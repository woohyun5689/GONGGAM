using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gonggam.Rhythm
{
    /// <summary>Independent body artwork above static floor rings; input stays on the existing lane areas.</summary>
    public sealed class GameplayCharacterView : IDisposable
    {
        // The identity atlas includes the original eyewear, brows, lips and character-specific eyes.
        // Pixel bounds use a small gutter around each figure; the blink frame is registered separately.
        private static readonly Rect[] FrontBounds = {
            new Rect(139, 235, 268, 488), new Rect(465, 190, 317, 533),
            new Rect(798, 5, 571, 718), new Rect(1402, 221, 285, 502),
            new Rect(1768, 275, 306, 448)
        };
        private static readonly Rect[] BlinkBounds = {
            new Rect(137, 231, 267, 485), new Rect(459, 187, 317, 529),
            new Rect(790, 4, 568, 712), new Rect(1389, 218, 283, 498),
            new Rect(1751, 272, 306, 444)
        };
        // Centers and radii in the base atlas's top-left pixel coordinates.
        private static readonly Vector4[] EyeA = {
            new Vector4(270, 480, 46, 49), new Vector4(582, 467, 51, 56),
            Vector4.zero, new Vector4(1489, 462, 49, 67), new Vector4(1875, 480, 42, 35)
        };
        private static readonly Vector4[] EyeB = {
            Vector4.zero, new Vector4(668, 466, 51, 56), Vector4.zero,
            new Vector4(1567, 462, 49, 67), new Vector4(1941, 481, 44, 42)
        };
        private static readonly Vector4[] Mouth = {
            new Vector4(272, 554, 38, 44), new Vector4(627, 521, 62, 40),
            new Vector4(1087, 466, 208, 132), new Vector4(1539, 526, 76, 46),
            new Vector4(1908, 538, 38, 46)
        };
        private readonly CharacterArtworkGraphic[] graphics = new CharacterArtworkGraphic[5];
        private readonly Material[] faceMaterials = new Material[5];
        private readonly CharacterAnimationState[] states = new CharacterAnimationState[5];
        private readonly bool[] heldLanes = new bool[5];
        private readonly List<int> chainStarts = new List<int>();
        private readonly HashSet<int> missedChains = new HashSet<int>();
        private RhythmSession trackedSession;
        private Vector2 centerAnchorMin, centerAnchorMax;
        public RectTransform Root { get; }

        public GameplayCharacterView(Transform parent)
        {
            Texture2D texture = Resources.Load<Texture2D>("Rhythm/Characters/IdentityBodies");
            Texture2D blink = Resources.Load<Texture2D>("Rhythm/Characters/IdentityBlink");
            Shader shader = Resources.Load<Shader>("Rhythm/CharacterFace");
            if (texture == null || blink == null || shader == null)
                throw new InvalidOperationException("The front character atlas or expression shader is missing.");
            Root = new GameObject("Animated characters", typeof(RectTransform)).GetComponent<RectTransform>();
            Root.SetParent(parent, false);
            Root.anchorMin = Vector2.zero;
            Root.anchorMax = Vector2.one;
            Root.offsetMin = Root.offsetMax = Vector2.zero;
            for (int lane = 0; lane < graphics.Length; lane++)
            {
                Rect bounds = CharacterArtworkGraphic.GameplayBounds[lane];
                // Leave a dedicated caption row below the characters inside the touch pads.
                bounds.height *= lane == 2 ? .72f : .85f;
                bounds.y = 850 - bounds.height;
                Rect source = FrontBounds[lane];
                // Preserve the artwork's aspect, original lane centre and planted ground position.
                float width = bounds.height * source.width / source.height;
                bounds = new Rect(PerspectiveLaneGeometry.CenterX(lane, 885) - width * 0.5f, bounds.y, width, bounds.height);
                var rect = new GameObject("Character " + (lane + 1), typeof(RectTransform)).GetComponent<RectTransform>();
                rect.SetParent(Root, false);
                rect.pivot = new Vector2(0.5f, 0);
                rect.anchorMin = rect.anchorMax = new Vector2(bounds.center.x / 1672, 1 - bounds.yMax / 941);
                rect.anchoredPosition = Vector2.zero;
                rect.sizeDelta = bounds.size;
                var graphic = rect.gameObject.AddComponent<CharacterArtworkGraphic>();
                graphic.Texture = texture;
                graphic.SourceRect = new Rect(source.x / 2172f * texture.width,
                    source.y / 724f * texture.height, source.width / 2172f * texture.width,
                    source.height / 724f * texture.height);
                graphic.RigIndex = lane;
                faceMaterials[lane] = new Material(shader) { name = "Character " + (lane + 1) + " expression" };
                Material face = faceMaterials[lane];
                face.SetTexture("_BlinkTex", blink);
                face.SetVector("_SourceRect", AtlasUv(source));
                face.SetVector("_BlinkRect", AtlasUv(BlinkBounds[lane]));
                face.SetVector("_EyeA", LocalFeature(EyeA[lane], source));
                face.SetVector("_EyeB", LocalFeature(EyeB[lane], source));
                face.SetVector("_MouthRect", LocalFeature(Mouth[lane], source));
                // The generated closed-eye patch omits pink's separate eyebrow; preserve its base pixels.
                face.SetVector("_BrowRect", lane == 3 ? LocalFeature(new Vector4(1584, 416, 46, 30), source) : Vector4.zero);
                face.SetFloat("_BlinkMode", lane == 2 ? 0 : lane == 0 || lane == 4 ? 1 : 2);
                graphic.material = faceMaterials[lane];
                graphic.raycastTarget = false;
                graphic.Pose = CharacterPose.Rest;
                graphic.SetAllDirty();
                graphics[lane] = graphic;
                states[lane] = new CharacterAnimationState();
            }
            centerAnchorMin = graphics[2].rectTransform.anchorMin;
            centerAnchorMax = graphics[2].rectTransform.anchorMax;
        }

        public Rect CenterGrabBounds
        {
            get
            {
                RectTransform rect = graphics[2].rectTransform;
                Vector2 min = PerspectiveLaneGeometry.LocalToReference(
                    Root.InverseTransformPoint(rect.TransformPoint(rect.rect.min)), Root.rect);
                Vector2 max = PerspectiveLaneGeometry.LocalToReference(
                    Root.InverseTransformPoint(rect.TransformPoint(rect.rect.max)), Root.rect);
                return Rect.MinMaxRect(min.x - 8, max.y - 8, max.x + 8, min.y + 8);
            }
        }

        public void SetLessonHighlight(int lane)
        {
            for (int i = 0; i < graphics.Length; i++)
                graphics[i].color = lane < 0 || lane == i ? Color.white : new Color(.55f, .55f, .55f, 1);
        }

        public void SetCenterPosition(float position)
        {
            float shift = (PerspectiveLaneGeometry.PathX(Mathf.Clamp(position, 1.66f, 2.34f), 885) -
                PerspectiveLaneGeometry.CenterX(2, 885)) / PerspectiveLaneGeometry.ReferenceWidth;
            graphics[2].rectTransform.anchorMin = centerAnchorMin + Vector2.right * shift;
            graphics[2].rectTransform.anchorMax = centerAnchorMax + Vector2.right * shift;
        }

        private static Vector4 AtlasUv(Rect pixels) => new Vector4(pixels.x / 2172f,
            1 - pixels.yMax / 724f, pixels.width / 2172f, pixels.height / 724f);

        private static Vector4 LocalFeature(Vector4 pixels, Rect source) => pixels == Vector4.zero ? Vector4.zero :
            new Vector4((pixels.x - source.x) / source.width, (source.yMax - pixels.y) / source.height,
                pixels.z / source.width, pixels.w / source.height);

        public CharacterPose PoseAt(int lane) => graphics[lane].Pose;
        public CharacterAnimationPhase PhaseAt(int lane, double time) => states[lane].PhaseAt(time);

        public void React(HitResult result, RhythmSession session, double time)
        {
            if (session == null || result.NoteIndex < 0 || result.Judgement == Judgement.None) return;
            TrackSession(session);
            ChartNote note = session.GetNote(result.NoteIndex);
            if (result.Judgement == Judgement.Miss)
            {
                // Breaking one hold resolves all of its remaining checkpoints in the same callback stack.
                if (note.chainId > 0 && !missedChains.Add(note.chainId)) return;
                states[note.lane].Miss(time);
            }
            else if (session.PreviousInChain(result.NoteIndex) < 0)
            {
                states[note.lane].Hit(time);
            }
        }

        public void Tick(RhythmSession session, double time, float bpm, bool playing)
        {
            // No unscaled clock or asynchronous tweens: pausing preserves the exact rendered pose.
            if (!playing) return;
            TrackSession(session);
            Array.Clear(heldLanes, 0, heldLanes.Length);
            if (session != null)
            {
                foreach (int start in chainStarts)
                {
                    if (!session.IsChainTracking(start)) continue;
                    int node = start;
                    int next = session.NextInChain(node);
                    while (next >= 0 && time > session.GetNote(next).time)
                    {
                        node = next;
                        next = session.NextInChain(node);
                    }
                    ChartNote from = session.GetNote(node);
                    float position = from.lane;
                    if (next >= 0)
                    {
                        ChartNote to = session.GetNote(next);
                        position = Mathf.Lerp(from.lane, to.lane, (float)((time - from.time) / (to.time - from.time)));
                    }
                    heldLanes[Mathf.Clamp(Mathf.RoundToInt(position), 0, 4)] = true;
                }
            }
            for (int lane = 0; lane < states.Length; lane++)
            {
                states[lane].SetHolding(heldLanes[lane], time);
                graphics[lane].Pose = states[lane].Evaluate(time, bpm, lane);
            }
        }

        public void Reset()
        {
            SetCenterPosition(2);
            trackedSession = null;
            chainStarts.Clear();
            missedChains.Clear();
            Array.Clear(heldLanes, 0, heldLanes.Length);
            for (int lane = 0; lane < states.Length; lane++)
            {
                states[lane].Reset();
                graphics[lane].Pose = CharacterPose.Rest;
            }
        }

        public void Dispose()
        {
            foreach (Material face in faceMaterials)
                if (face != null) UnityEngine.Object.Destroy(face);
        }

        private void TrackSession(RhythmSession session)
        {
            if (trackedSession == session) return;
            // Callers normally BeginRun first, but session replacement must also clear old reactions.
            Reset();
            trackedSession = session;
            if (session == null) return;
            for (int i = 0; i < session.TotalNotes; i++)
                if (session.PreviousInChain(i) < 0 && session.NextInChain(i) >= 0) chainStarts.Add(i);
        }
    }
}
