using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>One small, texture-free UI mesh, with deterministic particles and no per-frame objects.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class TitleStageEffectsGraphic : MaskableGraphic
    {
        private float elapsed, tapAge = -1;
        public Vector2 TapPoint { get; set; } = new Vector2(836, 650);

        public void SetTime(float time, float touchAge)
        {
            if (Mathf.Approximately(elapsed, time) && Mathf.Approximately(tapAge, touchAge)) return;
            elapsed = time;
            tapAge = touchAge;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = GetPixelAdjustedRect();
            // Soft moving beams stay inside the open stage, away from the character faces.
            for (int i = 0; i < 3; i++)
            {
                float sway = Mathf.Sin(elapsed * .24f + i * 2.1f) * 65;
                Vector2 top = new Vector2(690 + i * 140, -20);
                Vector2 bottom = new Vector2(590 + i * 245 + sway, 790);
                Beam(mesh, rect, top, bottom, 125, new Color(1, .79f, .43f, .021f));
            }
            // Halos line up with the five practical lamps in the approved illustration.
            for (int i = 0; i < 5; i++)
            {
                float x = 600 + i * 117;
                float pulse = .75f + .25f * Mathf.Sin(elapsed * 1.1f + i * .9f);
                Glow(mesh, rect, new Vector2(x, 648), new Vector2(35, 32), new Color(1, .69f, .28f, .13f * pulse));
                Glow(mesh, rect, new Vector2(x, 760), new Vector2(28, 105), new Color(1, .67f, .28f, .032f * pulse));
            }
            for (int i = 0; i < 42; i++)
            {
                float seed = Mathf.Repeat(i * .618034f, 1);
                float depth = Mathf.Repeat(i * .381966f + .17f, 1);
                float y = Mathf.Repeat(i * 73.7f - elapsed * (9 + depth * 11), 680) + 35;
                float x = 470 + seed * 730 + Mathf.Sin(elapsed * .38f + i * 1.7f) * 19;
                float edge = Mathf.SmoothStep(0, 1, Mathf.Min(y - 35, 715 - y) / 65);
                float a = (.10f + depth * .23f) * edge * (.65f + .35f * Mathf.Sin(elapsed * 1.3f + i));
                // Let lettering remain the brightest part of the picture.
                if (y < 335) a *= .5f;
                float radius = 1.1f + depth * 1.8f;
                Glow(mesh, rect, new Vector2(x, y), Vector2.one * radius * 2.7f, new Color(1, .76f, .37f, a * .4f), 10);
                RhythmCircleMesh.Disc(mesh, rect, new Vector2(x, y), radius, new Color(1, .86f, .57f, a), 8);
            }
            AppendTap(mesh, rect, TapPoint, tapAge);
        }

        // Shared with the screen-wide touch overlay so every screen uses the title's animation.
        internal static void AppendTap(VertexHelper mesh, Rect rect, Vector2 point, float age)
        {
            if (age < 0 || age >= TitleStageView.ExitDuration) return;
            float t = Mathf.Clamp01(age / TitleStageView.ExitDuration);
            float remaining = 1 - t;
            Color gold = new Color(1, .85f, .5f, remaining * .8f);
            float radiusOut = 14 + 330 * (1 - Mathf.Pow(1 - t, 3));
            RhythmCircleMesh.Ring(mesh, rect, point, radiusOut, 2.6f * remaining + .6f, gold);
            gold.a *= .45f;
            RhythmCircleMesh.Ring(mesh, rect, point, radiusOut * .72f, 1.4f, gold);
            Glow(mesh, rect, point, Vector2.one * (45 + 170 * t), new Color(1, .8f, .38f, remaining * remaining * .2f));
            for (int i = 0; i < 18; i++)
            {
                float angle = i * Mathf.PI * 2 / 18;
                float distance = (30 + i % 3 * 14) + 180 * t;
                Vector2 p = point + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                p.y += t * t * 38;
                Glow(mesh, rect, p, Vector2.one * (2 + i % 3) * remaining,
                    new Color(1, .88f, .56f, remaining * .9f), 8);
            }
        }

        private static void Beam(VertexHelper mesh, Rect rect, Vector2 top, Vector2 bottom, float width, Color tint)
        {
            const int slices = 10;
            for (int i = 0; i < slices; i++)
            {
                float left = (float)i / slices * 2 - 1, right = (float)(i + 1) / slices * 2 - 1;
                Color a = tint, b = tint;
                a.a *= 1 - Mathf.Abs(left);
                b.a *= 1 - Mathf.Abs(right);
                int start = mesh.currentVertCount;
                Add(mesh, rect, top + Vector2.right * left * 14, a);
                Add(mesh, rect, top + Vector2.right * right * 14, b);
                b.a = 0; a.a = 0;
                Add(mesh, rect, bottom + Vector2.right * right * width, b);
                Add(mesh, rect, bottom + Vector2.right * left * width, a);
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start, start + 2, start + 3);
            }
        }

        private static void Glow(VertexHelper mesh, Rect rect, Vector2 center, Vector2 radius, Color tint, int segments = 24)
        {
            if (radius.x <= 0 || tint.a <= 0) return;
            int start = mesh.currentVertCount;
            Add(mesh, rect, center, tint);
            tint.a = 0;
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2 / segments;
                Add(mesh, rect, center + new Vector2(Mathf.Cos(angle) * radius.x, Mathf.Sin(angle) * radius.y), tint);
                if (i > 0) mesh.AddTriangle(start, start + i, start + i + 1);
            }
        }

        private static void Add(VertexHelper mesh, Rect rect, Vector2 point, Color tint) =>
            mesh.AddVert(PerspectiveLaneGeometry.ReferenceToLocal(point, rect), tint, Vector2.zero);
    }
}
