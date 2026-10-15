using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>
    /// Independently poses a UV region of existing artwork. The mesh deforms, while UVs and source RGB
    /// stay fixed. The bottom edge is the ground anchor, so breathing never slides the feet.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CharacterArtworkGraphic : MaskableGraphic
    {
        public static readonly Rect[] GameplayBounds = {
            new Rect(263, 762, 110, 126), new Rect(535, 758, 98, 129),
            new Rect(764, 686, 141, 204), new Rect(1043, 769, 87, 118),
            new Rect(1307, 769, 93, 119)
        };

        private Texture2D texture;
        private Rect sourceRect;
        private CharacterPose pose = CharacterPose.Rest;
        private int rigIndex = -1;
        private Rect faceRect = new Rect(0.16f, 0.385f, 0.68f, 0.37f);
        private static readonly int ExpressionId = Shader.PropertyToID("_Expression");
        private static readonly int GazeId = Shader.PropertyToID("_Gaze");

        // Negative means the original seated menu artwork. Gameplay uses calibrated shoulder/hip joints.
        public int RigIndex
        {
            get => rigIndex;
            set { if (rigIndex == value) return; rigIndex = value; SetAllDirty(); }
        }
        public Rect FaceRect
        {
            get => faceRect;
            set { if (faceRect == value) return; faceRect = value; SetMaterialDirty(); }
        }
        public Texture2D Texture
        {
            get => texture;
            set { if (texture == value) return; texture = value; SetAllDirty(); }
        }
        public Rect SourceRect
        {
            get => sourceRect;
            set { if (sourceRect == value) return; sourceRect = value; SetVerticesDirty(); }
        }
        public CharacterPose Pose
        {
            get => pose;
            set { if (pose.Equals(value)) return; pose = value; SetVerticesDirty(); SetMaterialDirty(); }
        }
        public override Texture mainTexture => texture != null ? texture : Texture2D.whiteTexture;

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }

        protected override void UpdateMaterial()
        {
            base.UpdateMaterial();
            if (rigIndex < 0 || material == null || !material.HasProperty(ExpressionId)) return;
            // materialForRendering also covers stencil material instances created by a parent UI mask.
            ApplyExpression(material);
            Material rendered = materialForRendering;
            if (rendered != material) ApplyExpression(rendered);
        }

        private void ApplyExpression(Material target)
        {
            target.SetVector(ExpressionId, new Vector4(Mathf.Clamp01(pose.Blink), Mathf.Clamp01(pose.Smile),
                Mathf.Clamp01(pose.MouthOpen), Mathf.Clamp01(pose.Frown)));
            target.SetFloat(GazeId, Mathf.Clamp(pose.Gaze, -1, 1));
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (texture == null || sourceRect.width <= 0 || sourceRect.height <= 0) return;
            int columns = rigIndex >= 0 ? 32 : 12, rows = rigIndex >= 0 ? 40 : 20;
            Rect rect = rectTransform.rect;
            if (rect.width <= 0 || rect.height <= 0) return;
            Color32 tint = color;
            float sx = Mathf.Clamp(pose.ScaleX, 0.88f, 1.12f);
            float sy = Mathf.Clamp(pose.ScaleY, 0.88f, 1.12f);
            float lean = Mathf.Tan(Mathf.Clamp(pose.Lean, -6, 6) * Mathf.Deg2Rad);
            Vector2 motionSize = rigIndex >= 0 ? GameplayBounds[Mathf.Clamp(rigIndex, 0, 4)].size : sourceRect.size;
            if (rigIndex >= 0) motionSize.x = motionSize.y * rect.width / rect.height;
            float pixelX = rect.width / motionSize.x;
            float pixelY = rect.height / motionSize.y;
            float lift = Mathf.Clamp(pose.Lift, -motionSize.y * 0.03f, motionSize.y * 0.16f);
            float tip = Mathf.Clamp(pose.Tip, -motionSize.x * 0.04f, motionSize.x * 0.04f);
            float arms = Mathf.Clamp(pose.Arms, -motionSize.y * 0.035f, motionSize.y * 0.035f);
            for (int row = 0; row <= rows; row++)
            {
                float v = (float)row / rows;
                // Keep the lowermost foot pixels almost rigid while the torso breathes.
                float bodyWeight = Smooth(0.04f, 0.3f, v);
                float crownWeight = Smooth(0.58f, 1, v);
                float bendWeight = v * v;
                float armHeight = Mathf.Max(0, 1 - Mathf.Abs(v - 0.39f) / 0.2f);
                armHeight *= armHeight;
                for (int column = 0; column <= columns; column++)
                {
                    float u = (float)column / columns;
                    float centeredX = (u - 0.5f) * rect.width;
                    float armWeight = Smooth(0.16f, 0.43f, Mathf.Abs(u - 0.5f)) * armHeight;
                    var vertex = UIVertex.simpleVert;
                    vertex.position = new Vector3(
                        rect.center.x + centeredX * Mathf.Lerp(1, sx, bodyWeight) +
                            lean * rect.height * bendWeight + tip * pixelX * crownWeight,
                        rect.yMin + v * rect.height * Mathf.Lerp(1, sy, bodyWeight) +
                            lift * pixelY + arms * pixelY * armWeight);
                    if (rigIndex >= 0)
                    {
                        Vector2 point = Articulate(new Vector2(u, v), motionSize);
                        float weight = Smooth(0.06f, 0.36f, v);
                        float head = Smooth(0.56f, 0.98f, v);
                        // Local joints first, then a restrained torso sway. Face UVs follow this same mesh.
                        vertex.position = new Vector3(rect.center.x + (point.x - 0.5f) * rect.width *
                            Mathf.Lerp(1, sx, weight) + lean * rect.height * v * v + tip * pixelX * head,
                            rect.yMin + point.y * rect.height * Mathf.Lerp(1, sy, weight) + lift * pixelY);
                    }
                    vertex.color = tint;
                    vertex.uv0 = new Vector2((sourceRect.x + u * sourceRect.width) / texture.width,
                        1 - (sourceRect.yMax - v * sourceRect.height) / texture.height);
                    vertex.uv1 = new Vector2(u, v);
                    mesh.AddVert(vertex);
                }
            }
            for (int row = 0; row < rows; row++)
                for (int column = 0; column < columns; column++)
                {
                    int index = row * (columns + 1) + column;
                    mesh.AddTriangle(index, index + columns + 1, index + columns + 2);
                    mesh.AddTriangle(index, index + columns + 2, index + 1);
                }
        }

        private Vector2 Articulate(Vector2 uv, Vector2 size)
        {
            // Blend at the shoulder/hip rather than stretching the whole silhouette. Limiting weights to
            // their original half keeps the opposite hand/foot and the facial surface independent.
            bool left = uv.x < 0.5f;
            float side = left ? -1 : 1;
            float outer = left ? 1 - uv.x : uv.x;
            float shoulderY = rigIndex == 2 ? 0.47f : rigIndex == 0 ? 0.31f : 0.34f;
            var shoulder = new Vector2(left ? 0.26f : 0.74f, shoulderY);
            // Beyond this range the coarse source artwork cannot turn without folding at the armpit.
            float arm = Mathf.Clamp(left ? pose.LeftArm : pose.RightArm, -14, 40);
            Vector2 result = uv;
            // Integrate the joint's smooth rotation field in small steps. A single weighted blend
            // folds the armpit triangles at large raises, producing sharp edges on the hands/body.
            const int armSteps = 24;
            for (int step = 0; step < armSteps; step++)
            {
                float weight = ArmWeight(result, left, shoulderY, rigIndex == 2);
                if (weight <= 0 || arm == 0) break;
                result = Rotate(result, shoulder, arm * side * weight / armSteps, size);
            }
            var hip = new Vector2(left ? 0.35f : 0.65f, 0.15f);
            float footWeight = (1 - Smooth(0.055f, 0.16f, uv.y)) * Smooth(0.50f, 0.57f, outer);
            // Short legs have little room between ankle and belly. Bound combined lift/turn so
            // rapid taps on top of a dance step cannot reverse the visible ankle triangles.
            float swing = Mathf.Clamp(left ? pose.LeftFootSwing : pose.RightFootSwing, -10, 10);
            float footLift = Mathf.Clamp(left ? pose.LeftFoot : pose.RightFoot, 0, 4f);
            result += (Rotate(uv, hip, swing, size) - uv + new Vector2(0, footLift / size.y)) * footWeight;
            return result;
        }

        private static float ArmWeight(Vector2 point, bool left, float shoulderY, bool continuousBody)
        {
            // Lower the gate at the wrist without pulling the inner thigh into the arm joint.
            float outer = left ? 1 - point.x : point.x;
            float wrist = Smooth(0.69f, 0.87f, outer);
            float armFloor = Mathf.Lerp(continuousBody ? 0.30f : 0.20f, continuousBody ? 0.18f : 0.13f, wrist);
            // Protect the rounded belly. Without this anatomical exclusion both arm fields drag
            // the flanks outward and turn the torso into a diamond when the hands are raised.
            float torsoRadius = new Vector2((point.x - 0.5f) / 0.27f,
                (point.y - (continuousBody ? 0.32f : 0.22f)) / (continuousBody ? 0.25f : 0.16f)).magnitude;
            return Smooth(0.63f, 0.83f, outer) * Smooth(armFloor, armFloor + 0.10f, point.y) *
                (1 - Smooth(shoulderY + 0.005f, shoulderY + 0.085f, point.y)) * Smooth(1, 1.65f, torsoRadius);
        }

        private static Vector2 Rotate(Vector2 point, Vector2 pivot, float degrees, Vector2 size)
        {
            Vector2 delta = Vector2.Scale(point - pivot, size);
            float angle = degrees * Mathf.Deg2Rad;
            float s = Mathf.Sin(angle), c = Mathf.Cos(angle);
            return pivot + new Vector2((delta.x * c - delta.y * s) / size.x,
                (delta.x * s + delta.y * c) / size.y);
        }

        private static float Smooth(float from, float to, float value)
        {
            float t = Mathf.Clamp01((value - from) / (to - from));
            return t * t * (3 - 2 * t);
        }
    }
}
