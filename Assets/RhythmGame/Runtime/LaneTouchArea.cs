using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace Gonggam.Rhythm
{
    public sealed class LaneTouchArea : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IInitializePotentialDragHandler
    {
        public RhythmGameController Game { get; set; }
        public int Lane { get; set; }
        public void OnPointerDown(PointerEventData eventData)
        {
            // Native touch is handled by the controller; keep this path for mouse/pen only.
            if (eventData is ExtendedPointerEventData pointer && pointer.device is Touchscreen) return;
            if (eventData.button == PointerEventData.InputButton.Left) Game.BeginPointer(-10000 - eventData.pointerId, eventData.position);
        }

        public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData is ExtendedPointerEventData pointer && pointer.device is Touchscreen) return;
            if (eventData.button == PointerEventData.InputButton.Left) Game.MovePointer(-10000 - eventData.pointerId, eventData.position);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData is ExtendedPointerEventData pointer && pointer.device is Touchscreen) return;
            if (eventData.button != PointerEventData.InputButton.Left) return;
            Game.MovePointer(-10000 - eventData.pointerId, eventData.position);
            Game.EndPointer(-10000 - eventData.pointerId);
        }
    }
}
