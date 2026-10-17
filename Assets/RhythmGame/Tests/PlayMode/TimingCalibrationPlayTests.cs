using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Gonggam.Rhythm.Tests
{
    public sealed class TimingCalibrationPlayTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject root;
        private RhythmGameController game;
        private bool hadOffset;
        private float savedOffset;
        private bool hadAudioOffset;
        private float savedAudioOffset;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            hadOffset = PlayerPrefs.HasKey(RhythmGameController.InputOffsetPreferenceKey);
            savedOffset = PlayerPrefs.GetFloat(RhythmGameController.InputOffsetPreferenceKey);
            PlayerPrefs.DeleteKey(RhythmGameController.InputOffsetPreferenceKey);
            hadAudioOffset = PlayerPrefs.HasKey(RhythmGameController.AudioOffsetPreferenceKey);
            savedAudioOffset = PlayerPrefs.GetFloat(RhythmGameController.AudioOffsetPreferenceKey);
            PlayerPrefs.DeleteKey(RhythmGameController.AudioOffsetPreferenceKey);
            root = new GameObject("Timing calibration tests");
            game = root.AddComponent<RhythmGameController>();
            typeof(RhythmGameController).GetField("sceneTransitionSeconds", Private).SetValue(game, 0f);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(root);
            if (hadOffset) PlayerPrefs.SetFloat(RhythmGameController.InputOffsetPreferenceKey, savedOffset);
            else PlayerPrefs.DeleteKey(RhythmGameController.InputOffsetPreferenceKey);
            if (hadAudioOffset) PlayerPrefs.SetFloat(RhythmGameController.AudioOffsetPreferenceKey, savedAudioOffset);
            else PlayerPrefs.DeleteKey(RhythmGameController.AudioOffsetPreferenceKey);
            PlayerPrefs.Save();
            yield return null;
        }

        private void SetTime(double time) => typeof(RhythmGameController).GetField("startDsp", Private)
            .SetValue(game, AudioSettings.dspTime - time - (game.IsTutorial ? 0 : game.AudioOffsetMs / 1000.0));

        private void UseChart(params ChartNote[] notes)
        {
            typeof(RhythmGameController).GetField("chart", Private).SetValue(game, notes);
            var view = (ReferencePlayfieldView)typeof(RhythmGameController).GetField("view", Private).GetValue(game);
            view.CreateNotes(notes);
        }

        [UnityTest]
        public IEnumerator SettingsSaveResetAndReloadOffset()
        {
            game.ShowSettings();
            Assert.That(root.GetComponentInChildren<TimingCalibrationView>(), Is.Null,
                "Settings should only contain a link to the separate calibration screen.");
            var open = System.Array.Find(root.GetComponentsInChildren<Button>(), button => button.name == "Timing calibration");
            Assert.That(open, Is.Not.Null);
            open.onClick.Invoke();
            yield return null;
            Assert.That(game.State, Is.EqualTo(PlayState.Calibration));
            var timing = root.GetComponentInChildren<TimingCalibrationView>();
            Assert.That(timing, Is.Not.Null);
            timing.transform.Find("Controls viewport/Controls content/Offset slider").GetComponent<Slider>().value = 80;
            Assert.That(game.InputOffsetMs, Is.EqualTo(80));
            Assert.That(PlayerPrefs.GetFloat(RhythmGameController.InputOffsetPreferenceKey), Is.EqualTo(80));
            var second = new GameObject("Reload offset");
            try { Assert.That(second.AddComponent<RhythmGameController>().InputOffsetMs, Is.EqualTo(80)); }
            finally { Object.Destroy(second); }
            timing.transform.Find("Controls viewport/Controls content/Offset reset").GetComponent<Button>().onClick.Invoke();
            Assert.That(game.InputOffsetMs, Is.Zero);
            game.CloseTimingCalibration();
            Assert.That(game.State, Is.EqualTo(PlayState.Settings));
            game.CloseSettings();
            yield return null;
            Assert.That(game.State, Is.EqualTo(PlayState.Title));
        }

        [UnityTest]
        public IEnumerator AudioTabSavesAndResetsOnlyAudioOffset()
        {
            game.SetInputOffsetMs(80);
            game.ShowSettings();
            game.ShowTimingCalibration();
            yield return null;
            var timing = root.GetComponentInChildren<TimingCalibrationView>();
            timing.transform.Find("Controls viewport/Controls content/Audio offset tab").GetComponent<Button>().onClick.Invoke();
            timing.transform.Find("Controls viewport/Controls content/Offset slider").GetComponent<Slider>().value = 200;
            Assert.That(game.AudioOffsetMs, Is.EqualTo(200));
            Assert.That(game.InputOffsetMs, Is.EqualTo(80));
            Assert.That(timing.Previewing, Is.True);
            Assert.That(timing.transform.Find("Controls viewport/Controls content/Calibration start").GetComponent<Button>().interactable, Is.False);
            timing.StartCalibration();
            Assert.That(timing.Running, Is.False, "Audio adjustment must not overwrite input calibration through auto measurement.");
            var second = new GameObject("Reload both offsets");
            try
            {
                var reloaded = second.AddComponent<RhythmGameController>();
                Assert.That(reloaded.AudioOffsetMs, Is.EqualTo(200));
                Assert.That(reloaded.InputOffsetMs, Is.EqualTo(80));
            }
            finally { Object.Destroy(second); }
            timing.transform.Find("Controls viewport/Controls content/Offset reset").GetComponent<Button>().onClick.Invoke();
            Assert.That(game.AudioOffsetMs, Is.Zero);
            Assert.That(game.InputOffsetMs, Is.EqualTo(80));
            timing.transform.Find("Controls viewport/Controls content/Input offset tab").GetComponent<Button>().onClick.Invoke();
            Assert.That(timing.transform.Find("Controls viewport/Controls content/Offset slider").GetComponent<Slider>().value, Is.EqualTo(80));
            Assert.That(timing.transform.Find("Controls viewport/Controls content/Calibration start").GetComponent<Button>().interactable, Is.True);
        }

        [UnityTest]
        public IEnumerator AudioOffsetShiftsGameplayRelativeToMusicAndProtectsDelayedTail()
        {
            var started = typeof(RhythmGameController).GetMethod("MusicHasStarted", Private);
            var musicStart = typeof(RhythmGameController).GetProperty("MusicStartDsp", Private);
            var musicEnd = typeof(RhythmGameController).GetProperty("MusicEndTime", Private);
            float positiveOffsetNoteY = 0;
            foreach (float offset in new[] { 300f, -300f })
            {
                game.ReturnToSelection();
                game.SetAudioOffsetMs(offset);
                game.SetInputOffsetMs(80);
                UseChart(new ChartNote(0, 2));
                // Exercise the song scheduler directly, independent of the first-play tutorial preference.
                typeof(RhythmGameController).GetMethod("BeginPlayback", Private).Invoke(game, null);
                yield return null;
                double transportStart = (double)musicStart.GetValue(game);
                var songAtDsp = typeof(RhythmGameController).GetMethod("SongTimeAtDsp", Private);
                Assert.That((double)songAtDsp.Invoke(game, new object[] { transportStart + 2.08 }),
                    Is.EqualTo(2.08 - offset / 1000.0).Within(.00001),
                    "With input calibration fixed, the same music position must produce a different chart time.");
                Assert.That((bool)started.Invoke(game, new object[] { -.1 }), Is.EqualTo(offset > 0),
                    "During countdown, positive audio offset can already be playing.");
                Assert.That((bool)started.Invoke(game, new object[] { .1 }), Is.EqualTo(offset > 0),
                    "After chart time zero, negative audio offset can still be waiting to start.");
                // Hold the music position and input offset fixed, then inspect the actual playfield.
                typeof(RhythmGameController).GetField("startDsp", Private).SetValue(game, AudioSettings.dspTime - 1.68);
                Assert.That(game.JudgementTime, Is.EqualTo(1.6 - offset / 1000.0).Within(.05));
                game.SendMessage("RenderNotes", game.SongTime);
                var note = root.GetComponentInChildren<RhythmNoteGraphic>();
                Assert.That(note, Is.Not.Null);
                float noteY = (1 - (note.rectTransform.anchorMin.y + note.rectTransform.anchorMax.y) * .5f) * 941;
                if (offset > 0) positiveOffsetNoteY = noteY;
                else Assert.That(noteY, Is.GreaterThan(positiveOffsetNoteY + 10),
                    "Changing only audio calibration must visibly change note position at the same music position.");
                SetTime(2.08);
                Assert.That(game.JudgementTime, Is.EqualTo(2).Within(.05), "Apply input calibration once after audio calibration.");
                game.PressLane(0);
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1));
                var music = (AudioSource)typeof(RhythmGameController).GetField("source", Private).GetValue(game);
                Assert.That((double)musicEnd.GetValue(game), Is.GreaterThanOrEqualTo(music.clip.length - offset / 1000.0));
                game.SetAudioOffsetMs(0);
                Assert.That(game.AudioOffsetMs, Is.EqualTo(offset));
                game.PauseSong();
                game.SetAudioOffsetMs(0);
                Assert.That(game.AudioOffsetMs, Is.EqualTo(offset), "Pause must preserve the scheduled offset too.");
            }
        }

        [UnityTest]
        public IEnumerator AudioOffsetFromSettingsReachesActualPlaybackAndResumeWithFixedInputOffset()
        {
            const string seenKey = "Gonggam.Onboarding.Pads.v1.Seen";
            bool hadSeen = PlayerPrefs.HasKey(seenKey);
            int savedSeen = PlayerPrefs.GetInt(seenKey);
            AudioClip clip = null;
            try
            {
                PlayerPrefs.SetInt(seenKey, 1);
                if (Object.FindFirstObjectByType<AudioListener>() == null) root.AddComponent<AudioListener>();
                clip = AudioClip.Create("Audio offset integration", 44100 * 8, 1, 44100, false);
                var music = (AudioSource)typeof(RhythmGameController).GetField("source", Private).GetValue(game);
                foreach (float offset in new[] { 0f, 300f, -300f })
                {
                    game.ReturnToSelection();
                    game.SetInputOffsetMs(80);
                    game.ShowSettings();
                    game.ShowTimingCalibration();
                    yield return null;
                    var timing = root.GetComponentInChildren<TimingCalibrationView>();
                    timing.transform.Find("Controls viewport/Controls content/Audio offset tab").GetComponent<Button>().onClick.Invoke();
                    timing.transform.Find("Controls viewport/Controls content/Offset slider").GetComponent<Slider>().value = offset;
                    game.CloseTimingCalibration();
                    game.CloseSettings();
                    game.CloseSettings(); // Also leave the restored settings navigation, if present.
                    Assert.That(game.State, Is.EqualTo(PlayState.Ready));
                    Assert.That(game.AudioOffsetMs, Is.EqualTo(offset));
                    Assert.That(game.InputOffsetMs, Is.EqualTo(80));
                    music.clip = clip;
                    UseChart(new ChartNote(0, 2));
                    game.StartSong();
                    double deadline = Time.realtimeSinceStartupAsDouble + 10;
                    while ((game.State != PlayState.Playing || music.timeSamples < 4410) &&
                        Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                    Assert.That(game.State, Is.EqualTo(PlayState.Playing));
                    Assert.That(music.timeSamples, Is.GreaterThanOrEqualTo(4410), "Observe playback, not just a scheduled timestamp.");

                    for (int phase = 0; phase < 2; phase++)
                    {
                        double end = AudioSettings.dspTime + .3;
                        int observations = 0;
                        while (AudioSettings.dspTime < end && Time.realtimeSinceStartupAsDouble < deadline)
                        {
                            double musicTime = (double)music.timeSamples / clip.frequency;
                            Assert.That(musicTime - game.SongTime, Is.EqualTo(offset / 1000.0).Within(.05));
                            Assert.That(musicTime - game.JudgementTime, Is.EqualTo((offset + 80) / 1000.0).Within(.05));
                            // Buffered touches must use the same calibrated clock as rendering and direct taps.
                            typeof(RhythmGameController).GetMethod("CaptureInputClock", Private).Invoke(game, null);
                            double touchTime = (double)typeof(RhythmGameController).GetField("inputClockSongTime", Private).GetValue(game);
                            Assert.That(touchTime, Is.EqualTo(game.JudgementTime).Within(.01));
                            observations++;
                            yield return null;
                        }
                        Assert.That(observations, Is.GreaterThan(0));
                        if (phase != 0) continue;
                        game.PauseSong();
                        double paused = game.SongTime;
                        yield return null;
                        Assert.That(game.SongTime, Is.EqualTo(paused));
                        game.ResumeSong();
                        while (game.State == PlayState.Paused && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                        Assert.That(game.State, Is.EqualTo(PlayState.Playing));
                    }
                }
            }
            finally
            {
                game.PauseSong();
                if (clip != null) Object.Destroy(clip);
                if (hadSeen) PlayerPrefs.SetInt(seenKey, savedSeen);
                else PlayerPrefs.DeleteKey(seenKey);
                PlayerPrefs.Save();
            }
        }

        [UnityTest]
        public IEnumerator FallingNotesUseSavedOffsetInPreviewAndRawBeatsWhileMeasuring()
        {
            game.ShowSettings();
            game.ShowTimingCalibration();
            yield return null;
            var timing = root.GetComponentInChildren<TimingCalibrationView>();
            Assert.That(timing.Previewing, Is.True, "Opening calibration should start the metronome preview.");
            var render = typeof(TimingCalibrationView).GetMethod("RenderBeat", Private);
            var firstNote = (RectTransform)timing.transform.Find("Metronome artwork/Falling note lane/Beat note 0");
            double origin = (double)typeof(TimingCalibrationView).GetField("previewStart", Private).GetValue(timing);
            foreach (float offset in new[] { 120f, -100f })
            {
                timing.transform.Find("Controls viewport/Controls content/Offset slider").GetComponent<Slider>().value = offset;
                Assert.That(timing.Previewing, Is.True, "Manual adjustment must keep the metronome running.");
                Assert.That((double)typeof(TimingCalibrationView).GetField("previewStart", Private).GetValue(timing), Is.EqualTo(origin));
                render.Invoke(timing, new object[] { origin + offset / 1000.0 - .6 });
                float before = firstNote.anchoredPosition.y;
                render.Invoke(timing, new object[] { origin + offset / 1000.0 });
                Assert.That(firstNote.gameObject.activeSelf, Is.True);
                Assert.That(firstNote.anchoredPosition.y, Is.LessThan(before), "Notes must fall toward the judgement line.");
                Assert.That(156 - firstNote.anchoredPosition.y + firstNote.rect.height * .5f, Is.EqualTo(600).Within(.01));
            }
            timing.StartCalibration();
            var measurement = (TimingCalibration)typeof(TimingCalibrationView).GetField("measurement", Private).GetValue(timing);
            render.Invoke(timing, new object[] { measurement.StartDsp });
            Assert.That(156 - firstNote.anchoredPosition.y + firstNote.rect.height * .5f, Is.EqualTo(600).Within(.01),
                "Raw measurement must not incorporate the previously saved offset.");
            timing.StartPreview();
            timing.SendMessage("OnApplicationFocus", false);
            Assert.That(timing.Previewing, Is.False);
            Assert.That(timing.GetComponent<AudioSource>().isPlaying, Is.False);
            Assert.That(firstNote.gameObject.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator OffsetAlignsTapFlickHoldAndDisplayedJudgementPosition()
        {
            foreach (float offset in new[] { 120f, -100f })
            {
                game.ReturnToSelection();
                game.SetInputOffsetMs(offset);
                UseChart(new ChartNote(0, 2), new ChartNote(1, 3, gesture: NoteGesture.FlickRight),
                    new ChartNote(4, 4, 1), new ChartNote(4, 5, 1));
                game.StartSong();
                yield return null;
                SetTime(2 + offset / 1000.0);
                game.SendMessage("RenderNotes", game.SongTime);
                var note = root.GetComponentsInChildren<RhythmNoteGraphic>(true)[0];
                float referenceCenterY = (1 - (note.rectTransform.anchorMin.y + note.rectTransform.anchorMax.y) * .5f) * 941;
                Assert.That(referenceCenterY, Is.EqualTo(PerspectiveLaneGeometry.JudgementY).Within(2));
                game.PressLane(0);
                Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1));
                SetTime(2.94 + offset / 1000.0);
                game.Session.Press(10, 1, game.JudgementTime);
                SetTime(3 + offset / 1000.0);
                game.Session.Move(10, 1.22f, game.JudgementTime);
                SetTime(4 + offset / 1000.0);
                game.PressLane(4);
                SetTime(5 + offset / 1000.0);
                game.Session.Move(-104, 4, game.JudgementTime);
                game.Session.Advance(game.JudgementTime);
                Assert.That(game.Session.Score, Is.EqualTo(1000000));
                game.SetInputOffsetMs(0);
                Assert.That(game.InputOffsetMs, Is.EqualTo(offset), "An active song's clock must not jump.");
            }
        }

        [UnityTest]
        public IEnumerator CalibrationUsesPointerDownAndCancelsAudioOnFocusLossAndExit()
        {
            game.ShowSettings();
            game.ShowTimingCalibration();
            yield return null;
            var timing = root.GetComponentInChildren<TimingCalibrationView>();
            timing.StartCalibration();
            Assert.That(timing.Running, Is.True);
            var measurement = new TimingCalibration(AudioSettings.dspTime - 4 * TimingCalibration.BeatSeconds - .08);
            typeof(TimingCalibrationView).GetField("measurement", Private).SetValue(timing, measurement);
            var tap = timing.transform.Find("Calibration tap").gameObject;
            ExecuteEvents.Execute(tap, new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerDownHandler);
            Assert.That(timing.SampleCount, Is.EqualTo(1), "Record press, without waiting for finger release.");
            timing.SendMessage("OnApplicationFocus", false);
            Assert.That(timing.Running, Is.False);
            Assert.That(timing.GetComponent<AudioSource>().isPlaying, Is.False);
            Assert.That(game.InputOffsetMs, Is.Zero, "Canceled measurements must never be saved.");
            timing.StartCalibration();
            game.CloseTimingCalibration();
            game.CloseSettings();
            Assert.That(timing.Running, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RecommendationRequiresApplyAndReplacesThePreviousOffset()
        {
            game.SetInputOffsetMs(-40);
            game.SetAudioOffsetMs(200);
            game.ShowSettings();
            game.ShowTimingCalibration();
            yield return null;
            var timing = root.GetComponentInChildren<TimingCalibrationView>();
            timing.StartCalibration();
            var measurement = new TimingCalibration(AudioSettings.dspTime - 20);
            for (int i = 0; i < 8; i++) measurement.Tap(measurement.StartDsp + (i + 4) * TimingCalibration.BeatSeconds + .08);
            typeof(TimingCalibrationView).GetField("measurement", Private).SetValue(timing, measurement);
            timing.SendMessage("Update");
            Assert.That(game.InputOffsetMs, Is.EqualTo(-40), "Measuring must not silently change calibration.");
            var apply = timing.transform.Find("Controls viewport/Controls content/Calibration apply").GetComponent<Button>();
            Assert.That(apply.interactable, Is.True);
            apply.onClick.Invoke();
            Assert.That(game.InputOffsetMs, Is.EqualTo(80), "Use the absolute measured offset; do not add the previous one.");
            Assert.That(game.AudioOffsetMs, Is.EqualTo(200), "Residual input calibration must not reapply or overwrite the device offset.");
        }

        [UnityTest]
        public IEnumerator LosingFocusClearsThePendingRecommendationAndItsApplyInstruction()
        {
            game.SetInputOffsetMs(-40);
            game.ShowSettings();
            game.ShowTimingCalibration();
            yield return null;
            var timing = root.GetComponentInChildren<TimingCalibrationView>();
            timing.StartCalibration();
            var measurement = new TimingCalibration(AudioSettings.dspTime - 20);
            for (int i = 0; i < 8; i++) measurement.Tap(measurement.StartDsp + (i + 4) * TimingCalibration.BeatSeconds + .08);
            typeof(TimingCalibrationView).GetField("measurement", Private).SetValue(timing, measurement);
            timing.SendMessage("Update");
            var apply = timing.transform.Find("Controls viewport/Controls content/Calibration apply").GetComponent<Button>();
            Assert.That(apply.interactable, Is.True);
            timing.SendMessage("OnApplicationFocus", false);
            Assert.That(apply.interactable, Is.False);
            Assert.That(timing.transform.Find("Controls viewport/Controls content/Calibration status").GetComponent<Text>().text, Does.Contain("초기화"));
            Assert.That(timing.transform.Find("Controls viewport/Controls content/Calibration start").GetComponent<Button>().interactable, Is.True);
            Assert.That(game.InputOffsetMs, Is.EqualTo(-40), "Discarding a recommendation must preserve the saved offset.");
        }

        [UnityTest]
        public IEnumerator CaptureTimingSettings()
        {
            game.ShowSettings();
            game.ShowTimingCalibration();
            yield return null;
            Canvas.ForceUpdateCanvases();
            string directory = System.Environment.GetEnvironmentVariable("GONGGAM_TIMING_CAPTURE");
            if (string.IsNullOrEmpty(directory)) yield break;
            System.IO.Directory.CreateDirectory(directory);
            var canvas = root.GetComponentInChildren<Canvas>();
            var cameraObject = new GameObject("Timing settings capture", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            var target = new RenderTexture(1672, 941, 24); target.Create(); camera.targetTexture = target;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            Canvas.ForceUpdateCanvases(); game.SendMessage("RefreshLayout"); Canvas.ForceUpdateCanvases();
            foreach (var label in canvas.GetComponentsInChildren<Text>()) label.SetAllDirty();
            Canvas.ForceUpdateCanvases();
            camera.Render();
            var old = RenderTexture.active; RenderTexture.active = target;
            var image = new Texture2D(1672, 941, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1672, 941), 0, 0); image.Apply();
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory, "timing-settings.png"), image.EncodeToPNG());
            RenderTexture.active = old;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = null;
            target.Release(); Object.Destroy(target); Object.Destroy(image); Object.Destroy(cameraObject);
        }
    }
}
