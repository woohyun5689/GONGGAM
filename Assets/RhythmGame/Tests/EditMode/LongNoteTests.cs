using System;
using NUnit.Framework;
using UnityEngine;

namespace Gonggam.Rhythm.Tests
{
    public sealed class LongNoteTests
    {
        [Test]
        public void StraightHoldAwardsEndpointsOnceWithoutAnotherPress()
        {
            var session = new RhythmSession(new[] { new ChartNote(2, 1, 1), new ChartNote(2, 2, 1) });
            session.Press(7, 2, 1);
            session.Advance(1.9);
            Assert.That(session.JudgedNotes, Is.EqualTo(1));
            session.Advance(2);
            session.Release(7, 2);
            session.Advance(3);
            Assert.That(session.Score, Is.EqualTo(1000000));
            Assert.That(session.Count(Judgement.Perfect), Is.EqualTo(2));
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void DragFollowsTurnsAndLeavesIndependentTapsUntouched(int fps)
        {
            var session = new RhythmSession(new[] { new ChartNote(0, 1, 1), new ChartNote(1, 1.5f, 1),
                new ChartNote(2, 2, 1), new ChartNote(1, 2.5f, 1), new ChartNote(3, 1.5f) });
            session.Press(7, 0, 1);
            for (int frame = 1; frame <= fps * 1.5; frame++)
            {
                double time = 1 + (double)frame / fps;
                float position = time <= 2 ? (float)(2 * (time - 1)) : (float)(2 - 2 * (time - 2));
                session.Move(7, position, time);
                session.Advance(time);
            }
            Assert.That(session.Count(Judgement.Perfect), Is.EqualTo(4));
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(1));
        }

        [Test]
        public void ReleasingBreaksRemainingPathAndAnotherFingerCannotTakeIt()
        {
            var session = new RhythmSession(new[] { new ChartNote(0, 1, 1), new ChartNote(1, 2, 1), new ChartNote(2, 3, 1) });
            session.Press(7, 0, 1);
            session.Move(8, 1, 2); // Unrelated finger has no ownership.
            Assert.That(session.JudgedNotes, Is.EqualTo(1));
            session.Release(7, 1.2);
            session.Press(8, 1, 2);
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(2));
            Assert.That(session.Combo, Is.Zero);
            Assert.That(session.Complete, Is.True);
        }

        [Test]
        public void HoldingTheOriginalLaneCannotCompleteASlidingPath()
        {
            var session = new RhythmSession(new[] { new ChartNote(0, 1, 1), new ChartNote(2, 2, 1) });
            session.Press(7, 0, 1);
            session.Advance(2);
            Assert.That(session.Count(Judgement.Perfect), Is.EqualTo(1));
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(1));
        }

        [Test]
        public void BriefDriftIsForgivenButRemainingOutsideIsNot()
        {
            var session = new RhythmSession(new[] { new ChartNote(2, 1, 1), new ChartNote(2, 2, 1) });
            session.Press(7, 2, 1);
            session.Move(7, float.NaN, 1.01);
            session.Move(7, 2, 1.08);
            session.Advance(2);
            Assert.That(session.Score, Is.EqualTo(1000000));
            session = new RhythmSession(new[] { new ChartNote(2, 1, 1), new ChartNote(2, 2, 1) });
            session.Press(7, 2, 1);
            session.Move(7, float.NaN, 1.01);
            session.Advance(1.2);
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(1));
        }

        [Test]
        public void TwoFingersOwnSeparateChainsAndAFollowerCannotBeTapped()
        {
            var session = new RhythmSession(new[] { new ChartNote(0, 1, 1), new ChartNote(1, 2, 1),
                new ChartNote(4, 1, 2), new ChartNote(3, 2, 2) });
            session.Press(7, 0, 1);
            session.Press(8, 4, 1);
            for (int step = 1; step <= 100; step++)
            {
                double time = 1 + step / 100.0;
                session.Move(7, step / 100f, time);
                session.Move(8, 4 - step / 100f, time);
                session.Advance(time);
            }
            Assert.That(session.Score, Is.EqualTo(1000000));
            var unstarted = new RhythmSession(new[] { new ChartNote(0, 1, 1), new ChartNote(1, 2, 1) });
            Assert.That(unstarted.Press(9, 1, 2).Judgement, Is.EqualTo(Judgement.None));
            Assert.That(unstarted.Count(Judgement.Miss), Is.EqualTo(2));
        }

        [Test]
        public void PauseFreezesHoldAndRequiresFreshGrabOnResume()
        {
            var session = new RhythmSession(new[] { new ChartNote(2, 1, 1), new ChartNote(2, 2, 1) });
            session.Press(7, 2, 1);
            session.SuspendHolds();
            session.Release(7, 1.2);
            session.Advance(100);
            Assert.That(session.JudgedNotes, Is.EqualTo(1));
            session.ResumeHolds(1.2);
            session.Move(7, 2, 1.3); // Old finger state cannot auto-resume.
            Assert.That(float.IsNaN(session.PointerTarget(7, 1.3)), Is.True);
            session.Press(8, 2, 1.3);
            session.Advance(2);
            Assert.That(session.Score, Is.EqualTo(1000000));

            var abandoned = new RhythmSession(new[] { new ChartNote(2, 1, 1), new ChartNote(2, 2, 1) });
            abandoned.Press(7, 2, 1);
            abandoned.SuspendHolds();
            abandoned.ResumeHolds(1.2);
            abandoned.Advance(1.56);
            Assert.That(abandoned.Count(Judgement.Miss), Is.EqualTo(1));
        }

        [Test]
        public void InvalidOrSimultaneousChainPointsFailValidation()
        {
            Assert.Throws<ArgumentException>(() => new RhythmSession(new[] { new ChartNote(0, 1, 1) }));
            Assert.Throws<ArgumentException>(() => new RhythmSession(new[] { new ChartNote(0, 1, -1) }));
            Assert.Throws<ArgumentException>(() => new RhythmSession(new[] { new ChartNote(0, 1, 1), new ChartNote(1, 1, 1) }));
        }

        [Test]
        public void ContinuousLaneCoordinatesRoundTripAtAllRoadHeights()
        {
            foreach (float y in new[] { 100f, 400f, 654f, 850f })
                for (float lane = 0; lane <= 4; lane += 0.1f)
                    Assert.That(PerspectiveLaneGeometry.LanePositionAt(new Vector2(PerspectiveLaneGeometry.PathX(lane, y), y)),
                        Is.EqualTo(lane).Within(0.00001));
            Assert.That(float.IsNaN(PerspectiveLaneGeometry.LanePositionAt(new Vector2(0, 400))), Is.True);
        }
    }
}
