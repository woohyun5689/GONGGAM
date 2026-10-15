using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>Pooled UI bursts at the hit line, paired with a pulse in the character touch area.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class NoteHitBurstGraphic : MaskableGraphic
    {
        public const float Duration = 0.34f;
        private struct Burst
        {
            public int Lane;
            public float Started, Strength, Position;
        }

        private readonly Burst[] bursts = new Burst[24];
        private int count;
        public int ActiveBurstCount => count;
        private static readonly Color[] LaneColors = {
            new Color(0.25f, 1f, 0.42f), new Color(0.2f, 0.75f, 1f),
            RhythmNoteGraphic.Gold, new Color(1f, 0.25f, 0.7f), new Color(1f, 0.65f, 0.15f)
        };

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
                Color tint = LaneColors[burst.Lane];
                Vector2 hit = new Vector2(PerspectiveLaneGeometry.PathX(burst.Position, PerspectiveLaneGeometry.JudgementY), PerspectiveLaneGeometry.JudgementY);
                float size = PerspectiveLaneGeometry.LaneWidth(burst.Lane, hit.y) * 0.45f;

                // A fast white core, expanding shockwave, and twelve outward-moving shards.
                Ring(mesh, hit, size * (0.25f + spread), size * (0.13f + spread * 0.38f),
                    7 * (1 - t) + 1, WithAlpha(tint, alpha));
                Ring(mesh, hit, size * (0.18f + spread * 0.72f), size * (0.09f + spread * 0.24f),
                    3, WithAlpha(Color.white, alpha * 0.8f));
                float flash = Mathf.Clamp01(1 - t * 5);
                Diamond(mesh, hit, new Vector2(size * (0.6f + spread), 13 + spread * 20),
                    0, WithAlpha(Color.white, flash * burst.Strength));
                for (int shard = 0; shard < 12; shard++)
                {
                    float angle = shard * Mathf.PI * 2 / 12 + burst.Lane * 0.27f;
                    Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    float distance = size * (0.2f + spread * (shard % 2 == 0 ? 1.3f : 0.95f));
                    Vector2 position = hit + new Vector2(direction.x, direction.y * 0.65f) * distance;
                    Diamond(mesh, position, new Vector2((8 + shard % 3 * 3) * (1 - t), 3.5f * (1 - t)),
                        angle + t * 2, WithAlpha(shard % 3 == 0 ? Color.white : tint, alpha));
                }

                // The source characters are centered on the road's Y=800 row, while
                // their feet sit at Y=870. Keep the pulse aligned with the artwork.
                Vector2 touch = new Vector2(PerspectiveLaneGeometry.CenterX(burst.Lane, 885f),
                    PerspectiveLaneGeometry.TouchFeedbackY + 20);
                float touchWidth = PerspectiveLaneGeometry.LaneWidth(burst.Lane, touch.y) * 0.40f;
                Ring(mesh, touch, touchWidth * (0.65f + spread * 0.4f), 18 + spread * 23,
                    6 * (1 - t) + 1, WithAlpha(tint, alpha * 0.9f));
                Ring(mesh, touch, touchWidth * (0.45f + spread * 0.4f), 12 + spread * 17,
                    2.5f, WithAlpha(Color.white, alpha * 0.8f));
            }
        }

        private static Color WithAlpha(Color color, float alpha) { color.a = alpha; return color; }

        private void Ring(VertexHelper mesh, Vector2 center, float rx, float ry, float thickness, Color tint)
        {
            const int segments = 36;
            for (int segment = 0; segment < segments; segment++)
            {
                float a = segment * Mathf.PI * 2 / segments, b = (segment + 1) * Mathf.PI * 2 / segments;
                Quad(mesh,
                    center + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry),
                    center + new Vector2(Mathf.Cos(b) * rx, Mathf.Sin(b) * ry),
                    center + new Vector2(Mathf.Cos(b) * Mathf.Max(0, rx - thickness), Mathf.Sin(b) * Mathf.Max(0, ry - thickness)),
                    center + new Vector2(Mathf.Cos(a) * Mathf.Max(0, rx - thickness), Mathf.Sin(a) * Mathf.Max(0, ry - thickness)), tint);
            }
        }

        private void Diamond(VertexHelper mesh, Vector2 center, Vector2 size, float angle, Color tint)
        {
            Vector2 x = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * size.x;
            Vector2 y = new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle)) * size.y;
            Quad(mesh, center - x, center - y, center + x, center + y, tint);
        }

        private void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint)
        {
            if (tint.a <= 0) return;
            int index = mesh.currentVertCount;
            Rect rect = rectTransform.rect;
            mesh.AddVert(PerspectiveLaneGeometry.ReferenceToLocal(a, rect), tint, Vector2.zero);
            mesh.AddVert(PerspectiveLaneGeometry.ReferenceToLocal(b, rect), tint, Vector2.zero);
            mesh.AddVert(PerspectiveLaneGeometry.ReferenceToLocal(c, rect), tint, Vector2.zero);
            mesh.AddVert(PerspectiveLaneGeometry.ReferenceToLocal(d, rect), tint, Vector2.zero);
            mesh.AddTriangle(index, index + 1, index + 2);
            mesh.AddTriangle(index, index + 2, index + 3);
        }
    }
}
