using System;
using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    // One non-interactive mesh for every visible path, beneath the original note artwork.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LongNoteRibbonGraphic : MaskableGraphic
    {
        private RhythmSession session;
        private double songTime;
        private float approach;

        public void Render(RhythmSession value, double time, float travelTime)
        {
            session = value;
            songTime = time;
            approach = Mathf.Max(0.5f, travelTime);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (session == null) return;
            for (int i = 0; i < session.TotalNotes; i++)
            {
                int endIndex = session.NextInChain(i);
                if (endIndex < 0 || session.IsResolved(endIndex)) continue;
                ChartNote start = session.GetNote(i), end = session.GetNote(endIndex);
                // An unresolved special head/checkpoint is still visible at the judgement
                // row. Keep its outgoing path attached during the late/recovery window.
                // Only trim a consumed start; trimming every start to now detaches the
                // ribbon from the checkpoint that the judgement engine is waiting for.
                double from = start.special && !session.IsResolved(i)
                    ? start.time : Math.Max(start.time, songTime);
                double to = Math.Min(end.time, songTime + approach);
                if (to <= from) continue;
                bool active = session.IsChainActive(i);
                bool tracking = session.IsChainTracking(i);
                if (start.special)
                {
                    DrawSpecial(mesh, start, end, from, to, active, tracking);
                    continue;
                }
                Color tint = active ? (tracking ? new Color(0.25f, 1, 0.82f) : new Color(1, 0.44f, 0.48f))
                    : new Color(0.30f, 0.80f, 1);
                const int samples = 28;
                Vector2 prior = Point(start, end, from);
                float priorWidth = Width(start, end, from, prior.y);
                for (int step = 1; step <= samples; step++)
                {
                    double time = from + (to - from) * step / samples;
                    Vector2 point = Point(start, end, time);
                    float width = Width(start, end, time, point.y);
                    Band(mesh, prior, point, priorWidth * 0.66f, width * 0.66f, -1, 1, WithAlpha(tint, 0.09f));
                    Band(mesh, prior, point, priorWidth * 0.5f, width * 0.5f, -1, 1, WithAlpha(tint, active ? 0.42f : 0.25f));
                    Band(mesh, prior, point, priorWidth * 0.5f, width * 0.5f, -1, -0.88f, WithAlpha(tint, 0.9f));
                    Band(mesh, prior, point, priorWidth * 0.5f, width * 0.5f, 0.88f, 1, WithAlpha(tint, 0.9f));
                    Band(mesh, prior, point, priorWidth * 0.5f, width * 0.5f, -0.045f, 0.045f, new Color(0.8f, 1, 1, 0.5f));
                    prior = point;
                    priorWidth = width;
                }
                // Arrows face the upcoming part of the path and communicate lane changes.
                for (double time = start.time + 0.18; time < end.time; time += 0.28)
                {
                    if (time < from + 0.04 || time > to - 0.04) continue;
                    Vector2 p = Point(start, end, time);
                    Vector2 direction = (Point(start, end, time + 0.03) - p).normalized;
                    Vector2 side = new Vector2(-direction.y, direction.x);
                    float size = Mathf.Max(2, Width(start, end, time, p.y) * 0.24f);
                    Vector2 tip = p + direction * size * 0.5f;
                    Stroke(mesh, p - direction * size * 0.4f - side * size * 0.5f, tip, size * 0.10f, WithAlpha(tint, 0.9f));
                    Stroke(mesh, tip, p - direction * size * 0.4f + side * size * 0.5f, size * 0.10f, WithAlpha(tint, 0.9f));
                }
                if (active && songTime >= start.time && songTime < end.time)
                {
                    Vector2 p = Point(start, end, songTime);
                    float lane = Mathf.Lerp(start.lane, end.lane, (float)((songTime - start.time) / (end.time - start.time)));
                    float radius = Mathf.Lerp(PerspectiveLaneGeometry.NoteDiameter(start.lane, p.y),
                        PerspectiveLaneGeometry.NoteDiameter(end.lane, p.y),
                        (float)((songTime - start.time) / (end.time - start.time))) * .5f;
                    // The held head stays round and aligned with the receiver throughout the path.
                    RhythmCircleMesh.Disc(mesh, rectTransform.rect, p, radius * .8f, WithAlpha(tint, .28f));
                    RhythmCircleMesh.Ring(mesh, rectTransform.rect, p, radius * .8f, 4.5f, Color.white);
                    RhythmCircleMesh.Disc(mesh, rectTransform.rect, p, radius * .2f, Color.white);
                    // Project the same round marker into the character touch area.
                    Vector2 touch = new Vector2(PerspectiveLaneGeometry.PathX(lane, PerspectiveLaneGeometry.TouchFeedbackY),
                        PerspectiveLaneGeometry.TouchFeedbackY);
                    RhythmCircleMesh.Disc(mesh, rectTransform.rect, touch, 27, WithAlpha(tint, .4f));
                    RhythmCircleMesh.Ring(mesh, rectTransform.rect, touch, 27, 3.75f, Color.white);
                }
            }
        }

        private Vector2 Point(ChartNote start, ChartNote end, double time)
        {
            float t = (float)((time - start.time) / (end.time - start.time));
            float lane = Mathf.Lerp(start.Position, end.Position, t);
            return PerspectiveLaneGeometry.TravellingPoint(lane, time, songTime, approach, true);
        }

        private static float Width(ChartNote start, ChartNote end, double time, float y)
        {
            float lane = Mathf.Lerp(start.lane, end.lane, (float)((time - start.time) / (end.time - start.time)));
            return (PerspectiveLaneGeometry.PathX(lane + 0.16f, y) - PerspectiveLaneGeometry.PathX(lane - 0.16f, y))
                * PerspectiveLaneGeometry.NoteVisualScale;
        }

        private void DrawSpecial(VertexHelper mesh, ChartNote start, ChartNote end, double from, double to, bool active, bool tracking)
        {
            Color tint = active && !tracking ? new Color(1, 0.65f, 0.2f) : RhythmNoteGraphic.Gold;
            // Sample the judgement-row corner exactly. A straddling sample otherwise
            // cuts diagonally between the retained checkpoint and the approaching path.
            if (from < songTime && songTime < to)
            {
                DrawSpecialSection(mesh, start, end, from, songTime, tint);
                DrawSpecialSection(mesh, start, end, songTime, to, tint);
            }
            else DrawSpecialSection(mesh, start, end, from, to, tint);
        }

        private void DrawSpecialSection(VertexHelper mesh, ChartNote start, ChartNote end, double from, double to, Color tint)
        {
            Vector2 prior = Point(start, end, from);
            const int samples = 28;
            for (int step = 1; step <= samples; step++)
            {
                Vector2 p = Point(start, end, from + (to - from) * step / samples);
                float width = Mathf.Max(1.5f, PerspectiveLaneGeometry.LaneWidth(start.lane, p.y) * .028f)
                    * PerspectiveLaneGeometry.NoteVisualScale;
                Stroke(mesh, prior, p, width * 2.8f, WithAlpha(tint, 0.12f));
                Stroke(mesh, prior, p, width * 1.35f, new Color(0.22f, 0.12f, 0.015f, 0.9f));
                Stroke(mesh, prior, p, width, tint);
                Stroke(mesh, prior, p, width * 0.24f, new Color(1, 1, 0.74f, 0.9f));
                prior = p;
            }
        }

        private static Color WithAlpha(Color color, float alpha) { color.a = alpha; return color; }

        private void Band(VertexHelper mesh, Vector2 a, Vector2 b, float aw, float bw, float left, float right, Color tint) =>
            Quad(mesh, a + Vector2.right * (aw * left), b + Vector2.right * (bw * left),
                b + Vector2.right * (bw * right), a + Vector2.right * (aw * right), tint);

        private void Stroke(VertexHelper mesh, Vector2 a, Vector2 b, float thickness, Color tint)
        {
            Vector2 delta = (b - a).normalized;
            Vector2 normal = new Vector2(-delta.y, delta.x) * thickness * 0.5f;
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
