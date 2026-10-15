using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    // Resolution-independent note heads: bevelled tap bars and round gold path nodes.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RhythmNoteGraphic : MaskableGraphic
    {
        public int Lane;
        public bool Special, Checkpoint;
        public NoteGesture Gesture;
        public static readonly Color Gold = new Color(1f, 0.84f, 0.12f);
        public static readonly Color FlickCyan = new Color(.15f, .94f, 1f);
        public static Color LaneColor(int lane) => lane == 0 ? new Color(0.3f, 1, 0.5f) :
            lane == 1 ? new Color(0.25f, 0.75f, 1) : lane == 2 ? Gold :
            lane == 3 ? new Color(1, 0.35f, 0.73f) : new Color(1, 0.67f, 0.22f);

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r = rectTransform.rect;
            Color tint = LaneColor(Lane);
            if (Gesture != NoteGesture.Trace)
            {
                tint = FlickCyan;
                Oval(mesh, r, new Color(tint.r, tint.g, tint.b, .18f));
                Oval(mesh, Scale(r, .86f), tint);
                Oval(mesh, Scale(r, .72f), new Color(.025f, .08f, .09f));
                float direction = Gesture == NoteGesture.FlickLeft ? -1 : 1;
                Vector2 tip = r.center + Vector2.right * r.width * .25f * direction;
                Vector2 tail = r.center - Vector2.right * r.width * .2f * direction;
                Stroke(mesh, tail, tip, r.height * .11f, Color.white);
                Stroke(mesh, tip - new Vector2(r.width * .18f * direction, r.height * .23f), tip, r.height * .1f, Color.white);
                Stroke(mesh, tip + new Vector2(-r.width * .18f * direction, r.height * .23f), tip, r.height * .1f, Color.white);
            }
            else if (Special)
            {
                Oval(mesh, r, new Color(1, 0.72f, 0.08f, 0.22f));
                Oval(mesh, Scale(r, 0.79f), new Color(0.24f, 0.15f, 0.015f));
                Oval(mesh, Scale(r, 0.66f), tint);
                Oval(mesh, Scale(r, Checkpoint ? 0.26f : 0.38f), new Color(1, 1, 0.84f));
            }
            else
            {
                Bevel(mesh, r, new Color(tint.r, tint.g, tint.b, 0.16f));
                Bevel(mesh, Scale(r, 0.88f), new Color(tint.r * 0.18f, tint.g * 0.18f, tint.b * 0.18f));
                Bevel(mesh, Scale(r, 0.77f), tint);
                Rect core = Scale(r, 0.67f);
                core.height *= 0.38f;
                core.y = r.center.y + r.height * 0.02f;
                Bevel(mesh, core, new Color(0.94f, 1, 1, 0.94f));
            }
        }

        private static void Stroke(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color tint)
        {
            Vector2 d = (b - a).normalized;
            Vector2 n = new Vector2(-d.y, d.x) * width * .5f;
            int i = mesh.currentVertCount;
            mesh.AddVert(a - n, tint, Vector2.zero);
            mesh.AddVert(b - n, tint, Vector2.zero);
            mesh.AddVert(b + n, tint, Vector2.zero);
            mesh.AddVert(a + n, tint, Vector2.zero);
            mesh.AddTriangle(i, i + 1, i + 2);
            mesh.AddTriangle(i, i + 2, i + 3);
        }

        private static Rect Scale(Rect r, float scale) => new Rect(r.center - r.size * scale * 0.5f, r.size * scale);
        private static void Oval(VertexHelper mesh, Rect r, Color tint)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(r.center, tint, Vector2.zero);
            for (int i = 0; i <= 32; i++)
            {
                float a = i * Mathf.PI * 2 / 32;
                mesh.AddVert(r.center + new Vector2(Mathf.Cos(a) * r.width, Mathf.Sin(a) * r.height) * 0.5f, tint, Vector2.zero);
                if (i > 0) mesh.AddTriangle(start, start + i, start + i + 1);
            }
        }
        private static void Bevel(VertexHelper mesh, Rect r, Color tint)
        {
            float cut = Mathf.Min(r.height * 0.35f, r.width * 0.1f);
            Vector2[] points = { new Vector2(r.xMin + cut, r.yMin), new Vector2(r.xMax - cut, r.yMin),
                new Vector2(r.xMax, r.yMin + cut), new Vector2(r.xMax, r.yMax - cut),
                new Vector2(r.xMax - cut, r.yMax), new Vector2(r.xMin + cut, r.yMax),
                new Vector2(r.xMin, r.yMax - cut), new Vector2(r.xMin, r.yMin + cut) };
            int start = mesh.currentVertCount;
            foreach (Vector2 p in points) mesh.AddVert(p, tint, Vector2.zero);
            for (int i = 1; i < points.Length - 1; i++) mesh.AddTriangle(start, start + i, start + i + 1);
        }
    }
}
