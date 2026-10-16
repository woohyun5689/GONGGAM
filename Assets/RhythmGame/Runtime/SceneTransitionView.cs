using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>A blocking loading layer shared by screen changes, independent of either video player.</summary>
    public sealed class SceneTransitionView : System.IDisposable
    {
        private readonly RectTransform root, safeArea, content, referenceSafeArea, indicator;
        private readonly Text destination;
        private readonly Button cancel;
        private readonly MenuCharacterView characters;
        private float started;
        public MenuCharacterView CharactersView => characters;

        public SceneTransitionView(Canvas canvas, RectTransform playContent)
        {
            referenceSafeArea = (RectTransform)playContent.parent;
            root = Stretch("Scene transition", canvas.transform);
            var fill = root.gameObject.AddComponent<Image>();
            fill.color = new Color(0.015f, 0.015f, 0.02f, 0.65f);
            safeArea = Stretch("Safe Area", root);
            content = Stretch("Content", safeArea);
            ResponsiveUi.Fill(content);
            Font font = Resources.Load<Font>("Rhythm/Fonts/NanumGothic-Regular") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Label(content, font, "Eyebrow", "GONGGAM", new Rect(336, 245, 1000, 45), 25);
            destination = Label(content, font, "Destination", "", new Rect(236, 325, 1200, 92), 56);
            Label(content, font, "Status", "화면을 준비하고 있어요", new Rect(336, 443, 1000, 45), 26);
            var track = At("Loading track", content, new Rect(536, 535, 600, 7)).gameObject.AddComponent<MenuSurfaceGraphic>();
            track.color = new Color(1, 1, 1, 0.18f);
            track.raycastTarget = false;
            indicator = At("Loading indicator", content, new Rect(536, 535, 160, 7));
            var bar = indicator.gameObject.AddComponent<MenuSurfaceGraphic>();
            bar.color = new Color(0.96f, 0.95f, 0.92f);
            bar.raycastTarget = false;
            var cancelRect = At("Cancel", content, new Rect(716, 590, 240, MenuButtonStyle.Height));
            cancel = MenuButtonStyle.Create(cancelRect, "취소", font, () => { }, PauseActionIconGraphic.Symbol.Close);
            var characterTexture = Resources.Load<Texture2D>("Rhythm/Menu/Characters");
            if (characterTexture != null)
            {
                characters = new MenuCharacterView(content, characterTexture,
                    new Rect(486, 696, 700, 233), MenuCharacterMood.Loading);
                ResponsiveUi.Pin(characters.Root, new Rect(486, 696, 700, 233), ResponsiveUi.BottomCenter);
            }
            Canvas.preWillRenderCanvases += RefreshLayout;
            root.gameObject.SetActive(false);
        }

        public void Show(string title, UnityAction onCancel)
        {
            destination.text = title;
            cancel.onClick.RemoveAllListeners();
            cancel.gameObject.SetActive(onCancel != null);
            if (onCancel != null) cancel.onClick.AddListener(onCancel);
            started = Time.unscaledTime;
            root.gameObject.SetActive(true);
            Tick();
        }

        public void Tick()
        {
            if (!root.gameObject.activeSelf) return;
            root.SetAsLastSibling();
            RefreshLayout();
            ResponsiveUi.Pin(indicator, new Rect(536 + Mathf.PingPong((Time.unscaledTime - started) * 360, 440), 535, 160, 7), ResponsiveUi.Center);
            characters?.SetElapsedTime(Time.unscaledTime - started);
        }

        public void Hide() => root.gameObject.SetActive(false);

        public void Dispose() => Canvas.preWillRenderCanvases -= RefreshLayout;

        public void RefreshLayout()
        {
            if (root == null) return;
            ResponsiveUi.MirrorSafeArea(safeArea, referenceSafeArea);
            ResponsiveUi.FitLandscapeComposition(content);
            float height = Mathf.Max(MenuButtonStyle.Height, ResponsiveUi.TouchUnits(root.GetComponentInParent<Canvas>()));
            ResponsiveUi.Pin((RectTransform)cancel.transform, new Rect(716, 590, 240, height), ResponsiveUi.Center);
        }

        private static Text Label(Transform parent, Font font, string name, string text, Rect bounds, int size)
        {
            size = ResponsiveUi.ReadableFontSize(size);
            bounds.height = Mathf.Max(bounds.height, size * 1.3f);
            var label = At(name, parent, bounds).gameObject.AddComponent<Text>();
            label.font = font;
            label.text = text;
            label.fontSize = size;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = new Color(0.96f, 0.95f, 0.92f);
            label.raycastTarget = false;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 20;
            label.resizeTextMaxSize = size;
            return label;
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

        private static RectTransform At(string name, Transform parent, Rect bounds)
        {
            var rect = Stretch(name, parent);
            ResponsiveUi.Pin(rect, bounds, ResponsiveUi.Center);
            return rect;
        }
    }
}
