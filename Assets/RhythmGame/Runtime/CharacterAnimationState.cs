using System;
using UnityEngine;

namespace Gonggam.Rhythm
{
    public enum CharacterAnimationPhase { Idle, Tap, Hold, Release, Miss }

    /// <summary>Articulated dance and expressions driven entirely by the song clock.</summary>
    public sealed class CharacterAnimationState
    {
        public const double TapDuration = 0.18;
        public const double MissDuration = 0.30;
        public const double ReleaseDuration = 0.16;
        private double hitAt = double.NegativeInfinity;
        private double missAt = double.NegativeInfinity;
        private double holdAt = double.NegativeInfinity;
        private double releaseAt = double.NegativeInfinity;
        private bool holding;
        private CharacterPose lastPose = CharacterPose.Rest;
        private CharacterPose releasePose = CharacterPose.Rest;

        public void Hit(double time)
        {
            // Start a fresh attack even when the previous attack is still playing.
            hitAt = time;
            missAt = releaseAt = double.NegativeInfinity;
        }

        public void Miss(double time)
        {
            missAt = time;
            holding = false;
            hitAt = releaseAt = double.NegativeInfinity;
        }

        public void SetHolding(bool value, double time)
        {
            if (holding == value) return;
            holding = value;
            if (value)
            {
                holdAt = time;
                releaseAt = double.NegativeInfinity;
            }
            else
            {
                releasePose = lastPose;
                releaseAt = time;
                // A short hold can end during its attack. Recover from the displayed pose immediately.
                hitAt = double.NegativeInfinity;
            }
        }

        public void Reset()
        {
            hitAt = missAt = holdAt = releaseAt = double.NegativeInfinity;
            holding = false;
            lastPose = releasePose = CharacterPose.Rest;
        }

        public CharacterAnimationPhase PhaseAt(double time)
        {
            if (Active(time, missAt, MissDuration)) return CharacterAnimationPhase.Miss;
            if (Active(time, hitAt, TapDuration)) return CharacterAnimationPhase.Tap;
            if (holding) return CharacterAnimationPhase.Hold;
            if (Active(time, releaseAt, ReleaseDuration)) return CharacterAnimationPhase.Release;
            return CharacterAnimationPhase.Idle;
        }

        public CharacterPose Evaluate(double time, float bpm, int lane)
        {
            // Take the fractional dance cycle in double precision to avoid drift in long songs.
            double beat = time * Math.Max(1, bpm) / 60.0;
            float angle = (float)((beat - Math.Floor(beat)) * Math.PI * 2);
            float pulse = (1 - Mathf.Cos(angle)) * 0.5f;
            float sway = Mathf.Sin(angle);
            float stepAngle = (float)((beat - Math.Floor(beat / 2) * 2) * Math.PI);
            float stepSway = Mathf.Sin(stepAngle);
            // A planted foot eases to/from zero velocity before the other one lifts.
            float leftStep = Mathf.Pow(Mathf.Max(0, stepSway), 2);
            float rightStep = Mathf.Pow(Mathf.Max(0, -stepSway), 2);
            float personality = lane == 2 ? 0.72f : 1f;
            float direction = lane % 2 == 0 ? 1 : -1;
            var idle = CharacterPose.Rest;
            idle.ScaleX += pulse * 0.008f;
            idle.ScaleY -= pulse * 0.010f;
            idle.Lift = pulse * 1.2f * personality;
            idle.Lean = stepSway * 1.35f * direction;
            idle.Tip = sway * 0.7f;
            idle.Arms = pulse * 0.55f;
            idle.LeftArm = (leftStep * 19 + pulse * 3) * personality;
            idle.RightArm = (rightStep * 19 + pulse * 3) * personality;
            idle.LeftFoot = leftStep * 4.5f * personality;
            idle.RightFoot = rightStep * 4.5f * personality;
            // Splay the raised toes outward so the inner foot edge stays clear of its neighbour.
            idle.LeftFootSwing = -leftStep * 9 * personality;
            idle.RightFootSwing = rightStep * 9 * personality;
            idle.Gaze = stepSway * 0.16f;
            idle.Blink = BlinkAt(time, lane);
            CharacterPose held = HoldPose(time, pulse, sway, leftStep, rightStep, personality, direction);

            CharacterPose pose = idle;
            switch (PhaseAt(time))
            {
                case CharacterAnimationPhase.Tap:
                    float tap = (float)((time - hitAt) / TapDuration);
                    var squash = CharacterPose.Rest;
                    squash.ScaleX = 1.035f;
                    squash.ScaleY = 0.95f;
                    squash.Lean = 1.8f * direction;
                    squash.Tip = 1.5f * direction;
                    squash.Arms = 3;
                    squash.LeftArm = squash.RightArm = 8 * personality;
                    squash.Smile = 0.65f;
                    squash.MouthOpen = 0.18f;
                    var jump = CharacterPose.Rest;
                    jump.ScaleX = 0.985f;
                    jump.ScaleY = 1.025f;
                    jump.Lift = 9 * personality;
                    jump.Lean = -2.0f * direction;
                    jump.Tip = -2.4f * direction;
                    jump.Arms = 5;
                    jump.LeftArm = (direction > 0 ? 40 : 33) * personality;
                    jump.RightArm = (direction > 0 ? 33 : 40) * personality;
                    jump.LeftFoot = 3.5f * personality;
                    jump.RightFoot = 2.5f * personality;
                    jump.LeftFootSwing = -10 * personality;
                    jump.RightFootSwing = 10 * personality;
                    jump.Smile = 1;
                    jump.MouthOpen = 0.75f;
                    jump.Gaze = direction * 0.12f;
                    CharacterPose attack = tap < 0.30f
                        ? Blend(squash, jump, Smooth(tap / 0.30f))
                        : Blend(jump, holding ? held : CharacterPose.Rest, Smooth((tap - 0.30f) / 0.70f));
                    pose = Add(idle, attack);
                    break;
                case CharacterAnimationPhase.Hold:
                    pose = Add(idle, held);
                    break;
                case CharacterAnimationPhase.Release:
                    pose = Blend(releasePose, idle, Smooth((float)((time - releaseAt) / ReleaseDuration)));
                    break;
                case CharacterAnimationPhase.Miss:
                    float miss = (float)((time - missAt) / MissDuration);
                    var slump = CharacterPose.Rest;
                    slump.ScaleX = 1.015f;
                    slump.ScaleY = 0.965f;
                    slump.Lift = -2 * personality;
                    slump.Lean = -3.2f * direction;
                    slump.Tip = -3.0f * direction;
                    slump.Arms = -2.8f;
                    slump.LeftArm = slump.RightArm = -17 * personality;
                    slump.Blink = Mathf.Max(idle.Blink, 0.24f);
                    slump.Frown = 0.9f;
                    slump.Gaze = -0.3f * direction;
                    // Stop stepping on a miss, then ease all joints and the face back into the dance.
                    pose = Blend(slump, idle, Smooth(miss));
                    break;
            }
            lastPose = pose;
            return pose;
        }

        private CharacterPose HoldPose(double time, float pulse, float sway, float leftStep,
            float rightStep, float personality, float direction)
        {
            var pose = CharacterPose.Rest;
            if (!holding) return pose;
            pose.ScaleX = 1.018f + pulse * 0.012f;
            pose.ScaleY = 0.985f;
            pose.Lift = (3 + pulse * 2) * personality;
            pose.Lean = sway * 2.2f * direction;
            pose.Tip = sway * 2.8f;
            pose.Arms = 4.0f + pulse * 1.5f;
            pose.LeftArm = (25 + rightStep * 8) * personality;
            pose.RightArm = (25 + leftStep * 8) * personality;
            pose.LeftFoot = leftStep * 2 * personality;
            pose.RightFoot = rightStep * 2 * personality;
            pose.LeftFootSwing = -leftStep * 4 * personality;
            pose.RightFootSwing = rightStep * 4 * personality;
            pose.Smile = 0.85f + pulse * 0.1f;
            pose.MouthOpen = 0.22f + pulse * 0.2f;
            return Blend(CharacterPose.Rest, pose, Smooth((float)((time - holdAt) / 0.12)));
        }

        private static float BlinkAt(double time, int lane)
        {
            // Stagger by lane and vary the period; no wall clock, random generator, or frame counter.
            double elapsed = time - (2.15 + lane * 0.53);
            if (elapsed < 0) return 0;
            double period = 4.8 + lane * 0.17;
            double cycle = Math.Floor(elapsed / period);
            double local = elapsed - cycle * period;
            float blink = BlinkEnvelope(local);
            // An occasional second blink keeps long idle stretches from feeling mechanical.
            if (cycle % 3 == 2) blink = Mathf.Max(blink, BlinkEnvelope(local - 0.28));
            return blink;
        }

        private static float BlinkEnvelope(double elapsed)
        {
            if (elapsed < 0 || elapsed >= 0.16) return 0;
            return elapsed < 0.06 ? Smooth((float)(elapsed / 0.06))
                : 1 - Smooth((float)((elapsed - 0.06) / 0.10));
        }

        private static bool Active(double time, double start, double duration) => time >= start && time - start < duration;
        private static float Smooth(float value) { value = Mathf.Clamp01(value); return value * value * (3 - 2 * value); }

        private static CharacterPose Add(CharacterPose idle, CharacterPose reaction) => new CharacterPose {
            ScaleX = idle.ScaleX + reaction.ScaleX - 1,
            ScaleY = idle.ScaleY + reaction.ScaleY - 1,
            Lift = idle.Lift + reaction.Lift,
            Lean = idle.Lean + reaction.Lean,
            Tip = idle.Tip + reaction.Tip,
            Arms = idle.Arms + reaction.Arms,
            LeftArm = idle.LeftArm + reaction.LeftArm, RightArm = idle.RightArm + reaction.RightArm,
            LeftFoot = idle.LeftFoot + reaction.LeftFoot, RightFoot = idle.RightFoot + reaction.RightFoot,
            LeftFootSwing = idle.LeftFootSwing + reaction.LeftFootSwing,
            RightFootSwing = idle.RightFootSwing + reaction.RightFootSwing,
            Blink = Mathf.Clamp01(idle.Blink + reaction.Blink), Smile = Mathf.Clamp01(idle.Smile + reaction.Smile),
            MouthOpen = Mathf.Clamp01(idle.MouthOpen + reaction.MouthOpen),
            Frown = Mathf.Clamp01(idle.Frown + reaction.Frown), Gaze = Mathf.Clamp(idle.Gaze + reaction.Gaze, -1, 1)
        };

        private static CharacterPose Blend(CharacterPose a, CharacterPose b, float t) => new CharacterPose {
            ScaleX = Mathf.Lerp(a.ScaleX, b.ScaleX, t), ScaleY = Mathf.Lerp(a.ScaleY, b.ScaleY, t),
            Lift = Mathf.Lerp(a.Lift, b.Lift, t), Lean = Mathf.Lerp(a.Lean, b.Lean, t),
            Tip = Mathf.Lerp(a.Tip, b.Tip, t), Arms = Mathf.Lerp(a.Arms, b.Arms, t),
            LeftArm = Mathf.Lerp(a.LeftArm, b.LeftArm, t), RightArm = Mathf.Lerp(a.RightArm, b.RightArm, t),
            LeftFoot = Mathf.Lerp(a.LeftFoot, b.LeftFoot, t), RightFoot = Mathf.Lerp(a.RightFoot, b.RightFoot, t),
            LeftFootSwing = Mathf.Lerp(a.LeftFootSwing, b.LeftFootSwing, t),
            RightFootSwing = Mathf.Lerp(a.RightFootSwing, b.RightFootSwing, t),
            Blink = Mathf.Lerp(a.Blink, b.Blink, t), Smile = Mathf.Lerp(a.Smile, b.Smile, t),
            MouthOpen = Mathf.Lerp(a.MouthOpen, b.MouthOpen, t), Frown = Mathf.Lerp(a.Frown, b.Frown, t),
            Gaze = Mathf.Lerp(a.Gaze, b.Gaze, t)
        };
    }
}
