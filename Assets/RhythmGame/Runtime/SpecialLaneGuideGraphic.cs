using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    // Stages, centre boundaries and an unobstructed touch guide share the same input geometry.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SpecialLaneGuideGraphic : MaskableGraphic
    {
        public float KeyboardPosition = 2;
        public bool ShowKeyboard;
        public float CharacterPosition = 2;
        public bool CharacterHeld;
        private int highlightLane = -1;
        public int HighlightLane
        {
            get => highlightLane;
            set
            {
                if (highlightLane == value) return;
                highlightLane = value;
                SetVerticesDirty();
            }
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Color gold = LessonTint(RhythmNoteGraphic.Gold, 2);
            for (int lane = 0; lane < 5; lane++)
            {
                Color tint = LessonTint(RhythmNoteGraphic.LaneColor(lane), lane);
                Vector2 center = new Vector2(lane == 2 ? PerspectiveLaneGeometry.PathX(CharacterPosition, 885) :
                    PerspectiveLaneGeometry.CenterX(lane, 885), 850);
                float width = lane == 2 ? 80 : 70;
                for (int i = 0; i < 64; i++)
                {
                    float a = i * Mathf.PI / 32, b = (i + 1) * Mathf.PI / 32;
                    Line(mesh, center + new Vector2(Mathf.Cos(a) * width, Mathf.Sin(a) * 18),
                        center + new Vector2(Mathf.Cos(b) * width, Mathf.Sin(b) * 18), lane == 2 && CharacterHeld ? 5 : 3,
                        new Color(tint.r, tint.g, tint.b, lane == 2 && CharacterHeld ? 1 : 0.68f));
                }
            }
            float yPad = PerspectiveLaneGeometry.SpecialTouchY;
            float left = PerspectiveLaneGeometry.PathX(1.66f, yPad), right = PerspectiveLaneGeometry.PathX(2.34f, yPad);
            Line(mesh, new Vector2(left, yPad), new Vector2(right, yPad), 22, new Color(0.07f, 0.06f, 0.025f, 0.92f));
            Line(mesh, new Vector2(left, yPad), new Vector2(right, yPad), 2, new Color(gold.r, gold.g, gold.b, 0.6f));
            foreach (float position in new[] { 1.66f, 2f, 2.34f })
            {
                float x = PerspectiveLaneGeometry.PathX(position, yPad);
                Line(mesh, new Vector2(x, yPad - 7), new Vector2(x, yPad + 7), 2, gold);
            }
            if (ShowKeyboard)
            {
                float x = PerspectiveLaneGeometry.PathX(KeyboardPosition, yPad);
                Line(mesh, new Vector2(x, yPad - 9), new Vector2(x, yPad + 9), 6, LessonTint(Color.white, 2));
            }
        }
        private Color LessonTint(Color tint, int lane)
        {
            if (HighlightLane < 0 || HighlightLane == lane) return tint;
            return new Color(tint.r * .55f, tint.g * .55f, tint.b * .55f, tint.a);
        }
        private void Line(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color tint)
        {
            Vector2 d = (b - a).normalized;
            Vector2 n = new Vector2(-d.y, d.x) * width * 0.5f;
            int start = mesh.currentVertCount;
            foreach (Vector2 p in new[] { a - n, b - n, b + n, a + n })
                mesh.AddVert(PerspectiveLaneGeometry.ReferenceToLocal(p, rectTransform.rect), tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
