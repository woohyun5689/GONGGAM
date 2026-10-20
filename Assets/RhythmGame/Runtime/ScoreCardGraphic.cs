using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    // Draw the approved chamfered neon frame within the existing score-card bounds.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ScoreCardGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect bounds = rectTransform.rect;
            if (bounds.width <= 0 || bounds.height <= 0) return;
            float scale = Mathf.Min(1, Mathf.Min(bounds.width / 278f, bounds.height / 118f));
            float cut = 14 * scale;

            // A dark glass face keeps the score readable over the music video.
            AddVertex(mesh, bounds.center, new Color32(3, 10, 28, 240));
            for (int i = 0; i < 8; i++)
            {
                Vector2 point = Corner(bounds, cut, i);
                AddVertex(mesh, point, Color.Lerp(new Color32(3, 9, 25, 240),
                    new Color32(8, 27, 65, 240), Mathf.InverseLerp(bounds.yMin, bounds.yMax, point.y)));
            }
            for (int i = 0; i < 8; i++) mesh.AddTriangle(0, i + 1, (i + 1) % 8 + 1);

            // Glow, bright edge, blue bevel and fine inner rim all stay inside the card.
            Ring(mesh, bounds, cut, 0, 1.2f * scale,
                new Color32(20, 110, 255, 45), new Color32(45, 220, 255, 210));
            Ring(mesh, bounds, cut, 1.2f * scale, 2.3f * scale,
                new Color32(183, 249, 255, 255), new Color32(80, 210, 255, 255));
            Ring(mesh, bounds, cut, 2.3f * scale, 5.5f * scale,
                new Color32(12, 126, 249, 245), new Color32(8, 35, 126, 245));
            Ring(mesh, bounds, cut, 5.5f * scale, 6.2f * scale,
                new Color32(48, 198, 255, 220), new Color32(18, 98, 222, 150));
            Ring(mesh, bounds, cut, 6.2f * scale, 9 * scale,
                new Color32(15, 97, 230, 80), new Color32(5, 32, 90, 0));
        }

        private void Ring(VertexHelper mesh, Rect bounds, float cut, float outerInset,
            float innerInset, Color outerColor, Color innerColor)
        {
            Rect outer = Inset(bounds, outerInset), inner = Inset(bounds, innerInset);
            // Offset the diagonal by the same distance as the straight edges.
            float outerCut = Mathf.Max(0, cut - outerInset * (2 - Mathf.Sqrt(2)));
            float innerCut = Mathf.Max(0, cut - innerInset * (2 - Mathf.Sqrt(2)));
            int start = mesh.currentVertCount;
            for (int i = 0; i < 8; i++)
            {
                AddVertex(mesh, Corner(outer, outerCut, i), outerColor);
                AddVertex(mesh, Corner(inner, innerCut, i), innerColor);
            }
            for (int i = 0; i < 8; i++)
            {
                int a = start + i * 2, b = start + (i + 1) % 8 * 2;
                mesh.AddTriangle(a, b, a + 1);
                mesh.AddTriangle(b, b + 1, a + 1);
            }
        }

        private void AddVertex(VertexHelper mesh, Vector2 point, Color tint)
        {
            mesh.AddVert(point, tint * color, Vector2.zero);
        }

        private static Rect Inset(Rect bounds, float amount) => new Rect(
            bounds.xMin + amount, bounds.yMin + amount,
            bounds.width - amount * 2, bounds.height - amount * 2);

        private static Vector2 Corner(Rect bounds, float cut, int index)
        {
            switch (index)
            {
                case 0: return new Vector2(bounds.xMin + cut, bounds.yMax);
                case 1: return new Vector2(bounds.xMax - cut, bounds.yMax);
                case 2: return new Vector2(bounds.xMax, bounds.yMax - cut);
                case 3: return new Vector2(bounds.xMax, bounds.yMin + cut);
                case 4: return new Vector2(bounds.xMax - cut, bounds.yMin);
                case 5: return new Vector2(bounds.xMin + cut, bounds.yMin);
                case 6: return new Vector2(bounds.xMin, bounds.yMin + cut);
                default: return new Vector2(bounds.xMin, bounds.yMax - cut);
            }
        }
    }
}
