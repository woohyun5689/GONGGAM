using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>Texture-free rounded or clipped menu surfaces and directional video scrims.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MenuSurfaceGraphic : MaskableGraphic
    {
        public float Radius { get; set; } = 24;
        public float LeftOpacity { get; set; } = 1;
        public float RightOpacity { get; set; } = 1;
        public float GradientStart { get; set; }
        public float BorderWidth { get; set; }
        public float CornerCut { get; set; }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            if (CornerCut > 0)
            {
                // The rhythm-pad silhouette shares the existing, imported UI component.
                float cut = Mathf.Min(CornerCut, Mathf.Min(r.width, r.height) * .28f);
                Add(vh, r.center, r);
                Add(vh, new Vector2(r.xMin, r.yMax), r);
                Add(vh, new Vector2(r.xMax - cut, r.yMax), r);
                Add(vh, new Vector2(r.xMax, r.yMax - cut), r);
                Add(vh, new Vector2(r.xMax, r.yMin), r);
                Add(vh, new Vector2(r.xMin + cut, r.yMin), r);
                Add(vh, new Vector2(r.xMin, r.yMin + cut), r);
                for (int i = 1; i <= 6; i++) vh.AddTriangle(0, i, i == 6 ? 1 : i + 1);
                return;
            }
            float radius = Mathf.Min(Radius, Mathf.Min(r.width, r.height) * 0.5f);
            if (BorderWidth > 0)
            {
                float inset = Mathf.Min(BorderWidth, Mathf.Min(r.width, r.height) * 0.5f);
                Rect inner = new Rect(r.x + inset, r.y + inset, r.width - inset * 2, r.height - inset * 2);
                const int ringSegments = 8;
                for (int corner = 0; corner < 4; corner++)
                {
                    for (int step = 0; step <= ringSegments; step++)
                    {
                        float angle = (corner * 90 + step * 90f / ringSegments) * Mathf.Deg2Rad;
                        Add(vh, CornerPoint(r, radius, corner, angle), r);
                        Add(vh, CornerPoint(inner, Mathf.Max(0, radius - inset), corner, angle), r);
                    }
                }
                int ringCount = 4 * (ringSegments + 1) * 2;
                for (int i = 0; i < ringCount; i += 2)
                {
                    int next = (i + 2) % ringCount;
                    vh.AddTriangle(i, next, i + 1);
                    vh.AddTriangle(next, next + 1, i + 1);
                }
                return;
            }
            Add(vh, r.center, r);
            const int segments = 8;
            for (int corner = 0; corner < 4; corner++)
            {
                var center = new Vector2(corner == 0 || corner == 3 ? r.xMax - radius : r.xMin + radius,
                    corner < 2 ? r.yMax - radius : r.yMin + radius);
                for (int step = 0; step <= segments; step++)
                {
                    float angle = (corner * 90 + step * 90f / segments) * Mathf.Deg2Rad;
                    Add(vh, center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, r);
                }
            }
            int count = 4 * (segments + 1);
            for (int i = 1; i <= count; i++) vh.AddTriangle(0, i, i == count ? 1 : i + 1);
        }

        private static Vector2 CornerPoint(Rect r, float radius, int corner, float angle)
        {
            var center = new Vector2(corner == 0 || corner == 3 ? r.xMax - radius : r.xMin + radius,
                corner < 2 ? r.yMax - radius : r.yMin + radius);
            return center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        private void Add(VertexHelper vh, Vector2 point, Rect r)
        {
            var vertex = UIVertex.simpleVert;
            vertex.position = point;
            Color tint = color;
            float x = Mathf.InverseLerp(r.xMin, r.xMax, point.x);
            tint.a *= Mathf.Lerp(LeftOpacity, RightOpacity, Mathf.InverseLerp(GradientStart, 1, x));
            vertex.color = tint;
            vh.AddVert(vertex);
        }
    }
}
