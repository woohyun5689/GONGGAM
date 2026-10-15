using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>Transparent perspective road and fine rails projected through the input geometry.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RhythmLaneGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            float judgement = PerspectiveLaneGeometry.JudgementY;
            // The movie remains visible. The floor fades away before the character area.
            for (float y = 0; y < 820; y += 10)
            {
                float next = Mathf.Min(820, y + 10);
                Quad(mesh, Boundary(0, y), Boundary(5, y), Boundary(5, next), Boundary(0, next),
                    Floor(y), Floor(next));
            }
            for (int lane = 0; lane < 5; lane++)
            {
                if (lane == 2) continue;
                Rail(mesh, lane, false, new Color(.82f, .9f, .94f));
                Receiver(mesh, lane, judgement);
            }
            // The broad centre is a continuous drag lane, so only its two edges are marked.
            Rail(mesh, 2, true, new Color(.86f, .8f, .59f));
            Rail(mesh, 3, true, new Color(.86f, .8f, .59f));
            float left = PerspectiveLaneGeometry.BoundaryX(2, judgement);
            float right = PerspectiveLaneGeometry.BoundaryX(3, judgement);
            Line(mesh, new Vector2(left, judgement), new Vector2(right, judgement), 7,
                new Color(.01f, .015f, .02f, .72f));
            Line(mesh, new Vector2(left, judgement), new Vector2(right, judgement), 1.6f,
                new Color(.86f, .8f, .59f, .8f));
        }

        private static Color Floor(float y)
        {
            float depth = Mathf.Clamp01(y / PerspectiveLaneGeometry.JudgementY);
            float fade = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(680, 820, y));
            return new Color(.015f, .021f, .03f, Mathf.Lerp(.05f, .48f, depth) * fade);
        }

        private void Rail(VertexHelper mesh, int index, bool edge, Color tint)
        {
            float end = PerspectiveLaneGeometry.JudgementY;
            for (float y = 20; y < end; y += 10)
            {
                float next = Mathf.Min(end, y + 10);
                Vector2 a = edge ? Boundary(index, y) : new Vector2(PerspectiveLaneGeometry.CenterX(index, y), y);
                Vector2 b = edge ? Boundary(index, next) : new Vector2(PerspectiveLaneGeometry.CenterX(index, next), next);
                float depth = next / end;
                float opacity = Mathf.SmoothStep(0, 1, depth) * (edge ? .6f : .88f);
                float width = Mathf.Lerp(.7f, edge ? 1.6f : 2.1f, depth);
                Line(mesh, a, b, width + 2, new Color(.01f, .015f, .02f, opacity * .6f));
                Line(mesh, a, b, width, new Color(tint.r, tint.g, tint.b, opacity));
            }
        }

        private void Receiver(VertexHelper mesh, int lane, float y)
        {
            Vector2 center = new Vector2(PerspectiveLaneGeometry.CenterX(lane, y), y);
            float radius = Mathf.Min(34, PerspectiveLaneGeometry.NoteWidth(lane, y, .2f));
            Color tint = Color.Lerp(RhythmNoteGraphic.LaneColor(lane), Color.white, .58f);
            tint.a = .95f;
            for (int i = 0; i < 64; i++)
            {
                float a = i * Mathf.PI / 32, b = (i + 1) * Mathf.PI / 32;
                Vector2 p = center + new Vector2(Mathf.Cos(a) * radius, Mathf.Sin(a) * 12);
                Vector2 q = center + new Vector2(Mathf.Cos(b) * radius, Mathf.Sin(b) * 12);
                Triangle(mesh, center, p, q, new Color(.015f, .02f, .03f, .7f));
                Line(mesh, p, q, 2.5f, tint);
            }
        }

        private static Vector2 Boundary(int index, float y) => new Vector2(PerspectiveLaneGeometry.BoundaryX(index, y), y);

        private void Line(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color tint)
        {
            Vector2 d = (b - a).normalized;
            Vector2 n = new Vector2(-d.y, d.x) * width * .5f;
            Quad(mesh, a - n, b - n, b + n, a + n, tint, tint);
        }

        private void Triangle(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Color tint)
        {
            int start = mesh.currentVertCount;
            Add(mesh, a, tint); Add(mesh, b, tint); Add(mesh, c, tint);
            mesh.AddTriangle(start, start + 1, start + 2);
        }

        private void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color top, Color bottom)
        {
            int start = mesh.currentVertCount;
            Add(mesh, a, top); Add(mesh, b, top); Add(mesh, c, bottom); Add(mesh, d, bottom);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }

        private void Add(VertexHelper mesh, Vector2 p, Color tint) =>
            mesh.AddVert(PerspectiveLaneGeometry.ReferenceToLocal(p, rectTransform.rect), tint, Vector2.zero);
    }
}
