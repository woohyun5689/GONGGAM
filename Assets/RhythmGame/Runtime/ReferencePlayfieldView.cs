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
        private readonly Texture2D original;
        private readonly Material noteMaterial, circleMaterial, foregroundMaterial;
        private readonly CanvasScaler scaler;
        private readonly RectTransform safeRoot, content;
        private Rect layoutViewport, layoutSafeArea;
        private float layoutDensity;
        private readonly GameObject overlay;
        private readonly Text score, combo, judgement, countdown, title, subtitle, stats, primaryLabel, best;
        private readonly RectTransform songProgressRoot;
        private readonly SongProgressGraphic songProgress;
        private readonly Text elapsedTime, remainingTime;
        private int lastElapsedSecond = -1, lastRemainingSecond = -1;
        private readonly ReferenceArtworkGraphic perfect;
        private readonly Button pause, secondary;
        private readonly Button previousSong, nextSong, songSelect;
        private readonly Text selectionHeading;
        private RectTransform noteLayer;
        private RhythmNoteGraphic[] notes;
        private readonly SpecialLaneGuideGraphic specialGuide;
        private readonly SpecialJudgementGraphic specialJudgement;
        private LongNoteRibbonGraphic ribbons;
        private readonly NoteHitBurstGraphic hitBursts;
        private readonly RhythmLaneGraphic road;
        private readonly GameplayCharacterView characters;
        private readonly PlayTouchPadsGraphic touchPads;
        private readonly GameObject lessonPanel;
        private readonly Text lessonTitle, lessonInstruction, lessonStatus;
        private readonly Button skipLesson;
        private float feedbackUntil;
        public Canvas Canvas { get; }
        public RectTransform Content => content;

        public ReferencePlayfieldView(RhythmGameController controller, Transform parent)
        {
            game = controller;
            font = Resources.Load<Font>("Rhythm/Fonts/NanumGothic-Regular") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            original = Resources.Load<Texture2D>("Rhythm/GameplayReference");
            if (original == null) throw new InvalidOperationException("The reference playfield texture is missing.");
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
            // Lanes and hit coordinates use the entire available safe screen.
            ResponsiveUi.Fill(content);

            road = FullRect("Empty highway", content).gameObject.AddComponent<RhythmLaneGraphic>();
            road.raycastTarget = false;
            touchPads = FullRect("Touch pads", content).gameObject.AddComponent<PlayTouchPadsGraphic>();
            touchPads.raycastTarget = false;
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
            ApplyPlaySettings();
            var pauseRect = FullRect("Pause", content);
            ResponsiveUi.PinTop(pauseRect, new Rect(40, 24, 104, 104), false);
            pause = MenuButtonStyle.Create(pauseRect, "", font, game.TogglePause, PauseActionIconGraphic.Symbol.Pause);
            // The old artwork includes a baked COMBO caption; keep this card score-only.
            var scoreCard = FullRect("Score card", content);
            ResponsiveUi.PinTop(scoreCard, new Rect(1354, 24, 278, 118), true);
            var scoreSurface = scoreCard.gameObject.AddComponent<ScoreCardGraphic>();
            scoreSurface.raycastTarget = false;
            var scoreCaption = Label("Score caption", content, "SCORE", new Rect(1370, 34, 246, 30),
                22, new Color(.3f, 1, 1));
            ResponsiveUi.PinTop(scoreCaption.rectTransform, new Rect(1370, 34, 246, 30), true);
            score = Label("Score", content, "0", new Rect(1468, 26, 166, 50), 40, Color.white);
            ResponsiveUi.PinTop(score.rectTransform, new Rect(1370, 66, 246, 64), true);
            score.fontSize = score.resizeTextMaxSize = 50;

            songProgressRoot = FullRect("Song progress", content);
            // Keep the bar outside the score card, with an 18-unit gap below it.
            ResponsiveUi.PinTop(songProgressRoot, new Rect(1354, 160, 278, 64), true);
            var progressFrame = FullRect("Neon frame", songProgressRoot);
            ResponsiveUi.SetBounds(progressFrame, new Rect(0, 0, 278, 22));
            var progressArt = progressFrame.gameObject.AddComponent<RawImage>();
            progressArt.texture = Resources.Load<Texture2D>("Rhythm/SongProgressNeon");
            // Crop away the source's black margins and sample time labels.
            progressArt.uvRect = new Rect(0, 1f - 426f / 724f, 1, 148f / 724f);
            progressArt.raycastTarget = false;
            var progressFill = FullRect("Cyan fill", progressFrame);
            songProgress = progressFill.gameObject.AddComponent<SongProgressGraphic>();
            songProgress.raycastTarget = false;
            elapsedTime = ProgressTimeLabel("Elapsed", new Rect(16, 28, 114, 34), TextAnchor.MiddleLeft);
            remainingTime = ProgressTimeLabel("Remaining", new Rect(148, 28, 114, 34), TextAnchor.MiddleRight);
            UpdateSongProgress(0, game.TrackDurationSeconds);
            // One centred stack: judgement above a larger combo, clear of the receivers.
            var hitFeedback = FullRect("Hit feedback", content);
            ResponsiveUi.PlaceFixed(hitFeedback, new Rect(656, 260, 360, 208));
            combo = Label("Combo", hitFeedback, "", new Rect(0, 100, 360, 108), 88, Color.white);
            ResponsiveUi.SetBounds(combo.rectTransform, new Rect(0, 100, 360, 108));
            combo.fontStyle = FontStyle.Bold;
            AddFeedbackOutline(combo);
            var glow = combo.gameObject.AddComponent<Outline>();
            glow.effectColor = new Color(0, 0.6f, 1, 1);
            glow.effectDistance = new Vector2(2.5f, -2.5f);
            var outerGlow = combo.gameObject.AddComponent<Shadow>();
            outerGlow.effectColor = new Color(0, 1, 1, 0.65f);
            outerGlow.effectDistance = new Vector2(0, -1);
            judgement = Label("Judgement", hitFeedback, "", new Rect(0, 26, 360, 64), 48, Color.white);
            ResponsiveUi.SetBounds(judgement.rectTransform, new Rect(0, 26, 360, 64));
            judgement.fontStyle = FontStyle.BoldAndItalic;
            AddFeedbackOutline(judgement);
            perfect = Artwork("Original PERFECT lettering", hitFeedback, original, new Rect(753, 510, 170, 77));
            ResponsiveUi.SetBounds(perfect.rectTransform, new Rect(70, 0, 220, 100));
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
            var lesson = FullRect("First play lesson", content);
            ResponsiveUi.Pin(lesson, new Rect(40, 160, 690, 245), ResponsiveUi.TopLeft);
            var lessonBackground = lesson.gameObject.AddComponent<MenuSurfaceGraphic>();
            lessonBackground.color = new Color(.025f, .045f, .065f, .96f);
            lessonBackground.Radius = 20;
            lessonBackground.raycastTarget = false;
            lessonPanel = lesson.gameObject;
            lessonTitle = LessonLabel(lesson, "Step", new Vector2(22, 12), new Vector2(646, 56), 38);
            lessonInstruction = LessonLabel(lesson, "Instruction", new Vector2(22, 75), new Vector2(646, 98), 30);
            lessonStatus = LessonLabel(lesson, "Status", new Vector2(22, 181), new Vector2(646, 48), 28);
            var skipRect = FullRect("Skip lesson", content);
            ResponsiveUi.Pin(skipRect, new Rect(1362, 218, 270, 90), ResponsiveUi.TopRight);
            skipLesson = MenuButtonStyle.Create(skipRect, "건너뛰기", font, game.SkipTutorial);
            ShowLesson(false);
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
            specialJudgement.transform.SetSiblingIndex(layer.GetSiblingIndex());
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

        public void ApplyPlaySettings()
        {
            road.FloorOpacity = game.LaneOpacity;
            hitBursts.Simple = game.SimpleHitEffects;
        }

        public void RenderNotes(RhythmSession session, double time, float approach)
        {
            approach = Mathf.Max(.5f, approach);
            ribbons.Render(session, time, approach);
            SetCenterControl(game.CenterControlPosition, game.IsCenterCharacterHeld);
            // Use this frame's calibrated display time for the target as well as the path.
            specialJudgement.Render(session, time, approach, game.CenterControlPosition, game.IsCenterInputHeld);
            for (int i = 0; i < notes.Length; i++)
            {
                ChartNote note = session.GetNote(i);
                double remaining = note.time - time;
                // Keep every unresolved head on its receiver throughout the late-hit
                // window, including fast approaches that would otherwise leave the screen.
                Vector2 point = PerspectiveLaneGeometry.TravellingPoint(note.Position, note.time, time, approach, true);
                float y = point.y;
                bool visible = !session.IsResolved(i) && remaining <= approach;
                if (notes[i].gameObject.activeSelf != visible) notes[i].gameObject.SetActive(visible);
                if (!visible) continue;
                float diameter = PerspectiveLaneGeometry.NoteDiameter(note.lane, y);
                Place(notes[i].rectTransform, new Rect(point.x - diameter / 2, y - diameter / 2, diameter, diameter));
            }
            // Count down to calibrated chart zero; input calibration only affects notes.
            countdown.text = game.State == PlayState.Playing && game.SongTime < 0
                ? Math.Ceiling(-game.SongTime).ToString() : "";
            if (!game.IsTutorial) UpdateSongProgress(game.TrackElapsedSeconds, game.TrackDurationSeconds);
        }

        private Text ProgressTimeLabel(string name, Rect bounds, TextAnchor alignment)
        {
            Text label = Label(name, songProgressRoot, "", bounds, 26, new Color(.78f, .88f, 1));
            ResponsiveUi.SetBounds(label.rectTransform, bounds);
            label.alignment = alignment;
            label.resizeTextMinSize = 22;
            return label;
        }

        private void UpdateSongProgress(double elapsed, double total)
        {
            if (double.IsNaN(total) || double.IsInfinity(total) || total <= 0) total = 0;
            if (double.IsNaN(elapsed) || double.IsInfinity(elapsed)) elapsed = 0;
            elapsed = Math.Max(0, Math.Min(total, elapsed));
            songProgress.Progress = total > 0 ? (float)(elapsed / total) : 0;
            int elapsedSecond = (int)Math.Floor(elapsed);
            int remainingSecond = (int)Math.Ceiling(Math.Max(0, total - elapsed));
            // Rebuild text only when the displayed second changes.
            if (elapsedSecond != lastElapsedSecond)
            {
                lastElapsedSecond = elapsedSecond;
                elapsedTime.text = ProgressTime(elapsedSecond);
            }
            if (remainingSecond != lastRemainingSecond)
            {
                lastRemainingSecond = remainingSecond;
                remainingTime.text = "−" + ProgressTime(remainingSecond);
            }
        }

        private static string ProgressTime(int seconds) => (seconds / 60) + ":" + (seconds % 60).ToString("D2");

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
            if (content.rect.width <= 0 || content.rect.height <= 0 || !content.rect.Contains(local)) return false;
            point = PerspectiveLaneGeometry.LocalToReference(local, content.rect);
            return !float.IsNaN(point.x) && !float.IsInfinity(point.x) && !float.IsNaN(point.y) && !float.IsInfinity(point.y);
        }

        public bool CanGrabCenterCharacter(Vector2 screenPoint)
        {
            if (game.State != PlayState.Playing || game.Session == null || !game.Session.HasSpecialNotes ||
                !TryReferencePoint(screenPoint, out Vector2 point)) return false;
            // The body, floor ring and lower centre pad all control the same character.
            // A touch below/outside the body used to start a session hold without capturing
            // the character, so the pattern accepted input while the body stayed still.
            int lane = PerspectiveLaneGeometry.TouchLaneAt(point);
            if (lane >= 0 && lane != 2) return false;
            return characters.CenterGrabBounds.Contains(point) || lane == 2;
        }

        public void SetCenterControl(float position, bool held)
        {
            characters.SetCenterPosition(position);
            specialGuide.CharacterPosition = specialGuide.KeyboardPosition = position;
            specialGuide.CharacterHeld = held;
            specialGuide.ShowKeyboard = held || UnityEngine.InputSystem.Keyboard.current != null;
            specialGuide.SetVerticesDirty();
        }

        public void PressPad(int pointer, int lane) => touchPads.Press(pointer, lane);
        public void ReleasePad(int pointer) => touchPads.Release(pointer);

        public void ShowLesson(bool visible)
        {
            lessonPanel.SetActive(visible);
            skipLesson.gameObject.SetActive(visible);
            songProgressRoot.gameObject.SetActive(!visible);
            if (!visible) SetLessonHighlight(-1);
        }

        public void SetLesson(int step, string instruction, string status)
        {
            ShowLesson(true);
            lessonTitle.text = (step + 1) + " / 4  ·  " + FirstPlayLesson.Title(step);
            lessonInstruction.text = instruction;
            lessonStatus.text = status;
            SetLessonHighlight(FirstPlayLesson.Lane(step));
            score.text = "조작 연습";
            // Lesson progress already has its own heading; this number is always a combo.
            combo.text = game.Session != null && game.Session.Combo > 0 ? game.Session.Combo.ToString() : "";
        }

        private void SetLessonHighlight(int lane)
        {
            touchPads.HighlightLane = lane;
            specialGuide.HighlightLane = lane;
            characters.SetLessonHighlight(lane);
        }

        private Text LessonLabel(Transform parent, string name, Vector2 position, Vector2 size, int fontSize)
        {
            var rect = FullRect(name, parent);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(position.x, -position.y);
            rect.sizeDelta = size;
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font; text.fontSize = fontSize; text.color = Color.white;
            text.alignment = TextAnchor.MiddleLeft; text.raycastTarget = false;
            return text;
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
                safe = ResponsiveUi.SafeRect(viewport, screenSafe);
            }
            float scale = Mathf.Min(safe.width / PerspectiveLaneGeometry.ReferenceWidth,
                safe.height / PerspectiveLaneGeometry.ReferenceHeight);
            float density = ResponsiveUi.PixelDensity;
            if (viewport == layoutViewport && safe == layoutSafeArea && Mathf.Approximately(Canvas.scaleFactor, scale) &&
                Mathf.Approximately(layoutDensity, density)) return;

            layoutViewport = viewport;
            layoutSafeArea = safe;
            layoutDensity = density;
            scaler.scaleFactor = scale;
            // Input callbacks can precede CanvasScaler's rendering callback. Apply
            // the same scale now so hit coordinates use the resized layout too.
            Canvas.scaleFactor = scale;
            if (EventSystem.current != null)
                EventSystem.current.pixelDragThreshold = Mathf.Max(8, Mathf.RoundToInt(8 * ResponsiveUi.PixelDensity));
            safeRoot.anchorMin = new Vector2((safe.xMin - viewport.xMin) / viewport.width,
                (safe.yMin - viewport.yMin) / viewport.height);
            safeRoot.anchorMax = new Vector2((safe.xMax - viewport.xMin) / viewport.width,
                (safe.yMax - viewport.yMin) / viewport.height);
            ((RectTransform)Canvas.transform).ForceUpdateRectTransforms();
            ResponsiveUi.Fill(content);
            float target = Mathf.Max(104, ResponsiveUi.TouchUnits(Canvas));
            ResponsiveUi.PinTop((RectTransform)pause.transform, new Rect(40, 24, target, target), false);
            ResponsiveUi.Pin((RectTransform)skipLesson.transform,
                new Rect(1362, 218, 270, Mathf.Max(90, target)), ResponsiveUi.TopRight);
        }

        public void Tick(bool playing)
        {
            hitBursts.Tick();
            characters.Tick(game.Session, game.SongTime, game.SelectedSong != null ? game.SelectedSong.bpm : 120, playing);
            if (playing) SetCenterControl(game.CenterControlPosition, game.IsCenterCharacterHeld);
            if (!playing && game.State != PlayState.Paused) characters.Reset();
            if (!playing || Time.unscaledTime <= feedbackUntil) return;
            perfect.gameObject.SetActive(false);
            judgement.text = "";
        }

        public void UpdateStats(RhythmSession session)
        {
            combo.text = session != null && session.Combo > 0 ? session.Combo.ToString() : "";
            if (game.IsTutorial) return;
            score.text = session != null ? session.Score.ToString("N0") : "0";
        }

        public void ShowJudgement(HitResult result, RhythmSession session)
        {
            characters.React(result, session, game.SongTime);
            notes[result.NoteIndex].gameObject.SetActive(false);
            hitBursts.Play(session.GetNote(result.NoteIndex).lane, result.Judgement, session.GetNote(result.NoteIndex).Position);
            perfect.gameObject.SetActive(result.Judgement == Judgement.Perfect);
            judgement.text = result.Judgement == Judgement.Perfect ? "" : result.Judgement.ToString().ToUpperInvariant();
            judgement.color = result.Judgement == Judgement.Miss ? new Color(1, 0.25f, 0.4f) : new Color(0.3f, 1, 1);
            feedbackUntil = Time.unscaledTime + 0.55f;
            UpdateStats(session);
        }

        private static void AddFeedbackOutline(Text label)
        {
            var outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0, 0, 0, .95f);
            outline.effectDistance = new Vector2(2, -2);
        }

        public void BeginRun(RhythmSession session)
        {
            UpdateSongProgress(0, game.TrackDurationSeconds);
            touchPads.Clear();
            characters.Reset();
            hitBursts.Clear();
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
            ShowLesson(false);
            UpdateSongProgress(0, game.TrackDurationSeconds);
            touchPads.Clear();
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
                ? length + "\n좌우 패드를 터치해 노트를 연주하세요.\n중앙 캐릭터를 누른 채 좌우로 움직여 경로를 따라가세요."
                : length + "  /  MUSIC + VIDEO\n\nNo chart yet. Enjoy the song and background video.";
            primaryLabel.text = "플레이";
            best.text = "LOCAL BEST  " + localBest.ToString("N0");
            best.gameObject.SetActive(game.HasChart);
            secondary.gameObject.SetActive(false);
            pause.interactable = false;
        }

        public void ShowPause(string track)
        {
            touchPads.Clear();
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
            stats.text = "곡을 불러오지 못했습니다. 다른 곡을 선택해 주세요.";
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
