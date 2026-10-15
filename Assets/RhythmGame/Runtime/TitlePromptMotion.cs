using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>Breathes around the text centre; only the outer letters rise and fall.</summary>
    [RequireComponent(typeof(Text))]
    public sealed class TitlePromptMotion : BaseMeshEffect
    {
        private float scale = 1, edgeLift, brightness = 1;

        public void SetMotion(float newScale, float newEdgeLift, float newBrightness)
        {
            if (Mathf.Approximately(scale, newScale) && Mathf.Approximately(edgeLift, newEdgeLift)
                && Mathf.Approximately(brightness, newBrightness)) return;
            scale = newScale;
            edgeLift = newEdgeLift;
            brightness = newBrightness;
            graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vertices)
        {
            if (!IsActive() || vertices.currentVertCount == 0) return;
            UIVertex vertex = default;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < vertices.currentVertCount; i++)
            {
                vertices.PopulateUIVertex(ref vertex, i);
                min = Vector2.Min(min, vertex.position);
                max = Vector2.Max(max, vertex.position);
            }
            Vector2 centre = (min + max) * .5f;
            float halfWidth = Mathf.Max(1, (max.x - min.x) * .5f);
            for (int i = 0; i < vertices.currentVertCount; i++)
            {
                vertices.PopulateUIVertex(ref vertex, i);
                Vector2 offset = (Vector2)vertex.position - centre;
                float edge = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.22f, 1, Mathf.Abs(offset.x) / halfWidth));
                Vector2 position = centre + offset * scale;
                position.y += Mathf.Sign(offset.x) * edge * edgeLift * scale;
                vertex.position = new Vector3(position.x, position.y, vertex.position.z);
                // Keep the text readable even at the quietest point of the pulse.
                Color tint = vertex.color;
                tint.a *= Mathf.Clamp01(brightness);
                vertex.color = tint;
                vertices.SetUIVertex(vertex, i);
            }
        }
    }
}
