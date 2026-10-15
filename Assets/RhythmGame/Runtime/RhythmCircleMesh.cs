using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    // Circles in the same reference coordinates as the lanes and note paths.
    internal static class RhythmCircleMesh
    {
        public static void Disc(VertexHelper mesh, Rect rect, Vector2 center, float radius, Color tint, int segments = 48)
        {
            if (radius <= 0 || tint.a <= 0) return;
            int start = mesh.currentVertCount;
            Add(mesh, rect, center, tint);
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2 / segments;
                AddOffset(mesh, rect, center, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, tint);
                if (i > 0) mesh.AddTriangle(start, start + i, start + i + 1);
            }
        }

        public static void Ring(VertexHelper mesh, Rect rect, Vector2 center, float radius, float thickness, Color tint)
        {
            if (radius <= 0 || thickness <= 0 || tint.a <= 0) return;
            const int segments = 64;
            float inner = Mathf.Max(0, radius - thickness);
            int start = mesh.currentVertCount;
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2 / segments;
                Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                AddOffset(mesh, rect, center, direction * radius, tint);
                AddOffset(mesh, rect, center, direction * inner, tint);
                if (i == 0) continue;
                int index = start + i * 2;
                mesh.AddTriangle(index - 2, index, index + 1);
                mesh.AddTriangle(index - 2, index + 1, index - 1);
            }
        }

        private static void Add(VertexHelper mesh, Rect rect, Vector2 point, Color tint) =>
            mesh.AddVert(PerspectiveLaneGeometry.ReferenceToLocal(point, rect), tint, Vector2.zero);

        private static void AddOffset(VertexHelper mesh, Rect rect, Vector2 center, Vector2 offset, Color tint)
        {
            float scale = Mathf.Min(rect.width / 1672, rect.height / 941);
            Vector2 local = PerspectiveLaneGeometry.ReferenceToLocal(center, rect);
            mesh.AddVert(local + new Vector2(offset.x, -offset.y) * scale, tint, Vector2.zero);
        }
    }
}
