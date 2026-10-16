using System;
using NUnit.Framework;
using UnityEngine;

namespace Gonggam.Rhythm.Tests
{
    public sealed class SpecialPatternTests
    {
        [TestCase(true)] [TestCase(false)]
        public void SimultaneousSidePressDoesNotAdvanceAnotherPointersStalePosition(bool tapFirst)
        {
            var session = new RhythmSession(new[] { new ChartNote(2, 1, 1, true),
                new ChartNote(4, 1.4f), new ChartNote(2, 1.5f, 1, true, .3f) });
            session.Press(7, 2, 1);
            if (tapFirst) session.Press(8, 4, 1.4);
            session.Move(7, 2.24f, 1.4);
            if (!tapFirst) session.Press(8, 4, 1.4);
            session.Advance(1.4);
            session.Move(7, 2.3f, 1.5);
            session.Advance(1.5);
            Assert.That(session.Count(Judgement.Miss), Is.Zero);
            Assert.That(session.Score, Is.EqualTo(1000000));
        }

        private static ChartNote[] Path() => new[] { new ChartNote(2, 1, 1, true, 0),
            new ChartNote(2, 1.5f, 1, true, .3f), new ChartNote(2, 2f, 1, true, -.3f),
            new ChartNote(2, 2.5f, 1, true, 0), new ChartNote(4, 1.5f) };

        [TestCase(1.66f)] [TestCase(2f)] [TestCase(2.34f)]
        public void HeldCharacterStartsAtArrivalWithoutMatchingTheHead(float position)
        {
            var session = new RhythmSession(new[] { new ChartNote(2, 2, 1, true, -.34f), new ChartNote(2, 3, 1, true, .34f) });
            Assert.That(session.Press(7, position, 1.9).Judgement, Is.EqualTo(Judgement.None));
            session.SustainSpecial(7, position, 1.99);
            Assert.That(session.JudgedNotes, Is.Zero);
            session.SustainSpecial(7, position, 2);
            Assert.That(session.Count(Judgement.Perfect), Is.EqualTo(1));
            Assert.That(session.IsChainActive(0), Is.True);
        }

        [TestCase(20)] [TestCase(60)] [TestCase(120)]
        public void BroadApproximateMovementClearsEveryTurn(int fps)
        {
            var session = new RhythmSession(new[] { new ChartNote(2, 1, 1, true),
                new ChartNote(2, 2, 1, true, .3f), new ChartNote(2, 3, 1, true, -.3f) });
            session.SustainSpecial(7, 2, 1);
            for (int i = 1; i <= 2 * fps; i++)
            {
                double time = 1 + (double)i / fps;
                float approximate = time <= 2 ? 2 + (float)(time - 1) * .1f : 2.1f - (float)(time - 2) * .2f;
                session.SustainSpecial(7, approximate, time);
                session.Advance(time);
            }
            Assert.That(session.Score, Is.EqualTo(1000000), "A third of the authored travel should be enough.");
        }

        [Test]
        public void MissedTurnCanBeCaughtLateOrSkippedWithoutBreakingTheRest()
        {
            var path = new[] { new ChartNote(2, 1, 1, true, -.3f), new ChartNote(2, 2, 1, true, .3f),
                new ChartNote(2, 3, 1, true, -.3f), new ChartNote(2, 4, 1, true, .3f) };
            var session = new RhythmSession(path);
            session.SustainSpecial(7, 1.7f, 1);
            session.SustainSpecial(7, 1.7f, 2.1);
            Assert.That(session.Count(Judgement.Miss), Is.Zero);
            Assert.That(session.PointerTarget(7, 2.1), Is.EqualTo(2.3f), "An uncaught turn stays put during its recovery window.");
            session.SustainSpecial(7, 2.3f, 2.25);
            Assert.That(session.Count(Judgement.Good), Is.EqualTo(1));
            Assert.That(session.IsChainActive(0), Is.True);
            session.SustainSpecial(7, 2.3f, 3.4);
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(1), "Only this checkpoint is missed.");
            Assert.That(session.IsChainActive(0), Is.True);
            session.SustainSpecial(7, 2.3f, 4);
            Assert.That(session.Count(Judgement.Perfect), Is.EqualTo(2));
            Assert.That(session.Complete, Is.True);
        }

        [Test]
        public void ABriefDetourBetweenTurnsAndARecoveryAtTheDeadlineAreAllowed()
        {
            var session = new RhythmSession(new[] { new ChartNote(2, 1, 1, true), new ChartNote(2, 2, 1, true, .3f) });
            session.SustainSpecial(7, 2, 1);
            session.SustainSpecial(7, 1.66f, 1.4);
            session.SustainSpecial(7, 1.66f, 1.8);
            session.SustainSpecial(7, 1.66f, 2.35);
            Assert.That(session.Count(Judgement.Miss), Is.Zero);
            session.SustainSpecial(7, 2.3f, 2 + RhythmSession.SpecialRecoveryWindow);
            Assert.That(session.Count(Judgement.Good), Is.EqualTo(1));
            Assert.That(session.Complete, Is.True);
        }

        [Test]
        public void SpecialGuidePreviewsThenUsesTheExactJudgementTargetAndDisappearsOnFailure()
        {
            var session = new RhythmSession(Path());
            Assert.That(session.TryGetSpecialTarget(-2, 2, out _, out _), Is.False);
            Assert.That(session.TryGetSpecialTarget(.5, 2, out float target, out bool active), Is.True);
            Assert.That(target, Is.EqualTo(2));
            Assert.That(active, Is.False);
            session.Press(7, 2, 1);
            session.Move(7, 2.24f, 1.4);
            Assert.That(session.TryGetSpecialTarget(1.4, 2, out target, out active), Is.True);
            Assert.That(active, Is.True);
            Assert.That(target, Is.EqualTo(session.PointerTarget(7, 1.4)));
            Assert.That(target, Is.EqualTo(2.24f).Within(.0001));
            session.Release(7, 1.4);
            Assert.That(session.TryGetSpecialTarget(1.4, 2, out _, out _), Is.False);
        }

        [Test]
        public void ASecondPressStillExpiresMissedHeadsButLeavesHeldPathsToTheirOwnSamples()
        {
            var session = new RhythmSession(new[] { new ChartNote(0, 1), new ChartNote(1, 1, 2),
                new ChartNote(1, 2, 2), new ChartNote(2, 1, 1, true),
                new ChartNote(2, 1.5f, 1, true, .3f), new ChartNote(4, 1.7f) });
            session.Press(7, 2, 1);
            session.Press(8, 4, 1.7);
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(3), "The missed tap and unstarted hold still expire.");
            session.Move(7, 2.3f, 1.7);
            session.Advance(1.7);
            Assert.That(session.Count(Judgement.Perfect), Is.EqualTo(3));
            Assert.That(session.Complete, Is.True, "Advancing the expiry cursor must not lose a held checkpoint.");
        }

        [Test]
        public void HeldCharacterStartsSuccessiveSpecialsWithoutRetriggeringSideTaps()
        {
            var session = new RhythmSession(new[] { new ChartNote(2, 2, 1, true),
                new ChartNote(2, 3, 1, true, .3f), new ChartNote(4, 2.5f),
                new ChartNote(2, 4, 2, true), new ChartNote(2, 5, 2, true, -.3f) });
            session.SustainSpecial(7, 2, 1.9);
            Assert.That(session.JudgedNotes, Is.Zero);
            session.SustainSpecial(7, 2, 2);
            session.SustainSpecial(7, 2.15f, 2.5);
            session.Press(8, 4, 2.5);
            session.SustainSpecial(7, 2.3f, 3);
            session.SustainSpecial(7, 2, 4);
            session.SustainSpecial(7, 1.7f, 5);
            Assert.That(session.Score, Is.EqualTo(1000000));
            var taps = new RhythmSession(new[] { new ChartNote(2, 2), new ChartNote(2, 2.1f) });
            taps.SustainSpecial(7, 2, 2);
            taps.SustainSpecial(7, 2, 2.1);
            Assert.That(taps.JudgedNotes, Is.Zero);
        }

        [Test]
        public void HeldCharacterStillNeedsToFollowThePathAndCannotResumeWithoutAGrab()
        {
            var session = new RhythmSession(Path());
            session.SustainSpecial(7, 2, 1);
            session.SustainSpecial(7, 2, 2.6);
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(2), "Both distant turns still require movement.");
            session = new RhythmSession(Path());
            session.SustainSpecial(7, 2, 1);
            session.SuspendHolds();
            session.ResumeHolds(1.1);
            session.SustainSpecial(7, 2.06f, 1.1);
            Assert.That(float.IsNaN(session.PointerTarget(7, 1.1)), Is.True);
        }

        [TestCase(20)] [TestCase(60)] [TestCase(120)]
        public void TraceFollowsEveryTurnWhileOtherHandTaps(int fps)
        {
            var session = new RhythmSession(Path());
            Assert.That(session.Press(7, 2, 1).Judgement, Is.EqualTo(Judgement.Perfect));
            for (int i = 1; i <= fps * 1.5; i++)
            {
                double time = 1 + (double)i / fps;
                session.Move(7, session.PointerTarget(7, time), time);
                if (i == fps / 2) session.Press(8, 4, 1.5);
                session.Advance(time);
            }
            Assert.That(session.Score, Is.EqualTo(1000000));
        }

        [Test]
        public void HoldingStillOrUsingASideLaneCannotClearTheSpecialPath()
        {
            var session = new RhythmSession(Path());
            Assert.That(session.Press(7, 3, 1).Judgement, Is.EqualTo(Judgement.None));
            session.Press(7, 2, 1);
            session.Advance(2.8);
            Assert.That(session.Count(Judgement.Miss), Is.EqualTo(3), "Two untraced turns and the unplayed side tap miss.");
            session = new RhythmSession(Path());
            session.Press(7, 2, 1);
            session.Move(7, 3, 1.3);
            session.Move(7, 3, 2.9);
            Assert.That(session.IsChainActive(0), Is.False);
            Assert.That(session.Count(Judgement.Perfect), Is.EqualTo(1));
        }

        [Test]
        public void ResumeNeedsAGrabAtTheCurrentTracePosition()
        {
            var session = new RhythmSession(Path());
            session.Press(7, 2, 1);
            session.Move(7, 2.3f, 1.5);
            session.SuspendHolds();
            session.ResumeHolds(1.5);
            session.Press(8, 2, 1.5);
            Assert.That(float.IsNaN(session.PointerTarget(8, 1.5)), Is.True);
            session.Press(8, 2.3f, 1.5);
            Assert.That(session.PointerTarget(8, 1.5), Is.EqualTo(2.3f));
            session.Release(8, 1.51);
            Assert.That(session.IsChainActive(0), Is.False);
        }

        [Test]
        public void FreshGrabCanReconnectByDraggingIntoRangeBeforeTheResumeDeadline()
        {
            var session = new RhythmSession(Path());
            session.Press(7, 2, 1);
            session.Move(7, 2.3f, 1.5);
            session.Press(9, 4, 1.5);
            session.SuspendHolds();
            session.ResumeHolds(1.5);
            session.Press(8, 2.3f, 1.75);
            Assert.That(float.IsNaN(session.PointerTarget(8, 1.75)), Is.True);
            session.SustainSpecial(8, 1.94f, 1.8);
            Assert.That(session.PointerTarget(8, 1.8), Is.EqualTo(1.94f).Within(.0001));
            session.SustainSpecial(8, 1.7f, 2);
            session.SustainSpecial(8, 2, 2.5);
            session.Advance(2.5);
            Assert.That(session.Count(Judgement.Miss), Is.Zero);
            Assert.That(session.Complete, Is.True);
        }

        [TestCase(false)] [TestCase(true)]
        public void StaleOrReleasedContactCannotReconnectBySustaining(bool released)
        {
            var session = new RhythmSession(Path());
            session.Press(7, 2, 1);
            session.Move(7, 2.3f, 1.5);
            session.SuspendHolds();
            session.ResumeHolds(1.5);
            int pointer = released ? 8 : 7;
            if (released)
            {
                session.Press(pointer, 2.3f, 1.75);
                session.Release(pointer, 1.76);
            }
            session.SustainSpecial(pointer, 1.94f, 1.8);
            Assert.That(float.IsNaN(session.PointerTarget(pointer, 1.8)), Is.True);
            session.Advance(1.5 + RhythmSession.ResumeGrabWindow + .01);
            Assert.That(session.IsChainActive(0), Is.False);
        }

        [Test]
        public void DraggingIntoRangeAfterTheResumeDeadlineCannotReconnect()
        {
            var session = new RhythmSession(Path());
            session.Press(7, 2, 1);
            session.Move(7, 2.3f, 1.5);
            session.SuspendHolds();
            session.ResumeHolds(1.5);
            session.Press(8, 2.3f, 1.75);
            double late = 1.5 + RhythmSession.ResumeGrabWindow + .01;
            session.SustainSpecial(8, 1.7f, late);
            session.Advance(late);
            Assert.That(float.IsNaN(session.PointerTarget(8, late)), Is.True);
            Assert.That(session.IsChainActive(0), Is.False);
        }

        [Test]
        public void InvalidSpecialPathsCannotEnterGameplay()
        {
            Assert.Throws<ArgumentException>(() => new RhythmSession(new[] {
                new ChartNote(1, 1, 1, true), new ChartNote(2, 2, 1, true) }));
            Assert.Throws<ArgumentException>(() => new RhythmSession(new[] {
                new ChartNote(2, 1, 1, true), new ChartNote(2, 2, 1, true, .4f) }));
            Assert.Throws<ArgumentException>(() => new RhythmSession(new[] {
                new ChartNote(2, 1, 1, true), new ChartNote(2, 2, 1) }));
        }

        [Test]
        public void WideCentreAndFourSideLanesShareAccurateTouchGeometry()
        {
            foreach (float y in new[] { 200, 654, 740, 918f })
            {
                Assert.That(PerspectiveLaneGeometry.LaneWidth(2, y) / PerspectiveLaneGeometry.LaneWidth(1, y), Is.EqualTo(2.25f).Within(.001));
                foreach (float position in new[] { 1.66f, 2, 2.34f })
                {
                    var p = new Vector2(PerspectiveLaneGeometry.PathX(position, y), y);
                    Assert.That(PerspectiveLaneGeometry.LaneAt(p), Is.EqualTo(2));
                    Assert.That(PerspectiveLaneGeometry.LanePositionAt(p), Is.EqualTo(position).Within(.0001));
                }
            }
        }
    }
}
