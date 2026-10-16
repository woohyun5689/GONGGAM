using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>The approved illustration stays intact; lighting, dust and touch response are live UI.</summary>
    public sealed class TitleStageView : MonoBehaviour, IPointerDownHandler
    {
        public const float ExitDuration = 0.62f;
        private RhythmGameController game;
        private RectTransform referenceSafeArea, safeArea, composition, artRect;
        private RawImage surround;
        private Image fade;
        private Text startPrompt;
        private TitlePromptMotion promptMotion;
        private TitleStageEffectsGraphic effects;
        private Material artworkMaterial, surroundMaterial;
        private Canvas canvas;
        private float elapsed, exitElapsed;
        private bool exiting;
        private bool skipDelta;
        private int lastFrame = -1;
        private static readonly int AnimationTime = Shader.PropertyToID("_AnimationTime");

        public bool IsExiting => exiting;
        public bool ExitComplete => exiting && exitElapsed >= ExitDuration;
        public float Elapsed => elapsed;
        public RectTransform ArtworkRect => artRect;
        public Text StartPrompt => startPrompt;

        public void Initialize(RhythmGameController controller, RectTransform referenceSafe, Font font)
        {
            game = controller;
            referenceSafeArea = referenceSafe;
            canvas = GetComponentInParent<Canvas>();
            var hitArea = gameObject.AddComponent<Image>();
            hitArea.color = new Color(0.035f, 0.018f, 0.014f, 1);
            hitArea.raycastTarget = true; // Includes the margins of ultra-wide and notched screens.
            Texture2D artwork = Resources.Load<Texture2D>("Rhythm/Menu/StageTitle");
            Texture2D cleanArtwork = Resources.Load<Texture2D>("Rhythm/Menu/StageTitleClean");
            Shader shader = Resources.Load<Shader>("Rhythm/TitleStage");
            if (artwork == null) Debug.LogError("The stage title artwork is missing.");
            if (cleanArtwork == null) Debug.LogError("The title's text-free floor plate is missing.");
            if (shader == null) Debug.LogError("The stage title shader is missing.");
            surround = Stretch("Warm stage surround", transform).gameObject.AddComponent<RawImage>();
            surround.texture = artwork;
            surround.raycastTarget = false;
            if (shader != null)
            {
                surroundMaterial = new Material(shader) { name = "Stage surround (runtime)" };
                surroundMaterial.SetFloat("_Backdrop", 1);
                surround.material = surroundMaterial;
            }
            else surround.color = new Color(.2f, .14f, .1f, 1);
            safeArea = Stretch("Safe Area", transform);
            safeArea.gameObject.AddComponent<RectMask2D>();
            composition = Stretch("Composition", safeArea);
            artRect = Stretch("Artwork", composition);
            artRect.anchorMin = artRect.anchorMax = new Vector2(.5f, .5f);
            artRect.sizeDelta = new Vector2(1672, 941);
            var art = artRect.gameObject.AddComponent<RawImage>();
            art.texture = artwork;
            art.raycastTarget = false;
            if (shader != null)
            {
                artworkMaterial = new Material(shader) { name = "Stage title (runtime)" };
                artworkMaterial.SetTexture("_CleanStageTex", cleanArtwork);
                art.material = artworkMaterial;
            }
            else art.texture = cleanArtwork;
            effects = Stretch("Stage lighting and dust", artRect).gameObject.AddComponent<TitleStageEffectsGraphic>();
            effects.raycastTarget = false;
            var promptRect = Stretch("Start prompt", composition);
            ResponsiveUi.Pin(promptRect, new Rect(534, 805, 600, 90), ResponsiveUi.BottomCenter);
            startPrompt = promptRect.gameObject.AddComponent<Text>();
            startPrompt.font = font;
            startPrompt.fontSize = 40;
            startPrompt.fontStyle = FontStyle.Bold;
            startPrompt.alignment = TextAnchor.MiddleCenter;
            startPrompt.text = "화면을 터치해 시작";
            startPrompt.color = Color.white;
            startPrompt.raycastTarget = false;
            promptMotion = startPrompt.gameObject.AddComponent<TitlePromptMotion>();
            startPrompt.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1, -2);
            var versionRect = Stretch("Version", safeArea);
            versionRect.anchorMin = versionRect.anchorMax = versionRect.pivot = new Vector2(1, 1);
            versionRect.anchoredPosition = new Vector2(-30, -22);
            versionRect.sizeDelta = new Vector2(210, 28);
            var version = versionRect.gameObject.AddComponent<Text>();
            version.font = font;
            version.fontSize = 20;
            version.alignment = TextAnchor.MiddleRight;
            version.text = "v" + Application.version;
            version.color = new Color(1, .93f, .8f, .65f);
            version.raycastTarget = false;
            fade = Stretch("Stage fade", transform).gameObject.AddComponent<Image>();
            fade.color = Color.black;
            fade.raycastTarget = false;
        }

        public void Open()
        {
            startPrompt.gameObject.SetActive(true);
            elapsed = 0;
            skipDelta = false;
            lastFrame = Time.frameCount;
            CancelExit();
            RefreshLayout();
            Render();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                game.ContinueFromTitle(eventData.position);
        }

        public void BeginExit(Vector2 screenPoint)
        {
            if (exiting) return;
            RefreshLayout();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(artRect, screenPoint,
                canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, out Vector2 local);
            var point = new Vector2(Mathf.Clamp(local.x + 836, 0, 1672), Mathf.Clamp(470.5f - local.y, 0, 941));
            exiting = true;
            exitElapsed = 0;
            effects.TapPoint = point;
            Render();
        }

        public void CancelExit()
        {
            exiting = false;
            exitElapsed = 0;
            if (effects != null) effects.SetTime(elapsed, -1);
            if (fade != null) fade.color = Color.clear;
        }

        public void SkipNextDelta() => skipDelta = true;

        public void Tick(bool animate)
        {
            RefreshLayout();
            if (!gameObject.activeInHierarchy) return;
            if (lastFrame != Time.frameCount)
            {
                lastFrame = Time.frameCount;
                if (animate)
                {
                    if (skipDelta) skipDelta = false;
                    else
                    {
                        elapsed += Time.unscaledDeltaTime;
                        if (exiting) exitElapsed += Time.unscaledDeltaTime;
                    }
                }
            }
            Render();
        }

        public void RefreshLayout()
        {
            if (artRect == null) return;
            ResponsiveUi.MirrorSafeArea(safeArea, referenceSafeArea);
            ResponsiveUi.FitLandscapeComposition(composition);
            Vector2 available = composition.rect.size;
            float scale = Mathf.Max(available.x / 1672, available.y / 941);
            if (scale <= 0) return;
            artRect.localScale = Vector3.one * scale;
            // Preserve the approved framing. The prompt is independent of the artwork crop.
            float visibleHeight = available.y / (941 * scale);
            float bottom = Mathf.Min(Mathf.Max(.04f, .84f - visibleHeight), 1 - visibleHeight);
            bool promptCropped = bottom > .075f;
            if (promptCropped) bottom = Mathf.Min(Mathf.Max(.13f, bottom), 1 - visibleHeight);
            artRect.anchoredPosition = new Vector2(0, (.5f - bottom - visibleHeight * .5f) * 941 * scale);
            // Keep the prompt at the composition's bottom edge, including on unfolded displays.
        }

        private void Render()
        {
            // Only the independent text mesh receives motion; the floor has no animation inputs.
            float pulse = .5f - .5f * Mathf.Cos(elapsed * (Mathf.PI * 2 / 2.6f));
            float promptScale = Mathf.Lerp(.94f, 1.12f, pulse);
            float edgeLift = Mathf.Sin(elapsed * (Mathf.PI * 2 / 2.6f)) * 5f;
            float brightness = Mathf.Lerp(.78f, 1.08f, pulse);
            float leaving = exiting ? Mathf.Clamp01(exitElapsed / ExitDuration) : 0;
            if (artworkMaterial != null)
            {
                artworkMaterial.SetFloat(AnimationTime, elapsed);
            }
            promptMotion.SetMotion(promptScale, edgeLift, brightness * (1 - leaving));
            effects.SetTime(elapsed, exiting ? exitElapsed : -1);
            float alpha = exiting ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.26f, ExitDuration, exitElapsed))
                : 1 - Mathf.SmoothStep(0, 1, elapsed / .65f);
            fade.color = new Color(.018f, .009f, .006f, alpha);
        }

        private void OnDestroy()
        {
            if (artworkMaterial != null) Destroy(artworkMaterial);
            if (surroundMaterial != null) Destroy(surroundMaterial);
        }

        private static RectTransform Stretch(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }
    }
}
