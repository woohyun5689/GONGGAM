using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Gonggam.Rhythm.Tests
{
    public sealed class TitleStageTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject root;
        private RhythmGameController game;
        private TitleStageView stage;
        private InputSettings.EditorInputBehaviorInPlayMode oldEditor;
        private InputSettings.BackgroundBehavior oldBackground;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            oldEditor = InputSystem.settings.editorInputBehaviorInPlayMode;
            oldBackground = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            root = new GameObject("Stage title integration");
            game = root.AddComponent<RhythmGameController>();
            typeof(RhythmGameController).GetField("sceneTransitionSeconds", Private).SetValue(game, 0f);
            stage = root.GetComponentInChildren<TitleStageView>();
            yield return null;
            Canvas.ForceUpdateCanvases();
            yield return WaitForTitleInput();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputSystem.settings.editorInputBehaviorInPlayMode = oldEditor;
            InputSystem.settings.backgroundBehavior = oldBackground;
            Object.Destroy(root);
            yield return null;
        }

        private IEnumerator FinishTransition()
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 4;
            while (game.IsTransitioning && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(game.IsTransitioning, Is.False);
            Assert.That(game.State, Is.EqualTo(PlayState.Ready));
        }

        private IEnumerator WaitForTitleInput()
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 4;
            while (!game.CanContinueFromTitle && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(game.State, Is.EqualTo(PlayState.Title));
            Assert.That(game.CanContinueFromTitle, Is.True);
        }

        private void QueueTitleTouch(Touchscreen screen, UnityEngine.InputSystem.TouchPhase phase, double time = -1)
        {
            InputSystem.QueueStateEvent(screen, new TouchState
            {
                touchId = 1, phase = phase, position = new Vector2(Screen.width * .5f, Screen.height * .5f)
            }, time);
            InputSystem.Update();
            // UI processing must not replay a touch rejected by the timestamp/entrance guard.
            EventSystem.current.GetComponent<InputSystemUIInputModule>().Process();
        }

        [UnityTest]
        public IEnumerator TouchDuringEntranceMustBeReleasedBeforeANewTapCanStart()
        {
            var screen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                game.ReturnToTitle();
                QueueTitleTouch(screen, UnityEngine.InputSystem.TouchPhase.Began);
                Assert.That(game.IsTransitioning, Is.False);
                Assert.That(stage.IsExiting, Is.False);
                yield return new WaitForSecondsRealtime(TitleStageView.EntranceDuration + .15f);
                Assert.That(game.State, Is.EqualTo(PlayState.Title));
                Assert.That(game.CanContinueFromTitle, Is.False, "The initial held touch cannot arm the title.");
                QueueTitleTouch(screen, UnityEngine.InputSystem.TouchPhase.Ended);
                yield return WaitForTitleInput();
                QueueTitleTouch(screen, UnityEngine.InputSystem.TouchPhase.Began);
                Assert.That(stage.IsExiting, Is.True);
                QueueTitleTouch(screen, UnityEngine.InputSystem.TouchPhase.Ended);
                yield return FinishTransition();
            }
            finally { InputSystem.RemoveDevice(screen); }
        }

        [UnityTest]
        public IEnumerator ReturnTransitionDoesNotConsumeTitleEntrance()
        {
            game.ReturnToSelection();
            typeof(RhythmGameController).GetField("sceneTransitionSeconds", Private).SetValue(game, .2f);
            game.ReturnToTitle();
            Assert.That(game.IsTransitioning, Is.True);
            double deadline = Time.realtimeSinceStartupAsDouble + 4;
            while (game.IsTransitioning && Time.realtimeSinceStartupAsDouble < deadline)
            {
                Assert.That(stage.Elapsed, Is.Zero, "The entrance must wait for the transition overlay.");
                game.ContinueFromTitle(Vector2.zero);
                Assert.That(stage.IsExiting, Is.False);
                yield return null;
            }
            Assert.That(game.IsTransitioning, Is.False);
            Assert.That(stage.EntranceComplete, Is.False);
            game.ContinueFromTitle(Vector2.zero);
            Assert.That(stage.IsExiting, Is.False);
            yield return WaitForTitleInput();
        }

        [UnityTest]
        public IEnumerator BufferedTouchFromBeforeTitleReadinessCannotSkipTitleThroughUi()
        {
            var screen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                double epoch = (double)typeof(RhythmGameController).GetField("titleInputEpoch", Private).GetValue(game);
                QueueTitleTouch(screen, UnityEngine.InputSystem.TouchPhase.Began, epoch - .01);
                Assert.That(game.State, Is.EqualTo(PlayState.Title));
                Assert.That(game.IsTransitioning, Is.False);
                Assert.That(stage.IsExiting, Is.False);
                QueueTitleTouch(screen, UnityEngine.InputSystem.TouchPhase.Ended);
                yield return null;
                QueueTitleTouch(screen, UnityEngine.InputSystem.TouchPhase.Began);
                Assert.That(stage.IsExiting, Is.True);
                QueueTitleTouch(screen, UnityEngine.InputSystem.TouchPhase.Ended);
                yield return FinishTransition();
            }
            finally { InputSystem.RemoveDevice(screen); }
        }

        [UnityTest]
        public IEnumerator FocusRestoreTouchCannotStartUntilReleasedAndPressedAgain()
        {
            var screen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                game.SendMessage("OnApplicationFocus", false);
                QueueTitleTouch(screen, UnityEngine.InputSystem.TouchPhase.Began);
                Assert.That(game.IsTransitioning, Is.False);
                game.SendMessage("OnApplicationFocus", true);
                yield return null;
                yield return null;
                Assert.That(game.CanContinueFromTitle, Is.False);
                Assert.That(stage.IsExiting, Is.False);
                QueueTitleTouch(screen, UnityEngine.InputSystem.TouchPhase.Ended);
                yield return WaitForTitleInput();
                QueueTitleTouch(screen, UnityEngine.InputSystem.TouchPhase.Began);
                Assert.That(stage.IsExiting, Is.True);
                QueueTitleTouch(screen, UnityEngine.InputSystem.TouchPhase.Ended);
                yield return FinishTransition();
            }
            finally { InputSystem.RemoveDevice(screen); }
        }

        [UnityTest]
        public IEnumerator TitleUsesApprovedArtworkAndDoesNotDecodePreviewOrExposeMenuButtons()
        {
            Assert.That(stage, Is.Not.Null);
            var art = stage.ArtworkRect.GetComponent<RawImage>();
            Assert.That(art.texture, Is.SameAs(Resources.Load<Texture2D>("Rhythm/Menu/StageTitle")));
            Assert.That(art.material.shader.name, Is.EqualTo("Gonggam/TitleStage"));
            Assert.That(art.material.shader.isSupported, Is.True);
            Assert.That(stage.GetComponentsInChildren<Button>(), Is.Empty);
            var menu = root.transform.Find("Rhythm Canvas/Video-first menu");
            Assert.That(menu.Find("Safe Area/Content/Page/Primary"), Is.Null);
            Assert.That(menu.Find("Safe Area/Content/Page/Settings"), Is.Null);
            Assert.That(menu.GetComponent<AudioSource>().isPlaying, Is.False);
            Assert.That(menu.GetChild(0).gameObject.activeSelf, Is.False);
            yield return new WaitForSecondsRealtime(.15f);
            float before = stage.Elapsed;
            game.SendMessage("OnApplicationFocus", false);
            yield return new WaitForSecondsRealtime(.12f);
            Assert.That(stage.Elapsed, Is.EqualTo(before));
            game.SendMessage("OnApplicationFocus", true);
            yield return new WaitForSecondsRealtime(.12f);
            Assert.That(stage.Elapsed, Is.GreaterThan(before));
            game.ContinueFromTitle(new Vector2(Screen.width * .5f, Screen.height * .5f));
            game.SendMessage("OnApplicationFocus", false);
            yield return new WaitForSecondsRealtime(.75f);
            Assert.That(game.State, Is.EqualTo(PlayState.Title));
            Assert.That(stage.ExitComplete, Is.False, "A suspended exit must not expire in the background.");
            game.SendMessage("OnApplicationFocus", true);
            yield return FinishTransition();
        }

        [UnityTest]
        public IEnumerator TouchAtEveryScreenCornerAdvancesOnceAndNeverStartsSong()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                Vector2[] points = { new Vector2(4, 4), new Vector2(Screen.width - 4, 4),
                    new Vector2(4, Screen.height - 4), new Vector2(Screen.width - 4, Screen.height - 4) };
                foreach (Vector2 point in points)
                {
                    game.ReturnToTitle();
                    yield return WaitForTitleInput();
                    // The actual UI hit target also spans the entire viewport, not just the baked prompt.
                    var hits = new List<RaycastResult>();
                    EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
                    Assert.That(hits.Exists(h => h.gameObject == stage.gameObject), Is.True);
                    InputSystem.QueueStateEvent(touchscreen, new TouchState
                    { touchId = 1, phase = UnityEngine.InputSystem.TouchPhase.Began, position = point });
                    InputSystem.Update();
                    Assert.That(game.IsTransitioning, Is.True);
                    Assert.That(stage.IsExiting, Is.True);
                    Vector2 burst = stage.GetComponentInChildren<TitleStageEffectsGraphic>().TapPoint;
                    game.ContinueFromTitle(new Vector2(Screen.width / 2f, Screen.height / 2f));
                    Assert.That(stage.GetComponentInChildren<TitleStageEffectsGraphic>().TapPoint, Is.EqualTo(burst),
                        "A duplicate UI or second-finger event must not restart the exit.");
                    InputSystem.QueueStateEvent(touchscreen, new TouchState
                    { touchId = 1, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = point });
                    InputSystem.Update();
                    yield return FinishTransition();
                    yield return new WaitForSecondsRealtime(.08f);
                    Assert.That(game.State, Is.EqualTo(PlayState.Ready));
                    Assert.That(game.Session, Is.Null);
                    Assert.That(root.GetComponent<AudioSource>().isPlaying, Is.False);
                }
            }
            finally { InputSystem.RemoveDevice(touchscreen); }
        }

        [UnityTest]
        public IEnumerator MouseKeyboardSettingsAndCancelledExitRemainUsable()
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = new Vector2(60, 60), buttons = 1 });
                InputSystem.Update();
                game.SendMessage("Update");
                Assert.That(game.IsTransitioning, Is.True);
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                game.enabled = false;
                yield return new WaitForSecondsRealtime(.7f);
                game.enabled = true;
                yield return WaitForTitleInput();
                Assert.That(game.State, Is.EqualTo(PlayState.Title));
                Assert.That(game.IsTransitioning, Is.False);
                Assert.That(stage.IsExiting, Is.False);
                foreach (Key key in new[] { Key.Space, Key.Enter })
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                    InputSystem.Update();
                    game.SendMessage("Update");
                    Assert.That(game.IsTransitioning, Is.True);
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    InputSystem.Update();
                    yield return FinishTransition();
                    game.ReturnToTitle();
                    yield return WaitForTitleInput();
                }
                game.ReturnToSelection();
                var settings = root.transform.Find("Rhythm Canvas/Video-first menu/Safe Area/Content/Page/Settings").GetComponent<Button>();
                settings.onClick.Invoke();
                Assert.That(game.State, Is.EqualTo(PlayState.Settings));
                root.transform.Find("Rhythm Canvas/Video-first menu/Safe Area/Content/Page/Back").GetComponent<Button>().onClick.Invoke();
                Assert.That(game.State, Is.EqualTo(PlayState.Ready));
            }
            finally { InputSystem.RemoveDevice(mouse); InputSystem.RemoveDevice(keyboard); }
        }

        [UnityTest]
        public IEnumerator SongListsWithTwoAndFiveTracksRouteMouseAndTouchClicksToTheShownSong()
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            var libraryField = typeof(RhythmGameController).GetField("songLibrary", Private);
            var songField = typeof(RhythmGameController).GetField("song", Private);
            var originalLibrary = (SongChart[])libraryField.GetValue(game);
            SongChart originalSong = game.SelectedSong;
            var created = new List<SongChart>();
            AudioClip music = root.GetComponent<AudioSource>().clip;
            try
            {
                foreach (int count in new[] { 2, 5 })
                {
                    var songs = new SongChart[count];
                    for (int i = 0; i < count; i++)
                    {
                        songs[i] = ScriptableObject.CreateInstance<SongChart>();
                        songs[i].title = "목록 확인 " + i;
                        songs[i].songId = "selection-flow-" + count + "-" + i;
                        songs[i].music = music;
                        created.Add(songs[i]);
                    }
                    libraryField.SetValue(game, songs);
                    songField.SetValue(game, songs[0]);
                    game.ReturnToSelection();
                    yield return null;
                    var page = root.transform.Find("Rhythm Canvas/Video-first menu/Safe Area/Content/Page");
                    int cards = 0;
                    foreach (Button button in page.GetComponentsInChildren<Button>())
                        if (button.name.StartsWith("Song ", StringComparison.Ordinal)) cards++;
                    Assert.That(cards, Is.EqualTo(Math.Min(4, count)), "Each visible track appears exactly once.");
                    ClickSelectionWithMouse(mouse, "Song 1");
                    Assert.That(game.SelectedSong, Is.SameAs(songs[1]));
                    int destination = 0;
                    if (count > 4)
                    {
                        ClickSelectionWithMouse(mouse, "Next song");
                        Assert.That(game.SelectedSong, Is.SameAs(songs[2]));
                        destination = count - 1;
                    }
                    ClickSelectionWithTouch(touchscreen, "Song " + destination, count);
                    Assert.That(game.SelectedSong, Is.SameAs(songs[destination]));
                    Assert.That(game.State, Is.EqualTo(PlayState.Ready));
                    Assert.That(game.Session, Is.Null, "Selecting a card must not start gameplay.");
                    Assert.That(SelectionButton("Primary").interactable, Is.True);
                    ClickSelectionWithMouse(mouse, "Settings");
                    Assert.That(game.State, Is.EqualTo(PlayState.Settings));
                    ClickSelectionWithMouse(mouse, "Back");
                    Assert.That(game.State, Is.EqualTo(PlayState.Ready));
                    Assert.That(game.SelectedSong, Is.SameAs(songs[destination]));
                }
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(touchscreen);
                libraryField.SetValue(game, originalLibrary);
                songField.SetValue(game, originalSong);
                game.ReturnToSelection();
                foreach (SongChart song in created) Object.Destroy(song);
            }
        }

        private Button SelectionButton(string name) => root.transform.Find(
            "Rhythm Canvas/Video-first menu/Safe Area/Content/Page/" + name).GetComponent<Button>();

        private Vector2 SelectionButtonPoint(string name)
        {
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)SelectionButton(name).transform;
            var canvas = rect.GetComponentInParent<Canvas>();
            return RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,
                rect.TransformPoint(rect.rect.center));
        }

        private void ClickSelectionWithMouse(Mouse mouse, string name)
        {
            Vector2 point = SelectionButtonPoint(name);
            var module = EventSystem.current.GetComponent<InputSystemUIInputModule>();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point, buttons = 1 });
            InputSystem.Update();
            module.Process();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            InputSystem.Update();
            module.Process();
        }

        private void ClickSelectionWithTouch(Touchscreen touchscreen, string name, int id)
        {
            Vector2 point = SelectionButtonPoint(name);
            var module = EventSystem.current.GetComponent<InputSystemUIInputModule>();
            InputSystem.QueueStateEvent(touchscreen, new TouchState
                { touchId = id, phase = UnityEngine.InputSystem.TouchPhase.Began, position = point });
            InputSystem.Update();
            module.Process();
            InputSystem.QueueStateEvent(touchscreen, new TouchState
                { touchId = id, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = point });
            InputSystem.Update();
            module.Process();
        }

        [UnityTest]
        public IEnumerator PromptMovesIndependentlyWhileTheFloorStaysPixelIdentical()
        {
            yield return new WaitForSecondsRealtime(.8f);
            Assert.That(stage.StartPrompt.text, Is.EqualTo("화면을 터치해 시작"));
            Assert.That(stage.StartPrompt.raycastTarget, Is.False);
            var art = stage.ArtworkRect.GetComponent<RawImage>();
            Assert.That(art.material.GetTexture("_CleanStageTex"),
                Is.SameAs(Resources.Load<Texture2D>("Rhythm/Menu/StageTitleClean")));
            // Isolate the prompt from intentional dust/light effects, then compare actual pixels.
            stage.GetComponentInChildren<TitleStageEffectsGraphic>().gameObject.SetActive(false);
            using (var capture = new Capture(root.GetComponentInChildren<Canvas>(), game, stage, 1672, 941))
            {
                stage.StartPrompt.enabled = false;
                SetTitleTime(.65f);
                Color32[] floorA = capture.ReadFrame();
                string directory = Environment.GetEnvironmentVariable("GONGGAM_STAGE_CAPTURE");
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                    capture.Save(Path.Combine(directory, "floor-without-prompt.png"));
                }
                SetTitleTime(1.95f);
                Color32[] floorB = capture.ReadFrame();
                int changedFloorPixels = 0;
                for (int y = 0; y < 200; y++)
                    for (int x = 0; x < 1672; x++)
                        if (!floorA[y * 1672 + x].Equals(floorB[y * 1672 + x])) changedFloorPixels++;
                Assert.That(changedFloorPixels, Is.Zero,
                    "Prompt animation must never move or recolour the floor, including behind the letters.");

                stage.StartPrompt.enabled = true;
                SetTitleTime(.65f);
                Color32[] textA = capture.ReadFrame();
                SetTitleTime(1.95f);
                Color32[] textB = capture.ReadFrame();
                int changedTextPixels = 0;
                int changedSurroundingPixels = 0;
                for (int y = 0; y < 200; y++)
                    for (int x = 0; x < 1672; x++)
                    {
                        if (textA[y * 1672 + x].Equals(textB[y * 1672 + x])) continue;
                        if (x >= 640 && x < 1040 && y >= 40 && y < 145) changedTextPixels++;
                        else changedSurroundingPixels++;
                    }
                Assert.That(changedTextPixels, Is.GreaterThan(200), "The independent text must visibly animate.");
                Assert.That(changedSurroundingPixels, Is.Zero, "Only the text layer may move in the floor region.");
            }
        }

        private void SetTitleTime(float seconds)
        {
            typeof(TitleStageView).GetField("elapsed", Private).SetValue(stage, seconds);
            stage.Tick(false);
        }

        [UnityTest]
        public IEnumerator RenderStageAndCaptureNativeEffects()
        {
            string directory = Environment.GetEnvironmentVariable("GONGGAM_STAGE_CAPTURE");
            yield return new WaitForSecondsRealtime(.8f);
            var effects = stage.GetComponentInChildren<TitleStageEffectsGraphic>();
            Canvas.ForceUpdateCanvases();
            int count = effects.canvasRenderer.GetMesh().vertexCount;
            Assert.That(count, Is.GreaterThan(500).And.LessThan(5000));
            if (string.IsNullOrEmpty(directory)) yield break;
            Directory.CreateDirectory(directory);
            var canvas = root.GetComponentInChildren<Canvas>();
            // These are frames rendered by Unity's real UI/shader pipeline at deterministic sample times.
            using (var capture = new Capture(canvas, game, stage, 1672, 941))
            {
                for (int frame = 0; frame < 144; frame++)
                {
                    typeof(TitleStageView).GetField("elapsed", Private).SetValue(stage, frame / 24f);
                    stage.Tick(false);
                    capture.Save(Path.Combine(directory, "frame-" + frame.ToString("D3") + ".png"));
                }
                capture.Save(Path.Combine(directory, "title-stage.png"));
                Vector2 point = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera,
                    stage.ArtworkRect.TransformPoint(new Vector3(0, -40, 0)));
                stage.BeginExit(point);
                for (int frame = 0; frame < 16; frame++)
                {
                    typeof(TitleStageView).GetField("exitElapsed", Private).SetValue(stage, frame / 24f);
                    stage.Tick(false);
                    capture.Save(Path.Combine(directory, "frame-" + (144 + frame).ToString("D3") + ".png"));
                    if (frame == 5) capture.Save(Path.Combine(directory, "title-touch-impact.png"));
                }
            }
            stage.CancelExit();
            stage.Tick(false);
            using (var capture = new Capture(canvas, game, stage, 2400, 1080))
                capture.Save(Path.Combine(directory, "title-ultrawide.png"));
            using (var capture = new Capture(canvas, game, stage, 1200, 900))
                capture.Save(Path.Combine(directory, "title-tablet.png"));
            using (var capture = new Capture(canvas, game, stage, 2160, 1856))
                capture.Save(Path.Combine(directory, "title-fold-unfolded.png"));
        }

        private sealed class Capture : IDisposable
        {
            private readonly Canvas canvas;
            private readonly Camera camera;
            private readonly RenderTexture target;
            private readonly Texture2D image;
            private readonly RenderMode mode;
            private readonly Camera previousCamera;

            public Capture(Canvas canvas, RhythmGameController game, TitleStageView stage, int width, int height)
            {
                this.canvas = canvas;
                mode = canvas.renderMode;
                previousCamera = canvas.worldCamera;
                camera = new GameObject("Stage capture camera", typeof(Camera)).GetComponent<Camera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                target = new RenderTexture(width, height, 24);
                target.Create();
                camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1;
                Canvas.ForceUpdateCanvases();
                game.SendMessage("RefreshLayout");
                Canvas.ForceUpdateCanvases();
                stage.RefreshLayout();
                Canvas.ForceUpdateCanvases();
                Vector3[] corners = new Vector3[4];
                stage.ArtworkRect.GetWorldCorners(corners);
                Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
                Vector2 max = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
                Assert.That(min.x, Is.LessThanOrEqualTo(1));
                Assert.That(max.x, Is.GreaterThanOrEqualTo(width - 1));
                Assert.That(max.x - min.x, Is.EqualTo(width).Within(1));
                Assert.That(max.y - min.y, Is.EqualTo(height).Within(1));
                Assert.That(min.y, Is.EqualTo(0).Within(1));
                image = new Texture2D(width, height, TextureFormat.RGB24, false);
            }

            public void Save(string path)
            {
                RenderFrame();
                File.WriteAllBytes(path, image.EncodeToPNG());
            }

            public Color32[] ReadFrame()
            {
                RenderFrame();
                return image.GetPixels32();
            }

            private void RenderFrame()
            {
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
                image.Apply();
                RenderTexture.active = previous;
            }

            public void Dispose()
            {
                canvas.renderMode = mode;
                canvas.worldCamera = previousCamera;
                camera.targetTexture = null;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(image);
                Object.Destroy(camera.gameObject);
            }
        }
    }
}
