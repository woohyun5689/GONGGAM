using UnityEngine;

namespace Gonggam.Rhythm
{
    /// <summary>Only the lower character area within the perspective rails accepts clicks.</summary>
    public sealed class PerspectiveLaneRaycast : MonoBehaviour, ICanvasRaycastFilter
    {
        public int Lane { get; set; }
        public ReferencePlayfieldView View { get; set; }
        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (Lane == 2 && View != null && View.CanGrabCenterCharacter(screenPoint)) return true;
            var rectTransform = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, eventCamera, out Vector2 local))
                return false;
            Rect rect = rectTransform.rect;
            if (rect.width <= 0 || rect.height <= 0) return false;
            Vector2 uv = new Vector2((local.x - rect.xMin) / rect.width, (local.y - rect.yMin) / rect.height);
            return PerspectiveLaneGeometry.TouchLaneAt(PerspectiveLaneGeometry.NormalizedToReference(uv)) == Lane;
        }
    }
}
