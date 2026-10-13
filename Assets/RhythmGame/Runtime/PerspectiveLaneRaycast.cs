using UnityEngine;

namespace Gonggam.Rhythm
{
    /// <summary>The visible perspective rails, rather than rectangular slices, define touch lanes.</summary>
    public sealed class PerspectiveLaneRaycast : MonoBehaviour, ICanvasRaycastFilter
    {
        public int Lane { get; set; }
        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            var rectTransform = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, eventCamera, out Vector2 local))
                return false;
            Rect rect = rectTransform.rect;
            if (rect.width <= 0 || rect.height <= 0) return false;
            Vector2 uv = new Vector2((local.x - rect.xMin) / rect.width, (local.y - rect.yMin) / rect.height);
            return PerspectiveLaneGeometry.LaneAt(PerspectiveLaneGeometry.NormalizedToReference(uv)) == Lane;
        }
    }
}
