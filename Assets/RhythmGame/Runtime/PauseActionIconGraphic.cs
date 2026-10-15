using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>White pause symbols with a one-pixel soft edge at the current canvas scale.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class PauseActionIconGraphic : MaskableGraphic
    {
        public enum Symbol { Back, Restart, Play, Pause, Previous, Next, Settings, Close, Check }
        public Symbol Shape { get; set; }
        private float Edge => 1f / Mathf.Max(1, rectTransform.rect.width * (canvas != null ? canvas.scaleFactor : 1));

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (Shape == Symbol.Pause)
            {
                Quad(vh, new Vector2(.26f, .18f), new Vector2(.42f, .18f), new Vector2(.42f, .82f), new Vector2(.26f, .82f), 1, 1, 1, 1);
                Quad(vh, new Vector2(.58f, .18f), new Vector2(.74f, .18f), new Vector2(.74f, .82f), new Vector2(.58f, .82f), 1, 1, 1, 1);
                return;
            }
            if (Shape == Symbol.Previous || Shape == Symbol.Next)
            {
                float side = Shape == Symbol.Previous ? .65f : .35f;
                float tip = 1 - side;
                Segment(vh, new Vector2(side, .2f), new Vector2(tip, .5f));
                Segment(vh, new Vector2(tip, .5f), new Vector2(side, .8f));
                return;
            }
            if (Shape == Symbol.Close)
            {
                Segment(vh, new Vector2(.25f, .25f), new Vector2(.75f, .75f));
                Segment(vh, new Vector2(.25f, .75f), new Vector2(.75f, .25f));
                return;
            }
            if (Shape == Symbol.Check)
            {
                Segment(vh, new Vector2(.18f, .5f), new Vector2(.42f, .27f));
                Segment(vh, new Vector2(.42f, .27f), new Vector2(.82f, .75f));
                return;
            }
            if (Shape == Symbol.Settings)
            {
                for (int i = 0; i < 3; i++)
                {
                    float y = .25f + i * .25f, x = i == 1 ? .65f : .35f;
                    Segment(vh, new Vector2(.16f, y), new Vector2(.84f, y));
                    Quad(vh, new Vector2(x - .07f, y - .12f), new Vector2(x + .07f, y - .12f),
                        new Vector2(x + .07f, y + .12f), new Vector2(x - .07f, y + .12f), 1, 1, 1, 1);
                }
                return;
            }
            if (Shape == Symbol.Play)
                RoundedTriangle(vh, new Vector2(.27f, .14f), new Vector2(.86f, .5f), new Vector2(.27f, .86f), .065f);
            else if (Shape == Symbol.Restart)
            {
                // Two opposing arrowheads, like the reference's circular retry symbol.
                Arc(vh, 4, 176);
                Arc(vh, 184, 356);
                RoundedTriangle(vh, new Vector2(.035f, .55f), new Vector2(.305f, .55f), new Vector2(.17f, .38f), .018f);
                RoundedTriangle(vh, new Vector2(.965f, .45f), new Vector2(.695f, .45f), new Vector2(.83f, .62f), .018f);
            }
            else
            {
                // Broad return head with a sweeping, tapered tail.
                const int steps = 48;
                Vector2 previous = BackPoint(0);
                for (int i = 1; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    Vector2 next = BackPoint(t);
                    float before = (i - 1f) / steps;
                    Stroke(vh, previous, next, BackNormal(before), BackNormal(t), Mathf.Lerp(.17f, .008f, before), Mathf.Lerp(.17f, .008f, t));
                    previous = next;
                }
                RoundedTriangle(vh, new Vector2(.06f, .61f), new Vector2(.43f, .88f), new Vector2(.43f, .36f), .02f);
            }
        }

        private static Vector2 BackPoint(float t)
        {
            float s = 1 - t;
            return s * s * s * new Vector2(.35f, .61f) + 3 * s * s * t * new Vector2(.65f, .65f)
                + 3 * s * t * t * new Vector2(.91f, .52f) + t * t * t * new Vector2(.82f, .21f);
        }

        private void Segment(VertexHelper vh, Vector2 a, Vector2 b)
        {
            Vector2 direction = b - a;
            Vector2 normal = new Vector2(-direction.y, direction.x).normalized;
            Stroke(vh, a, b, normal, normal, .09f, .09f);
        }

        private void Arc(VertexHelper vh, float start, float end)
        {
            for (int i = 0; i < 48; i++)
            {
                float a = Mathf.Lerp(start, end, i / 48f) * Mathf.Deg2Rad;
                float b = Mathf.Lerp(start, end, (i + 1) / 48f) * Mathf.Deg2Rad;
                Stroke(vh, new Vector2(.5f + Mathf.Cos(a) * .33f, .5f + Mathf.Sin(a) * .33f),
                    new Vector2(.5f + Mathf.Cos(b) * .33f, .5f + Mathf.Sin(b) * .33f),
                    new Vector2(Mathf.Cos(a), Mathf.Sin(a)), new Vector2(Mathf.Cos(b), Mathf.Sin(b)), .085f, .085f);
            }
        }

        private static Vector2 BackNormal(float t)
        {
            Vector2 tangent = BackPoint(Mathf.Min(1, t + .001f)) - BackPoint(Mathf.Max(0, t - .001f));
            return new Vector2(-tangent.y, tangent.x).normalized;
        }

        private void Stroke(VertexHelper vh, Vector2 a, Vector2 b, Vector2 normalA, Vector2 normalB, float widthA, float widthB)
        {
            Vector2 a0 = a - normalA * widthA * .5f, a1 = a + normalA * widthA * .5f;
            Vector2 b0 = b - normalB * widthB * .5f, b1 = b + normalB * widthB * .5f;
            Quad(vh, a0, b0, b1, a1, 1, 1, 1, 1);
            Quad(vh, a0 - normalA * Edge, b0 - normalB * Edge, b0, a0, 0, 0, 1, 1);
            Quad(vh, a1, b1, b1 + normalB * Edge, a1 + normalA * Edge, 1, 1, 0, 0);
        }

        private void RoundedTriangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, float round)
        {
            var corners = new[] { a, b, c };
            var points = new List<Vector2>();
            for (int i = 0; i < 3; i++)
            {
                Vector2 tip = corners[i];
                Vector2 from = tip + (corners[(i + 2) % 3] - tip).normalized * round;
                Vector2 to = tip + (corners[(i + 1) % 3] - tip).normalized * round;
                for (int step = 0; step <= 8; step++)
                {
                    float t = step / 8f;
                    points.Add((1 - t) * (1 - t) * from + 2 * (1 - t) * t * tip + t * t * to);
                }
            }
            Vector2 center = (a + b + c) / 3;
            for (int i = 0; i < points.Count; i++)
            {
                Vector2 p = points[i], q = points[(i + 1) % points.Count];
                int first = vh.currentVertCount;
                Add(vh, center, 1); Add(vh, p, 1); Add(vh, q, 1);
                vh.AddTriangle(first, first + 1, first + 2);
                Vector2 normal = new Vector2(-(q - p).y, (q - p).x).normalized;
                if (Vector2.Dot(normal, (p + q) * .5f - center) < 0) normal = -normal;
                Quad(vh, p, q, q + normal * Edge, p + normal * Edge, 1, 1, 0, 0);
            }
        }

        private void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, float aa, float ab, float ac, float ad)
        {
            int first = vh.currentVertCount;
            Add(vh, a, aa); Add(vh, b, ab); Add(vh, c, ac); Add(vh, d, ad);
            vh.AddTriangle(first, first + 1, first + 2);
            vh.AddTriangle(first, first + 2, first + 3);
        }

        private void Add(VertexHelper vh, Vector2 point, float alpha)
        {
            Rect rect = rectTransform.rect;
            var vertex = UIVertex.simpleVert;
            vertex.position = new Vector2(rect.xMin + point.x * rect.width, rect.yMin + point.y * rect.height);
            Color tint = color;
            tint.a *= alpha;
            vertex.color = tint;
            vh.AddVert(vertex);
        }
    }
}
