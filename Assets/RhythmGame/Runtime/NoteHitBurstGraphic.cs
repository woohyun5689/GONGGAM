using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>Pooled circular shockwaves and light droplets, centred on each judged note.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class NoteHitBurstGraphic : MaskableGraphic
    {
        public const float Duration = 0.4f;
        private struct Burst
        {
            public int Lane;
            public float Started, Strength, Position;
        }

        private readonly Burst[] bursts = new Burst[24];
        private int count;
        public int ActiveBurstCount => count;

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }

        public void Play(int lane, Judgement judgement, float position = float.NaN)
        {
            if (lane < 0 || lane >= PerspectiveLaneGeometry.LaneCount ||
                (judgement != Judgement.Perfect && judgement != Judgement.Great && judgement != Judgement.Good)) return;
            if (count == bursts.Length)
            {
                for (int i = 1; i < count; i++) bursts[i - 1] = bursts[i];
                count--;
            }
            bursts[count++] = new Burst {
                Lane = lane, Position = float.IsNaN(position) ? lane : position, Started = Time.unscaledTime,
                Strength = judgement == Judgement.Perfect ? 1f : judgement == Judgement.Great ? 0.82f : 0.65f
            };
            SetVerticesDirty();
        }

        public void Tick()
        {
            if (count == 0) return;
            int live = 0;
            for (int i = 0; i < count; i++)
                if (Time.unscaledTime - bursts[i].Started < Duration) bursts[live++] = bursts[i];
            count = live;
            SetVerticesDirty();
        }

        public void Clear()
        {
            count = 0;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            for (int i = 0; i < count; i++)
            {
                Burst burst = bursts[i];
                float t = Mathf.Clamp01((Time.unscaledTime - burst.Started) / Duration);
                if (t >= 1) continue;
                float spread = 1 - Mathf.Pow(1 - t, 3);
                float alpha = (1 - t) * (1 - t) * burst.Strength;
                Color tint = RhythmNoteGraphic.LaneColor(burst.Lane);
                Vector2 hit = new Vector2(PerspectiveLaneGeometry.PathX(burst.Position, PerspectiveLaneGeometry.JudgementY), PerspectiveLaneGeometry.JudgementY);
                float radius = PerspectiveLaneGeometry.NoteDiameter(burst.Lane, hit.y) * .5f;
                Rect rect = rectTransform.rect;

                // Two true circular waves grow from the note rim, with a brief soft core.
                RhythmCircleMesh.Ring(mesh, rect, hit, radius * (.8f + spread * .9f),
                    5 * (1 - t) + 1, WithAlpha(tint, alpha));
                RhythmCircleMesh.Ring(mesh, rect, hit, radius * (.62f + spread * .65f),
                    2.5f * (1 - t) + .5f, WithAlpha(Color.white, alpha * .85f));
                float flash = Mathf.Clamp01(1 - t * 4);
                RhythmCircleMesh.Disc(mesh, rect, hit, radius * (.6f + spread * .3f), WithAlpha(tint, flash * .22f));
                RhythmCircleMesh.Disc(mesh, rect, hit, radius * .38f * (1 - t), WithAlpha(Color.white, flash * burst.Strength));
                for (int particle = 0; particle < 10; particle++)
                {
                    float angle = particle * Mathf.PI * 2 / 10 + burst.Lane * .27f;
                    Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    float distance = radius * (.55f + spread * (particle % 2 == 0 ? 1.3f : 1f));
                    Vector2 position = hit + direction * distance;
                    float dotRadius = (3 + particle % 3) * (1 - t) * burst.Strength;
                    RhythmCircleMesh.Disc(mesh, rect, position, dotRadius * 1.8f, WithAlpha(tint, alpha * .15f), 16);
                    RhythmCircleMesh.Disc(mesh, rect, position, dotRadius,
                        WithAlpha(particle % 3 == 0 ? Color.white : tint, alpha), 16);
                }

                // The source characters are centered on the road's Y=800 row, while
                // their feet sit at Y=870. Keep the pulse aligned with the artwork.
                Vector2 touch = new Vector2(PerspectiveLaneGeometry.PathX(burst.Position, 885f),
                    PerspectiveLaneGeometry.TouchFeedbackY + 20);
                RhythmCircleMesh.Ring(mesh, rect, touch, 16 + spread * 18,
                    3 * (1 - t) + 1, WithAlpha(tint, alpha * .65f));
            }
        }

        private static Color WithAlpha(Color color, float alpha) { color.a = alpha; return color; }
    }
}
