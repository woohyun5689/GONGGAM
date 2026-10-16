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

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            hadOffset = PlayerPrefs.HasKey(RhythmGameController.InputOffsetPreferenceKey);
            savedOffset = PlayerPrefs.GetFloat(RhythmGameController.InputOffsetPreferenceKey);
            PlayerPrefs.DeleteKey(RhythmGameController.InputOffsetPreferenceKey);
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
            PlayerPrefs.Save();
            yield return null;
        }

        private void SetTime(double time) => typeof(RhythmGameController).GetField("startDsp", Private).SetValue(game, AudioSettings.dspTime - time);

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
            yield return null;
            var timing = root.GetComponentInChildren<TimingCalibrationView>();
            Assert.That(timing, Is.Not.Null);
            timing.transform.Find("Offset slider").GetComponent<Slider>().value = 80;
            Assert.That(game.InputOffsetMs, Is.EqualTo(80));
            Assert.That(PlayerPrefs.GetFloat(RhythmGameController.InputOffsetPreferenceKey), Is.EqualTo(80));
            var second = new GameObject("Reload offset");
            try { Assert.That(second.AddComponent<RhythmGameController>().InputOffsetMs, Is.EqualTo(80)); }
            finally { Object.Destroy(second); }
            timing.transform.Find("Offset reset").GetComponent<Button>().onClick.Invoke();
            Assert.That(game.InputOffsetMs, Is.Zero);
            game.CloseSettings();
            yield return null;
            Assert.That(game.State, Is.EqualTo(PlayState.Title));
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
            game.CloseSettings();
            Assert.That(timing.Running, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RecommendationRequiresApplyAndReplacesThePreviousOffset()
        {
            game.SetInputOffsetMs(-40);
            game.ShowSettings();
            yield return null;
            var timing = root.GetComponentInChildren<TimingCalibrationView>();
            timing.StartCalibration();
            var measurement = new TimingCalibration(AudioSettings.dspTime - 20);
            for (int i = 0; i < 8; i++) measurement.Tap(measurement.StartDsp + (i + 4) * TimingCalibration.BeatSeconds + .08);
            typeof(TimingCalibrationView).GetField("measurement", Private).SetValue(timing, measurement);
            timing.SendMessage("Update");
            Assert.That(game.InputOffsetMs, Is.EqualTo(-40), "Measuring must not silently change calibration.");
            var apply = timing.transform.Find("Calibration apply").GetComponent<Button>();
            Assert.That(apply.interactable, Is.True);
            apply.onClick.Invoke();
            Assert.That(game.InputOffsetMs, Is.EqualTo(80), "Use the absolute measured offset; do not add the previous one.");
        }

        [UnityTest]
        public IEnumerator LosingFocusClearsThePendingRecommendationAndItsApplyInstruction()
        {
            game.SetInputOffsetMs(-40);
            game.ShowSettings();
            yield return null;
            var timing = root.GetComponentInChildren<TimingCalibrationView>();
            timing.StartCalibration();
            var measurement = new TimingCalibration(AudioSettings.dspTime - 20);
            for (int i = 0; i < 8; i++) measurement.Tap(measurement.StartDsp + (i + 4) * TimingCalibration.BeatSeconds + .08);
            typeof(TimingCalibrationView).GetField("measurement", Private).SetValue(timing, measurement);
            timing.SendMessage("Update");
            var apply = timing.transform.Find("Calibration apply").GetComponent<Button>();
            Assert.That(apply.interactable, Is.True);
            timing.SendMessage("OnApplicationFocus", false);
            Assert.That(apply.interactable, Is.False);
            Assert.That(timing.transform.Find("Calibration status").GetComponent<Text>().text, Does.Contain("초기화"));
            Assert.That(timing.transform.Find("Calibration start").GetComponent<Button>().interactable, Is.True);
            Assert.That(game.InputOffsetMs, Is.EqualTo(-40), "Discarding a recommendation must preserve the saved offset.");
        }

        [UnityTest]
        public IEnumerator CaptureTimingSettings()
        {
            game.ShowSettings();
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
