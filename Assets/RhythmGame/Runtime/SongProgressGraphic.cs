using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    // The approved artwork supplies the stationary neon frame. This layer replaces
    // its baked fill, so only the cyan channel changes length, never the frame.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SongProgressGraphic : MaskableGraphic
    {
        private float progress;
        public float Progress
        {
            get => progress;
            set
            {
                float next = float.IsNaN(value) || float.IsInfinity(value) ? 0 : Mathf.Clamp01(value);
                if (Mathf.Approximately(progress, next)) return;
                progress = next;
                SetVerticesDirty();
            }
        }

        private static readonly Color[] EmptyColors =
        {
            new Color32(7, 15, 57, 255), new Color32(6, 16, 45, 255),
            new Color32(4, 9, 30, 255), new Color32(7, 23, 57, 255)
        };
        private static readonly Color[] FillColors =
        {
            new Color32(131, 246, 255, 255), new Color32(189, 251, 255, 255),
            new Color32(67, 234, 255, 255), new Color32(0, 189, 233, 255),
            new Color32(0, 181, 238, 255), new Color32(106, 244, 255, 255)
        };

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect bounds = rectTransform.rect;
            if (bounds.width <= 0 || bounds.height <= 0) return;
            // Matches the approved animation's 2172 x 148 crop (source Y 278..426).
            Rect channel = new Rect(bounds.xMin + bounds.width * .0575f,
                bounds.yMax - bounds.height * (.277f + .4865f),
                bounds.width * .8865f, bounds.height * .4865f);
            RoundedBand(mesh, channel, EmptyColors);
            if (progress <= 0) return;
            channel.width *= progress;
            RoundedBand(mesh, channel, FillColors);
        }

        private void RoundedBand(VertexHelper mesh, Rect bounds, Color[] gradient)
        {
            float radius = Mathf.Min(bounds.width, bounds.height) * .5f;
            const int steps = 24;
            for (int i = 0; i < steps; i++)
            {
                float top = (float)i / steps, bottom = (float)(i + 1) / steps;
                float topInset = RoundedInset(top * bounds.height, bounds.height, radius);
                float bottomInset = RoundedInset(bottom * bounds.height, bounds.height, radius);
                int start = mesh.currentVertCount;
                Color topColor = GradientAt(gradient, top) * color;
                Color bottomColor = GradientAt(gradient, bottom) * color;
                mesh.AddVert(new Vector2(bounds.xMin + topInset, bounds.yMax - top * bounds.height), topColor, Vector2.zero);
                mesh.AddVert(new Vector2(bounds.xMax - topInset, bounds.yMax - top * bounds.height), topColor, Vector2.zero);
                mesh.AddVert(new Vector2(bounds.xMax - bottomInset, bounds.yMax - bottom * bounds.height), bottomColor, Vector2.zero);
                mesh.AddVert(new Vector2(bounds.xMin + bottomInset, bounds.yMax - bottom * bounds.height), bottomColor, Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start, start + 2, start + 3);
            }
        }

        private static float RoundedInset(float y, float height, float radius)
        {
            float distance = Mathf.Max(0, radius - Mathf.Min(y, height - y));
            return radius - Mathf.Sqrt(Mathf.Max(0, radius * radius - distance * distance));
        }

        private static Color GradientAt(Color[] colors, float t)
        {
            float position = t * (colors.Length - 1);
            int index = Mathf.Min(colors.Length - 2, Mathf.FloorToInt(position));
            return Color.Lerp(colors[index], colors[index + 1], position - index);
        }
    }
}
