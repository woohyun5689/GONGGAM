using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>Pooled circular shockwaves and light droplets, centred on each judged note.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class NoteHitBurstGraphic : MaskableGraphic
    {
        public const float Duration = 0.55f;
        private struct Burst
        {
            public int Lane;
            public float Started, Strength, Position;
        }

        private readonly Burst[] bursts = new Burst[24];
        private int count;
        public int ActiveBurstCount => count;
        private bool simple;
        public bool Simple
        {
            get => simple;
            set
            {
                if (simple == value) return;
                simple = value;
                Clear();
            }
        }
        private float EffectDuration => simple ? .22f : Duration;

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
                if (Time.unscaledTime - bursts[i].Started < EffectDuration) bursts[live++] = bursts[i];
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
                float t = Mathf.Clamp01((Time.unscaledTime - burst.Started) / EffectDuration);
                if (t >= 1) continue;
                float spread = 1 - Mathf.Pow(1 - t, 3);
                float alpha = Mathf.Pow(1 - t, 1.35f) * burst.Strength;
                Color tint = Color.Lerp(RhythmNoteGraphic.LaneColor(burst.Lane), Color.white, .18f);
                Vector2 hit = new Vector2(PerspectiveLaneGeometry.PathX(burst.Position, PerspectiveLaneGeometry.JudgementY), PerspectiveLaneGeometry.JudgementY);
                float radius = PerspectiveLaneGeometry.NoteDiameter(burst.Lane, hit.y) * .5f;
                Rect rect = rectTransform.rect;

                if (simple)
                {
                    // Keep success feedback, without flashes, particles or the foot pulse.
                    RhythmCircleMesh.Ring(mesh, rect, hit, radius * (.8f + spread * .15f),
                        3, WithAlpha(tint, alpha * .7f));
                    continue;
                }

                // A dark rim preserves contrast against bright movie frames.
                RhythmCircleMesh.Ring(mesh, rect, hit, radius * (.8f + spread * .9f) + 2,
                    10 * (1 - t) + 3, new Color(.015f, .025f, .04f, alpha * .8f));
                // Two circular waves grow from the note rim, with a longer bright core.
                RhythmCircleMesh.Ring(mesh, rect, hit, radius * (.8f + spread * .9f),
                    8 * (1 - t) + 1.5f, WithAlpha(tint, alpha));
                RhythmCircleMesh.Ring(mesh, rect, hit, radius * (.62f + spread * .65f),
                    4 * (1 - t) + 1, WithAlpha(Color.white, alpha));
                float flash = Mathf.Clamp01(1 - t * 3);
                RhythmCircleMesh.Disc(mesh, rect, hit, radius * (.6f + spread * .3f), WithAlpha(tint, flash * .4f * burst.Strength));
                RhythmCircleMesh.Disc(mesh, rect, hit, radius * .45f * (1 - t), WithAlpha(Color.white, flash * burst.Strength));
                for (int particle = 0; particle < 10; particle++)
                {
                    float angle = particle * Mathf.PI * 2 / 10 + burst.Lane * .27f;
                    Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    float distance = radius * (.55f + spread * (particle % 2 == 0 ? 1.3f : 1f));
                    Vector2 position = hit + direction * distance;
                    float dotRadius = (4.5f + particle % 3 * 1.5f) * (1 - t) * burst.Strength;
                    RhythmCircleMesh.Disc(mesh, rect, position, dotRadius * 1.8f, WithAlpha(tint, alpha * .3f), 16);
                    RhythmCircleMesh.Disc(mesh, rect, position, dotRadius,
                        WithAlpha(particle % 3 == 0 ? Color.white : tint, alpha), 16);
                }

                // The source characters are centered on the road's Y=800 row, while
                // their feet sit at Y=870. Keep the pulse aligned with the artwork.
                Vector2 touch = new Vector2(PerspectiveLaneGeometry.PathX(burst.Position, 885f),
                    PerspectiveLaneGeometry.TouchFeedbackY + 20);
                RhythmCircleMesh.Ring(mesh, rect, touch, 24 + spread * 27,
                    4.5f * (1 - t) + 1.5f, WithAlpha(tint, alpha * .85f));
            }
        }

        private static Color WithAlpha(Color color, float alpha) { color.a = alpha; return color; }
    }
}
