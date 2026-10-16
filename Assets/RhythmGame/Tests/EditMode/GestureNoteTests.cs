using System;
using NUnit.Framework;

namespace Gonggam.Rhythm.Tests
{
    public sealed class GestureNoteTests
    {
        private static ChartNote Flick(int lane = 0, NoteGesture kind = NoteGesture.FlickRight, float time = 1) =>
            new ChartNote(lane, time, 0, false, 0, kind);

        [TestCase(0, 1)] [TestCase(1, -1)] [TestCase(3, 1)] [TestCase(4, -1)]
        public void FlickUsesThePressedSideLaneAndCorrectDirection(int lane, int direction)
        {
            var session = new RhythmSession(new[] { Flick(lane, direction < 0 ? NoteGesture.FlickLeft : NoteGesture.FlickRight) });
            Assert.That(session.Press(7, lane, .94).Judgement, Is.EqualTo(Judgement.None));
            session.Move(7, lane + direction * .22f, 1);
            Assert.That(session.Score, Is.EqualTo(1000000));
            session.Move(7, lane + direction * .3f, 1.01);
            Assert.That(session.JudgedNotes, Is.EqualTo(1));
        }

        [TestCase(0)] [TestCase(1)] [TestCase(2)] [TestCase(3)]
        public void FlickRejectsTapWrongDirectionSlowDragAndWrongLane(int action)
        {
            var session = new RhythmSession(new[] { Flick() });
            session.Press(7, action == 3 ? 1 : 0, action == 2 ? .7 : .95);
            if (action == 1) session.Move(7, -.22f, 1);
            if (action == 2)
                for (int step = 1; step <= 30; step++) session.Move(7, step * .008f, .7 + step * .01);
            if (action == 3) session.Move(7, 1.22f, 1);
            session.Advance(1 + RhythmSession.GoodWindow + .01);
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(1));
        }

        [Test]
        public void FlickContactCannotSurviveReleaseOrPauseAndOtherFingerCannotMoveIt()
        {
            foreach (bool pause in new[] { false, true })
            {
                var session = new RhythmSession(new[] { Flick() });
                session.Press(7, 0, .94);
                session.Move(8, .22f, .98);
                if (pause) { session.SuspendHolds(); session.ResumeHolds(.95); }
                else session.Release(7, .95);
                session.Move(7, .22f, 1);
                Assert.That(session.Flick(7, 1, 1).Judgement, Is.EqualTo(Judgement.None));
                session.Advance(1 + RhythmSession.GoodWindow + .01);
                Assert.That(session.Score, Is.Zero);
            }
        }

        [TestCase(0, 1)] [TestCase(1, -1)] [TestCase(3, 1)] [TestCase(4, -1)]
        public void FastFlickCanFinishBeyondTheOriginalLane(int lane, int direction)
        {
            var session = new RhythmSession(new[] { Flick(lane, direction < 0 ? NoteGesture.FlickLeft : NoteGesture.FlickRight) });
            session.Press(7, lane + direction * .35f, .94);
            session.Move(7, lane + direction * 1.1f, 1);
            Assert.That(session.Score, Is.EqualTo(1000000), "The originating finger owns the note even after crossing a rail.");
        }

        [Test]
        public void VisibleGestureHeadCanOnlyBeGrabbedInItsLaneAndTimingWindow()
        {
            var session = new RhythmSession(new[] { Flick(0), new ChartNote(4, 1) });
            Assert.That(session.CanBeginSideGesture(0, 1), Is.True);
            Assert.That(session.CanBeginSideGesture(0, .8), Is.True);
            Assert.That(session.CanBeginSideGesture(0, 1.2), Is.True);
            Assert.That(session.CanBeginSideGesture(0, .779), Is.False);
            Assert.That(session.CanBeginSideGesture(0, 1.221), Is.False);
            Assert.That(session.CanBeginSideGesture(4, 1), Is.False);
            Assert.That(session.CanBeginSideGesture(2, 1), Is.False);
            session.SuspendHolds();
            Assert.That(session.CanBeginSideGesture(0, 1), Is.False);
        }

        [Test]
        public void EarlyStrokeIsNotStoredUntilTheNoteArrives()
        {
            var session = new RhythmSession(new[] { Flick() });
            session.Press(7, 0, .6);
            session.Move(7, .22f, .65);
            session.Move(7, .22f, 1);
            session.Advance(1 + RhythmSession.GoodWindow + .01);
            Assert.That(session.Score, Is.Zero);
        }

        [Test]
        public void FastStrokeAfterSlowMovementUsesTheMostRecentWindow()
        {
            var session = new RhythmSession(new[] { Flick() });
            session.Press(7, 0, .8);
            session.Move(7, .02f, .9);
            session.Move(7, .10f, .95);
            session.Move(7, .21f, 1);
            Assert.That(session.Count(Judgement.Perfect), Is.EqualTo(1),
                "A .19-lane stroke in the last 100ms must survive the older anchor expiring.");
        }

        [Test]
        public void MinimumFlickDistanceAndDurationAreInclusiveInEveryLane(
            [Values(0, 1, 3, 4)] int lane, [Values(-1, 1)] int direction, [Values(.08, .16)] double duration)
        {
            var session = new RhythmSession(new[] { Flick(lane, direction < 0 ? NoteGesture.FlickLeft : NoteGesture.FlickRight) });
            session.Press(7, lane, 1 - duration);
            session.Move(7, lane + direction * RhythmSession.FlickTravel * .5f, 1 - duration * .5);
            session.Move(7, lane + direction * RhythmSession.FlickTravel, 1);
            Assert.That(session.Score, Is.EqualTo(1000000));
        }

        [TestCase(20)] [TestCase(30)] [TestCase(60)] [TestCase(120)]
        public void ValidStrokeIsIndependentOfWindowAlignmentAndSampleRate(int fps)
        {
            var session = new RhythmSession(new[] { Flick() });
            session.Press(7, 0, .8);
            // Slow preparation, then .2 lanes in 100ms, finishing on the beat.
            for (int step = 1; step <= fps / 5; step++)
            {
                double time = .8 + (double)step / fps;
                float position = (float)(time <= .9 ? (time - .8) * .2 : .02 + (time - .9) * 2);
                session.Move(7, position, time);
            }
            Assert.That(session.Count(Judgement.Perfect), Is.EqualTo(1));
        }

        [TestCase(20)] [TestCase(60)] [TestCase(120)]
        public void RollingWindowStillRejectsMovementJustBelowRequiredSpeed(int fps)
        {
            var session = new RhythmSession(new[] { Flick() });
            session.Press(7, 0, .6);
            for (int step = 1; step <= fps * .6; step++)
            {
                double elapsed = (double)step / fps;
                session.Move(7, (float)(elapsed * .179 / RhythmSession.FlickWindow), .6 + elapsed);
            }
            session.Advance(1 + RhythmSession.GoodWindow + .01);
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(1));
        }

        [Test]
        public void OppositeMovementCannotBeAddedToAFlickAndAHeldFingerCanStartFresh()
        {
            var session = new RhythmSession(new[] { Flick() });
            session.Press(7, 0, .5);
            session.Move(7, 0, .9);
            session.Move(7, -.1f, .93);
            session.Move(7, 0, .96);
            Assert.That(session.JudgedNotes, Is.Zero, "The two opposing .1-lane movements are not one .2-lane flick.");
            session.Move(7, .1f, 1);
            Assert.That(session.Count(Judgement.Perfect), Is.EqualTo(1));
        }

        [TestCase(-.221, Judgement.None)] [TestCase(-.220, Judgement.Good)]
        [TestCase(-.130, Judgement.Great)] [TestCase(-.070, Judgement.Perfect)]
        [TestCase(0, Judgement.Perfect)] [TestCase(.070, Judgement.Perfect)]
        [TestCase(.130, Judgement.Great)] [TestCase(.220, Judgement.Good)]
        [TestCase(.221, Judgement.Miss)]
        public void FlickJudgementUsesStrokeCompletionTime(double error, Judgement expected)
        {
            var session = new RhythmSession(new[] { Flick() });
            session.Press(7, 0, 1 + error - .06);
            session.Move(7, .22f, 1 + error);
            Assert.That(session.JudgedNotes, Is.EqualTo(expected == Judgement.None ? 0 : 1));
            if (expected != Judgement.None) Assert.That(session.Count(expected), Is.EqualTo(1));
        }

        [Test]
        public void AConsumedStrokeCannotScoreTheNextNoteWithoutMoreMovement()
        {
            var session = new RhythmSession(new[] { Flick(), Flick(time: 1.1f) });
            session.Press(7, 0, .94);
            session.Move(7, .22f, 1);
            session.Move(7, .22f, 1.1);
            Assert.That(session.JudgedNotes, Is.EqualTo(1));
            session.Advance(session.GetNote(1).time + RhythmSession.GoodWindow + .01);
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(1));
        }

        [Test]
        public void PerspectiveLaneDriftDoesNotCountAsHorizontalGestureMovement()
        {
            var flick = new RhythmSession(new[] { Flick() });
            flick.Press(7, 0, .94);
            flick.Move(7, .3f, 1, 0);
            flick.Advance(1.2);
            Assert.That(flick.Score, Is.Zero);
        }

        [TestCase(20)] [TestCase(60)] [TestCase(120)]
        public void SideHoldClearsWithoutMovementAtDifferentFrameRates(int fps)
        {
            var session = new RhythmSession(new[] { new ChartNote(1, 1, 1), new ChartNote(1, 2, 1) });
            session.Press(7, 1, 1);
            for (int step = 1; step <= fps; step++)
            {
                double time = 1 + (double)step / fps;
                session.Move(7, 1, time);
                session.Advance(time);
            }
            Assert.That(session.Score, Is.EqualTo(1000000));
        }

        [Test]
        public void GesturesCannotReplaceTheCentreOrMixInsideAHold()
        {
            Assert.Throws<ArgumentException>(() => new RhythmSession(new[] { Flick(2) }));
            Assert.Throws<ArgumentException>(() => new RhythmSession(new[] {
                new ChartNote(1, 1, 1, gesture: NoteGesture.FlickLeft), new ChartNote(1, 2, 1) }));
        }

        [Test]
        public void RetiredGestureCannotLoadAndFlickSerializationKeepsItsDirection()
        {
            Assert.Throws<ArgumentException>(() => new RhythmSession(new[] {
                new ChartNote(1, 1, 1, gesture: (NoteGesture)1), new ChartNote(1, 2, 1, gesture: (NoteGesture)1) }));
            foreach (int value in new[] { 2, 3 })
            {
                var session = new RhythmSession(new[] { Flick(kind: (NoteGesture)value) });
                session.Press(7, 0, .94);
                session.Move(7, value == 2 ? -.22f : .22f, 1);
                Assert.That(session.Score, Is.EqualTo(1000000));
            }
        }

        internal static void PlayHead(RhythmSession session, int index)
        {
            ChartNote note = session.GetNote(index);
            int pointer = note.chainId > 0 ? note.chainId : -1;
            if (note.IsFlick)
            {
                session.Press(pointer, note.lane, note.time - .06);
                session.Move(pointer, note.lane + (note.gesture == NoteGesture.FlickLeft ? -.22f : .22f), note.time);
                session.Release(pointer, note.time);
            }
            else session.Press(pointer, note.Position, note.time);
        }

        internal static void MoveHeld(RhythmSession session, int pointer, double time)
        {
            float target = session.PointerTarget(pointer, time);
            if (float.IsNaN(target)) return;
            session.Move(pointer, target, time);
        }
    }
}
