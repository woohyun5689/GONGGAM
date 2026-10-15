using System.Reflection;
using NUnit.Framework;

namespace Gonggam.Rhythm.Tests
{
    public sealed class CharacterAnimationTests
    {
        [Test]
        public void IdleStaysOnSongBeatWithoutAccumulatingFrameTime()
        {
            var animation = new CharacterAnimationState();
            CharacterPose first = animation.Evaluate(0.125, 120, 0);
            CharacterPose longSong = animation.Evaluate(3600.125, 120, 0);
            Assert.That(longSong.Equals(first), Is.True);
            Assert.That(animation.Evaluate(1.125, 120, 0).Equals(first), Is.True,
                "The full dance takes two beats so the left and right feet alternate.");
            Assert.That(animation.Evaluate(0.25, 60, 0).Equals(first), Is.True);
            Assert.That(animation.Evaluate(0.125, 60, 0).Equals(first), Is.False);
        }

        [Test]
        public void RapidHitsRestartTheAttackImmediatelyAndThenReturnToIdle()
        {
            var animation = new CharacterAnimationState();
            animation.Hit(1);
            CharacterPose first = animation.Evaluate(1, 120, 0);
            Assert.That(first.ScaleY, Is.LessThan(0.96f));
            Assert.That(animation.Evaluate(1.055, 120, 0).Lift, Is.GreaterThan(5));
            animation.Hit(1.07);
            Assert.That(animation.PhaseAt(1.07), Is.EqualTo(CharacterAnimationPhase.Tap));
            Assert.That(animation.Evaluate(1.07, 120, 0).ScaleY, Is.LessThan(0.96f));
            Assert.That(animation.PhaseAt(1.30), Is.EqualTo(CharacterAnimationPhase.Idle));
        }

        [Test]
        public void HoldLoopsAfterItsAttackAndSettlesAtRelease()
        {
            var animation = new CharacterAnimationState();
            animation.Hit(1);
            animation.SetHolding(true, 1);
            Assert.That(animation.PhaseAt(1.05), Is.EqualTo(CharacterAnimationPhase.Tap));
            Assert.That(animation.PhaseAt(1.3), Is.EqualTo(CharacterAnimationPhase.Hold));
            CharacterPose held = animation.Evaluate(1.3, 120, 1);
            Assert.That(held.Arms, Is.GreaterThan(3));
            animation.SetHolding(true, 1.4);
            Assert.That(animation.PhaseAt(1.4), Is.EqualTo(CharacterAnimationPhase.Hold), "A checkpoint must not retrigger the attack.");
            animation.SetHolding(false, 1.4);
            Assert.That(animation.PhaseAt(1.4), Is.EqualTo(CharacterAnimationPhase.Release));
            Assert.That(animation.Evaluate(1.4, 120, 1).Equals(held), Is.True, "Release begins at the last rendered pose.");
            Assert.That(animation.PhaseAt(1.6), Is.EqualTo(CharacterAnimationPhase.Idle));
        }

        [Test]
        public void AttackFlowsIntoTheHoldPoseWithoutDroppingToRest()
        {
            var animation = new CharacterAnimationState();
            animation.Hit(1);
            animation.SetHolding(true, 1);
            CharacterPose before = animation.Evaluate(1 + CharacterAnimationState.TapDuration - 0.00001, 120, 0);
            CharacterPose after = animation.Evaluate(1 + CharacterAnimationState.TapDuration + 0.00001, 120, 0);
            Assert.That(after.Lift, Is.EqualTo(before.Lift).Within(0.005f));
            Assert.That(after.Arms, Is.EqualTo(before.Arms).Within(0.005f));
            Assert.That(after.ScaleY, Is.EqualTo(before.ScaleY).Within(0.0001f));
            AssertAllChannelsNear(before, after, 0.01f);
        }

        [Test]
        public void FrozenSongTimePreservesAllPoseChannelsAndRecoveryDuration()
        {
            var animation = new CharacterAnimationState();
            animation.Hit(3);
            CharacterPose paused = animation.Evaluate(3.07, 140, 2);
            for (int frame = 0; frame < 200; frame++)
                Assert.That(animation.Evaluate(3.07, 140, 2).Equals(paused), Is.True);
            Assert.That(animation.PhaseAt(3.07), Is.EqualTo(CharacterAnimationPhase.Tap));
            Assert.That(animation.PhaseAt(3.19), Is.EqualTo(CharacterAnimationPhase.Idle));
        }

        [Test]
        public void MissInterruptsHoldAndNewSuccessCanRecoverImmediately()
        {
            var animation = new CharacterAnimationState();
            animation.SetHolding(true, 1);
            animation.Miss(2);
            Assert.That(animation.PhaseAt(2), Is.EqualTo(CharacterAnimationPhase.Miss));
            Assert.That(animation.Evaluate(2, 120, 4).ScaleY, Is.LessThan(0.97f));
            Assert.That(animation.PhaseAt(2.31), Is.EqualTo(CharacterAnimationPhase.Idle));
            animation.Miss(3);
            animation.Hit(3.1);
            Assert.That(animation.PhaseAt(3.1), Is.EqualTo(CharacterAnimationPhase.Tap));
            animation.Reset();
            Assert.That(animation.PhaseAt(3.1), Is.EqualTo(CharacterAnimationPhase.Idle));
            Assert.That(animation.Evaluate(0, 120, 4).Equals(CharacterPose.Rest), Is.True);
        }

        [Test]
        public void IdleAlternatesPlantedFeetAndMatchingArmGestures()
        {
            var animation = new CharacterAnimationState();
            CharacterPose left = animation.Evaluate(0.25, 120, 0);
            CharacterPose right = animation.Evaluate(0.75, 120, 0);
            Assert.That(left.LeftFoot, Is.GreaterThan(4));
            Assert.That(left.RightFoot, Is.Zero);
            Assert.That(right.RightFoot, Is.EqualTo(left.LeftFoot).Within(0.001f));
            Assert.That(right.LeftFoot, Is.Zero);
            Assert.That(left.LeftArm - left.RightArm, Is.GreaterThan(15));
            Assert.That(right.RightArm - right.LeftArm, Is.GreaterThan(15));
            Assert.That(left.LeftFootSwing, Is.LessThan(-5));
            Assert.That(right.RightFootSwing, Is.GreaterThan(5));
            Assert.That(left.Gaze, Is.GreaterThan(0));
            Assert.That(right.Gaze, Is.LessThan(0));
            CharacterPose planted = animation.Evaluate(0.5, 120, 0);
            Assert.That(planted.LeftFoot + planted.RightFoot, Is.LessThan(0.0001f));
            AssertAllChannelsNear(animation.Evaluate(0.5 - 0.00001, 120, 0),
                animation.Evaluate(0.5 + 0.00001, 120, 0), 0.001f);
            CharacterPose heavy = animation.Evaluate(0.25, 120, 2);
            Assert.That(heavy.LeftFoot, Is.LessThan(left.LeftFoot));
            Assert.That(heavy.LeftArm, Is.LessThan(left.LeftArm));
        }

        [Test]
        public void BlinkIsBriefLaneStaggeredAndIndependentOfTempo()
        {
            var animation = new CharacterAnimationState();
            Assert.That(animation.Evaluate(2.1, 120, 0).Blink, Is.Zero);
            Assert.That(animation.Evaluate(2.21, 120, 0).Blink, Is.GreaterThan(0.99f));
            Assert.That(animation.Evaluate(2.4, 120, 0).Blink, Is.Zero);
            Assert.That(animation.Evaluate(2.21, 120, 1).Blink, Is.Zero,
                "The cast should not blink in synchrony.");
            Assert.That(animation.Evaluate(2.74, 120, 1).Blink, Is.GreaterThan(0.99f));
            Assert.That(animation.Evaluate(2.21, 60, 0).Blink,
                Is.EqualTo(animation.Evaluate(2.21, 180, 0).Blink));
            for (int lane = 0; lane < 5; lane++)
            {
                int closures = 0;
                bool closed = false;
                for (int tick = 0; tick < 1600; tick++)
                {
                    bool nowClosed = animation.Evaluate(tick / 100.0, 120, lane).Blink > 0.9f;
                    if (nowClosed && !closed) closures++;
                    closed = nowClosed;
                }
                Assert.That(closures, Is.InRange(3, 5), "Natural blinks recur, including an occasional double blink.");
            }
        }

        [Test]
        public void HitAndHoldUseHappyFacesWhileMissDropsTheLimbsAndRecovers()
        {
            var animation = new CharacterAnimationState();
            animation.Hit(1);
            CharacterPose hit = animation.Evaluate(1.054, 120, 0);
            Assert.That(hit.LeftArm, Is.GreaterThan(35));
            Assert.That(hit.RightArm, Is.GreaterThan(30));
            Assert.That(hit.LeftFoot, Is.GreaterThan(3));
            Assert.That(hit.RightFoot, Is.GreaterThan(2));
            Assert.That(hit.Smile, Is.GreaterThan(0.99f));
            Assert.That(hit.MouthOpen, Is.GreaterThan(0.7f));
            Assert.That(hit.Frown, Is.Zero);
            animation.SetHolding(true, 1.1);
            CharacterPose hold = animation.Evaluate(1.3, 120, 0);
            Assert.That(hold.LeftArm, Is.GreaterThan(24));
            Assert.That(hold.RightArm, Is.GreaterThan(24));
            Assert.That(hold.Smile, Is.GreaterThan(0.8f));
            Assert.That(hold.MouthOpen, Is.GreaterThan(0.2f));
            animation.Miss(1.4);
            CharacterPose miss = animation.Evaluate(1.4, 120, 0);
            Assert.That(miss.LeftArm, Is.LessThan(0));
            Assert.That(miss.RightArm, Is.LessThan(0));
            Assert.That(miss.LeftFoot + miss.RightFoot, Is.Zero);
            Assert.That(miss.Frown, Is.GreaterThan(0.8f));
            Assert.That(miss.Smile + miss.MouthOpen, Is.Zero);
            Assert.That(animation.Evaluate(1.55, 120, 0).Frown, Is.LessThan(miss.Frown));
            AssertAllChannelsNear(animation.Evaluate(1.4 + CharacterAnimationState.MissDuration - 0.00001, 120, 0),
                new CharacterAnimationState().Evaluate(1.4 + CharacterAnimationState.MissDuration, 120, 0), 0.005f);
        }

        [Test]
        public void ReleaseBlendsEveryJointAndExpressionFromTheDisplayedPose()
        {
            var animation = new CharacterAnimationState();
            animation.SetHolding(true, 1);
            CharacterPose displayed = animation.Evaluate(2.21, 120, 0);
            Assert.That(displayed.Blink, Is.GreaterThan(0.99f));
            animation.SetHolding(false, 2.22);
            Assert.That(animation.Evaluate(2.22, 120, 0), Is.EqualTo(displayed));
            double midpoint = 2.22 + CharacterAnimationState.ReleaseDuration / 2;
            CharacterPose idle = new CharacterAnimationState().Evaluate(midpoint, 120, 0);
            CharacterPose released = animation.Evaluate(midpoint, 120, 0);
            foreach (FieldInfo channel in PoseChannels)
            {
                float expected = ((float)channel.GetValue(displayed) + (float)channel.GetValue(idle)) / 2;
                Assert.That((float)channel.GetValue(released), Is.EqualTo(expected).Within(0.0001f), channel.Name);
            }
            double finish = 2.22 + CharacterAnimationState.ReleaseDuration + 0.00001;
            Assert.That(animation.Evaluate(finish, 120, 0),
                Is.EqualTo(new CharacterAnimationState().Evaluate(finish, 120, 0)));
        }

        [Test]
        public void EarlyHoldReleaseDoesNotFinishAnOutdatedAttack()
        {
            var animation = new CharacterAnimationState();
            animation.Hit(1);
            animation.SetHolding(true, 1);
            CharacterPose displayed = animation.Evaluate(1.04, 120, 0);
            animation.SetHolding(false, 1.05);
            Assert.That(animation.PhaseAt(1.05), Is.EqualTo(CharacterAnimationPhase.Release));
            Assert.That(animation.Evaluate(1.05, 120, 0), Is.EqualTo(displayed));
        }

        [TestCase(CharacterAnimationPhase.Idle)]
        [TestCase(CharacterAnimationPhase.Tap)]
        [TestCase(CharacterAnimationPhase.Hold)]
        [TestCase(CharacterAnimationPhase.Release)]
        [TestCase(CharacterAnimationPhase.Miss)]
        public void PausedSongTimeFreezesFaceAndJointsInEveryPhase(CharacterAnimationPhase phase)
        {
            var animation = new CharacterAnimationState();
            if (phase == CharacterAnimationPhase.Tap) animation.Hit(2.15);
            if (phase == CharacterAnimationPhase.Hold || phase == CharacterAnimationPhase.Release)
                animation.SetHolding(true, 1);
            if (phase == CharacterAnimationPhase.Release)
            {
                animation.Evaluate(2.18, 120, 0);
                animation.SetHolding(false, 2.19);
            }
            if (phase == CharacterAnimationPhase.Miss) animation.Miss(2.15);
            CharacterPose frozen = animation.Evaluate(2.21, 120, 0);
            Assert.That(animation.PhaseAt(2.21), Is.EqualTo(phase));
            for (int frame = 0; frame < 200; frame++)
                Assert.That(animation.Evaluate(2.21, 120, 0), Is.EqualTo(frozen));
            Assert.That(animation.Evaluate(2.26, 120, 0), Is.Not.EqualTo(frozen));
        }

        [Test]
        public void PoseEqualityAndHashIncludeEveryJointAndExpression()
        {
            CharacterPose rest = CharacterPose.Rest;
            Assert.That(rest.GetHashCode(), Is.EqualTo(CharacterPose.Rest.GetHashCode()));
            foreach (FieldInfo channel in PoseChannels)
            {
                object changed = rest;
                channel.SetValue(changed, (float)channel.GetValue(rest) + 0.5f);
                Assert.That(rest.Equals((CharacterPose)changed), Is.False, channel.Name);
                Assert.That(rest.GetHashCode(), Is.Not.EqualTo(changed.GetHashCode()), channel.Name);
            }
        }

        private static readonly FieldInfo[] PoseChannels = typeof(CharacterPose).GetFields(BindingFlags.Public | BindingFlags.Instance);

        private static void AssertAllChannelsNear(CharacterPose expected, CharacterPose actual, float tolerance)
        {
            foreach (FieldInfo channel in PoseChannels)
                Assert.That((float)channel.GetValue(actual),
                    Is.EqualTo((float)channel.GetValue(expected)).Within(tolerance), channel.Name);
        }
    }
}
