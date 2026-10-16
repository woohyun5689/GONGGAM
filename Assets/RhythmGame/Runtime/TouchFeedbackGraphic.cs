using UnityEngine;
using UnityEngine.UI;

namespace Gonggam.Rhythm
{
    /// <summary>Non-blocking touch bursts that survive menu changes and animate while paused.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class TouchFeedbackGraphic : MaskableGraphic
    {
        // Reuse storage even during rapid multi-touch input; replace the oldest burst at capacity.
        private const int Capacity = 32;
        private readonly Vector2[] points = new Vector2[Capacity];
        private readonly float[] started = new float[Capacity];
        private int first, count;

        public static TouchFeedbackGraphic Create(Canvas canvas)
        {
            var root = new GameObject("Touch feedback", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(canvas.transform, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            var graphic = root.gameObject.AddComponent<TouchFeedbackGraphic>();
            graphic.raycastTarget = false;
            graphic.maskable = false;
            return graphic;
        }

        public void ShowTouch(Vector2 screenPoint)
        {
            if (Screen.width <= 0 || Screen.height <= 0) return;
            if (count == Capacity)
            {
                first = (first + 1) % Capacity;
                count--;
            }
            int index = (first + count++) % Capacity;
            points[index] = new Vector2(screenPoint.x / Screen.width, screenPoint.y / Screen.height);
            started[index] = Time.unscaledTime;
            SetVerticesDirty();
        }

        public void ClearTouches()
        {
            first = count = 0;
            SetVerticesDirty();
        }

        private void LateUpdate()
        {
            if (count == 0) return;
            // Menus and loading panels may move to the front during Update.
            transform.SetAsLastSibling();
            while (count > 0 && Time.unscaledTime - started[first] >= TitleStageView.ExitDuration)
            {
                first = (first + 1) % Capacity;
                count--;
            }
            SetVerticesDirty(); // Also clear the mesh when the final burst expires.
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (count == 0) return;
            Rect viewport = rectTransform.rect;
            // Match the title artwork's uniform cover scale, keeping rings circular on every aspect ratio.
            float scale = Mathf.Max(viewport.width / 1672f, viewport.height / 941f);
            if (scale <= 0) return;
            Vector2 size = new Vector2(1672, 941) * scale;
            Rect reference = new Rect(viewport.center - size * .5f, size);
            for (int i = 0; i < count; i++)
            {
                int index = (first + i) % Capacity;
                Vector2 local = viewport.min + Vector2.Scale(points[index], viewport.size);
                Vector2 point = PerspectiveLaneGeometry.LocalToReference(local, reference);
                TitleStageEffectsGraphic.AppendTap(mesh, reference, point, Time.unscaledTime - started[index]);
            }
        }
    }
}
