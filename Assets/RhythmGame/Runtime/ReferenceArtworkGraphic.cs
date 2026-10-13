using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>Draws UVs directly from the supplied artwork without making derivative sprite files.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ReferenceArtworkGraphic : MaskableGraphic
    {
        public Texture2D Artwork { get; set; }
        public Rect SourcePixels { get; set; } = new Rect(0, 0, 1672, 941);
        public bool Highway { get; set; }
        public float StartY { get; set; }
        public float EdgeInset { get; set; }
        private Vector2[] normalizedOutline;

        /// <summary>
        /// Optional convex cutout, using top-left-origin 0..1 coordinates within SourcePixels.
        /// Points must follow the perimeter in order. This removes neighboring baked rails without changing source RGB.
        /// </summary>
        public Vector2[] NormalizedOutline
        {
            get => normalizedOutline;
            set
            {
                normalizedOutline = value;
                SetVerticesDirty();
            }
        }
        public override Texture mainTexture => Artwork != null ? Artwork : Texture2D.whiteTexture;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect rect = rectTransform.rect;
            if (!Highway)
            {
                if (normalizedOutline != null && normalizedOutline.Length >= 3)
                    AddOutline(vh, rect, SourcePixels);
                else
                    AddQuad(vh, rect.min, rect.max, SourcePixels, 0);
                return;
            }
            const float step = 8;
            int index = 0;
            for (float y0 = StartY; y0 < PerspectiveLaneGeometry.ReferenceHeight; y0 += step)
            {
                float y1 = Mathf.Min(y0 + step, PerspectiveLaneGeometry.ReferenceHeight);
                float x00 = Mathf.Max(0, PerspectiveLaneGeometry.BoundaryX(0, y0) + EdgeInset);
                float x01 = Mathf.Min(PerspectiveLaneGeometry.ReferenceWidth, PerspectiveLaneGeometry.BoundaryX(5, y0) - EdgeInset);
                float x10 = Mathf.Max(0, PerspectiveLaneGeometry.BoundaryX(0, y1) + EdgeInset);
                float x11 = Mathf.Min(PerspectiveLaneGeometry.ReferenceWidth, PerspectiveLaneGeometry.BoundaryX(5, y1) - EdgeInset);
                AddVertex(vh, rect, new Vector2(x00, y0));
                AddVertex(vh, rect, new Vector2(x01, y0));
                AddVertex(vh, rect, new Vector2(x11, y1));
                AddVertex(vh, rect, new Vector2(x10, y1));
                vh.AddTriangle(index, index + 1, index + 2);
                vh.AddTriangle(index, index + 2, index + 3);
                index += 4;
            }
        }

        private void AddOutline(VertexHelper vh, Rect rect, Rect source)
        {
            for (int i = 0; i < normalizedOutline.Length; i++)
            {
                Vector2 point = normalizedOutline[i];
                Vector2 sourcePoint = new Vector2(source.xMin + point.x * source.width,
                    source.yMin + point.y * source.height);
                var vertex = UIVertex.simpleVert;
                vertex.position = new Vector3(rect.xMin + point.x * rect.width,
                    rect.yMax - point.y * rect.height);
                vertex.color = color;
                vertex.uv0 = PerspectiveLaneGeometry.ReferenceToNormalized(sourcePoint);
                vertex.uv1 = new Vector2(point.x, 1f - point.y);
                vh.AddVert(vertex);
            }
            for (int i = 1; i < normalizedOutline.Length - 1; i++)
                vh.AddTriangle(0, i, i + 1);
        }

        private void AddVertex(VertexHelper vh, Rect rect, Vector2 point)
        {
            Vector2 uv = PerspectiveLaneGeometry.ReferenceToNormalized(point);
            var v = UIVertex.simpleVert;
            v.position = new Vector3(rect.xMin + uv.x * rect.width, rect.yMin + uv.y * rect.height);
            v.color = color;
            v.uv0 = uv;
            vh.AddVert(v);
        }

        private void AddQuad(VertexHelper vh, Vector2 min, Vector2 max, Rect source, int index)
        {
            Vector2 uvMin = new Vector2(source.xMin / 1672f, 1 - source.yMax / 941f);
            Vector2 uvMax = new Vector2(source.xMax / 1672f, 1 - source.yMin / 941f);
            Vector2[] positions = { min, new Vector2(min.x, max.y), max, new Vector2(max.x, min.y) };
            Vector2[] uvs = { uvMin, new Vector2(uvMin.x, uvMax.y), uvMax, new Vector2(uvMax.x, uvMin.y) };
            Vector2[] local = { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            for (int i = 0; i < 4; i++)
            {
                var v = UIVertex.simpleVert;
                v.position = positions[i];
                v.color = color;
                v.uv0 = uvs[i];
                v.uv1 = local[i];
                vh.AddVert(v);
            }
            vh.AddTriangle(index, index + 1, index + 2);
            vh.AddTriangle(index, index + 2, index + 3);
        }
    }
}
