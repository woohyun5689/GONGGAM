using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    // Circular note heads retain lane colours, gold path nodes, and flick arrows.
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
            float diameter = Mathf.Min(r.width, r.height);
            r = new Rect(r.center - Vector2.one * diameter * .5f, Vector2.one * diameter);
            Color tint = LaneColor(Lane);
            if (Gesture != NoteGesture.Trace)
            {
                tint = FlickCyan;
                Circle(mesh, r, new Color(tint.r, tint.g, tint.b, .16f));
                Circle(mesh, Scale(r, .88f), new Color(.015f, .04f, .055f));
                Circle(mesh, Scale(r, .8f), tint);
                Circle(mesh, Scale(r, .65f), new Color(.025f, .08f, .09f));
                float direction = Gesture == NoteGesture.FlickLeft ? -1 : 1;
                Vector2 tip = r.center + Vector2.right * r.width * .25f * direction;
                Vector2 tail = r.center - Vector2.right * r.width * .2f * direction;
                Stroke(mesh, tail, tip, r.height * .11f, Color.white);
                Stroke(mesh, tip - new Vector2(r.width * .18f * direction, r.height * .23f), tip, r.height * .1f, Color.white);
                Stroke(mesh, tip + new Vector2(-r.width * .18f * direction, r.height * .23f), tip, r.height * .1f, Color.white);
            }
            else if (Special)
            {
                Circle(mesh, r, new Color(1, .72f, .08f, .18f));
                Circle(mesh, Scale(r, .88f), new Color(.24f, .15f, .015f));
                Circle(mesh, Scale(r, .8f), tint);
                Circle(mesh, Scale(r, .62f), new Color(.55f, .33f, .025f));
                Circle(mesh, Scale(r, Checkpoint ? .24f : .38f), new Color(1, 1, .84f));
            }
            else
            {
                Circle(mesh, r, new Color(tint.r, tint.g, tint.b, .16f));
                Circle(mesh, Scale(r, .88f), new Color(tint.r * .12f, tint.g * .12f, tint.b * .12f));
                Circle(mesh, Scale(r, .8f), Color.Lerp(tint, Color.white, .2f));
                Circle(mesh, Scale(r, .65f), new Color(tint.r * .4f, tint.g * .4f, tint.b * .4f));
                Circle(mesh, Scale(r, Checkpoint ? .24f : .36f), new Color(.94f, 1, 1));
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
        private static void Circle(VertexHelper mesh, Rect r, Color tint)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(r.center, tint, Vector2.zero);
            for (int i = 0; i <= 48; i++)
            {
                float a = i * Mathf.PI * 2 / 48;
                mesh.AddVert(r.center + new Vector2(Mathf.Cos(a) * r.width, Mathf.Sin(a) * r.height) * 0.5f, tint, Vector2.zero);
                if (i > 0) mesh.AddTriangle(start, start + i, start + i + 1);
            }
        }
    }
}
