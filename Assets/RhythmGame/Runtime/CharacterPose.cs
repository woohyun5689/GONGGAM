using System;

namespace Gonggam.Rhythm
{
    /// <summary>Body and joint poses use source pixels/degrees; expression channels use 0..1.</summary>
    public struct CharacterPose : IEquatable<CharacterPose>
    {
        // Arms remains the small artwork deformation used by the menu characters.
        public float ScaleX, ScaleY, Lift, Lean, Tip, Arms;
        public float LeftArm, RightArm;
        public float LeftFoot, RightFoot, LeftFootSwing, RightFootSwing;
        public float Blink, Smile, MouthOpen, Frown, Gaze;

        public static CharacterPose Rest => new CharacterPose { ScaleX = 1, ScaleY = 1 };

        public bool Equals(CharacterPose other) => ScaleX == other.ScaleX && ScaleY == other.ScaleY &&
            Lift == other.Lift && Lean == other.Lean && Tip == other.Tip && Arms == other.Arms &&
            LeftArm == other.LeftArm && RightArm == other.RightArm &&
            LeftFoot == other.LeftFoot && RightFoot == other.RightFoot &&
            LeftFootSwing == other.LeftFootSwing && RightFootSwing == other.RightFootSwing &&
            Blink == other.Blink && Smile == other.Smile && MouthOpen == other.MouthOpen &&
            Frown == other.Frown && Gaze == other.Gaze;

        public override bool Equals(object other) => other is CharacterPose pose && Equals(pose);

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(ScaleX); hash.Add(ScaleY); hash.Add(Lift); hash.Add(Lean); hash.Add(Tip); hash.Add(Arms);
            hash.Add(LeftArm); hash.Add(RightArm); hash.Add(LeftFoot); hash.Add(RightFoot);
            hash.Add(LeftFootSwing); hash.Add(RightFootSwing);
            hash.Add(Blink); hash.Add(Smile); hash.Add(MouthOpen); hash.Add(Frown); hash.Add(Gaze);
            return hash.ToHashCode();
        }
    }
}
