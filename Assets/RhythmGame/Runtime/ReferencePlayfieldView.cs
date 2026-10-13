using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    // Composes unchanged source pixels with an empty road and actual gameplay elements.
    public sealed class ReferencePlayfieldView : IDisposable
    {
        private readonly RhythmGameController game;
        private readonly Font font;
        private readonly Texture2D original, clean;
        private readonly Material noteMaterial, circleMaterial, foregroundMaterial, floorMaterial;
        private readonly CanvasScaler scaler;
        private readonly RectTransform safeRoot, content;
        private Rect layoutViewport, layoutSafeArea;
        private readonly GameObject overlay;
        private readonly Text score, combo, judgement, countdown, title, subtitle, stats, primaryLabel, best;
        private readonly ReferenceArtworkGraphic perfect;
        private readonly Button pause, secondary;
        private readonly Button previousSong, nextSong, songSelect;
        private readonly Text selectionHeading;
        private RectTransform noteLayer;
        private ReferenceArtworkGraphic[] notes;
        private LongNoteRibbonGraphic ribbons;
        private float feedbackUntil;
        private readonly Rect[] noteSamples = {
            new Rect(429, 493, 162, 43), new Rect(550, 592, 180, 48),
            new Rect(766, 438, 140, 39), new Rect(940, 591, 179, 49), new Rect(1081, 491, 163, 46)
        };
        public Canvas Canvas { get; }
        public RectTransform Content => content;

        public ReferencePlayfieldView(RhythmGameController controller, Transform parent)
        {
            game = controller;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            original = Resources.Load<Texture2D>("Rhythm/GameplayReference");
            clean = Resources.Load<Texture2D>("Rhythm/GameplayClean");
            if (original == null || clean == null) throw new InvalidOperationException("The reference playfield textures are missing.");
            Shader shader = Resources.Load<Shader>("Rhythm/ReferenceArtwork");
            if (shader == null) throw new InvalidOperationException("The reference artwork shader is missing.");
            noteMaterial = new Material(shader) { name = "Original neon note cutout" };
            noteMaterial.SetFloat("_Mode", 1);
            circleMaterial = new Material(shader) { name = "Original pause circle" };
            circleMaterial.SetFloat("_Mode", 2);
            foregroundMaterial = new Material(shader) { name = "Original character and ring cutouts" };
            foregroundMaterial.SetFloat("_Mode", 3);
            floorMaterial = new Material(shader) { name = "Subtle lane tint without neon rails" };
            floorMaterial.SetFloat("_Mode", 4);
            floorMaterial.SetFloat("_LaneOpacity", 0.15f);

            var canvasObject = new GameObject("Rhythm Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(parent, false);
            Canvas = canvasObject.GetComponent<Canvas>();
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;
            scaler = canvasObject.GetComponent<CanvasScaler>();
            // RefreshLayout supplies one scale for the entire reference composition,
            // including text and effects, using the available safe area.
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            safeRoot = FullRect("Safe Area", canvasObject.transform);
            content = FullRect("Content", safeRoot);
            content.anchorMin = content.anchorMax = new Vector2(0.5f, 0.5f);
            content.sizeDelta = new Vector2(PerspectiveLaneGeometry.ReferenceWidth, PerspectiveLaneGeometry.ReferenceHeight);
            content.anchoredPosition = Vector2.zero;

            var road = Artwork("Empty highway", content, clean, new Rect(0, 0, 1672, 941));
            road.Highway = true;
            road.EdgeInset = -12;
            road.material = floorMaterial;
            road.SetVerticesDirty();
            var foreground = Artwork("Original characters and foreground", content, original, new Rect(0, 0, 1672, 941));
            foreground.Highway = true;
            foreground.StartY = 690;
            foreground.EdgeInset = 12;
            foreground.material = foregroundMaterial;
            foreground.SetVerticesDirty();
            for (int lane = 0; lane < 5; lane++)
            {
                var image = FullRect("Lane " + (lane + 1), content).gameObject.AddComponent<Image>();
                image.color = Color.clear;
                image.canvasRenderer.cullTransparentMesh = false;
                image.raycastTarget = true;
                image.gameObject.AddComponent<PerspectiveLaneRaycast>().Lane = lane;
                var touch = image.gameObject.AddComponent<LaneTouchArea>();
                touch.Game = game;
                touch.Lane = lane;
            }
            var pauseArt = Artwork("Pause", content, original, new Rect(47, 5, 90, 90));
            pauseArt.material = circleMaterial;
            pauseArt.raycastTarget = true;
            pause = pauseArt.gameObject.AddComponent<Button>();
            pause.targetGraphic = pauseArt;
            pause.transition = Selectable.Transition.None;
            pause.navigation = new Navigation { mode = Navigation.Mode.None };
            pause.onClick.AddListener(game.TogglePause);
            Artwork("Score card", content, clean, new Rect(1454, 20, 190, 136));
            score = Label("Score", content, "0", new Rect(1468, 26, 166, 50), 40, Color.white);
            combo = Label("Combo", content, "0", new Rect(1490, 96, 127, 55), 52, Color.white);
            var glow = combo.gameObject.AddComponent<Outline>();
            glow.effectColor = new Color(0, 0.6f, 1, 1);
            glow.effectDistance = new Vector2(2.5f, -2.5f);
            var outerGlow = combo.gameObject.AddComponent<Shadow>();
            outerGlow.effectColor = new Color(0, 1, 1, 0.65f);
            outerGlow.effectDistance = new Vector2(0, -1);
            judgement = Label("Judgement", content, "", new Rect(750, 510, 172, 65), 34, Color.white);
            judgement.fontStyle = FontStyle.BoldAndItalic;
            judgement.transform.localRotation = Quaternion.Euler(0, 0, 9);
            perfect = Artwork("Original PERFECT lettering", content, original, new Rect(753, 510, 170, 77));
            perfect.material = noteMaterial;
            // Exclude the baked rails at both edges of the feedback crop.
            perfect.NormalizedOutline = new[] {
                new Vector2(0.065f, 0), new Vector2(0.90f, 0),
                new Vector2(0.97f, 1), new Vector2(0, 1), new Vector2(0, 0.43f)
            };
            perfect.gameObject.SetActive(false);
            countdown = Label("Countdown", content, "", new Rect(751, 290, 170, 110), 84, Color.white);

            var panel = FullRect("Menu overlay", content).gameObject.AddComponent<Image>();
            panel.color = new Color(0, 0, 0, 0.65f);
            overlay = panel.gameObject;
            title = Label("Title", panel.transform, "", new Rect(440, 265, 792, 85), 56, Color.white);
            subtitle = Label("Subtitle", panel.transform, "", new Rect(420, 345, 832, 60), 25, new Color(0.65f, 0.85f, 1));
            stats = Label("Stats", panel.transform, "", new Rect(450, 412, 772, 155), 25, Color.white);
            MakeButton("Primary", panel.transform, "PLAY", new Rect(686, 585, 300, 60), PrimaryAction, out primaryLabel);
            secondary = MakeButton("Secondary", panel.transform, "RESTART", new Rect(686, 660, 300, 48), game.StartSong, out _);
            best = Label("Best", panel.transform, "", new Rect(580, 656, 512, 42), 20, Color.white);
            selectionHeading = Label("Song selection", panel.transform, "SELECT SONG", new Rect(500, 200, 672, 42), 24, new Color(0.3f, 1, 1));
            previousSong = MakeButton("Previous song", panel.transform, "< PREVIOUS", new Rect(430, 735, 260, 56), () => game.ChangeSong(-1), out _);
            nextSong = MakeButton("Next song", panel.transform, "NEXT >", new Rect(982, 735, 260, 56), () => game.ChangeSong(1), out _);
            songSelect = MakeButton("Song select", panel.transform, "SONG SELECT", new Rect(686, 735, 300, 56), game.ReturnToSelection, out _);
            songSelect.gameObject.SetActive(false);
            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() == null)
            {
                var events = new GameObject("Rhythm Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(parent, false);
            }
            UnityEngine.Canvas.preWillRenderCanvases += RefreshLayout;
            RefreshLayout();
        }

        public void CreateNotes(ChartNote[] chart)
        {
            if (noteLayer != null)
            {
                noteLayer.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(noteLayer.gameObject);
            }
            notes = new ReferenceArtworkGraphic[chart.Length];
            // Polygons exclude the original lane rails and hold tails surrounding the tap-note art.
            Vector2[][] outlines = {
                Outline(0, 450,497, 581,497, 588,503, 580,525, 572,532, 435,532, 429,526, 439,504),
                Outline(1, 570,597, 716,597, 727,604, 725,620, 718,634, 562,636, 550,630, 552,618, 560,605),
                Outline(2, 781,442, 892,442, 902,447, 901,466, 895,474, 778,474, 769,470, 770,451),
                Outline(3, 953,596, 1099,596, 1110,604, 1117,623, 1111,634, 955,635, 943,628, 942,609),
                Outline(4, 1094,496, 1216,496, 1226,501, 1240,522, 1237,529, 1100,532, 1091,524, 1084,502)
            };
            var layer = FullRect("Notes", content);
            noteLayer = layer;
            layer.SetSiblingIndex(7);
            ribbons = FullRect("Hold paths", layer).gameObject.AddComponent<LongNoteRibbonGraphic>();
            ribbons.raycastTarget = false;
            for (int i = 0; i < chart.Length; i++)
            {
                notes[i] = Artwork("Note " + i, layer, original, noteSamples[chart[i].lane]);
                notes[i].material = noteMaterial;
                notes[i].NormalizedOutline = outlines[chart[i].lane];
                notes[i].gameObject.SetActive(false);
            }
        }

        private Vector2[] Outline(int lane, params float[] points)
        {
            Rect sample = noteSamples[lane];
            var polygon = new Vector2[points.Length / 2];
            for (int i = 0; i < polygon.Length; i++)
                polygon[i] = new Vector2((points[i * 2] - sample.x) / sample.width, (points[i * 2 + 1] - sample.y) / sample.height);
            return polygon;
        }

        public void RenderNotes(RhythmSession session, double time, float approach)
        {
            ribbons.Render(session, time, approach);
            for (int i = 0; i < notes.Length; i++)
            {
                ChartNote note = session.GetNote(i);
                double remaining = note.time - time;
                float travel = (float)(1 - remaining / approach);
                float y = PerspectiveLaneGeometry.JudgementY * Mathf.Pow(Mathf.Max(0, travel), 1.65f);
                bool visible = !session.IsResolved(i) && remaining <= approach && y < 690;
                if (notes[i].gameObject.activeSelf != visible) notes[i].gameObject.SetActive(visible);
                if (!visible) continue;
                float width = Mathf.Max(2, PerspectiveLaneGeometry.NoteWidth(note.lane, y, 0.86f));
                float height = width * noteSamples[note.lane].height / noteSamples[note.lane].width;
                float x = PerspectiveLaneGeometry.CenterX(note.lane, y);
                Place(notes[i].rectTransform, new Rect(x - width / 2, y - height / 2, width, height));
            }
            countdown.text = time < 0 ? Math.Ceiling(-time).ToString() : "";
        }

        public int LaneAtScreenPoint(Vector2 screenPoint)
        {
            float position = LanePositionAtScreenPoint(screenPoint);
            return float.IsNaN(position) ? -1 : Mathf.Clamp(Mathf.FloorToInt(position + 0.5f), 0, 4);
        }

        public float LanePositionAtScreenPoint(Vector2 screenPoint)
        {
            if (overlay.activeSelf) return float.NaN;
            RefreshLayout();
            Camera camera = Canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : Canvas.worldCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(content, screenPoint, camera, out Vector2 local))
                return float.NaN;
            if (content.rect.width <= 0 || content.rect.height <= 0) return float.NaN;
            return PerspectiveLaneGeometry.LanePositionAt(PerspectiveLaneGeometry.LocalToReference(local, content.rect));
        }

        public void RefreshLayout()
        {
            if (Canvas == null) return;
            Rect viewport = Canvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? new Rect(0, 0, Screen.width, Screen.height)
                : Canvas.pixelRect;
            // A minimized window can temporarily report an empty rendering area.
            if (viewport.width <= 0 || viewport.height <= 0) return;
            Rect safe = viewport;
            bool rendersToScreen = Canvas.renderMode == RenderMode.ScreenSpaceOverlay ||
                (Canvas.worldCamera != null && Canvas.worldCamera.targetTexture == null);
            if (rendersToScreen)
            {
                Rect screenSafe = Screen.safeArea;
                safe = Rect.MinMaxRect(Mathf.Max(viewport.xMin, screenSafe.xMin),
                    Mathf.Max(viewport.yMin, screenSafe.yMin),
                    Mathf.Min(viewport.xMax, screenSafe.xMax),
                    Mathf.Min(viewport.yMax, screenSafe.yMax));
                if (safe.width <= 0 || safe.height <= 0) safe = viewport;
            }
            float scale = Mathf.Min(safe.width / PerspectiveLaneGeometry.ReferenceWidth,
                safe.height / PerspectiveLaneGeometry.ReferenceHeight);
            if (viewport == layoutViewport && safe == layoutSafeArea && Mathf.Approximately(Canvas.scaleFactor, scale)) return;

            layoutViewport = viewport;
            layoutSafeArea = safe;
            scaler.scaleFactor = scale;
            // Input callbacks can precede CanvasScaler's rendering callback. Apply
            // the same scale now so hit coordinates use the resized layout too.
            Canvas.scaleFactor = scale;
            safeRoot.anchorMin = new Vector2((safe.xMin - viewport.xMin) / viewport.width,
                (safe.yMin - viewport.yMin) / viewport.height);
            safeRoot.anchorMax = new Vector2((safe.xMax - viewport.xMin) / viewport.width,
                (safe.yMax - viewport.yMin) / viewport.height);
            ((RectTransform)Canvas.transform).ForceUpdateRectTransforms();
        }

        public void Tick(bool playing)
        {
            if (!playing || Time.unscaledTime <= feedbackUntil) return;
            perfect.gameObject.SetActive(false);
            judgement.text = "";
        }

        public void UpdateStats(RhythmSession session)
        {
            score.text = session != null ? session.Score.ToString("N0") : "0";
            combo.text = session != null ? session.Combo.ToString() : "0";
        }

        public void ShowJudgement(HitResult result, RhythmSession session)
        {
            notes[result.NoteIndex].gameObject.SetActive(false);
            perfect.gameObject.SetActive(result.Judgement == Judgement.Perfect);
            judgement.text = result.Judgement == Judgement.Perfect ? "" : result.Judgement.ToString().ToUpperInvariant();
            judgement.color = result.Judgement == Judgement.Miss ? new Color(1, 0.25f, 0.4f) : new Color(0.3f, 1, 1);
            feedbackUntil = Time.unscaledTime + 0.55f;
            UpdateStats(session);
        }

        public void BeginRun(RhythmSession session)
        {
            overlay.SetActive(false);
            content.Find("Menu overlay/Primary").gameObject.SetActive(true);
            pause.interactable = true;
            perfect.gameObject.SetActive(false);
            judgement.text = countdown.text = "";
            foreach (var note in notes) note.gameObject.SetActive(false);
            ribbons.Render(null, 0, 1);
            UpdateStats(session);
        }

        public void ShowReady(string track, string artist, int localBest, float duration)
        {
            overlay.SetActive(true);
            SetSelectionControls(true);
            songSelect.gameObject.SetActive(false);
            content.Find("Menu overlay/Primary").gameObject.SetActive(true);
            UpdateStats(null);
            judgement.text = countdown.text = "";
            perfect.gameObject.SetActive(false);
            title.text = track;
            subtitle.text = artist;
            string length = TimeSpan.FromSeconds(Math.Ceiling(duration)).ToString(@"m\:ss");
            stats.text = game.HasChart
                ? length + "\nTap notes at the line. Hold + drag along linked notes.\nD / F / SPACE / J / K: hold the key under the path."
                : length + "  /  MUSIC + VIDEO\n\nNo chart yet. Enjoy the song and background video.";
            primaryLabel.text = "PLAY  /  ENTER";
            best.text = "LOCAL BEST  " + localBest.ToString("N0");
            best.gameObject.SetActive(game.HasChart);
            secondary.gameObject.SetActive(false);
            pause.interactable = false;
        }

        public void ShowPause(string track)
        {
            SetSelectionControls(false);
            songSelect.gameObject.SetActive(true);
            overlay.SetActive(true);
            title.text = "PAUSED";
            subtitle.text = track;
            stats.text = "Your progress is held here.\nFor a long note, resume and grab its glowing path again.";
            primaryLabel.text = "RESUME";
            best.gameObject.SetActive(false);
            secondary.gameObject.SetActive(true);
        }

        public void HideMenu() => overlay.SetActive(false);

        public void ShowResults(RhythmSession session, int localBest)
        {
            SetSelectionControls(false);
            songSelect.gameObject.SetActive(true);
            overlay.SetActive(true);
            title.text = "TRACK COMPLETE";
            subtitle.text = session.Accuracy.ToString("F2") + "% ACCURACY   /   " + session.Score.ToString("N0") + " POINTS";
            stats.text = "PERFECT  " + session.Count(Judgement.Perfect) + "      GREAT  " + session.Count(Judgement.Great) +
                "\nGOOD  " + session.Count(Judgement.Good) + "      MISS  " + session.Count(Judgement.Miss) +
                "\n\nMAX COMBO  " + session.MaxCombo + " / " + session.TotalNotes;
            primaryLabel.text = "PLAY AGAIN";
            best.gameObject.SetActive(true);
            best.text = "LOCAL BEST  " + localBest.ToString("N0");
            secondary.gameObject.SetActive(false);
            pause.interactable = false;
        }

        public void ShowError(string message)
        {
            overlay.SetActive(true);
            SetSelectionControls(false);
            songSelect.gameObject.SetActive(true);
            title.text = "CHECK SONG CHART";
            subtitle.text = message;
            stats.text = "Fix the Song Chart in the Inspector, then enter Play mode again.";
            content.Find("Menu overlay/Primary").gameObject.SetActive(false);
            secondary.gameObject.SetActive(false);
        }

        private void SetSelectionControls(bool selecting)
        {
            selectionHeading.gameObject.SetActive(selecting);
            selectionHeading.text = "SELECT SONG" + (game.SongCount > 0 ? "  /  " + (game.SelectedSongIndex + 1) + " OF " + game.SongCount : "");
            previousSong.gameObject.SetActive(selecting && game.SongCount > 1);
            nextSong.gameObject.SetActive(selecting && game.SongCount > 1);
        }

        public void ShowLoading(string track)
        {
            overlay.SetActive(true);
            SetSelectionControls(false);
            title.text = track;
            subtitle.text = "LOADING VIDEO";
            stats.text = "Playback will begin when the video is ready.";
            content.Find("Menu overlay/Primary").gameObject.SetActive(false);
            secondary.gameObject.SetActive(false);
            best.gameObject.SetActive(false);
            songSelect.gameObject.SetActive(true);
            pause.interactable = false;
        }

        public void ShowPreviewComplete(string track)
        {
            overlay.SetActive(true);
            SetSelectionControls(false);
            title.text = "PLAYBACK COMPLETE";
            subtitle.text = track;
            stats.text = "No chart yet. Choose another song or play again.";
            content.Find("Menu overlay/Primary").gameObject.SetActive(true);
            primaryLabel.text = "PLAY AGAIN";
            best.gameObject.SetActive(false);
            secondary.gameObject.SetActive(false);
            songSelect.gameObject.SetActive(true);
            pause.interactable = false;
        }

        private void PrimaryAction()
        {
            if (game.State == PlayState.Paused) game.ResumeSong();
            else if (game.State == PlayState.Ready || game.State == PlayState.Results) game.StartSong();
        }

        private RectTransform FullRect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static void Place(RectTransform rect, Rect pixels)
        {
            rect.anchorMin = new Vector2(pixels.xMin / 1672, 1 - pixels.yMax / 941);
            rect.anchorMax = new Vector2(pixels.xMax / 1672, 1 - pixels.yMin / 941);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private ReferenceArtworkGraphic Artwork(string name, Transform parent, Texture2D texture, Rect pixels)
        {
            var rect = FullRect(name, parent);
            Place(rect, pixels);
            var graphic = rect.gameObject.AddComponent<ReferenceArtworkGraphic>();
            graphic.Artwork = texture;
            graphic.SourcePixels = pixels;
            graphic.raycastTarget = false;
            graphic.SetAllDirty();
            return graphic;
        }

        private Text Label(string name, Transform parent, string value, Rect pixels, int size, Color color)
        {
            var rect = FullRect(name, parent);
            Place(rect, pixels);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.text = value;
            label.fontSize = size;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = color;
            label.raycastTarget = false;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 1;
            label.resizeTextMaxSize = size;
            return label;
        }

        private Button MakeButton(string name, Transform parent, string caption, Rect pixels, UnityEngine.Events.UnityAction action, out Text label)
        {
            var rect = FullRect(name, parent);
            Place(rect, pixels);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0, 0.12f, 0.2f, 0.96f);
            var border = rect.gameObject.AddComponent<Outline>();
            border.effectColor = new Color(0, 0.8f, 1, 0.8f);
            border.effectDistance = new Vector2(1, -1);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(action);
            label = Label("Caption", rect, caption, new Rect(0, 0, 1672, 941), 25, Color.white);
            return button;
        }

        public void Dispose()
        {
            UnityEngine.Canvas.preWillRenderCanvases -= RefreshLayout;
            UnityEngine.Object.Destroy(noteMaterial);
            UnityEngine.Object.Destroy(circleMaterial);
            UnityEngine.Object.Destroy(foregroundMaterial);
            UnityEngine.Object.Destroy(floorMaterial);
        }
    }
}
