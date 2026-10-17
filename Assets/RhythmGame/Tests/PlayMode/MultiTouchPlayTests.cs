using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Gonggam.Rhythm.Tests
{
    public sealed class MultiTouchPlayTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly int[] Lanes = { 0, 1, 3, 4 };
        private GameObject root;
        private RhythmGameController game;
        private Touchscreen screen;
        private InputSettings.EditorInputBehaviorInPlayMode editorInput;
        private InputSettings.BackgroundBehavior background;
        private bool hadOffset;
        private float savedOffset;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            hadOffset = PlayerPrefs.HasKey(RhythmGameController.InputOffsetPreferenceKey);
            savedOffset = PlayerPrefs.GetFloat(RhythmGameController.InputOffsetPreferenceKey);
            PlayerPrefs.DeleteKey(RhythmGameController.InputOffsetPreferenceKey);
            screen = InputSystem.AddDevice<Touchscreen>();
            root = new GameObject("Multi-touch tests");
            game = root.AddComponent<RhythmGameController>();
            typeof(RhythmGameController).GetField("sceneTransitionSeconds", Private).SetValue(game, 0f);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(root);
            yield return null;
            InputSystem.RemoveDevice(screen);
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
            InputSystem.settings.backgroundBehavior = background;
            if (hadOffset) PlayerPrefs.SetFloat(RhythmGameController.InputOffsetPreferenceKey, savedOffset);
            else PlayerPrefs.DeleteKey(RhythmGameController.InputOffsetPreferenceKey);
            PlayerPrefs.Save();
        }

        private void StartChart(params ChartNote[] notes)
        {
            typeof(RhythmGameController).GetField("chart", Private).SetValue(game, notes);
            var view = (ReferencePlayfieldView)typeof(RhythmGameController).GetField("view", Private).GetValue(game);
            view.CreateNotes(notes);
            game.StartSong();
            Canvas.ForceUpdateCanvases();
        }

        private void SetTime(double time) => typeof(RhythmGameController).GetField("startDsp", Private)
            .SetValue(game, AudioSettings.dspTime - time - (game.IsTutorial ? 0 : game.AudioOffsetMs / 1000.0));

        private Vector2 Point(int lane, float y = 850, float offset = 0)
        {
            var content = (RectTransform)root.transform.Find("Rhythm Canvas/Safe Area/Content");
            Vector2 normalized = PerspectiveLaneGeometry.ReferenceToNormalized(new Vector2(
                PerspectiveLaneGeometry.CenterX(lane, y) + offset * PerspectiveLaneGeometry.LaneWidth(lane, y), y));
            Vector2 local = new Vector2(content.rect.xMin + normalized.x * content.rect.width,
                content.rect.yMin + normalized.y * content.rect.height);
            return RectTransformUtility.WorldToScreenPoint(root.GetComponentInChildren<Canvas>().worldCamera, content.TransformPoint(local));
        }

        private void Queue(int slot, UnityEngine.InputSystem.TouchPhase phase, int id = 0) =>
            InputSystem.QueueStateEvent(screen, new TouchState
            { touchId = id == 0 ? slot + 1 : id, phase = phase, position = Point(Lanes[slot]) });

        private void QueueAt(int id, UnityEngine.InputSystem.TouchPhase phase, int lane, double time, float offset = 0) =>
            InputSystem.QueueStateEvent(screen, new TouchState
            { touchId = id, phase = phase, position = Point(lane, offset: offset) }, time);

        // Exercise a screen snapshot as well as the per-contact native event path.
        private void QueueTogether(UnityEngine.InputSystem.TouchPhase phase, int idBase = 1)
        {
            using (StateEvent.From(screen, out var packet))
            {
                for (int slot = 0; slot < 4; slot++)
                    screen.touches[slot].WriteValueIntoEvent(new TouchState
                    { touchId = idBase + slot, phase = phase, position = Point(Lanes[slot]) }, packet);
                InputSystem.QueueEvent(packet);
            }
        }

        [UnityTest]
        public IEnumerator FourSimultaneousContactsInOnePacketAllHitExactlyOnce()
        {
            var notes = new List<ChartNote>();
            foreach (int lane in Lanes) { notes.Add(new ChartNote(lane, 2)); notes.Add(new ChartNote(lane, 2.08f)); }
            StartChart(notes.ToArray());
            yield return null;
            SetTime(2);
            QueueTogether(UnityEngine.InputSystem.TouchPhase.Began);
            InputSystem.Update();
            EventSystem.current.GetComponent<InputSystemUIInputModule>().Process();
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(4), "A single packet must hit all four side lanes exactly once.");
            SetTime(2.08);
            QueueTogether(UnityEngine.InputSystem.TouchPhase.Stationary);
            InputSystem.Update();
            Assert.That(game.Session.JudgedNotes, Is.EqualTo(4), "Held fingers must not hit another note.");
            QueueTogether(UnityEngine.InputSystem.TouchPhase.Ended);
            InputSystem.Update();
            QueueTogether(UnityEngine.InputSystem.TouchPhase.Began, 11);
            InputSystem.Update();
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(8));
        }

        [UnityTest]
        public IEnumerator FourHoldsKeepIndependentOwnershipWhenOneFingerIsCanceled()
        {
            var notes = new List<ChartNote>();
            for (int i = 0; i < 4; i++) { notes.Add(new ChartNote(Lanes[i], 2, i + 1)); notes.Add(new ChartNote(Lanes[i], 3, i + 1)); }
            StartChart(notes.ToArray());
            yield return null;
            SetTime(2);
            for (int i = 3; i >= 0; i--) Queue(i, UnityEngine.InputSystem.TouchPhase.Began);
            InputSystem.Update();
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(4));
            SetTime(2.2);
            Queue(1, UnityEngine.InputSystem.TouchPhase.Canceled);
            InputSystem.Update();
            SetTime(3);
            for (int i = 0; i < 4; i++) if (i != 1) Queue(i, UnityEngine.InputSystem.TouchPhase.Moved);
            InputSystem.Update();
            game.Session.Advance(game.JudgementTime);
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(7));
            Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator FourQuickTapsCanBeginAndEndInTheSameInputUpdate()
        {
            var notes = new List<ChartNote>();
            foreach (int lane in Lanes) notes.Add(new ChartNote(lane, 2));
            StartChart(notes.ToArray());
            yield return null;
            SetTime(2);
            for (int i = 0; i < 4; i++) Queue(i, UnityEngine.InputSystem.TouchPhase.Began);
            for (int i = 0; i < 4; i++) Queue(i, UnityEngine.InputSystem.TouchPhase.Ended);
            InputSystem.Update();
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator FourFlicksRecognizeEachFingersReleaseMovement()
        {
            var notes = new List<ChartNote>();
            for (int i = 0; i < 4; i++) notes.Add(new ChartNote(Lanes[i], 2,
                gesture: i % 2 == 0 ? NoteGesture.FlickRight : NoteGesture.FlickLeft));
            StartChart(notes.ToArray());
            yield return null;
            SetTime(1.94);
            QueueTogether(UnityEngine.InputSystem.TouchPhase.Began);
            InputSystem.Update();
            SetTime(2);
            using (StateEvent.From(screen, out var packet))
            {
                for (int i = 0; i < 4; i++) screen.touches[i].WriteValueIntoEvent(new TouchState
                {
                    touchId = i + 1, phase = UnityEngine.InputSystem.TouchPhase.Ended,
                    position = Point(Lanes[i], offset: i % 2 == 0 ? .24f : -.24f)
                }, packet);
                InputSystem.QueueEvent(packet);
            }
            InputSystem.Update();
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(4));
            Assert.That(game.Session.Score, Is.EqualTo(1000000));
        }

        [UnityTest]
        public IEnumerator OneFingerCanRetapWhileThreeOthersContinueHolding()
        {
            var notes = new List<ChartNote> { new ChartNote(0, 2), new ChartNote(0, 2.5f) };
            for (int i = 1; i < 4; i++) { notes.Add(new ChartNote(Lanes[i], 2, i)); notes.Add(new ChartNote(Lanes[i], 3, i)); }
            StartChart(notes.ToArray());
            yield return null;
            SetTime(2);
            for (int i = 0; i < 4; i++) Queue(i, UnityEngine.InputSystem.TouchPhase.Began);
            InputSystem.Update();
            SetTime(2.5);
            Queue(0, UnityEngine.InputSystem.TouchPhase.Ended);
            Queue(0, UnityEngine.InputSystem.TouchPhase.Began, 20);
            Queue(0, UnityEngine.InputSystem.TouchPhase.Ended, 20);
            InputSystem.Update();
            SetTime(3);
            for (int i = 1; i < 4; i++) Queue(i, UnityEngine.InputSystem.TouchPhase.Moved);
            InputSystem.Update();
            game.Session.Advance(game.JudgementTime);
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(8));
            Assert.That(game.Session.Count(Judgement.Miss), Is.Zero);
        }

        [UnityTest]
        public IEnumerator ReusedContactSlotsAcceptFourNewTouchIdentities()
        {
            var notes = new List<ChartNote>();
            foreach (int lane in Lanes) { notes.Add(new ChartNote(lane, 2)); notes.Add(new ChartNote(lane, 3)); }
            StartChart(notes.ToArray());
            yield return null;
            SetTime(2);
            QueueTogether(UnityEngine.InputSystem.TouchPhase.Began);
            InputSystem.Update();
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(4));
            // A replaced contact is a new press even when the slot's button remains down.
            SetTime(3);
            QueueTogether(UnityEngine.InputSystem.TouchPhase.Began, 21);
            InputSystem.Update();
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(8));
        }

        [UnityTest]
        public IEnumerator BufferedTapUsesItsEventTimeAndAppliesCalibrationOnce()
        {
            game.SetInputOffsetMs(120);
            StartChart(new ChartNote(0, 2));
            // Let this run's input epoch precede the simulated buffered events.
            yield return new WaitForSecondsRealtime(.4f);
            SetTime(2 + .12 + .3);
            double now = InputState.currentTime;
            QueueAt(1, UnityEngine.InputSystem.TouchPhase.Began, 0, now - .3);
            InputSystem.Update();
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1),
                "A 300ms delivery delay must not change an on-time calibrated tap into a miss.");
        }

        [UnityTest]
        public IEnumerator BufferedFlickUsesTheReleaseTimestamp()
        {
            StartChart(new ChartNote(0, 2, gesture: NoteGesture.FlickRight));
            yield return new WaitForSecondsRealtime(.4f);
            SetTime(2.3);
            double now = InputState.currentTime;
            QueueAt(1, UnityEngine.InputSystem.TouchPhase.Began, 0, now - .35);
            QueueAt(1, UnityEngine.InputSystem.TouchPhase.Ended, 0, now - .3, .24f);
            InputSystem.Update();
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1),
                "The final release movement occurred on the beat even when delivered in a later frame.");
        }

        [UnityTest]
        public IEnumerator TouchDeltaResetCannotHideBufferedFlickOrHoldRelease()
        {
            StartChart(new ChartNote(1, 1.9f, 1), new ChartNote(0, 2, gesture: NoteGesture.FlickRight),
                new ChartNote(1, 2.5f, 1));
            yield return new WaitForSecondsRealtime(.5f);
            SetTime(2.2);
            double now = InputState.currentTime;
            QueueAt(1, UnityEngine.InputSystem.TouchPhase.Began, 0, now - .3);
            QueueAt(2, UnityEngine.InputSystem.TouchPhase.Began, 1, now - .3);
            QueueAt(1, UnityEngine.InputSystem.TouchPhase.Moved, 0, now - .28, .02f);
            QueueAt(2, UnityEngine.InputSystem.TouchPhase.Moved, 1, now - .28, .02f);
            InputSystem.Update();
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1));
            // The next input update resets both nonzero deltas at its current time
            // before it processes these older, but genuine, release events.
            QueueAt(1, UnityEngine.InputSystem.TouchPhase.Ended, 0, now - .2, .24f);
            QueueAt(2, UnityEngine.InputSystem.TouchPhase.Ended, 1, now - .2, .02f);
            InputSystem.Update();
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(2));
            Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1),
                "Releasing a finger must break its hold even after a synthetic delta reset.");
        }

        [UnityTest]
        public IEnumerator StationaryFrameDoesNotCompressABufferedSlowStroke()
        {
            StartChart(new ChartNote(0, 2, gesture: NoteGesture.FlickRight));
            yield return new WaitForSecondsRealtime(.5f);
            SetTime(2.2);
            double now = InputState.currentTime;
            QueueAt(1, UnityEngine.InputSystem.TouchPhase.Began, 0, now - .4);
            InputSystem.Update();
            game.SendMessage("Update");
            QueueAt(1, UnityEngine.InputSystem.TouchPhase.Ended, 0, now - .1, .24f);
            InputSystem.Update();
            Assert.That(game.Session.JudgedNotes, Is.Zero,
                "A 24% movement over 300ms never travels 18% within the flick's 160ms window.");
            game.Session.Advance(2.5);
            Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator BufferedEarlyReleaseCannotFinishAHoldAtDeliveryTime()
        {
            StartChart(new ChartNote(0, 2, 1), new ChartNote(0, 2.3f, 1));
            yield return new WaitForSecondsRealtime(.5f);
            SetTime(2.4);
            double now = InputState.currentTime;
            QueueAt(1, UnityEngine.InputSystem.TouchPhase.Began, 0, now - .4);
            QueueAt(1, UnityEngine.InputSystem.TouchPhase.Ended, 0, now - .2);
            InputSystem.Update();
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1));
            Assert.That(game.Session.Count(Judgement.Miss), Is.EqualTo(1),
                "The finger lifted 100ms before the tail, despite delivery after the tail.");
        }

        [UnityTest]
        public IEnumerator QueuedPressFromBeforeResumeCannotEnterTheResumedRun()
        {
            StartChart(new ChartNote(0, 2));
            yield return new WaitForSecondsRealtime(.05f);
            SetTime(2);
            double beforePause = InputState.currentTime - .01;
            game.PauseSong();
            game.ResumeSong();
            QueueAt(1, UnityEngine.InputSystem.TouchPhase.Began, 0, beforePause);
            InputSystem.Update();
            Assert.That(game.Session.JudgedNotes, Is.Zero);
            QueueAt(2, UnityEngine.InputSystem.TouchPhase.Began, 0, InputState.currentTime);
            InputSystem.Update();
            Assert.That(game.Session.Count(Judgement.Perfect), Is.EqualTo(1),
                "Only a contact created after resuming can score or reacquire a hold.");
        }
    }
}
