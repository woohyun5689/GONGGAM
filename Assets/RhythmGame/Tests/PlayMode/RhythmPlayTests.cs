using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Gonggam.Rhythm.Tests
{
    public sealed class RhythmPlayTests
    {
        private GameObject root;
        private RhythmGameController game;
        private InputSettings.EditorInputBehaviorInPlayMode previousEditorInput;
        private InputSettings.BackgroundBehavior previousBackground;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // Batch-mode has no focused Game view. Route synthetic devices to the player loop.
            previousEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            previousBackground = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            root = new GameObject("Test Rhythm Game");
            game = root.AddComponent<RhythmGameController>();
            yield return null;
            Canvas.ForceUpdateCanvases();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputSystem.settings.editorInputBehaviorInPlayMode = previousEditorInput;
            InputSystem.settings.backgroundBehavior = previousBackground;
            Object.Destroy(root);
            yield return null;
        }

        private void SetSongTime(double value)
        {
            typeof(RhythmGameController).GetField("startDsp", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(game, AudioSettings.dspTime - value);
        }

        private Vector2 ReferenceScreenPoint(Vector2 referencePoint)
        {
            var rect = (RectTransform)root.transform.Find("Rhythm Canvas/Safe Area/Content");
            Vector2 normalized = PerspectiveLaneGeometry.ReferenceToNormalized(referencePoint);
            Vector2 local = new Vector2(rect.rect.xMin + normalized.x * rect.rect.width,
                rect.rect.yMin + normalized.y * rect.rect.height);
            var canvas = root.GetComponentInChildren<Canvas>();
            return RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, rect.TransformPoint(local));
        }

        [UnityTest]
        public IEnumerator ScreenBuildsAndRestartClearsState()
        {
            Assert.That(game.State, Is.EqualTo(PlayState.Ready));
            Assert.That(root.GetComponentsInChildren<LaneTouchArea>().Length, Is.EqualTo(5));
            game.StartSong();
            SetSongTime(2);
            game.PressLane(0);
            Assert.That(game.Session.Combo, Is.EqualTo(1));
            game.PauseSong();
            game.StartSong();
            Assert.That(game.Session.Score, Is.Zero);
            Assert.That(game.Session.Combo, Is.Zero);
            Assert.That(game.Session.JudgedNotes, Is.Zero);
            Assert.That(game.SongTime, Is.LessThan(0));
            yield return null;
        }

        [UnityTest]
        public IEnumerator PauseFreezesClockAndBlocksHitsThenResumes()
        {
            game.StartSong();
            SetSongTime(2);
            game.PauseSong();
            double frozen = game.SongTime;
            game.PressLane(0);
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.That(game.SongTime, Is.EqualTo(frozen));
            Assert.That(game.Session.JudgedNotes, Is.Zero);
            game.ResumeSong();
            Assert.That(game.SongTime, Is.EqualTo(frozen).Within(0.04));
            game.PressLane(0);
            Assert.That(game.Session.Combo, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator SuccessfulHitsPlayAudioWithoutReplacingTheMusic()
        {
            root.AddComponent<AudioListener>();
            var music = root.GetComponent<AudioSource>();
            var musicClip = music.clip;
            var hits = root.transform.Find("Note hit sounds").GetComponent<AudioSource>();
            double[] offsets = { 0, 0.065, 0.12 };
            Judgement[] expected = { Judgement.Perfect, Judgement.Great, Judgement.Good };
            for (int i = 0; i < offsets.Length; i++)
            {
                game.StartSong();
                SetSongTime(2 + offsets[i]);
                double before = game.SongTime;
                game.PressLane(0);
                Assert.That(game.Session.Count(expected[i]), Is.EqualTo(1));
                Assert.That(hits.isPlaying, Is.True, expected[i] + " should play a hit sound.");
                Assert.That(music.clip, Is.SameAs(musicClip));
                Assert.That(game.SongTime, Is.EqualTo(before).Within(0.02), "Hit sounds must not reset the song clock.");
                // Allow the 150ms snare and queued output buffers to drain.
                yield return new WaitForSecondsRealtime(0.35f);
                Assert.That(hits.isPlaying, Is.False, "Hit sounds must finish without looping.");
            }
        }

        [UnityTest]
        public IEnumerator MissesEmptyPressesAndMenuTransitionsDoNotLeaveHitAudioPlaying()
        {
            root.AddComponent<AudioListener>();
            var hits = root.transform.Find("Note hit sounds").GetComponent<AudioSource>();
            game.PressLane(0);
            Assert.That(hits.isPlaying, Is.False);
            game.StartSong();
            game.PressLane(0); // Countdown.
            SetSongTime(1.8);
            game.PressLane(0); // Too early.
            SetSongTime(2);
            game.PressLane(4); // Empty lane.
            Assert.That(hits.isPlaying, Is.False);
            SetSongTime(2.2);
            game.PressLane(0); // Expired note.
            Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1));
            Assert.That(hits.isPlaying, Is.False);

            game.StartSong();
            SetSongTime(2);
            game.PressLane(0);
            Assert.That(hits.isPlaying, Is.True);
            game.PauseSong();
            Assert.That(hits.isPlaying, Is.False);
            game.ResumeSong();
            Assert.That(hits.isPlaying, Is.False, "Resume must not replay the previous hit.");
            SetSongTime(2.5);
            game.PressLane(2);
            Assert.That(hits.isPlaying, Is.True);
            game.StartSong();
            Assert.That(hits.isPlaying, Is.False, "Restart must clear old hit audio.");
            SetSongTime(2);
            game.PressLane(0);
            game.ReturnToSelection();
            Assert.That(hits.isPlaying, Is.False);

            typeof(RhythmGameController).GetField("hitSoundVolume", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(game, 0f);
            game.StartSong();
            SetSongTime(2);
            game.PressLane(0);
            Assert.That(game.Session.Combo, Is.EqualTo(1));
            Assert.That(hits.isPlaying, Is.False, "Muted hit sounds must still allow scoring.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator PointerRaycastReachesLaneAtTopMiddleAndBottom()
        {
            var lanes = root.GetComponentsInChildren<LaneTouchArea>();
            foreach (var lane in lanes)
            foreach (float y in new[] { 100f, 400f, 850f })
            {
                game.StartSong();
                Canvas.ForceUpdateCanvases();
                for (int i = 0; i < game.Session.TotalNotes; i++)
                {
                    ChartNote note = game.Session.GetNote(i);
                    if (note.lane != lane.Lane) continue;
                    SetSongTime(note.time);
                    break;
                }
                Vector2 position = ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.CenterX(lane.Lane, y), y));
                var data = new PointerEventData(EventSystem.current) { position = position, button = PointerEventData.InputButton.Left };
                var hits = new System.Collections.Generic.List<RaycastResult>();
                EventSystem.current.RaycastAll(data, hits);
                Assert.That(hits.Count, Is.GreaterThan(0));
                Assert.That(hits[0].gameObject, Is.EqualTo(lane.gameObject), "Lane " + lane.Lane + " at reference Y=" + y);
                ExecuteEvents.Execute(hits[0].gameObject, data, ExecuteEvents.pointerDownHandler);
                Assert.That(game.Session.Combo, Is.EqualTo(1));
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator BackdropOutsidePerspectiveRoadDoesNotTriggerALane()
        {
            game.StartSong();
            Canvas.ForceUpdateCanvases();
            foreach (Vector2 point in new[] { new Vector2(100, 200), new Vector2(1500, 200) })
            {
                var data = new PointerEventData(EventSystem.current) { position = ReferenceScreenPoint(point) };
                var hits = new System.Collections.Generic.List<RaycastResult>();
                EventSystem.current.RaycastAll(data, hits);
                foreach (var hit in hits)
                    Assert.That(hit.gameObject.GetComponent<LaneTouchArea>(), Is.Null);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ReferenceArtworkLoadsAndLiveHudFollowsJudgements()
        {
            var original = Resources.Load<Texture2D>("Rhythm/GameplayReference");
            var clean = Resources.Load<Texture2D>("Rhythm/GameplayClean");
            Assert.That(original, Is.Not.Null, "The supplied reference image must ship with the game.");
            Assert.That(clean, Is.Not.Null, "The black background playfield must ship with the game.");
            Assert.That(original.width, Is.EqualTo(1672));
            Assert.That(original.height, Is.EqualTo(941));
            var images = root.GetComponentsInChildren<ReferenceArtworkGraphic>(true);
            Assert.That(System.Array.Exists(images, image => image.Artwork == original), Is.True);
            Assert.That(System.Array.Exists(images, image => image.Artwork == clean), Is.True);
            foreach (var image in images)
                Assert.That(image.GetComponent<CanvasRenderer>(), Is.Not.Null,
                    image.name + " requires a CanvasRenderer to display its artwork.");

            game.StartSong();
            SetSongTime(2);
            game.PressLane(0);
            var content = root.transform.Find("Rhythm Canvas/Safe Area/Content");
            Assert.That(content.Find("Score").GetComponent<Text>().text, Is.EqualTo(game.Session.Score.ToString("N0")));
            Assert.That(content.Find("Combo").GetComponent<Text>().text, Does.Contain("1"));
            var rect = (RectTransform)content;
            Assert.That(rect.rect.width / rect.rect.height, Is.EqualTo(1672f / 941f).Within(0.001f),
                "The complete reference composition must retain its aspect ratio.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator KeyboardDeviceProducesLaneHit()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                game.StartSong();
                SetSongTime(2);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
                yield return null;
                yield return null;
                Assert.That(game.Session.Count(Judgement.Perfect) + game.Session.Count(Judgement.Great) + game.Session.Count(Judgement.Good), Is.EqualTo(1));
            }
            finally { InputSystem.RemoveDevice(keyboard); }
        }

        [UnityTest]
        public IEnumerator TwoTouchesHitAChordInTheSameFrame()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                game.StartSong();
                // Let textures and the first UI mesh upload before measuring input timing.
                yield return null;
                Canvas.ForceUpdateCanvases();
                foreach (int lane in new[] { 1, 3 })
                {
                    const float y = 654;
                    Vector2 position = ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.CenterX(lane, y), y));
                    InputSystem.QueueStateEvent(touchscreen, new TouchState {
                        touchId = lane + 1, phase = UnityEngine.InputSystem.TouchPhase.Began, position = position
                    });
                }
                SetSongTime(13.5);
                InputSystem.Update();
                var module = EventSystem.current.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
                Assert.That(touchscreen.touches[0].press.isPressed, Is.True, "Synthetic touch must reach Input System.");
                Assert.That(module.leftClick.action.enabled, Is.True, "UI click action must be enabled.");
                // UI processing must not score the same native touches a second time.
                module.Process();
                Assert.That(game.Session.Count(Judgement.Perfect) + game.Session.Count(Judgement.Great) + game.Session.Count(Judgement.Good), Is.EqualTo(2),
                    "State=" + game.State + " time=" + game.SongTime + " position=" + touchscreen.touches[0].position.ReadValue() +
                    " pointerOver=" + EventSystem.current.IsPointerOverGameObject(touchscreen.touches[0].touchId.ReadValue()));
            }
            finally { InputSystem.RemoveDevice(touchscreen); }
        }

        private void UseChart(params ChartNote[] notes)
        {
            typeof(RhythmGameController).GetField("chart", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(game, notes);
            var view = (ReferencePlayfieldView)typeof(RhythmGameController)
                .GetField("view", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game);
            view.CreateNotes(notes);
        }

        private static void QueueTouch(Touchscreen screen, int id, UnityEngine.InputSystem.TouchPhase phase, Vector2 position)
        {
            InputSystem.QueueStateEvent(screen, new TouchState { touchId = id, phase = phase, position = position });
        }

        [UnityTest]
        public IEnumerator NativeTouchesHitEveryLaneAtAnyHeightWithoutGraphicRaycasts()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                UseChart(new ChartNote(0, 2), new ChartNote(1, 2), new ChartNote(2, 2), new ChartNote(3, 2), new ChartNote(4, 2));
                game.StartSong();
                yield return null;
                // A culled transparent input graphic must not stop gameplay on mobile.
                root.GetComponentInChildren<GraphicRaycaster>().enabled = false;
                foreach (float y in new[] { 100f, 400f, 850f })
                {
                    game.StartSong();
                    Canvas.ForceUpdateCanvases();
                    for (int lane = 0; lane < 5; lane++)
                        QueueTouch(touchscreen, lane + 1, UnityEngine.InputSystem.TouchPhase.Began,
                            ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.CenterX(lane, y), y)));
                    SetSongTime(2);
                    InputSystem.Update();
                    Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(5), "All fingers must score at Y=" + y);
                    for (int lane = 0; lane < 5; lane++)
                        QueueTouch(touchscreen, lane + 1, UnityEngine.InputSystem.TouchPhase.Ended,
                            ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.CenterX(lane, y), y)));
                    InputSystem.Update();
                }
            }
            finally { InputSystem.RemoveDevice(touchscreen); }
        }

        [UnityTest]
        public IEnumerator NativeTouchDoesNotDoubleHitThroughUiOrRepeatWhileHeld()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                UseChart(new ChartNote(2, 2), new ChartNote(2, 2.08f));
                game.StartSong();
                yield return null;
                Canvas.ForceUpdateCanvases();
                Vector2 point = ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.CenterX(2, 850), 850));
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Began, point);
                SetSongTime(2);
                InputSystem.Update();
                EventSystem.current.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>().Process();
                Assert.That(game.Session.JudgedNotes, Is.EqualTo(1), "The UI copy must not score the next nearby note.");

                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Moved, point + Vector2.up);
                SetSongTime(2.08);
                InputSystem.Update();
                Assert.That(game.Session.JudgedNotes, Is.EqualTo(1), "Holding or dragging must not trigger another hit.");
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Ended, point);
                InputSystem.Update();
                QueueTouch(touchscreen, 2, UnityEngine.InputSystem.TouchPhase.Began, point);
                SetSongTime(2.08);
                InputSystem.Update();
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(2));
            }
            finally { InputSystem.RemoveDevice(touchscreen); }
        }

        [UnityTest]
        public IEnumerator NativeTouchesIgnoreOutsideRoadAndPauseMenu()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                game.StartSong();
                yield return null;
                Canvas.ForceUpdateCanvases();
                Vector2 outside = ReferenceScreenPoint(new Vector2(100, 400));
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Began, outside);
                SetSongTime(2);
                InputSystem.Update();
                Assert.That(game.Session.JudgedNotes, Is.Zero);
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Ended, outside);
                InputSystem.Update();

                game.PauseSong();
                Vector2 lane = ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.CenterX(0, 850), 850));
                QueueTouch(touchscreen, 2, UnityEngine.InputSystem.TouchPhase.Began, lane);
                InputSystem.Update();
                Assert.That(game.Session.JudgedNotes, Is.Zero, "Menu touches must not hit notes behind the menu.");
                game.ResumeSong();
                SetSongTime(2);
                QueueTouch(touchscreen, 2, UnityEngine.InputSystem.TouchPhase.Moved, lane + Vector2.up);
                InputSystem.Update();
                Assert.That(game.Session.JudgedNotes, Is.Zero, "A held menu touch must not become a gameplay press.");
            }
            finally { InputSystem.RemoveDevice(touchscreen); }
        }

        [UnityTest]
        public IEnumerator CountdownCanBePausedAndRescheduled()
        {
            game.StartSong();
            game.PauseSong();
            double frozen = game.SongTime;
            yield return new WaitForSecondsRealtime(0.1f);
            game.ResumeSong();
            Assert.That(game.SongTime, Is.EqualTo(frozen).Within(0.04));
            Assert.That(game.SongTime, Is.LessThan(0));
            Assert.That(game.Session.JudgedNotes, Is.Zero);
        }

        [UnityTest]
        public IEnumerator CompletingSongShowsResultsAndReplayWorks()
        {
            game.StartSong();
            SetSongTime(36);
            yield return null;
            yield return null;
            Assert.That(game.State, Is.EqualTo(PlayState.Results));
            Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(78));
            var title = root.transform.Find("Rhythm Canvas/Safe Area/Content/Menu overlay/Title").GetComponent<Text>();
            Assert.That(title.text, Is.EqualTo("TRACK COMPLETE"));
            game.StartSong();
            Assert.That(game.State, Is.EqualTo(PlayState.Playing));
            Assert.That(game.Session.JudgedNotes, Is.Zero);
        }

        [UnityTest]
        public IEnumerator LanesBlendWithBackdropWithoutNeonBoundariesAndPreserveForeground()
        {
            game.StartSong();
            SetSongTime(2);
            game.PauseSong();
            var content = root.transform.Find("Rhythm Canvas/Safe Area/Content");
            foreach (string name in new[] { "Menu overlay", "Notes", "Judgement", "Original PERFECT lettering", "Countdown" })
                content.Find(name).gameObject.SetActive(false);
            yield return null;

            // Render the same floor over two backgrounds to distinguish partial transparency
            // from both an opaque fill and a completely transparent lane.
            var backdrop = System.Array.Find(root.GetComponentsInChildren<RawImage>(),
                candidate => candidate.name == "Black / Video Background");
            Assert.That(backdrop, Is.Not.Null);
            Texture previousTexture = backdrop.texture;
            Color previousColor = backdrop.color;
            backdrop.texture = Texture2D.whiteTexture;
            backdrop.color = new Color(0.19f, 0.47f, 0.63f, 1);
            string screenshot = System.Environment.GetEnvironmentVariable("GONGGAM_SCREENSHOT");
            string proofPath = string.IsNullOrEmpty(screenshot) ? null :
                System.IO.Path.ChangeExtension(screenshot, null) + "-semitransparency-proof.png";
            int[] floorRows = { 400, 920 };
            var colouredFloor = new Color[floorRows.Length, PerspectiveLaneGeometry.LaneCount];
            Color colouredBackground = Color.black;
            try
            {
                CaptureCanvas(proofPath, 1672, 941, image =>
                {
                    Color background = ReferencePixel(image, 100, 400);
                    colouredBackground = background;
                    Assert.That(Mathf.Max(background.r, background.g, background.b), Is.GreaterThan(0.3f),
                        "The proof backdrop must be visible and non-black.");
                    for (int row = 0; row < floorRows.Length; row++)
                    for (int lane = 0; lane < PerspectiveLaneGeometry.LaneCount; lane++)
                    {
                        int y = floorRows[row];
                        int x = Mathf.RoundToInt(PerspectiveLaneGeometry.CenterX(lane, y));
                        Color floor = ReferencePixel(image, x, y);
                        colouredFloor[row, lane] = floor;
                        Assert.That(RgbDifference(floor, background), Is.InRange(0.005f, 0.12f),
                            "Lane " + (lane + 1) + " must apply only a subtle tint at reference (" + x + ", " + y + ").");
                    }
                    foreach (int y in new[] { 400, 800 })
                    for (int boundary = 0; boundary <= PerspectiveLaneGeometry.LaneCount; boundary++)
                    foreach (int offset in new[] { -4, 0, 4 })
                    {
                        int x = Mathf.RoundToInt(PerspectiveLaneGeometry.BoundaryX(boundary, y)) + offset;
                        Color edge = ReferencePixel(image, x, y);
                        Assert.That(Mathf.Max(edge.r, edge.g, edge.b), Is.LessThan(0.65f),
                            "Neon must not remain at boundary " + boundary + " near reference (" + x + ", " + y + ").");
                    }
                    Assert.That(RgbDifference(ReferencePixel(image, 832, 825), background), Is.GreaterThan(0.2f),
                        "The cream character must remain visible over the semi-transparent floor.");
                    Assert.That(RgbDifference(ReferencePixel(image, 835, 654), background), Is.GreaterThan(0.2f),
                        "The judgement line must remain visible over the semi-transparent floor.");
                });
                backdrop.color = Color.black;
                CaptureCanvas(null, 1672, 941, image =>
                {
                    // Measure scene-linear contrast, avoiding sRGB encoding differences in the PNG.
                    float backgroundChange = RgbDifference(ReferencePixel(image, 100, 400).linear, colouredBackground.linear);
                    for (int row = 0; row < floorRows.Length; row++)
                    for (int lane = 0; lane < PerspectiveLaneGeometry.LaneCount; lane++)
                    {
                        int y = floorRows[row];
                        int x = Mathf.RoundToInt(PerspectiveLaneGeometry.CenterX(lane, y));
                        float floorChange = RgbDifference(ReferencePixel(image, x, y).linear, colouredFloor[row, lane].linear);
                        Assert.That(floorChange / backgroundChange, Is.InRange(0.75f, 0.95f),
                            "Lane " + (lane + 1) + " must preserve most background contrast while retaining a slight tint at Y=" + y + ".");
                    }
                });
            }
            finally
            {
                backdrop.texture = previousTexture;
                backdrop.color = previousColor;
            }
        }

        private static Color ReferencePixel(Texture2D image, int x, int topY) =>
            image.GetPixel(x, image.height - 1 - topY);

        private static float RgbDifference(Color actual, Color expected) =>
            Mathf.Max(Mathf.Abs(actual.r - expected.r), Mathf.Abs(actual.g - expected.g), Mathf.Abs(actual.b - expected.b));

        [UnityTest]
        public IEnumerator NativeDragCompletesConnectedNotesWithoutRepressing()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                UseChart(new ChartNote(0, 2, 1), new ChartNote(1, 2.5f, 1), new ChartNote(2, 3, 1), new ChartNote(3, 2.5f));
                game.StartSong();
                yield return null;
                Canvas.ForceUpdateCanvases();
                for (int step = 0; step <= 20; step++)
                {
                    float lane = step / 10f;
                    // Native movement must work at any road height, without UI raycasts.
                    root.GetComponentInChildren<GraphicRaycaster>().enabled = false;
                    Vector2 point = ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.PathX(lane, 850), 850));
                    QueueTouch(touchscreen, 1, step == 0 ? UnityEngine.InputSystem.TouchPhase.Began : UnityEngine.InputSystem.TouchPhase.Moved, point);
                    SetSongTime(2 + step / 20.0);
                    InputSystem.Update();
                    game.SendMessage("Update");
                }
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(3));
                Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1), "A drag must not trigger independent taps.");
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Ended,
                    ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.PathX(2, 850), 850)));
                InputSystem.Update();
                Assert.That(game.Session.JudgedNotes, Is.EqualTo(4));
            }
            finally { InputSystem.RemoveDevice(touchscreen); }
        }

        [UnityTest]
        public IEnumerator NativeLiftBreaksHoldAndRestartClearsFingerOwnership()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                UseChart(new ChartNote(2, 2, 1), new ChartNote(2, 3, 1));
                game.StartSong();
                yield return null;
                Vector2 point = ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.PathX(2, 654), 654));
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Began, point);
                SetSongTime(2);
                InputSystem.Update();
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Ended, point);
                SetSongTime(2.2);
                InputSystem.Update();
                Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1));
                game.StartSong();
                QueueTouch(touchscreen, 2, UnityEngine.InputSystem.TouchPhase.Began, point);
                SetSongTime(2);
                InputSystem.Update();
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1));
                SetSongTime(3);
                game.SendMessage("Update");
                Assert.That(game.Session.Score, Is.EqualTo(1000000));
            }
            finally { InputSystem.RemoveDevice(touchscreen); }
        }

        [UnityTest]
        public IEnumerator MouseDragCrossesLaneUiWithoutLosingItsHold()
        {
            UseChart(new ChartNote(1, 2, 1), new ChartNote(2, 3, 1));
            game.StartSong();
            yield return null;
            var lane = root.GetComponentsInChildren<LaneTouchArea>()[1];
            var data = new PointerEventData(EventSystem.current) { pointerId = -1, button = PointerEventData.InputButton.Left };
            for (int step = 0; step <= 20; step++)
            {
                data.position = ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.PathX(1 + step / 20f, 654), 654));
                SetSongTime(2 + step / 20.0);
                if (step == 0) ExecuteEvents.Execute(lane.gameObject, data, ExecuteEvents.pointerDownHandler);
                else ExecuteEvents.Execute(lane.gameObject, data, ExecuteEvents.dragHandler);
            }
            ExecuteEvents.Execute(lane.gameObject, data, ExecuteEvents.pointerUpHandler);
            Assert.That(game.Session.Score, Is.EqualTo(1000000));
        }

        [UnityTest]
        public IEnumerator HoldPathsRenderBehindNotesInLandscapeAndPortrait()
        {
            UseChart(new ChartNote(0, 2, 1), new ChartNote(2, 3.4f, 1), new ChartNote(1, 4.2f, 1),
                new ChartNote(3, 2.8f, 2), new ChartNote(4, 3.6f, 2));
            game.StartSong();
            game.Session.Press(7, 0, 2);
            game.Session.Move(7, 0.8571429f, 2.6);
            SetSongTime(2.6);
            game.PauseSong();
            game.Session.ResumeHolds(game.SongTime);
            game.Session.Press(8, 0.8571429f, game.SongTime);
            root.transform.Find("Rhythm Canvas/Safe Area/Content/Menu overlay").gameObject.SetActive(false);
            yield return null;
            Canvas.ForceUpdateCanvases();
            var ribbons = root.GetComponentInChildren<LongNoteRibbonGraphic>();
            Assert.That(ribbons, Is.Not.Null);
            Assert.That(ribbons.raycastTarget, Is.False);
            var mesh = ribbons.canvasRenderer.GetMesh();
            Assert.That(mesh.vertexCount, Is.GreaterThan(100), "Connected paths must have visible geometry.");
            string path = System.Environment.GetEnvironmentVariable("GONGGAM_HOLD_SCREENSHOT");
            if (!string.IsNullOrEmpty(path))
            {
                CaptureCanvas(path, 1672, 941);
                CaptureCanvas(System.IO.Path.ChangeExtension(path, null) + "-portrait.png", 900, 1200);
            }
        }

        [UnityTest]
        public IEnumerator CapturePlayableScreen()
        {
            game.StartSong();
            for (int i = 0; i < game.Session.TotalNotes; i++)
            {
                ChartNote note = game.Session.GetNote(i);
                if (note.time < 9.6) game.Session.TryHit(note.lane, note.time);
            }
            SetSongTime(9.6);
            yield return null;
            game.PauseSong();
            // Freeze the note positions while retaining the playfield for a deterministic visual check.
            root.transform.Find("Rhythm Canvas/Safe Area/Content/Menu overlay").gameObject.SetActive(false);
            yield return null;
            string path = System.Environment.GetEnvironmentVariable("GONGGAM_SCREENSHOT");
            if (!string.IsNullOrEmpty(path))
            {
                CaptureCanvas(path, 1672, 941);
                CaptureCanvas(System.IO.Path.ChangeExtension(path, null) + "-portrait.png", 900, 1200);
            }
            Assert.That(root.GetComponentsInChildren<Canvas>().Length, Is.EqualTo(1));
        }

        private void CaptureCanvas(string path, int width, int height, System.Action<Texture2D> inspect = null)
        {
            var canvas = root.GetComponentInChildren<Canvas>();
            var cameraObject = new GameObject("Screenshot Camera", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            var target = new RenderTexture(width, height, 24);
            target.Create();
            camera.targetTexture = target;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1;
            Canvas.ForceUpdateCanvases();
            game.SendMessage("RefreshLayout");
            Canvas.ForceUpdateCanvases();
            typeof(RhythmGameController).GetMethod("RenderNotes", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(game, new object[] { game.SongTime });
            Canvas.ForceUpdateCanvases();
            var composition = (RectTransform)root.transform.Find("Rhythm Canvas/Safe Area/Content");
            Assert.That(composition.rect.width / composition.rect.height, Is.EqualTo(1672f / 941f).Within(0.001f));
            camera.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            try
            {
                if (!string.IsNullOrEmpty(path)) System.IO.File.WriteAllBytes(path, image.EncodeToPNG());
                inspect?.Invoke(image);
            }
            finally
            {
                RenderTexture.active = previous;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = null;
                camera.targetTexture = null;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(image);
                Object.Destroy(cameraObject);
            }
        }
    }
}
