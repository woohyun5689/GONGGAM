using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    // Input and target are projected onto the actual judgement line, not the character's feet.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SpecialJudgementGraphic : MaskableGraphic
    {
        public bool Visible { get; private set; }
        public bool HasTarget { get; private set; }
        public bool Active { get; private set; }
        public bool Holding { get; private set; }
        public bool InRange { get; private set; }
        public float TargetPosition { get; private set; } = 2;
        public float PlayerPosition { get; private set; } = 2;
        public Color FeedbackColor => Holding && HasTarget
            ? (InRange ? new Color(.3f, 1, .73f) : new Color(1, .65f, .2f)) : RhythmNoteGraphic.Gold;
        public string Status => !HasTarget ? "다음 패턴 대기" : !Holding ? "캐릭터를 누르세요" :
            !Active ? "준비 완료 · 자동 시작" : !InRange ?
            (PlayerPosition < TargetPosition ? "오른쪽으로 →" : "← 왼쪽으로") : "누른 채 유지";

        public void Render(RhythmSession session, double time, float preview, float position, bool held)
        {
            Visible = session != null && session.HasSpecialNotes;
            float target = 2;
            bool active = false;
            HasTarget = Visible && session.TryGetSpecialTarget(time, preview, out target, out active);
            TargetPosition = target;
            Active = active;
            PlayerPosition = position;
            Holding = held;
            InRange = HasTarget && (!Active || Mathf.Abs(position - target) <= RhythmSession.SpecialTolerance);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!Visible) return;
            float y = PerspectiveLaneGeometry.JudgementY;
            float left = PerspectiveLaneGeometry.BoundaryX(2, y), right = PerspectiveLaneGeometry.BoundaryX(3, y);
            Color gold = RhythmNoteGraphic.Gold;
            Color dark = new Color(.025f, .045f, .06f, .94f);
            Line(mesh, new Vector2(left, y), new Vector2(right, y), 12, dark);
            Line(mesh, new Vector2(left, y), new Vector2(right, y), 2, new Color(1, 1, 1, .65f));
            foreach (float edge in new[] { left, right })
                Line(mesh, new Vector2(edge, y - 9), new Vector2(edge, y + 9), 3, gold);

            if (HasTarget)
            {
                float a = PerspectiveLaneGeometry.PathX(Active ? Mathf.Max(1.66f, TargetPosition - RhythmSession.SpecialTolerance) : 1.66f, y);
                float b = PerspectiveLaneGeometry.PathX(Active ? Mathf.Min(2.34f, TargetPosition + RhythmSession.SpecialTolerance) : 2.34f, y);
                float x = PerspectiveLaneGeometry.PathX(TargetPosition, y);
                Line(mesh, new Vector2(a, y), new Vector2(b, y), 32, dark);
                Line(mesh, new Vector2(a, y), new Vector2(b, y), 26, new Color(gold.r, gold.g, gold.b, .28f));
                foreach (float dy in new[] { -16f, 16f })
                    Line(mesh, new Vector2(a, y + dy), new Vector2(b, y + dy), 3, gold);
                foreach (float edge in new[] { a, b })
                    Line(mesh, new Vector2(edge, y - 16), new Vector2(edge, y + 16), 4, gold);
                Line(mesh, new Vector2(x, y - 21), new Vector2(x, y - 16), 4, gold);
            }

            float playerX = PerspectiveLaneGeometry.PathX(PlayerPosition, y);
            // A thin tether ties the white cursor to the held body without hiding the note path.
            Line(mesh, new Vector2(playerX, y + 21),
                new Vector2(PerspectiveLaneGeometry.PathX(PlayerPosition, 885), 885),
                2, new Color(1, 1, 1, Holding ? .42f : .18f));
            Vector2 p = new Vector2(playerX, y);
            Diamond(mesh, p, 15, 22, dark);
            Diamond(mesh, p, 12, 18, FeedbackColor);
            Diamond(mesh, p, 7, 12, Color.white);

            if (HasTarget && Active && Holding && !InRange)
            {
                float direction = Mathf.Sign(TargetPosition - PlayerPosition);
                float bodyX = PerspectiveLaneGeometry.PathX(PlayerPosition, 885);
                // Large arrows beside the character keep the instruction near the thumb.
                for (int i = 0; i < 2; i++)
                {
                    Vector2 tip = new Vector2(bodyX + direction * (124 + i * 27), 776);
                    Vector2 upper = tip + new Vector2(-direction * 20, -21);
                    Vector2 lower = tip + new Vector2(-direction * 20, 21);
                    Line(mesh, upper, tip, 12, dark);
                    Line(mesh, tip, lower, 12, dark);
                    Line(mesh, upper, tip, 7, FeedbackColor);
                    Line(mesh, tip, lower, 7, FeedbackColor);
                }
            }
        }

        private void Diamond(VertexHelper mesh, Vector2 p, float x, float y, Color tint) =>
            Quad(mesh, p + Vector2.left * x, p + Vector2.down * y,
                p + Vector2.right * x, p + Vector2.up * y, tint);

        private void Line(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color tint)
        {
            Vector2 delta = (b - a).normalized;
            Vector2 normal = new Vector2(-delta.y, delta.x) * width * .5f;
            Quad(mesh, a - normal, b - normal, b + normal, a + normal, tint);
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
