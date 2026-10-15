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
        private readonly Material noteMaterial, circleMaterial, foregroundMaterial;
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
        private RhythmNoteGraphic[] notes;
        private readonly SpecialLaneGuideGraphic specialGuide;
        private readonly SpecialJudgementGraphic specialJudgement;
        private readonly Text specialHintTitle, specialHint, specialLineLabel;
        private readonly Text gestureHint;
        private readonly Text[] laneJudgements = new Text[5];
        private readonly float[] laneFeedbackUntil = new float[5];
        private LongNoteRibbonGraphic ribbons;
        private readonly NoteHitBurstGraphic hitBursts;
        private readonly GameplayCharacterView characters;
        private float feedbackUntil;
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
            foregroundMaterial = new Material(shader) { name = "Original stationary character stages" };
            foregroundMaterial.SetFloat("_Mode", 6);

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

            var road = FullRect("Empty highway", content).gameObject.AddComponent<RhythmLaneGraphic>();
            road.raycastTarget = false;
            specialGuide = FullRect("Special lane guide", content).gameObject.AddComponent<SpecialLaneGuideGraphic>();
            specialGuide.raycastTarget = false;
            characters = new GameplayCharacterView(content);
            specialJudgement = FullRect("Special judgement line", content).gameObject.AddComponent<SpecialJudgementGraphic>();
            specialJudgement.raycastTarget = false;
            for (int lane = 0; lane < 5; lane++)
            {
                var image = FullRect("Lane " + (lane + 1), content).gameObject.AddComponent<Image>();
                image.color = Color.clear;
                image.canvasRenderer.cullTransparentMesh = false;
                image.raycastTarget = true;
                var laneRaycast = image.gameObject.AddComponent<PerspectiveLaneRaycast>();
                laneRaycast.Lane = lane;
                laneRaycast.View = this;
                var touch = image.gameObject.AddComponent<LaneTouchArea>();
                touch.Game = game;
                touch.Lane = lane;
            }
            hitBursts = FullRect("Note hit bursts", content).gameObject.AddComponent<NoteHitBurstGraphic>();
            for (int lane = 0; lane < 5; lane++)
            {
                laneJudgements[lane] = Label("Lane judgement " + lane, content, "",
                    new Rect(PerspectiveLaneGeometry.CenterX(lane, PerspectiveLaneGeometry.JudgementY) - 80, 594, 160, 32),
                    24, Color.white);
                laneJudgements[lane].gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .9f);
            }
            Font korean = Resources.Load<Font>("Rhythm/Fonts/NanumGothic-Regular") ?? font;
            specialLineLabel = Label("Special judgement caption", content, "캐릭터를 누르세요", new Rect(1040, 673, 280, 42), 28, RhythmNoteGraphic.Gold);
            specialLineLabel.font = korean;
            specialLineLabel.gameObject.AddComponent<Outline>().effectColor = Color.black;
            specialHintTitle = Label("Special judgement title", content, "중앙 특수 노트", new Rect(1326, 183, 330, 40), 24, RhythmNoteGraphic.Gold);
            specialHintTitle.font = korean;
            specialHintTitle.gameObject.AddComponent<Outline>().effectColor = Color.black;
            specialHint = Label("Special judgement help", content, "", new Rect(1326, 223, 330, 72), 24, Color.white);
            specialHint.font = korean;
            specialHint.gameObject.AddComponent<Outline>().effectColor = Color.black;
            gestureHint = Label("Side gesture help", content, "좌우 레인 플릭\n파랑 화살표: 방향대로 튕기기", new Rect(1326, 320, 330, 100), 21, Color.white);
            gestureHint.font = korean;
            gestureHint.gameObject.AddComponent<Outline>().effectColor = Color.black;
            var pauseRect = FullRect("Pause", content);
            Place(pauseRect, new Rect(47, 14, 80, 80));
            pause = MenuButtonStyle.Create(pauseRect, "", font, game.TogglePause, PauseActionIconGraphic.Symbol.Pause);
            Artwork("Score card", content, clean, new Rect(1454, 20, 190, 136));
            score = Label("Score", content, "0", new Rect(1468, 26, 166, 50), 40, Color.white);
            combo = Label("Combo", content, "0", new Rect(1490, 96, 127, 55), 52, Color.white);
            var glow = combo.gameObject.AddComponent<Outline>();
            glow.effectColor = new Color(0, 0.6f, 1, 1);
            glow.effectDistance = new Vector2(2.5f, -2.5f);
            var outerGlow = combo.gameObject.AddComponent<Shadow>();
            outerGlow.effectColor = new Color(0, 1, 1, 0.65f);
            outerGlow.effectDistance = new Vector2(0, -1);
            judgement = Label("Judgement", content, "", new Rect(1090, 380, 230, 65), 34, Color.white);
            judgement.fontStyle = FontStyle.BoldAndItalic;
            judgement.transform.localRotation = Quaternion.Euler(0, 0, 9);
            perfect = Artwork("Original PERFECT lettering", content, original, new Rect(753, 510, 170, 77));
            Place(perfect.rectTransform, new Rect(1110, 370, 170, 77));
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
            // Keep view indices identical to RhythmSession, including editor preview charts.
            chart = (ChartNote[])chart.Clone();
            Array.Sort(chart, (a, b) => a.time != b.time ? a.time.CompareTo(b.time) : a.lane.CompareTo(b.lane));
            var seenChains = new System.Collections.Generic.HashSet<int>();
            if (noteLayer != null)
            {
                noteLayer.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(noteLayer.gameObject);
            }
            notes = new RhythmNoteGraphic[chart.Length];
            var layer = FullRect("Notes", content);
            noteLayer = layer;
            // Draw notes over the road and under the independently animated bodies.
            layer.SetSiblingIndex(characters.Root.GetSiblingIndex());
            specialJudgement.transform.SetSiblingIndex(characters.Root.GetSiblingIndex());
            ribbons = FullRect("Hold paths", layer).gameObject.AddComponent<LongNoteRibbonGraphic>();
            ribbons.raycastTarget = false;
            for (int i = 0; i < chart.Length; i++)
            {
                notes[i] = FullRect("Note " + i, layer).gameObject.AddComponent<RhythmNoteGraphic>();
                notes[i].Lane = chart[i].lane;
                notes[i].Special = chart[i].special;
                notes[i].Gesture = chart[i].gesture;
                notes[i].Checkpoint = chart[i].chainId > 0 && !seenChains.Add(chart[i].chainId);
                notes[i].raycastTarget = false;
                notes[i].gameObject.SetActive(false);
            }
        }

        public void RenderNotes(RhythmSession session, double time, float approach)
        {
            ribbons.Render(session, time, approach);
            SetCenterControl(game.CenterControlPosition, game.IsCenterCharacterHeld);
            specialJudgement.Render(session, game.JudgementTime, approach, game.CenterControlPosition, game.IsCenterInputHeld);
            specialHint.gameObject.SetActive(specialJudgement.Visible);
            specialHintTitle.gameObject.SetActive(specialJudgement.Visible);
            specialLineLabel.gameObject.SetActive(specialJudgement.Visible);
            specialHint.text = "누르고 좌우로 움직이세요\n놓쳐도 계속 이어갈 수 있어요";
            specialLineLabel.text = specialJudgement.Status;
            specialLineLabel.color = specialJudgement.FeedbackColor;
            specialHint.color = specialJudgement.FeedbackColor;
            gestureHint.gameObject.SetActive(session != null && session.HasGestureNotes);
            for (int i = 0; i < notes.Length; i++)
            {
                ChartNote note = session.GetNote(i);
                double remaining = note.time - time;
                float travel = (float)(1 - remaining / approach);
                float y = PerspectiveLaneGeometry.JudgementY * Mathf.Pow(Mathf.Max(0, travel), 1.65f);
                bool visible = !session.IsResolved(i) && remaining <= approach && y < 690;
                if (notes[i].gameObject.activeSelf != visible) notes[i].gameObject.SetActive(visible);
                if (!visible) continue;
                bool gesture = note.gesture != NoteGesture.Trace;
                float width = Mathf.Max(2, PerspectiveLaneGeometry.NoteWidth(note.lane, y, gesture ? .54f : note.special ? 0.105f : 0.86f));
                float height = width * (gesture ? .7f : note.special ? 0.52f : 0.23f);
                float x = PerspectiveLaneGeometry.PathX(note.Position, y);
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
            return TryReferencePoint(screenPoint, out Vector2 point) ? PerspectiveLaneGeometry.TouchLanePositionAt(point) : float.NaN;
        }

        public bool TryReferencePoint(Vector2 screenPoint, out Vector2 point)
        {
            point = default;
            if (overlay.activeSelf) return false;
            RefreshLayout();
            Camera camera = Canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : Canvas.worldCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(content, screenPoint, camera, out Vector2 local))
                return false;
            if (content.rect.width <= 0 || content.rect.height <= 0) return false;
            point = PerspectiveLaneGeometry.LocalToReference(local, content.rect);
            return !float.IsNaN(point.x) && !float.IsInfinity(point.x) && !float.IsNaN(point.y) && !float.IsInfinity(point.y);
        }

        public bool CanGrabCenterCharacter(Vector2 screenPoint) => game.State == PlayState.Playing &&
            game.Session != null && game.Session.HasSpecialNotes && TryReferencePoint(screenPoint, out Vector2 point) &&
            characters.CenterGrabBounds.Contains(point);

        public void SetCenterControl(float position, bool held)
        {
            characters.SetCenterPosition(position);
            specialGuide.CharacterPosition = specialGuide.KeyboardPosition = position;
            specialGuide.CharacterHeld = held;
            specialGuide.ShowKeyboard = held || UnityEngine.InputSystem.Keyboard.current != null;
            specialGuide.SetVerticesDirty();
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
            hitBursts.Tick();
            characters.Tick(game.Session, game.SongTime, game.SelectedSong != null ? game.SelectedSong.bpm : 120, playing);
            if (playing) SetCenterControl(game.CenterControlPosition, game.IsCenterCharacterHeld);
            if (!playing && game.State != PlayState.Paused) characters.Reset();
            for (int lane = 0; lane < laneJudgements.Length; lane++)
                if ((!playing && game.State != PlayState.Paused) || Time.unscaledTime > laneFeedbackUntil[lane])
                    laneJudgements[lane].text = "";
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
            characters.React(result, session, game.SongTime);
            notes[result.NoteIndex].gameObject.SetActive(false);
            hitBursts.Play(session.GetNote(result.NoteIndex).lane, result.Judgement, session.GetNote(result.NoteIndex).Position);
            int lane = session.GetNote(result.NoteIndex).lane;
            laneJudgements[lane].text = result.Judgement.ToString().ToUpperInvariant();
            laneJudgements[lane].color = result.Judgement == Judgement.Miss ? new Color(1, .3f, .4f) : new Color(.6f, 1, .88f);
            laneFeedbackUntil[lane] = Time.unscaledTime + .45f;
            perfect.gameObject.SetActive(result.Judgement == Judgement.Perfect);
            judgement.text = result.Judgement == Judgement.Perfect ? "" : result.Judgement.ToString().ToUpperInvariant();
            judgement.color = result.Judgement == Judgement.Miss ? new Color(1, 0.25f, 0.4f) : new Color(0.3f, 1, 1);
            feedbackUntil = Time.unscaledTime + 0.55f;
            UpdateStats(session);
        }

        public void BeginRun(RhythmSession session)
        {
            characters.Reset();
            hitBursts.Clear();
            overlay.SetActive(false);
            content.Find("Menu overlay/Primary").gameObject.SetActive(true);
            pause.interactable = true;
            perfect.gameObject.SetActive(false);
            judgement.text = countdown.text = "";
            foreach (Text label in laneJudgements) label.text = "";
            foreach (var note in notes) note.gameObject.SetActive(false);
            ribbons.Render(null, 0, 1);
            UpdateStats(session);
        }

        public void ShowReady(string track, string artist, int localBest, float duration)
        {
            characters.Reset();
            hitBursts.Clear();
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
                ? length + "\nSides: D / F / J / K. Centre: hold SPACE + Left / Right.\nTouch: hold the centre character and drag left / right."
                : length + "  /  MUSIC + VIDEO\n\nNo chart yet. Enjoy the song and background video.";
            primaryLabel.text = "PLAY  /  ENTER";
            best.text = "LOCAL BEST  " + localBest.ToString("N0");
            best.gameObject.SetActive(game.HasChart);
            secondary.gameObject.SetActive(false);
            pause.interactable = false;
        }

        public void ShowPause(string track)
        {
            hitBursts.Clear();
            SetSelectionControls(false);
            songSelect.gameObject.SetActive(true);
            overlay.SetActive(true);
            title.text = "PAUSED";
            subtitle.text = track;
            stats.text = "Your progress is held here.\nFor a long note, resume and grab the lower glowing marker.";
            primaryLabel.text = "RESUME";
            best.gameObject.SetActive(false);
            secondary.gameObject.SetActive(true);
        }

        public void HideMenu() => overlay.SetActive(false);

        public void ShowResults(RhythmSession session, int localBest)
        {
            characters.Reset();
            hitBursts.Clear();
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
            characters.Reset();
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
            characters.Reset();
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
            characters.Reset();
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
            var button = MenuButtonStyle.Create(rect, caption, font, action);
            label = rect.Find("Caption").GetComponent<Text>();
            return button;
        }

        public void Dispose()
        {
            UnityEngine.Canvas.preWillRenderCanvases -= RefreshLayout;
            UnityEngine.Object.Destroy(noteMaterial);
            UnityEngine.Object.Destroy(circleMaterial);
            UnityEngine.Object.Destroy(foregroundMaterial);
            characters.Dispose();
        }
    }
}
