using System;
using UnityEngine;

namespace Gonggam.Rhythm
{
    /// <summary>
    /// Road coordinates measured from the 1672 by 941 reference artwork.
    /// Reference positions use a top-left origin; normalized positions use Unity's bottom-left origin.
    /// </summary>
    public static class PerspectiveLaneGeometry
    {
        public const int LaneCount = 5;
        public const float ReferenceWidth = 1672f;
        public const float ReferenceHeight = 941f;
        public const float JudgementY = 654f;
        public const float NoteVisualScale = 1.5f;
        // The visible receiver and the lower pad are one continuous input area.
        public const float TouchAreaTopY = JudgementY - 36f;
        public const float TouchFeedbackY = 850f;
        public const float SpecialTouchY = 858f;

        // Extra rows follow the gently curved rails in the supplied artwork.
        private static readonly float[] Rows = { 0f, 200f, 400f, JudgementY, 800f, ReferenceHeight };
        private static readonly float[,] Boundaries =
        {
            { 824f, 829f, 834f, 839f, 844f, 849f },
            { 677f, 743f, 805f, 867f, 928f, 992f },
            { 516f, 650f, 771f, 899f, 1020f, 1153f },
            { 293f, 524f, 727f, 941f, 1144f, 1375f },
            { 158f, 451f, 708f, 961f, 1212f, 1505f },
            { 25f, 380f, 685f, 983f, 1281f, 1632f }
        };

        /// <summary>Returns a rail's reference X at a top-origin Y; finite offscreen Y is clamped.</summary>
        public static float BoundaryX(int boundaryIndex, float topY)
        {
            if (boundaryIndex < 0 || boundaryIndex > LaneCount)
                throw new ArgumentOutOfRangeException(nameof(boundaryIndex));
            if (!IsFinite(topY)) throw new ArgumentOutOfRangeException(nameof(topY));
            topY = Mathf.Clamp(topY, 0f, ReferenceHeight);
            for (int row = 1; row < Rows.Length; row++)
            {
                if (topY > Rows[row]) continue;
                float progress = (topY - Rows[row - 1]) / (Rows[row] - Rows[row - 1]);
                float left = Mathf.Lerp(Boundaries[row - 1, 0], Boundaries[row, 0], progress);
                float right = Mathf.Lerp(Boundaries[row - 1, LaneCount], Boundaries[row, LaneCount], progress);
                // 16 : 16 : 36 : 16 : 16. Keep the outer silhouette and open up the centre.
                float fraction = boundaryIndex <= 2 ? boundaryIndex * 0.16f : 0.68f + (boundaryIndex - 3) * 0.16f;
                return Mathf.Lerp(left, right, fraction);
            }
            return Boundaries[Rows.Length - 1, boundaryIndex];
        }

        /// <summary>
        /// Returns the lane under a reference point, or -1 outside the road.
        /// A shared rail belongs to the lane on its right; the outer right rail belongs to the last lane.
        /// </summary>
        public static int LaneAt(Vector2 referencePoint)
        {
            if (!IsFinite(referencePoint.x) || !IsFinite(referencePoint.y) ||
                referencePoint.y < 0f || referencePoint.y > ReferenceHeight)
                return -1;
            if (referencePoint.x < BoundaryX(0, referencePoint.y) ||
                referencePoint.x > BoundaryX(LaneCount, referencePoint.y))
                return -1;
            for (int lane = 0; lane < LaneCount - 1; lane++)
                if (referencePoint.x < BoundaryX(lane + 1, referencePoint.y)) return lane;
            return LaneCount - 1;
        }

        public static float CenterX(int lane, float topY)
        {
            ValidateLane(lane);
            return (BoundaryX(lane, topY) + BoundaryX(lane + 1, topY)) * 0.5f;
        }

        // Continuous coordinates keep dragging smooth across the curved lane boundaries.
        public static float LanePositionAt(Vector2 point)
        {
            int lane = LaneAt(point);
            if (lane < 0) return float.NaN;
            return lane - 0.5f + (point.x - BoundaryX(lane, point.y)) / LaneWidth(lane, point.y);
        }

        public static int TouchLaneAt(Vector2 point) =>
            point.y < TouchAreaTopY ? -1 : LaneAt(point);

        public static float TouchLanePositionAt(Vector2 point) =>
            TouchLaneAt(point) < 0 ? float.NaN : LanePositionAt(point);

        public static float PathX(float lanePosition, float topY)
        {
            float value = Mathf.Clamp(lanePosition + 0.5f, 0, LaneCount);
            int lane = Mathf.Min(LaneCount - 1, Mathf.FloorToInt(value));
            return Mathf.Lerp(BoundaryX(lane, topY), BoundaryX(lane + 1, topY), value - lane);
        }

        public static float LaneWidth(int lane, float topY)
        {
            ValidateLane(lane);
            return BoundaryX(lane + 1, topY) - BoundaryX(lane, topY);
        }

        public static Vector2 NoteCenter(int lane, float topY) => new Vector2(CenterX(lane, topY), topY);

        // Heads and ribbon samples must use the same clock, travel curve and projection.
        // Special checkpoints stay on the judgement row until the session resolves them;
        // ordinary notes can still pass the row during their late-hit window.
        public static Vector2 TravellingPoint(float position, double noteTime, double displayTime,
            float approach, bool stopAtJudgement)
        {
            float travel = Mathf.Max(0, (float)(1 - (noteTime - displayTime) / Mathf.Max(.5f, approach)));
            if (stopAtJudgement) travel = Mathf.Min(1, travel);
            float y = JudgementY * Mathf.Pow(travel, 1.65f);
            return new Vector2(PathX(position, y), y);
        }

        public static float NoteWidth(int lane, float topY, float widthFraction = 0.82f)
        {
            if (!IsFinite(widthFraction)) throw new ArgumentOutOfRangeException(nameof(widthFraction));
            return LaneWidth(lane, topY) * Mathf.Clamp01(widthFraction);
        }

        // Note heads and their receivers share a diameter at the judgement row.
        public static float NoteDiameter(int lane, float topY) =>
            Mathf.Max(2, NoteWidth(lane, topY, lane == 2 ? .16f : .52f)) * NoteVisualScale;

        public static Vector2 ReferenceToNormalized(Vector2 referencePoint) =>
            new Vector2(referencePoint.x / ReferenceWidth, 1f - referencePoint.y / ReferenceHeight);

        public static Vector2 NormalizedToReference(Vector2 normalizedPoint) =>
            new Vector2(normalizedPoint.x * ReferenceWidth, (1f - normalizedPoint.y) * ReferenceHeight);

        /// <summary>Maps the reference artwork into a RectTransform's local rectangle.</summary>
        public static Vector2 ReferenceToLocal(Vector2 referencePoint, Rect localRect)
        {
            Vector2 normalized = ReferenceToNormalized(referencePoint);
            return new Vector2(localRect.xMin + normalized.x * localRect.width,
                localRect.yMin + normalized.y * localRect.height);
        }

        public static Vector2 LocalToReference(Vector2 localPoint, Rect localRect)
        {
            if (localRect.width <= 0f || localRect.height <= 0f)
                throw new ArgumentException("The local rectangle must have a positive size.", nameof(localRect));
            return NormalizedToReference(new Vector2((localPoint.x - localRect.xMin) / localRect.width,
                (localPoint.y - localRect.yMin) / localRect.height));
        }

        private static void ValidateLane(int lane)
        {
            if (lane < 0 || lane >= LaneCount) throw new ArgumentOutOfRangeException(nameof(lane));
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
