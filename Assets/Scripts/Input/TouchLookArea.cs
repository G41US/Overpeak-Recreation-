using UnityEngine;
using UnityEngine.EventSystems;

namespace OverPeak.Input
{
    public sealed class TouchLookArea : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        [SerializeField] private float sensitivity = 0.12f;
        private int _pointerId = int.MinValue;
        private Vector2 _lastPosition;

        public void OnPointerDown(PointerEventData eventData)
        {
            _pointerId = eventData.pointerId;
            _lastPosition = eventData.position;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId != _pointerId) return;
            Vector2 delta = eventData.position - _lastPosition;
            _lastPosition = eventData.position;
            MobileInputBridge.Look += delta * sensitivity;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId == _pointerId)
                _pointerId = int.MinValue;
        }
    }
}
