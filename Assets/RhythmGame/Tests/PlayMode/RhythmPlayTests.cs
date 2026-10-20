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
            SetTransitionDuration(0);
            yield return null;
            // Input/rendering tests use the authored fixture, including deliberate
            // simultaneous notes. Song loading/exclusivity is tested separately below.
            UseChart(DemoSong.CreateChart().ToArray());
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
                .SetValue(game, AudioSettings.dspTime - value - (game.IsTutorial ? 0 : game.AudioOffsetMs / 1000.0));
        }

        private void SetTransitionDuration(float seconds) => typeof(RhythmGameController)
            .GetField("sceneTransitionSeconds", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(game, seconds);

        private IEnumerator WaitForTransition()
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (game.IsTransitioning && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(game.IsTransitioning, Is.False, "A local screen transition must finish.");
        }

        private IEnumerator WaitForResume()
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (game.State == PlayState.Paused && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(game.State, Is.EqualTo(PlayState.Playing), "Resume must complete its countdown.");
        }

        [UnityTest]
        public IEnumerator ScreenTransitionsShowLoadingAndKeepPauseInstant()
        {
            SetTransitionDuration(0.45f);
            var loading = root.transform.Find("Rhythm Canvas/Scene transition");
            game.ReturnToSelection();
            Assert.That(game.IsTransitioning, Is.True);
            Assert.That(loading.gameObject.activeInHierarchy, Is.True);
            Assert.That(loading.GetSiblingIndex(), Is.EqualTo(loading.parent.childCount - 1));
            game.StartSong(); // A click arriving from the covered destination must be ignored.
            Assert.That(game.State, Is.EqualTo(PlayState.Ready));
            yield return new WaitForSecondsRealtime(0.12f);
            Assert.That(game.IsTransitioning, Is.True);
            string screenshot = System.Environment.GetEnvironmentVariable("GONGGAM_TRANSITION_SCREENSHOT");
            if (!string.IsNullOrEmpty(screenshot)) CaptureCanvas(screenshot, 1672, 941);
            yield return WaitForTransition();
            Assert.That(loading.gameObject.activeSelf, Is.False);
            game.StartSong();
            Assert.That(game.State, Is.EqualTo(PlayState.Loading));
            Assert.That(root.GetComponent<AudioSource>().isPlaying, Is.False);
            yield return WaitForTransition();
            Assert.That(game.State, Is.EqualTo(PlayState.Playing));
            Assert.That(game.SongTime, Is.InRange(-3.1, -2.7), "The countdown starts after the loading screen closes.");
            game.PauseSong();
            Assert.That(game.State, Is.EqualTo(PlayState.Paused));
            Assert.That(game.IsTransitioning, Is.False);
            game.ResumeSong();
            yield return WaitForResume();
            Assert.That(game.State, Is.EqualTo(PlayState.Playing));
            Assert.That(game.IsTransitioning, Is.False);
            SetSongTime(36);
            yield return null;
            Assert.That(game.State, Is.EqualTo(PlayState.Results));
            Assert.That(game.IsTransitioning, Is.True);
            yield return WaitForTransition();
            game.ReturnToSelection();
            yield return WaitForTransition();
            game.ReturnToTitle();
            Assert.That(game.IsTransitioning, Is.True);
            yield return WaitForTransition();
            game.ShowSettings();
            Assert.That(game.IsTransitioning, Is.True);
            yield return WaitForTransition();
            Assert.That(game.State, Is.EqualTo(PlayState.Settings));
        }

        [UnityTest]
        public IEnumerator CancellingOrDisablingLoadingNeverStartsPlaybackLater()
        {
            SetTransitionDuration(0.45f);
            game.StartSong();
            var loading = root.transform.Find("Rhythm Canvas/Scene transition");
            loading.Find("Safe Area/Content/Cancel").GetComponent<Button>().onClick.Invoke();
            yield return WaitForTransition();
            yield return new WaitForSecondsRealtime(0.55f);
            Assert.That(game.State, Is.EqualTo(PlayState.Ready));
            Assert.That(root.GetComponent<AudioSource>().isPlaying, Is.False);
            game.StartSong();
            game.enabled = false;
            yield return new WaitForSecondsRealtime(0.6f);
            game.enabled = true;
            yield return null;
            Assert.That(game.State, Is.EqualTo(PlayState.Ready));
            Assert.That(game.IsTransitioning, Is.False);
            Assert.That(loading.gameObject.activeSelf, Is.False);
            Assert.That(root.GetComponent<AudioSource>().isPlaying, Is.False);
        }

        [UnityTest]
        public IEnumerator LoadingAndItsDeadlineWaitUntilFocusAndPauseBothClear()
        {
            SetTransitionDuration(.25f);
            game.StartSong();
            Assert.That(game.State, Is.EqualTo(PlayState.Loading));
            game.SendMessage("OnApplicationFocus", false);
            game.SendMessage("OnApplicationPause", true);
            var clock = typeof(RhythmGameController).GetProperty("ForegroundTime", BindingFlags.Instance | BindingFlags.NonPublic);
            double suspendedClock = (double)clock.GetValue(game);
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(game.State, Is.EqualTo(PlayState.Loading));
            Assert.That(game.IsTransitioning, Is.True);
            Assert.That(root.GetComponent<AudioSource>().isPlaying, Is.False);
            Assert.That((double)clock.GetValue(game), Is.EqualTo(suspendedClock).Within(.01),
                "Background time must not consume the transition minimum or video timeout.");

            game.SendMessage("OnApplicationFocus", true);
            yield return new WaitForSecondsRealtime(.15f);
            Assert.That(game.State, Is.EqualTo(PlayState.Loading), "Focus alone does not clear an outstanding application pause.");
            Assert.That(game.IsTransitioning, Is.True);
            Assert.That((double)clock.GetValue(game), Is.EqualTo(suspendedClock).Within(.01));

            game.SendMessage("OnApplicationPause", false);
            Assert.That((double)clock.GetValue(game), Is.EqualTo(suspendedClock).Within(.05),
                "Resuming must exclude the entire suspended interval instead of jumping the deadline forward.");
            yield return WaitForTransition();
            Assert.That(game.State, Is.EqualTo(PlayState.Playing));
            Assert.That(game.SongTime, Is.InRange(-3.1, -2.6), "The countdown begins after foreground loading finishes.");
        }

        private Vector2 CenterCharacterReferencePoint(float x, float y)
        {
            Canvas.ForceUpdateCanvases();
            var content = (RectTransform)root.transform.Find("Rhythm Canvas/Safe Area/Content");
            var body = (RectTransform)content.Find("Animated characters/Character 3");
            Vector2 local = new Vector2(Mathf.Lerp(body.rect.xMin, body.rect.xMax, x),
                Mathf.Lerp(body.rect.yMin, body.rect.yMax, y));
            return PerspectiveLaneGeometry.LocalToReference(content.InverseTransformPoint(body.TransformPoint(local)), content.rect);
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
            Assert.That(game.State, Is.EqualTo(PlayState.Title));
            game.ReturnToSelection();
            Assert.That(game.State, Is.EqualTo(PlayState.Ready));
            Assert.That(root.GetComponentsInChildren<LaneTouchArea>().Length, Is.EqualTo(5));
            UseChart(DemoSong.CreateChart().ToArray());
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
        public IEnumerator PauseDialogSupportsButtonEscapeResumeAndSongSelection()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                game.StartSong();
                SetSongTime(2);
                root.transform.Find("Rhythm Canvas/Safe Area/Content/Pause").GetComponent<Button>().onClick.Invoke();
                var menu = root.transform.Find("Rhythm Canvas/Video-first menu");
                Assert.That(game.State, Is.EqualTo(PlayState.Paused));
                Assert.That(menu.gameObject.activeInHierarchy, Is.True);
                Assert.That(menu.GetComponentInChildren<RawImage>(true).gameObject.activeInHierarchy, Is.False);
                Assert.That(menu.Find("Safe Area/Content/Page/Title").GetComponent<Text>().text, Is.EqualTo("PAUSE"));
                yield return null; // Let the newly created controls enter the canvas raycast registry.
                Canvas.ForceUpdateCanvases();
                foreach (string name in new[] { "Song select", "Restart", "Primary" })
                {
                    var target = (RectTransform)menu.Find("Safe Area/Content/Page/" + name);
                    var pointer = new PointerEventData(EventSystem.current)
                    {
                        position = RectTransformUtility.WorldToScreenPoint(null, target.TransformPoint(target.rect.center)),
                        button = PointerEventData.InputButton.Left
                    };
                    var hits = new System.Collections.Generic.List<RaycastResult>();
                    EventSystem.current.RaycastAll(pointer, hits);
                    Assert.That(hits.Count, Is.GreaterThan(0));
                    Assert.That(hits[0].gameObject, Is.EqualTo(target.gameObject), "Pause control must receive pointer input: " + name);
                    if (name == "Primary") ExecuteEvents.Execute(target.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                }
                Assert.That(game.State, Is.EqualTo(PlayState.Playing));
                Assert.That(menu.gameObject.activeSelf, Is.False);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                yield return null;
                Assert.That(game.State, Is.EqualTo(PlayState.Paused));
                Assert.That(menu.gameObject.activeInHierarchy, Is.True);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                yield return null;
                Assert.That(game.State, Is.EqualTo(PlayState.Playing));
                Assert.That(menu.gameObject.activeSelf, Is.False);
                game.PauseSong();
                menu.Find("Safe Area/Content/Page/Song select").GetComponent<Button>().onClick.Invoke();
                Assert.That(game.State, Is.EqualTo(PlayState.Ready));
                Assert.That(menu.GetComponentInChildren<RawImage>(true).gameObject.activeInHierarchy, Is.True);
                Assert.That(root.GetComponent<AudioSource>().isPlaying, Is.False);
            }
            finally { InputSystem.RemoveDevice(keyboard); }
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
            Assert.That(game.State, Is.EqualTo(PlayState.Paused));
            var counter = root.transform.Find("Rhythm Canvas/Video-first menu/Safe Area/Content/Page/Resume countdown")
                .GetComponent<Text>();
            Assert.That(counter.text, Is.EqualTo("3"));
            double resumeAt = (double)typeof(RhythmGameController)
                .GetField("resumeDsp", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game);
            Assert.That(resumeAt - AudioSettings.dspTime, Is.InRange(2.8, 3.0));
            game.ResumeSong(); // A second tap must not restart or bypass the countdown.
            Assert.That((double)typeof(RhythmGameController)
                .GetField("resumeDsp", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game), Is.EqualTo(resumeAt));
            game.PressLane(0);
            yield return new WaitForSecondsRealtime(.15f);
            Assert.That(game.SongTime, Is.EqualTo(frozen));
            Assert.That(game.Session.JudgedNotes, Is.Zero);
            yield return WaitForResume();
            Assert.That(game.SongTime, Is.EqualTo(frozen).Within(0.04));
            game.PressLane(0);
            Assert.That(game.Session.Combo, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator LosingFocusDuringResumeReturnsToPauseWithoutAdvancing()
        {
            game.StartSong();
            SetSongTime(2);
            game.PauseSong();
            double frozen = game.SongTime;
            game.ResumeSong();
            game.SendMessage("OnApplicationFocus", false);
            yield return null;
            Assert.That(game.State, Is.EqualTo(PlayState.Paused));
            Assert.That(game.SongTime, Is.EqualTo(frozen));
            Assert.That(root.GetComponent<AudioSource>().isPlaying, Is.False);
            var page = root.transform.Find("Rhythm Canvas/Video-first menu/Safe Area/Content/Page");
            Assert.That(page.Find("Resume countdown"), Is.Null);
            Assert.That(page.Find("Primary").GetComponent<Button>().interactable, Is.True);
            game.SendMessage("OnApplicationFocus", true);
            Assert.That(game.State, Is.EqualTo(PlayState.Paused));
            game.ResumeSong();
            Assert.That(root.transform.Find("Rhythm Canvas/Video-first menu/Safe Area/Content/Page/Resume countdown")
                .GetComponent<Text>().text, Is.EqualTo("3"));
            yield return WaitForResume();
        }

        [UnityTest]
        public IEnumerator SongProgressUsesMusicLengthAndResetsForRestart()
        {
            double length = root.GetComponent<AudioSource>().clip.length;
            UseChart(new ChartNote(0, (float)length + 10)); // A late chart note must not extend the music bar.
            typeof(RhythmGameController).GetField("audioOffsetMs", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(game, 300f);
            typeof(RhythmGameController).GetField("inputOffsetMs", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(game, -150f);
            var view = (ReferencePlayfieldView)typeof(RhythmGameController)
                .GetField("view", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game);
            var progress = root.GetComponentInChildren<SongProgressGraphic>(true);
            game.StartSong();
            SetSongTime(-1);
            view.RenderNotes(game.Session, game.JudgementTime, 1.8f);
            Assert.That(progress.Progress, Is.Zero, "Pre-song count-in must not fill the bar.");
            Assert.That(game.TrackDurationSeconds, Is.EqualTo(length));
            SetSongTime(length * .5 - .3);
            view.RenderNotes(game.Session, game.JudgementTime, 1.8f);
            Assert.That(progress.Progress, Is.EqualTo(.5f).Within(.001f),
                "Progress follows music time, independently of input offset.");
            SetSongTime(length + 1);
            view.RenderNotes(game.Session, game.JudgementTime, 1.8f);
            Assert.That(progress.Progress, Is.EqualTo(1));
            Assert.That(root.transform.Find("Rhythm Canvas/Safe Area/Content/Song progress/Remaining")
                .GetComponent<Text>().text, Is.EqualTo("−0:00"));
            game.StartSong();
            Assert.That(progress.Progress, Is.Zero, "A new run must immediately clear the old progress.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator SongProgressStaysFrozenDuringPauseAndResumeCountdown()
        {
            game.StartSong();
            SetSongTime(4);
            game.PauseSong();
            game.SendMessage("Update");
            var progress = root.GetComponentInChildren<SongProgressGraphic>(true);
            float frozen = progress.Progress;
            var progressRoot = root.transform.Find("Rhythm Canvas/Safe Area/Content/Song progress");
            Assert.That(progressRoot.Find("Neon frame").GetComponent<RawImage>().texture, Is.Not.Null);
            foreach (Graphic graphic in progressRoot.GetComponentsInChildren<Graphic>())
                Assert.That(graphic.raycastTarget, Is.False, "The progress display must never intercept a touch.");
            yield return new WaitForSecondsRealtime(.15f);
            Assert.That(progress.Progress, Is.EqualTo(frozen));
            game.ResumeSong();
            yield return new WaitForSecondsRealtime(.15f);
            Assert.That(game.State, Is.EqualTo(PlayState.Paused));
            Assert.That(progress.Progress, Is.EqualTo(frozen).Within(.0001f));
            game.StartSong(); // Restarting also cancels the pending resume.
            Assert.That(progress.Progress, Is.Zero);
        }

        [UnityTest]
        public IEnumerator SuccessfulHitsPlayAudioWithoutReplacingTheMusic()
        {
            root.AddComponent<AudioListener>();
            var music = root.GetComponent<AudioSource>();
            var musicClip = music.clip;
            var hits = root.transform.Find("Note hit sounds").GetComponent<AudioSource>();
            double[] offsets = { 0, 0.10, 0.18 };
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
                // Allow the cue and queued output buffers to drain.
                yield return new WaitForSecondsRealtime(Resources.Load<AudioClip>("Rhythm/PromptBeat/note-hit-blue").length + 0.15f);
                Assert.That(hits.isPlaying, Is.False, "Hit sounds must finish without looping.");
            }
        }

        [UnityTest]
        public IEnumerator LanesUseTheirPaletteSpecialPatternsStaySeparateAndChordsOverlap()
        {
            root.AddComponent<AudioListener>();
            UseChart(new ChartNote(0, 2), new ChartNote(1, 2), new ChartNote(2, 2),
                new ChartNote(3, 2), new ChartNote(4, 2));
            var player = (HitSoundPlayer)typeof(RhythmGameController)
                .GetField("hitSounds", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game);
            var palette = typeof(HitSoundPlayer).GetField("sounds", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(player);
            string[] fields = { "Blue", "Blue", "Original", "Red", "Red" };
            string[] cues = { "blue", "blue", "original", "red", "red" };
            var tapFields = new FieldInfo[5];
            var originals = new AudioClip[5];
            for (int lane = 0; lane < 5; lane++)
            {
                tapFields[lane] = palette.GetType().GetField(fields[lane], BindingFlags.Instance | BindingFlags.NonPublic);
                originals[lane] = (AudioClip)tapFields[lane].GetValue(palette);
                Assert.That(originals[lane], Is.SameAs(Resources.Load<AudioClip>("Rhythm/PromptBeat/note-hit-" + cues[lane])));
                Assert.That(originals[lane].loadState, Is.EqualTo(AudioDataLoadState.Loaded));
                Assert.That(originals[lane].loadType, Is.EqualTo(AudioClipLoadType.DecompressOnLoad));
            }
            var hits = root.transform.Find("Note hit sounds").GetComponent<AudioSource>();
            // PlayOneShot leaves source.clip unset. A long probe distinguishes the
            // selected palette route and proves later one-shots do not replace it.
            var probe = AudioClip.Create("Palette routing probe", 44100 * 2, 1, 44100, false);
            try
            {
                for (int lane = 0; lane < RhythmSession.LaneCount; lane++)
                {
                    game.StartSong();
                    SetSongTime(2);
                    tapFields[lane].SetValue(palette, probe);
                    game.PressLane(lane);
                    tapFields[lane].SetValue(palette, originals[lane]);
                    Assert.That(game.Session.Combo, Is.EqualTo(1));
                    yield return new WaitForSecondsRealtime(0.4f);
                    Assert.That(hits.isPlaying, Is.True, "The lane must use its selected palette: " + lane);
                    game.PauseSong();
                    Assert.That(hits.isPlaying, Is.False);
                }

                UseChart(new ChartNote(2, 2, 1, true), new ChartNote(2, 2.6f, 1, true));
                game.StartSong();
                SetSongTime(2);
                game.Session.Press(99, 2, 2);
                Assert.That(game.Session.Combo, Is.EqualTo(1));
                var specialAccents = root.transform.Find("Special pattern accents").GetComponent<AudioSource>();
                var specialShaker = root.transform.Find("Special pattern shaker").GetComponent<AudioSource>();
                Assert.That(specialAccents.isPlaying, Is.True);
                Assert.That(hits.isPlaying, Is.False);
                yield return new WaitForSecondsRealtime(0.4f);
                Assert.That(specialShaker.isPlaying, Is.True, "The controller updates progress audio during a held special.");
                game.PauseSong();
                Assert.That(specialShaker.isPlaying || specialAccents.isPlaying, Is.False);

                UseChart(new ChartNote(0, 2), new ChartNote(1, 2), new ChartNote(0, 2.1f));
                game.StartSong();
                SetSongTime(2);
                tapFields[0].SetValue(palette, probe);
                game.PressLane(0);
                tapFields[0].SetValue(palette, originals[0]);
                game.PressLane(1);
                SetSongTime(2.1);
                game.PressLane(0);
                Assert.That(game.Session.Combo, Is.EqualTo(3));
                yield return new WaitForSecondsRealtime(originals[0].length + 0.15f);
                Assert.That(hits.isPlaying, Is.True, "Chords and repeated hits must not cut off earlier voices.");
            }
            finally
            {
                for (int lane = 0; lane < 5; lane++) tapFields[lane].SetValue(palette, originals[lane]);
                hits.Stop();
                Object.Destroy(probe);
            }
        }

        [UnityTest]
        public IEnumerator ImportedPaletteAndSupportLoopsSurviveAnotherPlayersDisposal()
        {
            string[] paths = { "PromptBeat/note-hit-original", "PromptBeat/note-hit-blue", "PromptBeat/note-hit-red",
                "PromptBeat/long-note-original", "PromptBeat/long-note-blue-step-1", "PromptBeat/long-note-blue-step-2",
                "PromptBeat/long-note-blue-step-3", "PromptBeat/long-note-blue-step-4", "PromptBeat/long-note-red-step-1",
                "PromptBeat/long-note-red-step-2", "PromptBeat/long-note-red-step-3", "PromptBeat/long-note-red-step-4",
                "Minimal/processing", "Minimal/streaming" };
            var clips = new AudioClip[paths.Length];
            for (int i = 0; i < paths.Length; i++)
            {
                clips[i] = Resources.Load<AudioClip>("Rhythm/" + paths[i]);
                Assert.That(clips[i], Is.Not.Null);
            }
            var anotherPlayer = new HitSoundPlayer(root.transform);
            anotherPlayer.Dispose();
            yield return null;
            for (int i = 0; i < paths.Length; i++)
            {
                Assert.That(clips[i] != null, Is.True, "Imported clips are shared across player instances.");
                Assert.That(Resources.Load<AudioClip>("Rhythm/" + paths[i]), Is.SameAs(clips[i]));
            }
        }

        [UnityTest]
        public IEnumerator HoldCheckpointsPlayScratchStepsAndSuccessfulTailEndsTheSustain()
        {
            root.AddComponent<AudioListener>();
            UseChart(new ChartNote(2, 2, 1), new ChartNote(2, 2.6f, 1),
                new ChartNote(2, 3.13f, 1), new ChartNote(4, 3.13f));
            game.StartSong();
            var hits = root.transform.Find("Note hit sounds").GetComponent<AudioSource>();
            var player = (HitSoundPlayer)typeof(RhythmGameController)
                .GetField("hitSounds", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game);
            SetSongTime(2);
            game.Session.Press(7, 2, 2);
            Assert.That(hits.isPlaying, Is.True, "The hold head is a real attack.");
            player.UpdateSpecial(game.Session, 2, game.HitSoundVolume, .05f);
            var sustain = root.transform.Find("Hold sustain 1").GetComponent<AudioSource>();
            Assert.That(sustain.isPlaying, Is.True);
            Assert.That(sustain.clip, Is.SameAs(Resources.Load<AudioClip>("Rhythm/Minimal/processing")));
            hits.Stop();
            game.Session.Move(7, 2, 2.6f);
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(2));
            Assert.That(hits.isPlaying, Is.True, "A successful intermediate checkpoint plays a scratch step.");
            Assert.That(sustain.isPlaying, Is.True);
            hits.Stop();
            SetSongTime(3.13f);
            game.Session.Move(7, 2, 3.13f);
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(3));
            Assert.That(sustain.isPlaying, Is.False, "The successful tail ends its sustain immediately.");
            Assert.That(hits.isPlaying, Is.False, "A successful tail ends tracking without adding a release attack.");
            hits.Stop();
            game.PressLane(4);
            Assert.That(hits.isPlaying, Is.True, "A separate tap at the release still plays normally.");
            Assert.That(game.Session.Score, Is.EqualTo(1000000));
            yield return null;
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
            SetSongTime(2 - RhythmSession.GoodWindow - .05);
            game.PressLane(0); // Too early.
            SetSongTime(2);
            game.PressLane(4); // Empty lane.
            Assert.That(hits.isPlaying, Is.False);
            SetSongTime(2 + RhythmSession.GoodWindow + .05);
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
            yield return WaitForResume();
            Assert.That(hits.isPlaying, Is.False, "Resume must not replay the previous hit.");
            SetSongTime(2.5);
            game.PressLane(2);
            var specialAccents = root.transform.Find("Special pattern accents").GetComponent<AudioSource>();
            var specialShaker = root.transform.Find("Special pattern shaker").GetComponent<AudioSource>();
            Assert.That(specialAccents.isPlaying, Is.True);
            Assert.That(hits.isPlaying, Is.False);
            game.StartSong();
            Assert.That(hits.isPlaying, Is.False, "Restart must clear old hit audio.");
            Assert.That(specialAccents.isPlaying || specialShaker.isPlaying, Is.False, "Restart clears special audio too.");
            SetSongTime(2);
            game.PressLane(0);
            game.ReturnToSelection();
            Assert.That(hits.isPlaying, Is.False);

            typeof(RhythmGameController).GetField("hitSoundVolume", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(game, 0f);
            UseChart(DemoSong.CreateChart().ToArray());
            game.StartSong();
            SetSongTime(2);
            game.PressLane(0);
            Assert.That(game.Session.Combo, Is.EqualTo(1));
            Assert.That(hits.isPlaying, Is.False, "Muted hit sounds must still allow scoring.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator PointerRaycastReachesEveryLaneFromReceiverBandToPads()
        {
            var lanes = root.GetComponentsInChildren<LaneTouchArea>();
            foreach (var lane in lanes)
            foreach (float y in new[] { 618.1f, 654f, 740.1f, 850f, 940f })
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
            Assert.That(root.transform.Find("Rhythm Canvas/Safe Area/Content/Score card").GetComponent<MenuSurfaceGraphic>(),
                Is.Not.Null, "The score card must not reuse artwork with a baked COMBO caption.");
            foreach (var image in images)
                Assert.That(image.GetComponent<CanvasRenderer>(), Is.Not.Null,
                    image.name + " requires a CanvasRenderer to display its artwork.");

            game.StartSong();
            SetSongTime(2);
            game.PressLane(0);
            var content = root.transform.Find("Rhythm Canvas/Safe Area/Content");
            Assert.That(content.Find("Score").GetComponent<Text>().text, Is.EqualTo(game.Session.Score.ToString("N0")));
            Assert.That(content.Find("Hit feedback/Combo").GetComponent<Text>().text, Does.Contain("1"));
            var rect = (RectTransform)content;
            Assert.That(rect.rect.size, Is.EqualTo(((RectTransform)rect.parent).rect.size),
                "The playfield must use the complete safe area instead of a fixed 16:9 box.");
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
                // Exercise simultaneous left/right input independently of demo arrangement changes.
                UseChart(new ChartNote(1, 13.5f), new ChartNote(3, 13.5f));
                game.StartSong();
                // Let textures and the first UI mesh upload before measuring input timing.
                yield return null;
                Canvas.ForceUpdateCanvases();
                foreach (int lane in new[] { 1, 3 })
                {
                    const float y = 850;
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

        [UnityTest]
        public IEnumerator ConfiguredSpecialPatternsRestoreSidePreviewsAndScoreEveryOutsideNote()
        {
            var song = ScriptableObject.CreateInstance<SongChart>();
            song.music = root.GetComponent<AudioSource>().clip;
            song.songId = "test-exclusive-" + System.Guid.NewGuid().ToString("N");
            song.notes.AddRange(new[] {
                new ChartNote(0, 2),
                new ChartNote(1, 6, 2), new ChartNote(1, 9, 2),
                new ChartNote(2, 10, 1, true),
                new ChartNote(4, 11, gesture: NoteGesture.FlickLeft),
                new ChartNote(2, 12, 1, true), new ChartNote(3, 13), new ChartNote(4, 16)
            });
            try
            {
                typeof(RhythmGameController).GetField("song", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(game, song);
                typeof(RhythmGameController).GetMethod("ConfigureSong", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(game, new object[] { false });
                game.StartSong();
                yield return null;
                Assert.That(game.Session.TotalNotes, Is.EqualTo(7));
                Assert.That(root.GetComponentsInChildren<RhythmNoteGraphic>(true).Length, Is.EqualTo(7),
                    "Rendering and scoring must use the same restored chart.");
                SetSongTime(2);
                game.PressLane(0);
                Assert.That(game.Session.Combo, Is.EqualTo(1));
                SetSongTime(6);
                game.Session.Press(70, 1, 6);
                SetSongTime(8.21);
                yield return null;
                var visible = root.GetComponentsInChildren<RhythmNoteGraphic>();
                Assert.That(System.Array.Exists(visible, note => note.Special), Is.True);
                Assert.That(System.Array.Exists(visible, note => !note.Special), Is.True,
                    "A restored hold can finish while the next special is approaching.");
                SetSongTime(9);
                game.Session.Move(70, 1, 9);
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(3));
                SetSongTime(10);
                game.Session.Press(71, 2, 10);
                SetSongTime(11.3);
                yield return null;
                Assert.That(System.Array.Exists(root.GetComponentsInChildren<RhythmNoteGraphic>(), note => note.Lane == 3), Is.True,
                    "The side note at 13 may approach during the special, since its actual hit is later.");
                SetSongTime(12);
                game.Session.Move(71, 2, 12);
                SetSongTime(13);
                game.PressLane(3);
                SetSongTime(16);
                game.PressLane(4);
                game.Session.Advance(17);
                Assert.That(game.Session.Count(Judgement.Miss), Is.Zero, "Excluded notes cannot produce hidden misses.");
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(7));
                Assert.That(game.Session.Score, Is.EqualTo(1000000));
                Assert.That(game.Session.Complete, Is.True);
            }
            finally
            {
                PlayerPrefs.DeleteKey("Gonggam.Best." + song.songId + SpecialPatternExclusivity.ScoreKeySuffix);
                PlayerPrefs.DeleteKey("Gonggam.Best." + song.songId + SpecialPatternExclusivity.ScoreKeySuffix + RhythmSession.SpecialScoreKeySuffix);
                Object.Destroy(song);
            }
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
        public IEnumerator NativeTouchesHitEveryLaneFromReceiverBandToPadsWithoutGraphicRaycasts()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                UseChart(new ChartNote(0, 2), new ChartNote(1, 2), new ChartNote(2, 2), new ChartNote(3, 2), new ChartNote(4, 2));
                game.StartSong();
                yield return null;
                // A culled transparent input graphic must not stop gameplay on mobile.
                root.GetComponentInChildren<GraphicRaycaster>().enabled = false;
                foreach (float y in new[] { 618.1f, 654f, 740.1f, 850f, 940f })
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
                yield return WaitForResume();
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
            yield return WaitForResume();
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
            Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(game.Session.TotalNotes));
            var title = root.transform.Find("Rhythm Canvas/Safe Area/Content/Menu overlay/Title").GetComponent<Text>();
            Assert.That(title.text, Is.EqualTo("TRACK COMPLETE"));
            game.StartSong();
            Assert.That(game.State, Is.EqualTo(PlayState.Playing));
            Assert.That(game.Session.JudgedNotes, Is.Zero);
        }

        [UnityTest]
        public IEnumerator TransparentRailsPreserveVideoAndForeground()
        {
            game.StartSong();
            SetSongTime(2);
            game.PauseSong();
            var content = root.transform.Find("Rhythm Canvas/Safe Area/Content");
            foreach (string name in new[] { "Menu overlay", "Notes", "Hit feedback", "Countdown" })
                content.Find(name).gameObject.SetActive(false);
            root.transform.Find("Rhythm Canvas/Video-first menu").gameObject.SetActive(false);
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
            // Sample between the thin rails; their bright strokes intentionally differ from the floor.
            int[] floorRows = { 400, 600 };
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
                        int x = Mathf.RoundToInt(PerspectiveLaneGeometry.CenterX(lane, y) + PerspectiveLaneGeometry.LaneWidth(lane, y) * .22f);
                        Color floor = ReferencePixel(image, x, y);
                        colouredFloor[row, lane] = floor;
                        Assert.That(RgbDifference(floor, background), Is.InRange(0.02f, 0.45f),
                            "The neutral road must remain visible over the video at reference (" + x + ", " + y + ").");
                    }
                    for (int lane = 0; lane < PerspectiveLaneGeometry.LaneCount; lane++)
                    {
                        int x = Mathf.RoundToInt(PerspectiveLaneGeometry.CenterX(lane, 935));
                        Assert.That(RgbDifference(ReferencePixel(image, x, 935), background), Is.LessThan(.02f),
                            "The road should fade out below the characters.");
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
                        int x = Mathf.RoundToInt(PerspectiveLaneGeometry.CenterX(lane, y) + PerspectiveLaneGeometry.LaneWidth(lane, y) * .22f);
                        float floorChange = RgbDifference(ReferencePixel(image, x, y).linear, colouredFloor[row, lane].linear);
                        Assert.That(floorChange / backgroundChange, Is.InRange(0.5f, 0.8f),
                            "The movie must remain legible through the road at Y=" + y + ".");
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
                    // Native movement must work in the character area without UI raycasts.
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
                Vector2 point = ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.PathX(2, 850), 850));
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
                data.position = ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.PathX(1 + step / 20f, 850), 850));
                SetSongTime(2 + step / 20.0);
                if (step == 0) ExecuteEvents.Execute(lane.gameObject, data, ExecuteEvents.pointerDownHandler);
                else ExecuteEvents.Execute(lane.gameObject, data, ExecuteEvents.dragHandler);
            }
            ExecuteEvents.Execute(lane.gameObject, data, ExecuteEvents.pointerUpHandler);
            Assert.That(game.Session.Score, Is.EqualTo(1000000));
        }

        [UnityTest]
        public IEnumerator RoadAboveReceiverBandRejectsMouseAndNativeTouch()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                UseChart(new ChartNote(2, 2));
                game.StartSong();
                yield return null;
                Canvas.ForceUpdateCanvases();
                var lane = root.GetComponentsInChildren<LaneTouchArea>()[2];
                Vector2 c = ReferenceScreenPoint(new Vector2(834, 850));
                foreach (float y in new[] { 100f, 400f, 617.9f })
                {
                    game.StartSong();
                    Vector2 point = ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.CenterX(2, y), y));
                    var data = new PointerEventData(EventSystem.current) { position = point, button = PointerEventData.InputButton.Left };
                    var hits = new System.Collections.Generic.List<RaycastResult>();
                    EventSystem.current.RaycastAll(data, hits);
                    foreach (var hit in hits) Assert.That(hit.gameObject.GetComponent<LaneTouchArea>(), Is.Null);
                    SetSongTime(2);
                    ExecuteEvents.Execute(lane.gameObject, data, ExecuteEvents.pointerDownHandler);
                    QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Began, point);
                    InputSystem.Update();
                    Assert.That(game.Session.JudgedNotes, Is.Zero, "A/B must not hit even at perfect timing.");
                    QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Moved, c);
                    InputSystem.Update();
                    Assert.That(game.Session.JudgedNotes, Is.Zero, "Sliding into C is not a fresh tap.");
                    QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Ended, c);
                    InputSystem.Update();
                    SetSongTime(2);
                    QueueTouch(touchscreen, 2, UnityEngine.InputSystem.TouchPhase.Began, c);
                    InputSystem.Update();
                    Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1));
                    QueueTouch(touchscreen, 2, UnityEngine.InputSystem.TouchPhase.Ended, c);
                    InputSystem.Update();
                }
            }
            finally { InputSystem.RemoveDevice(touchscreen); }
        }

        [UnityTest]
        public IEnumerator DraggingAboveReceiverBandBreaksHoldAfterGrace()
        {
            UseChart(new ChartNote(2, 2, 1), new ChartNote(2, 3, 1));
            game.StartSong();
            yield return null;
            SetSongTime(2);
            game.BeginPointer(7, ReferenceScreenPoint(new Vector2(834, 850)));
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1));
            SetSongTime(2.1);
            game.MovePointer(7, ReferenceScreenPoint(new Vector2(834, 600)));
            SetSongTime(2.1 + RhythmSession.HoldDriftGrace + .01);
            game.MovePointer(7, ReferenceScreenPoint(new Vector2(834, 600)));
            Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator SuccessfulHitsBurstAndPulseThenExpireInLandscapeAndPortrait()
        {
            UseChart(new ChartNote(0, 2), new ChartNote(1, 2), new ChartNote(2, 2), new ChartNote(3, 2), new ChartNote(4, 2),
                new ChartNote(0, 2.8f), new ChartNote(2, 3.1f), new ChartNote(4, 2.8f));
            game.StartSong();
            yield return null;
            var bursts = root.GetComponentInChildren<NoteHitBurstGraphic>();
            Assert.That(bursts.raycastTarget, Is.False);
            SetSongTime(2);
            for (int lane = 0; lane < 5; lane++) game.PressLane(lane);
            Assert.That(bursts.ActiveBurstCount, Is.EqualTo(5), "Simultaneous hits must each have their own burst.");
            yield return new WaitForSecondsRealtime(0.06f);
            Canvas.ForceUpdateCanvases();
            Assert.That(bursts.canvasRenderer.GetMesh().vertexCount, Is.GreaterThan(500));
            string path = System.Environment.GetEnvironmentVariable("GONGGAM_BURST_SCREENSHOT");
            if (!string.IsNullOrEmpty(path))
            {
                CaptureCanvas(path, 1672, 941);
                CaptureCanvas(System.IO.Path.ChangeExtension(path, null) + "-portrait.png", 900, 1200);
            }
            yield return new WaitForSecondsRealtime(NoteHitBurstGraphic.Duration);
            bursts.Tick();
            Canvas.ForceUpdateCanvases();
            Assert.That(bursts.ActiveBurstCount, Is.Zero);
            Assert.That(bursts.canvasRenderer.GetMesh().vertexCount, Is.Zero, "No stale flash after the animation ends.");
        }

        [UnityTest]
        public IEnumerator EmptyPressesAndMissesDoNotBurstAndTransitionsClearEffects()
        {
            var bursts = root.GetComponentInChildren<NoteHitBurstGraphic>();
            foreach (double offset in new[] { 0.0, 0.10, 0.18 })
            {
                game.StartSong();
                SetSongTime(1.8);
                game.PressLane(0);
                Assert.That(bursts.ActiveBurstCount, Is.Zero);
                SetSongTime(2 + offset);
                game.PressLane(4);
                Assert.That(bursts.ActiveBurstCount, Is.Zero);
                game.PressLane(0);
                Assert.That(bursts.ActiveBurstCount, Is.EqualTo(1));
                game.PauseSong();
                Assert.That(bursts.ActiveBurstCount, Is.Zero);
            }
            game.StartSong();
            SetSongTime(2.2);
            game.PressLane(0);
            Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1));
            Assert.That(bursts.ActiveBurstCount, Is.Zero);
            game.StartSong();
            SetSongTime(2);
            game.PressLane(0);
            game.StartSong();
            Assert.That(bursts.ActiveBurstCount, Is.Zero);
            SetSongTime(2);
            game.PressLane(0);
            game.ReturnToSelection();
            Assert.That(bursts.ActiveBurstCount, Is.Zero);
            yield return null;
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
            root.transform.Find("Rhythm Canvas/Video-first menu").gameObject.SetActive(false);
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
            root.transform.Find("Rhythm Canvas/Video-first menu").gameObject.SetActive(false);
            yield return null;
            string path = System.Environment.GetEnvironmentVariable("GONGGAM_SCREENSHOT");
            if (!string.IsNullOrEmpty(path))
            {
                CaptureCanvas(path, 1672, 941);
                CaptureCanvas(System.IO.Path.ChangeExtension(path, null) + "-portrait.png", 900, 1200);
            }
            Assert.That(root.GetComponentsInChildren<Canvas>().Length, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator NativeTouchTracesWideCentreWhileSecondFingerTaps()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                UseChart(new ChartNote(2, 2, 1, true), new ChartNote(2, 2.5f, 1, true, .3f),
                    new ChartNote(2, 3, 1, true, -.3f), new ChartNote(2, 3.5f, 1, true), new ChartNote(4, 2.5f));
                game.StartSong();
                yield return null;
                Canvas.ForceUpdateCanvases();
                for (int step = 0; step <= 180; step++)
                {
                    double time = 2 + step / 120.0;
                    float position = time <= 2.5 ? 2 + (float)(time - 2) * .6f :
                        time <= 3 ? 2.3f - (float)(time - 2.5) * 1.2f : 1.7f + (float)(time - 3) * .6f;
                    SetSongTime(time);
                    QueueTouch(touchscreen, 1, step == 0 ? UnityEngine.InputSystem.TouchPhase.Began : UnityEngine.InputSystem.TouchPhase.Moved,
                        ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.PathX(position, 918), 918)));
                    InputSystem.Update();
                    if (step == 60)
                    {
                        QueueTouch(touchscreen, 2, UnityEngine.InputSystem.TouchPhase.Began,
                            ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.CenterX(4, 850), 850)));
                        InputSystem.Update();
                    }
                }
                Assert.That(game.Session.Score, Is.EqualTo(1000000));
                Assert.That(game.Session.Count(Judgement.Miss), Is.Zero);
            }
            finally { InputSystem.RemoveDevice(touchscreen); }
        }

        [UnityTest]
        public IEnumerator SpecialJudgementGuideShowsCalibratedTargetActualCursorAndIndependentFeedback()
        {
            UseChart(new ChartNote(2, 2, 1, true), new ChartNote(2, 2.5f, 1, true, .3f),
                new ChartNote(2, 3, 1, true, -.3f), new ChartNote(0, 2.4f), new ChartNote(4, 2.4f));
            game.StartSong();
            yield return null;
            var guide = root.GetComponentInChildren<SpecialJudgementGraphic>();
            var view = (ReferencePlayfieldView)typeof(RhythmGameController).GetField("view", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            typeof(RhythmGameController).GetField("inputOffsetMs", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(game, 80f);
            SetSongTime(2.08);
            float x = PerspectiveLaneGeometry.CenterX(2, 885);
            game.BeginPointer(7, ReferenceScreenPoint(new Vector2(x, 810)));
            SetSongTime(2.48);
            game.MovePointer(7, ReferenceScreenPoint(new Vector2(x + .24f * PerspectiveLaneGeometry.LaneWidth(2, 885), 810)));
            game.PressLane(0);
            game.PressLane(4);
            view.RenderNotes(game.Session, game.SongTime, 3);
            Assert.That(guide.TargetPosition, Is.EqualTo(2.24f).Within(.003), "Guide must include the input timing calibration.");
            Assert.That(guide.PlayerPosition, Is.EqualTo(game.CenterControlPosition).Within(.001));
            Assert.That(guide.Active && guide.InRange && guide.Holding, Is.True);
            Assert.That(guide.Status, Is.EqualTo("누른 채 유지"));
            Assert.That(view.Content.Find("Hit feedback/Original PERFECT lettering").gameObject.activeSelf, Is.True);
            Assert.That(view.Content.Find("Hit feedback/Combo").GetComponent<Text>().text, Is.EqualTo(game.Session.Combo.ToString()));
            foreach (int lane in new[] { 0, 4 })
                Assert.That(view.Content.Find("Lane judgement " + lane), Is.Null, "Judgements share the central combo display.");
            Canvas.ForceUpdateCanvases();
            Assert.That(guide.canvasRenderer.GetMesh().vertexCount, Is.GreaterThan(40));
            Assert.That(guide.raycastTarget, Is.False, "The guide cannot consume simultaneous input.");
            string capture = System.Environment.GetEnvironmentVariable("GONGGAM_JUDGEMENT_SCREENSHOT");
            if (!string.IsNullOrEmpty(capture))
            {
                SetSongTime(2.48);
                CaptureCanvas(capture, 1672, 941);
                SetSongTime(2.48);
                CaptureCanvas(System.IO.Path.ChangeExtension(capture, null) + "-portrait.png", 900, 1200);
            }
            SetSongTime(2.48);
            game.MovePointer(7, ReferenceScreenPoint(new Vector2(x - .12f * PerspectiveLaneGeometry.LaneWidth(2, 885), 810)));
            view.RenderNotes(game.Session, game.SongTime, 3);
            Assert.That(guide.InRange, Is.False);
            Assert.That(guide.FeedbackColor.r, Is.GreaterThan(guide.FeedbackColor.g));
            Assert.That(guide.Status, Is.EqualTo("오른쪽으로 →"));
            game.EndPointer(7);
            view.RenderNotes(game.Session, game.SongTime, 3);
            Assert.That(guide.HasTarget, Is.False, "A broken path must not keep showing a valid target.");
        }

        [UnityTest]
        public IEnumerator SimultaneousNativeSideTapsAndCharacterMovementWorkInEitherEventOrder()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                foreach (bool tapFirst in new[] { true, false })
                {
                    UseChart(new ChartNote(2, 2, 1, true), new ChartNote(2, 2.5f, 1, true, .3f),
                        new ChartNote(0, 2.4f), new ChartNote(1, 2.4f), new ChartNote(3, 2.4f), new ChartNote(4, 2.4f));
                    game.StartSong();
                    yield return null;
                    float x = PerspectiveLaneGeometry.CenterX(2, 885);
                    Vector2 grab = ReferenceScreenPoint(new Vector2(x, 810));
                    SetSongTime(2);
                    QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Began, grab);
                    InputSystem.Update();
                    Vector2 moved = ReferenceScreenPoint(new Vector2(x + .24f * PerspectiveLaneGeometry.LaneWidth(2, 885), 810));
                    SetSongTime(2.4);
                    if (!tapFirst) QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Moved, moved);
                    foreach (int lane in new[] { 0, 1, 3, 4 })
                        QueueTouch(touchscreen, lane + 2, UnityEngine.InputSystem.TouchPhase.Began,
                            ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.CenterX(lane, 850), 850)));
                    if (tapFirst) QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Moved, moved);
                    InputSystem.Update();
                    SetSongTime(2.5);
                    QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Moved,
                        ReferenceScreenPoint(new Vector2(x + .3f * PerspectiveLaneGeometry.LaneWidth(2, 885), 810)));
                    InputSystem.Update();
                    Assert.That(game.Session.Count(Judgement.Miss), Is.Zero, "Tap first: " + tapFirst);
                    Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(6));
                    foreach (int id in new[] { 1, 2, 3, 5, 6 })
                        QueueTouch(touchscreen, id, UnityEngine.InputSystem.TouchPhase.Ended, grab);
                    InputSystem.Update();
                }
            }
            finally { InputSystem.RemoveDevice(touchscreen); }
        }

        [UnityTest]
        public IEnumerator HeldCharacterOverlappingSideLaneDoesNotStealSecondFinger()
        {
            UseChart(new ChartNote(2, 2, 1, true), new ChartNote(2, 3, 1, true, .34f), new ChartNote(3, 3));
            game.StartSong();
            yield return null;
            float x = PerspectiveLaneGeometry.CenterX(2, 885);
            SetSongTime(2);
            game.BeginPointer(7, ReferenceScreenPoint(new Vector2(x, 810)));
            SetSongTime(3);
            game.MovePointer(7, ReferenceScreenPoint(new Vector2(x + .34f * PerspectiveLaneGeometry.LaneWidth(2, 885), 810)));
            Vector2 side = ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.BoundaryX(3, 750) + 5, 750));
            var view = (ReferencePlayfieldView)typeof(RhythmGameController).GetField("view", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            Assert.That(view.CanGrabCenterCharacter(side), Is.True, "Reproduce the moved body's overlap.");
            Assert.That(view.LaneAtScreenPoint(side), Is.EqualTo(3));
            game.BeginPointer(8, side);
            Assert.That(game.IsCenterCharacterHeld, Is.True);
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(3));
        }

        [UnityTest]
        public IEnumerator EasySpecialStartsOffCentreAndContinuesAfterOneMissedTurn()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                UseChart(new ChartNote(2, 2, 1, true, -.3f), new ChartNote(2, 3, 1, true, .3f),
                    new ChartNote(2, 4, 1, true, -.3f), new ChartNote(2, 5, 1, true, .3f));
                game.StartSong();
                yield return null;
                float x = PerspectiveLaneGeometry.CenterX(2, 885), width = PerspectiveLaneGeometry.LaneWidth(2, 885);
                Vector2 grab = ReferenceScreenPoint(new Vector2(x, 810));
                SetSongTime(1.5);
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Began, grab);
                InputSystem.Update();
                game.SendMessage("Update");
                var guide = root.GetComponentInChildren<SpecialJudgementGraphic>();
                Assert.That(guide.Status, Is.EqualTo("준비 완료 · 자동 시작"));
                Assert.That(game.Session.JudgedNotes, Is.Zero);
                SetSongTime(2);
                game.SendMessage("Update");
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1), "Start without aligning to the left-hand head.");
                SetSongTime(3.1);
                game.SendMessage("Update");
                Assert.That(guide.Status, Is.EqualTo("오른쪽으로 →"));
                Assert.That(game.Session.Count(Judgement.Miss), Is.Zero);
                string screenshot = System.Environment.GetEnvironmentVariable("GONGGAM_EASY_SPECIAL_SCREENSHOT");
                if (!string.IsNullOrEmpty(screenshot))
                {
                    SetSongTime(3.1);
                    CaptureCanvas(screenshot, 1672, 941);
                    SetSongTime(3.1);
                    CaptureCanvas(System.IO.Path.ChangeExtension(screenshot, null) + "-portrait.png", 900, 1200);
                }
                SetSongTime(3.35);
                game.SendMessage("Update");
                Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1));
                Assert.That(game.Session.IsChainActive(0), Is.True);
                SetSongTime(4);
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Moved,
                    ReferenceScreenPoint(new Vector2(x - .1f * width, 810)));
                InputSystem.Update();
                SetSongTime(5);
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Moved,
                    ReferenceScreenPoint(new Vector2(x + .1f * width, 810)));
                InputSystem.Update();
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(3));
                Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1));
                Assert.That(game.Session.Complete, Is.True);
                Assert.That(game.IsCenterCharacterHeld, Is.True, "No second grab is needed after a missed turn.");
            }
            finally { InputSystem.RemoveDevice(touchscreen); }
        }

        [UnityTest]
        public IEnumerator SpaceCanArmBeforeArrivalButMustBePressedAgainAfterPause()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                UseChart(new ChartNote(2, 2, 1, true, -.3f), new ChartNote(2, 3, 1, true));
                game.StartSong();
                yield return null;
                SetSongTime(1.5);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                InputSystem.Update();
                game.SendMessage("Update");
                Assert.That(game.Session.JudgedNotes, Is.Zero);
                SetSongTime(2);
                game.SendMessage("Update");
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1));
                InputSystem.Update(); // The held key is no longer a fresh press after the pause.
                game.PauseSong();
                game.ResumeSong();
                yield return WaitForResume();
                SetSongTime(2.25);
                game.SendMessage("Update");
                Assert.That(float.IsNaN(game.Session.PointerTarget(-102, game.JudgementTime)), Is.True);
                Assert.That(game.IsCenterInputHeld, Is.False, "A held stale key must not show an armed guide after pause.");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                game.SendMessage("Update");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                InputSystem.Update();
                game.SendMessage("Update");
                Assert.That(float.IsNaN(game.Session.PointerTarget(-102, game.JudgementTime)), Is.False);
            }
            finally { InputSystem.RemoveDevice(keyboard); }
        }

        [UnityTest]
        public IEnumerator MobileCharacterGrabArmsThenTracesWithAnotherFinger()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                UseChart(new ChartNote(2, 2, 1, true), new ChartNote(2, 2.5f, 1, true, .3f),
                    new ChartNote(2, 3, 1, true, -.3f), new ChartNote(4, 2.5f));
                game.StartSong();
                yield return null;
                Canvas.ForceUpdateCanvases();
                Vector2 head = CenterCharacterReferencePoint(.75f, .88f);
                float grabX = head.x;
                SetSongTime(1.5);
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Began, ReferenceScreenPoint(head));
                InputSystem.Update();
                Assert.That(game.IsCenterCharacterHeld, Is.True, "The rendered head must be grabbable at every aspect ratio.");
                Assert.That(game.CenterControlPosition, Is.EqualTo(2), "Grabbing the edge must not make the body jump.");
                Assert.That(game.Session.JudgedNotes, Is.Zero);
                for (int step = 0; step <= 120; step++)
                {
                    double time = 2 + step / 120.0;
                    float position = time <= 2.5 ? 2 + (float)(time - 2) * .6f : 2.3f - (float)(time - 2.5) * 1.2f;
                    SetSongTime(time);
                    float x = grabX + (position - 2) * PerspectiveLaneGeometry.LaneWidth(2, 885);
                    QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Moved,
                        ReferenceScreenPoint(new Vector2(x, 800 + Mathf.Sin(step * .1f) * 160)));
                    InputSystem.Update();
                    Assert.That(game.CenterControlPosition, Is.EqualTo(position).Within(.001));
                    var body = (RectTransform)root.transform.Find("Rhythm Canvas/Safe Area/Content/Animated characters/Character 3");
                    Assert.That((body.anchorMin.x + body.anchorMax.x) * .5f * 1672,
                        Is.EqualTo(PerspectiveLaneGeometry.PathX(position, 885)).Within(.01));
                    if (step == 60)
                    {
                        QueueTouch(touchscreen, 2, UnityEngine.InputSystem.TouchPhase.Began,
                            ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.CenterX(4, 850), 850)));
                        InputSystem.Update();
                    }
                }
                Assert.That(game.Session.Score, Is.EqualTo(1000000));
                Assert.That(game.Session.Count(Judgement.Miss), Is.Zero);
                string screenshot = System.Environment.GetEnvironmentVariable("GONGGAM_MOBILE_DRAG_SCREENSHOT");
                if (!string.IsNullOrEmpty(screenshot))
                {
                    game.PauseSong();
                    root.transform.Find("Rhythm Canvas/Safe Area/Content/Menu overlay").gameObject.SetActive(false);
                    root.transform.Find("Rhythm Canvas/Video-first menu").gameObject.SetActive(false);
                    CaptureCanvas(screenshot, 1672, 941);
                    CaptureCanvas(System.IO.Path.ChangeExtension(screenshot, null) + "-portrait.png", 900, 1200);
                }
            }
            finally { InputSystem.RemoveDevice(touchscreen); }
        }

        [UnityTest]
        public IEnumerator NativeCentrePadDragMovesRenderedCharacterAndGuideTogether()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                UseChart(new ChartNote(2, 2, 1, true), new ChartNote(2, 3, 1, true, .3f),
                    new ChartNote(4, 8));
                game.StartSong();
                yield return null;
                Canvas.ForceUpdateCanvases();
                var content = (RectTransform)root.transform.Find("Rhythm Canvas/Safe Area/Content");
                var body = (RectTransform)content.Find("Animated characters/Character 3");
                var guide = root.GetComponentInChildren<SpecialLaneGuideGraphic>();
                Vector2 initial = RectTransformUtility.WorldToScreenPoint(null, body.TransformPoint(body.rect.center));
                // Start on the visible pad below the body, where the old body-only hit test failed.
                float grabX = PerspectiveLaneGeometry.PathX(2.2f, PerspectiveLaneGeometry.SpecialTouchY);
                Vector2 grab = ReferenceScreenPoint(new Vector2(grabX, PerspectiveLaneGeometry.SpecialTouchY));
                SetSongTime(1.5);
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Began, grab);
                InputSystem.Update();
                Assert.That(game.IsCenterCharacterHeld, Is.True);
                Assert.That(game.CenterControlPosition, Is.EqualTo(2), "An off-centre grab must not teleport the body.");

                SetSongTime(2);
                game.SendMessage("Update");
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1));
                SetSongTime(2.5);
                Vector2 moved = ReferenceScreenPoint(new Vector2(
                    grabX + .15f * PerspectiveLaneGeometry.LaneWidth(2, 885), 800));
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Moved, moved);
                InputSystem.Update();
                game.SendMessage("Update");
                Canvas.ForceUpdateCanvases();
                Vector2 actual = RectTransformUtility.WorldToScreenPoint(null, body.TransformPoint(body.rect.center));
                Assert.That(actual.x - initial.x, Is.EqualTo(moved.x - grab.x).Within(.1f));
                Assert.That(actual.y, Is.EqualTo(initial.y).Within(.1f), "Vertical thumb drift must not lift the body.");
                Assert.That(game.CenterControlPosition, Is.EqualTo(2.15f).Within(.001f));
                Assert.That(guide.CharacterPosition, Is.EqualTo(game.CenterControlPosition).Within(.001f));
                Assert.That(guide.CharacterHeld, Is.True);

                // A second centre contact must not take over or release the captured finger.
                QueueTouch(touchscreen, 2, UnityEngine.InputSystem.TouchPhase.Began, grab);
                InputSystem.Update();
                QueueTouch(touchscreen, 2, UnityEngine.InputSystem.TouchPhase.Ended, grab);
                InputSystem.Update();
                Assert.That(game.IsCenterCharacterHeld, Is.True);
                Assert.That(game.CenterControlPosition, Is.EqualTo(2.15f).Within(.001f));

                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Canceled, moved);
                InputSystem.Update();
                Canvas.ForceUpdateCanvases();
                Assert.That(game.IsCenterCharacterHeld, Is.False);
                Assert.That(game.CenterControlPosition, Is.EqualTo(2));
                Assert.That(guide.CharacterPosition, Is.EqualTo(2));
                Vector2 released = RectTransformUtility.WorldToScreenPoint(null, body.TransformPoint(body.rect.center));
                Assert.That(Vector2.Distance(released, initial), Is.LessThan(.1f));
            }
            finally { InputSystem.RemoveDevice(touchscreen); }
        }

        [UnityTest]
        public IEnumerator MobileStationaryGrabStartsOnArrivalAndCancellationStopsIt()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                UseChart(new ChartNote(2, 2, 1, true), new ChartNote(2, 3, 1, true),
                    new ChartNote(2, 4, 2, true), new ChartNote(2, 5, 2, true));
                game.StartSong();
                yield return null;
                float x = PerspectiveLaneGeometry.CenterX(2, 885);
                SetSongTime(1);
                game.BeginPointer(99, ReferenceScreenPoint(new Vector2(x, 400)));
                Assert.That(game.IsCenterCharacterHeld, Is.False, "The road itself is not the character.");
                Vector2 grab = ReferenceScreenPoint(CenterCharacterReferencePoint(.5f, .88f));
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Began, grab);
                InputSystem.Update();
                Assert.That(game.IsCenterCharacterHeld, Is.True);
                Assert.That(game.Session.JudgedNotes, Is.Zero);
                SetSongTime(2);
                game.SendMessage("Update"); // No movement event; a stationary held finger must still be sampled.
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1));
                SetSongTime(2.1);
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Canceled, grab);
                InputSystem.Update();
                Assert.That(game.IsCenterCharacterHeld, Is.False);
                Assert.That(game.CenterControlPosition, Is.EqualTo(2));
                Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1));
                SetSongTime(4.02);
                game.SendMessage("Update");
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1), "Cancellation must not leave an armed touch.");
                QueueTouch(touchscreen, 2, UnityEngine.InputSystem.TouchPhase.Began, grab);
                InputSystem.Update();
                Assert.That(game.IsCenterCharacterHeld, Is.True);
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(2));
            }
            finally { InputSystem.RemoveDevice(touchscreen); }
        }

        [UnityTest]
        public IEnumerator MobileCharacterOwnershipReleasePauseAndRestartAreExplicit()
        {
            UseChart(new ChartNote(2, 2, 1, true), new ChartNote(2, 3, 1, true, .3f), new ChartNote(4, 2.2f));
            game.StartSong();
            yield return null;
            float x = PerspectiveLaneGeometry.CenterX(2, 885);
            Vector2 grab = ReferenceScreenPoint(new Vector2(x, 810));
            SetSongTime(2);
            game.BeginPointer(71, grab);
            SetSongTime(2.2);
            game.MovePointer(71, ReferenceScreenPoint(new Vector2(x + .06f * PerspectiveLaneGeometry.LaneWidth(2, 885), 810)));
            float owned = game.CenterControlPosition;
            game.BeginPointer(72, grab);
            game.MovePointer(72, ReferenceScreenPoint(new Vector2(x - 500, 810)));
            game.EndPointer(72);
            Assert.That(game.IsCenterCharacterHeld, Is.True);
            Assert.That(game.CenterControlPosition, Is.EqualTo(owned));
            game.PauseSong();
            Assert.That(game.IsCenterCharacterHeld, Is.False);
            game.MovePointer(71, ReferenceScreenPoint(new Vector2(x + 500, 810)));
            Assert.That(game.CenterControlPosition, Is.EqualTo(owned));
            game.ResumeSong();
            yield return WaitForResume();
            game.MovePointer(71, grab);
            Assert.That(game.IsCenterCharacterHeld, Is.False, "A stale contact cannot grab after resume.");
            game.BeginPointer(73, ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.PathX(owned, 885), 810)));
            Assert.That(game.IsCenterCharacterHeld, Is.True);
            game.EndPointer(73);
            Assert.That(game.Session.Count(Judgement.Miss), Is.GreaterThanOrEqualTo(1));
            Assert.That(game.CenterControlPosition, Is.EqualTo(2));
            game.StartSong();
            SetSongTime(1);
            game.BeginPointer(74, grab);
            game.MovePointer(74, ReferenceScreenPoint(new Vector2(x + 1000, 300)));
            Assert.That(game.CenterControlPosition, Is.EqualTo(2.34f), "Dragging clamps to the special lane.");
            game.StartSong();
            Assert.That(game.IsCenterCharacterHeld, Is.False);
            Assert.That(game.CenterControlPosition, Is.EqualTo(2));
            Assert.That(game.Session.JudgedNotes, Is.Zero);
        }

        [UnityTest]
        public IEnumerator SpaceDoesNotAutomaticallyFollowSpecialTurns()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                UseChart(new ChartNote(2, 2, 1, true), new ChartNote(2, 2.5f, 1, true, .3f), new ChartNote(2, 3, 1, true));
                game.StartSong();
                SetSongTime(2);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                yield return null;
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1));
                SetSongTime(2.5 + RhythmSession.SpecialRecoveryWindow + .02);
                yield return null;
                Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1), "The missed turn must not end the next segment.");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.RightArrow));
                yield return new WaitForSecondsRealtime(.08f);
                Assert.That(game.CenterKeyboardPosition, Is.GreaterThan(2.03f));
                game.StartSong();
                Assert.That(game.CenterKeyboardPosition, Is.EqualTo(2));
            }
            finally { InputSystem.RemoveDevice(keyboard); }
        }

        [UnityTest]
        public IEnumerator LateTapHoldAndFlickHeadsStayVisibleUntilHitOrMiss()
        {
            var view = (ReferencePlayfieldView)typeof(RhythmGameController)
                .GetField("view", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game);
            foreach (float approach in new[] { .5f, 1.8f, 4f })
            {
                UseChart(new ChartNote(0, 2), new ChartNote(1, 2, 1),
                    new ChartNote(3, 2, gesture: NoteGesture.FlickLeft), new ChartNote(4, 2),
                    new ChartNote(1, 3, 1));
                game.StartSong();
                yield return null;
                var heads = new RhythmNoteGraphic[4];
                for (int i = 0; i < heads.Length; i++)
                    heads[i] = view.Content.Find("Notes/Note " + i).GetComponent<RhythmNoteGraphic>();
                foreach (double error in new[] { .08, RhythmSession.GreatWindow, RhythmSession.GoodWindow })
                {
                    double time = 2 + error;
                    game.Session.Advance(time);
                    view.RenderNotes(game.Session, time, approach);
                    foreach (var head in heads)
                    {
                        Assert.That(head.gameObject.activeSelf, Is.True,
                            "An unresolved head must remain visible through the inclusive late window.");
                        Vector2 center = PerspectiveLaneGeometry.NormalizedToReference(
                            (head.rectTransform.anchorMin + head.rectTransform.anchorMax) * .5f);
                        Assert.That(center.y, Is.EqualTo(PerspectiveLaneGeometry.JudgementY).Within(.01));
                        Assert.That(center.x, Is.EqualTo(PerspectiveLaneGeometry.CenterX(head.Lane,
                            PerspectiveLaneGeometry.JudgementY)).Within(.01));
                    }
                }
                double deadline = 2 + RhythmSession.GoodWindow;
                Assert.That(game.Session.Press(7, 0, deadline).Judgement, Is.EqualTo(Judgement.Good));
                Assert.That(game.Session.Press(8, 1, deadline).Judgement, Is.EqualTo(Judgement.Good));
                game.Session.Press(9, 3, deadline);
                Assert.That(game.Session.Flick(9, -1, deadline).Judgement, Is.EqualTo(Judgement.Good));
                view.RenderNotes(game.Session, deadline, approach);
                for (int i = 0; i < 3; i++) Assert.That(heads[i].gameObject.activeSelf, Is.False);
                Assert.That(heads[3].gameObject.activeSelf, Is.True);
                game.Session.Advance(deadline + .01);
                view.RenderNotes(game.Session, deadline + .01, approach);
                Assert.That(heads[3].gameObject.activeSelf, Is.False, "An expired note must disappear after Miss.");
                Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1));
            }
        }

        [UnityTest]
        public IEnumerator CaptureSpecialLaneLayout()
        {
            UseChart(new ChartNote(2, 3, 1, true), new ChartNote(2, 3.5f, 1, true, .3f),
                new ChartNote(2, 3.7f, 1, true, .3f), new ChartNote(2, 4.2f, 1, true, -.3f),
                new ChartNote(2, 4.5f, 1, true), new ChartNote(0, 3.15f), new ChartNote(1, 3.4f),
                new ChartNote(3, 3.15f), new ChartNote(4, 3.4f));
            game.StartSong();
            SetSongTime(2.85);
            yield return null;
            game.PauseSong();
            root.transform.Find("Rhythm Canvas/Safe Area/Content/Menu overlay").gameObject.SetActive(false);
            root.transform.Find("Rhythm Canvas/Video-first menu").gameObject.SetActive(false);
            yield return null;
            var ribbon = root.GetComponentInChildren<LongNoteRibbonGraphic>();
            Assert.That(ribbon.canvasRenderer.GetMesh().vertexCount, Is.GreaterThan(100));
            var heads = root.GetComponentsInChildren<RhythmNoteGraphic>(true);
            Assert.That(System.Array.Exists(heads, n => n.Special), Is.True);
            foreach (var head in heads)
            {
                Assert.That(head.GetComponent<CanvasRenderer>(), Is.Not.Null, "Every rebuilt note must render.");
                int index = int.Parse(head.name.Substring(5));
                Assert.That(head.Lane, Is.EqualTo(game.Session.GetNote(index).lane));
                Assert.That(head.Special, Is.EqualTo(game.Session.GetNote(index).special));
            }
            Assert.That(root.GetComponentInChildren<SpecialLaneGuideGraphic>().GetComponent<CanvasRenderer>(), Is.Not.Null);
            string path = System.Environment.GetEnvironmentVariable("GONGGAM_SPECIAL_SCREENSHOT");
            if (!string.IsNullOrEmpty(path))
            {
                CaptureCanvas(path, 1672, 941);
                CaptureCanvas(System.IO.Path.ChangeExtension(path, null) + "-portrait.png", 900, 1200);
            }
        }

        [UnityTest]
        public IEnumerator SideHoldNeedsNoShakingWhileOtherFingerTaps()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                UseChart(new ChartNote(1, 2, 1), new ChartNote(4, 2.4f),
                    new ChartNote(1, 2.8f, 1));
                game.StartSong();
                yield return null;
                Canvas.ForceUpdateCanvases();
                SetSongTime(2);
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Began,
                    ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.PathX(1, 850), 850)));
                InputSystem.Update();
                for (int step = 1; step <= 96; step++)
                {
                    double time = 2 + step / 120.0;
                    const float position = 1;
                    SetSongTime(time);
                    QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Moved,
                        ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.PathX(position, 850), 850)));
                    if (step == 48) QueueTouch(touchscreen, 2, UnityEngine.InputSystem.TouchPhase.Began,
                        ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.PathX(4, 850), 850)));
                    InputSystem.Update();
                    game.Session.Advance(game.JudgementTime);
                }
                Assert.That(game.Session.Score, Is.EqualTo(1000000));
                Assert.That(game.IsCenterCharacterHeld, Is.False);
                Assert.That(game.CenterControlPosition, Is.EqualTo(2));
            }
            finally { InputSystem.RemoveDevice(touchscreen); }
        }

        [UnityTest]
        public IEnumerator SideFlickRequiresNativeSwipeAndKeyboardArrow()
        {
            var touchscreen = InputSystem.AddDevice<Touchscreen>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                UseChart(new ChartNote(0, 2, 0, false, 0, NoteGesture.FlickRight),
                    new ChartNote(3, 3, 0, false, 0, NoteGesture.FlickLeft),
                    new ChartNote(4, 4, 0, false, 0, NoteGesture.FlickLeft));
                game.StartSong();
                yield return null;
                Canvas.ForceUpdateCanvases();
                SetSongTime(1.94);
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Began,
                    ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.PathX(0, 850), 850)));
                InputSystem.Update();
                Assert.That(game.Session.JudgedNotes, Is.Zero);
                SetSongTime(2);
                QueueTouch(touchscreen, 1, UnityEngine.InputSystem.TouchPhase.Moved,
                    ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.PathX(.25f, 850), 850)));
                InputSystem.Update();
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1));
                SetSongTime(2.94);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.J));
                yield return null;
                Assert.That(game.Session.JudgedNotes, Is.EqualTo(1));
                SetSongTime(3);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.J, Key.LeftArrow));
                yield return null;
                Assert.That(game.Session.Count(Judgement.Miss), Is.Zero);
                Assert.That(game.Session.JudgedNotes, Is.EqualTo(2));
                Assert.That(game.IsCenterCharacterHeld, Is.False);
                Assert.That(game.CenterControlPosition, Is.EqualTo(2), "Side gestures must not steer the centre character.");
                SetSongTime(3.94);
                QueueTouch(touchscreen, 3, UnityEngine.InputSystem.TouchPhase.Began,
                    ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.PathX(4, 850), 850)));
                InputSystem.Update();
                SetSongTime(4);
                QueueTouch(touchscreen, 3, UnityEngine.InputSystem.TouchPhase.Canceled,
                    ReferenceScreenPoint(new Vector2(PerspectiveLaneGeometry.PathX(3.75f, 850), 850)));
                InputSystem.Update();
                game.Session.Advance(4.2);
                Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1), "Canceled movement cannot score a flick.");
            }
            finally { InputSystem.RemoveDevice(touchscreen); InputSystem.RemoveDevice(keyboard); }
        }

        [UnityTest]
        public IEnumerator KeyboardSideHoldCompletesWithoutArrowKeys()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                UseChart(new ChartNote(1, 2, 1),
                    new ChartNote(1, 3.2f, 1));
                game.StartSong();
                yield return null;
                SetSongTime(1.97);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.F));
                yield return null;
                // Let the DSP clock advance naturally. Repeatedly seeking it
                // backwards after real-time waits makes this test frame-rate dependent.
                double deadline = Time.realtimeSinceStartupAsDouble + 5;
                while (game.JudgementTime < 3.25 && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    yield return new WaitForSecondsRealtime(.12f);
                }
                Assert.That(game.Session.Count(Judgement.Miss), Is.Zero);
                Assert.That(game.Session.Complete, Is.True);
                Assert.That(game.CenterControlPosition, Is.EqualTo(2));
            }
            finally { InputSystem.RemoveDevice(keyboard); }
        }

        [UnityTest]
        public IEnumerator VerticalFingerMovementCannotScoreASideFlick()
        {
            UseChart(new ChartNote(0, 2, 0, false, 0, NoteGesture.FlickRight));
            game.StartSong();
            yield return null;
            Canvas.ForceUpdateCanvases();
            float x = PerspectiveLaneGeometry.CenterX(0, 750);
            SetSongTime(1.94);
            game.BeginPointer(7, ReferenceScreenPoint(new Vector2(x, 750)));
            SetSongTime(2);
            game.MovePointer(7, ReferenceScreenPoint(new Vector2(x, 930)));
            game.Session.Advance(2.2);
            Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator CaptureSideGestureNotes()
        {
            UseChart(new ChartNote(0, 2, 1),
                new ChartNote(3, 2.2f, 0, false, 0, NoteGesture.FlickRight),
                new ChartNote(4, 2.6f, 0, false, 0, NoteGesture.FlickLeft),
                new ChartNote(0, 3, 1),
                new ChartNote(2, 3.2f, 2, true), new ChartNote(2, 4.2f, 2, true, .3f));
            game.StartSong();
            yield return null;
            SetSongTime(1.7);
            game.PauseSong();
            var view = (ReferencePlayfieldView)typeof(RhythmGameController).GetField("view", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game);
            var menus = (VideoFirstMenuView)typeof(RhythmGameController).GetField("menus", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game);
            menus.Hide();
            view.HideMenu();
            string directory = System.Environment.GetEnvironmentVariable("GONGGAM_GESTURE_CAPTURE");
            if (!string.IsNullOrEmpty(directory))
            {
                System.IO.Directory.CreateDirectory(directory);
                CaptureCanvas(System.IO.Path.Combine(directory, "side-gestures.png"), 1672, 941);
                CaptureCanvas(System.IO.Path.Combine(directory, "side-gestures-portrait.png"), 900, 1200);
            }
            Assert.That(game.Session.GetNote(0).lane, Is.EqualTo(0));
            Assert.That(game.Session.HasGestureNotes, Is.True);
        }

        [UnityTest]
        public IEnumerator MobileFlickKeepsItsFingerAfterLeavingTheBottomTouchRegion()
        {
            var screen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                UseChart(new ChartNote(3, 2, 0, false, 0, NoteGesture.FlickRight));
                game.StartSong();
                yield return null;
                Canvas.ForceUpdateCanvases();
                float x = PerspectiveLaneGeometry.CenterX(3, 760);
                float width = PerspectiveLaneGeometry.LaneWidth(3, 760);
                SetSongTime(1.94);
                QueueTouch(screen, 1, UnityEngine.InputSystem.TouchPhase.Began, ReferenceScreenPoint(new Vector2(x, 760)));
                InputSystem.Update();
                SetSongTime(2);
                QueueTouch(screen, 1, UnityEngine.InputSystem.TouchPhase.Ended,
                    ReferenceScreenPoint(new Vector2(x + width * .8f, 700)));
                InputSystem.Update();
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1));
                Assert.That(game.IsCenterCharacterHeld, Is.False);
            }
            finally { InputSystem.RemoveDevice(screen); }
        }

        [UnityTest]
        public IEnumerator MobileFlickAfterSlowPreparationKeepsRecentMovementInEverySideLane()
        {
            var screen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                UseChart(new ChartNote(0, 2, gesture: NoteGesture.FlickLeft),
                    new ChartNote(1, 3, gesture: NoteGesture.FlickRight),
                    new ChartNote(3, 4, gesture: NoteGesture.FlickLeft),
                    new ChartNote(4, 5, gesture: NoteGesture.FlickRight));
                game.StartSong();
                yield return null;
                Canvas.ForceUpdateCanvases();
                int[] lanes = { 0, 1, 3, 4 };
                for (int i = 0; i < lanes.Length; i++)
                {
                    float x = PerspectiveLaneGeometry.CenterX(lanes[i], 850);
                    float width = PerspectiveLaneGeometry.LaneWidth(lanes[i], 850);
                    int direction = i % 2 == 0 ? -1 : 1;
                    double beat = 2 + i;
                    SetSongTime(beat - .2);
                    QueueTouch(screen, i + 1, UnityEngine.InputSystem.TouchPhase.Began,
                        ReferenceScreenPoint(new Vector2(x, 850)));
                    InputSystem.Update();
                    double[] times = { beat - .1, beat - .05, beat };
                    float[] distances = { .02f, .10f, .21f };
                    for (int step = 0; step < times.Length; step++)
                    {
                        SetSongTime(times[step]);
                        QueueTouch(screen, i + 1, step == 2 ? UnityEngine.InputSystem.TouchPhase.Ended : UnityEngine.InputSystem.TouchPhase.Moved,
                            ReferenceScreenPoint(new Vector2(x + direction * width * distances[step], 850)));
                        InputSystem.Update();
                    }
                    Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(i + 1));
                }
                Assert.That(game.Session.Score, Is.EqualTo(1000000));
            }
            finally { InputSystem.RemoveDevice(screen); }
        }

        [UnityTest]
        public IEnumerator MobileFlickCanStartOnTheVisibleJudgementLine()
        {
            var screen = InputSystem.AddDevice<Touchscreen>();
            try
            {
                UseChart(new ChartNote(3, 3, 0, false, 0, NoteGesture.FlickRight));
                game.StartSong();
                yield return null;
                Canvas.ForceUpdateCanvases();
                const float y = PerspectiveLaneGeometry.JudgementY;
                float x = PerspectiveLaneGeometry.CenterX(3, y);
                float width = PerspectiveLaneGeometry.LaneWidth(3, y);
                SetSongTime(2.94);
                QueueTouch(screen, 2, UnityEngine.InputSystem.TouchPhase.Began, ReferenceScreenPoint(new Vector2(x, y)));
                InputSystem.Update();
                SetSongTime(3);
                QueueTouch(screen, 2, UnityEngine.InputSystem.TouchPhase.Ended,
                    ReferenceScreenPoint(new Vector2(x + width * .9f, y - 80)));
                InputSystem.Update();
                Assert.That(game.Session.Score, Is.EqualTo(1000000));
                Assert.That(game.CenterControlPosition, Is.EqualTo(2));
            }
            finally { InputSystem.RemoveDevice(screen); }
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
            if (game.Session != null)
                typeof(RhythmGameController).GetMethod("RenderNotes", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(game, new object[] { game.SongTime });
            foreach (var text in canvas.GetComponentsInChildren<Text>()) text.SetAllDirty();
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
