using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    // Uses the same perspective boundaries as hit testing. Decorative labels never intercept input.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class PlayTouchPadsGraphic : MaskableGraphic
    {
        private readonly Dictionary<int, int> contacts = new Dictionary<int, int>();
        private int highlightLane = -1;
        public int HighlightLane
        {
            get => highlightLane;
            set
            {
                int lane = value >= 0 && value < 5 ? value : -1;
                if (highlightLane == lane) return;
                highlightLane = lane;
                SetVerticesDirty();
            }
        }
        public void Press(int pointer, int lane)
        {
            if (lane < 0 || lane >= 5) return;
            contacts[pointer] = lane;
            SetVerticesDirty();
        }
        public void Release(int pointer) { if (contacts.Remove(pointer)) SetVerticesDirty(); }
        public void Clear() { contacts.Clear(); SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            bool lesson = HighlightLane >= 0;
            // Below notes and feedback: dim the road without hiding the timing cues or blocking input.
            if (lesson)
                Quad(mesh, Vector2.zero, new Vector2(PerspectiveLaneGeometry.ReferenceWidth, 0),
                    new Vector2(PerspectiveLaneGeometry.ReferenceWidth, PerspectiveLaneGeometry.ReferenceHeight),
                    new Vector2(0, PerspectiveLaneGeometry.ReferenceHeight), new Color(0, 0, 0, .32f));
            for (int lane = 0; lane < 5; lane++)
            {
                bool highlighted = HighlightLane == lane;
                bool pressed = contacts.ContainsValue(lane) && (!lesson || highlighted);
                Color tint = RhythmNoteGraphic.LaneColor(lane);
                Fill(mesh, lane, PerspectiveLaneGeometry.TouchAreaTopY, 740, 0,
                    new Color(tint.r, tint.g, tint.b, pressed ? .22f : highlighted ? .16f : .055f));
                Fill(mesh, lane, 740, 939, 6, new Color(.035f, .065f, .09f, .96f));
                Fill(mesh, lane, 744, 935, 10,
                    new Color(tint.r, tint.g, tint.b, pressed ? (highlighted ? .48f : .42f) : highlighted ? .34f : .12f));
                Fill(mesh, lane, 740, pressed || highlighted ? 750 : 746, 6,
                    new Color(tint.r, tint.g, tint.b, 1));
                Fill(mesh, lane, 934, 939, 6, new Color(tint.r, tint.g, tint.b, .7f));
                // The rail edges make the complete playable area visible, including the receiver row.
                Edge(mesh, lane, false, tint, pressed || highlighted ? .95f : .35f);
                Edge(mesh, lane, true, tint, pressed || highlighted ? .95f : .35f);
                if (highlighted)
                {
                    PadOutline(mesh, lane, 20, new Color(tint.r, tint.g, tint.b, .12f));
                    PadOutline(mesh, lane, 12, new Color(tint.r, tint.g, tint.b, .22f));
                    PadOutline(mesh, lane, 6, tint);
                    PadOutline(mesh, lane, 2.5f, new Color(1, 1, 1, .9f));
                    // Keep the receiver aligned with the real judgement row and circular on wide screens.
                    if (lane != 2)
                    {
                        var center = new Vector2(PerspectiveLaneGeometry.CenterX(lane, PerspectiveLaneGeometry.JudgementY),
                            PerspectiveLaneGeometry.JudgementY);
                        float radius = PerspectiveLaneGeometry.NoteDiameter(lane, center.y) * .5f;
                        RhythmCircleMesh.Ring(mesh, rectTransform.rect, center, radius + 10, 3, tint);
                        RhythmCircleMesh.Ring(mesh, rectTransform.rect, center, radius, 4, Color.white);
                    }
                }
                else if (lesson)
                    Fill(mesh, lane, 740, 939, 6, new Color(0, 0, 0, .32f));
            }
        }

        private void PadOutline(VertexHelper mesh, int lane, float width, Color tint)
        {
            Fill(mesh, lane, 740, 740 + width, 6, tint);
            Fill(mesh, lane, 939 - width, 939, 6, tint);
            float[] rows = { 740, 800, 939 };
            for (int i = 1; i < rows.Length; i++)
            {
                float top = rows[i - 1], bottom = rows[i];
                float leftTop = PerspectiveLaneGeometry.BoundaryX(lane, top) + 6;
                float leftBottom = PerspectiveLaneGeometry.BoundaryX(lane, bottom) + 6;
                float rightTop = PerspectiveLaneGeometry.BoundaryX(lane + 1, top) - 6;
                float rightBottom = PerspectiveLaneGeometry.BoundaryX(lane + 1, bottom) - 6;
                Quad(mesh, new Vector2(leftTop, top), new Vector2(leftTop + width, top),
                    new Vector2(leftBottom + width, bottom), new Vector2(leftBottom, bottom), tint);
                Quad(mesh, new Vector2(rightTop - width, top), new Vector2(rightTop, top),
                    new Vector2(rightBottom, bottom), new Vector2(rightBottom - width, bottom), tint);
            }
        }

        private void Fill(VertexHelper mesh, int lane, float top, float bottom, float inset, Color tint)
        {
            float split = top < 654 && bottom > 654 ? 654 : top < 800 && bottom > 800 ? 800 : -1;
            if (split > 0)
            {
                Fill(mesh, lane, top, split, inset, tint);
                Fill(mesh, lane, split, bottom, inset, tint);
                return;
            }
            Quad(mesh,
                new Vector2(PerspectiveLaneGeometry.BoundaryX(lane, top) + inset, top),
                new Vector2(PerspectiveLaneGeometry.BoundaryX(lane + 1, top) - inset, top),
                new Vector2(PerspectiveLaneGeometry.BoundaryX(lane + 1, bottom) - inset, bottom),
                new Vector2(PerspectiveLaneGeometry.BoundaryX(lane, bottom) + inset, bottom), tint);
        }

        private void Edge(VertexHelper mesh, int lane, bool right, Color tint, float alpha)
        {
            int edge = lane + (right ? 1 : 0);
            float inset = right ? -6 : 6;
            // Split at the geometry's 800px row so the visible border follows the hit area.
            float[] rows = { PerspectiveLaneGeometry.TouchAreaTopY, 654, 740, 800, 939 };
            tint.a = alpha;
            for (int i = 1; i < rows.Length; i++)
            {
                Vector2 a = new Vector2(PerspectiveLaneGeometry.BoundaryX(edge, rows[i - 1]) + inset, rows[i - 1]);
                Vector2 b = new Vector2(PerspectiveLaneGeometry.BoundaryX(edge, rows[i]) + inset, rows[i]);
                Quad(mesh, a, a + Vector2.right * 2, b + Vector2.right * 2, b, tint);
            }
        }

        private void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint)
        {
            int index = mesh.currentVertCount;
            Rect rect = rectTransform.rect;
            mesh.AddVert(PerspectiveLaneGeometry.ReferenceToLocal(a, rect), tint, Vector2.zero);
            mesh.AddVert(PerspectiveLaneGeometry.ReferenceToLocal(b, rect), tint, Vector2.zero);
            mesh.AddVert(PerspectiveLaneGeometry.ReferenceToLocal(c, rect), tint, Vector2.zero);
            mesh.AddVert(PerspectiveLaneGeometry.ReferenceToLocal(d, rect), tint, Vector2.zero);
            mesh.AddTriangle(index, index + 1, index + 2);
            mesh.AddTriangle(index, index + 2, index + 3);
        }
    }
}
