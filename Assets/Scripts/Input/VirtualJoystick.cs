using UnityEngine;
using UnityEngine.EventSystems;

namespace OverPeak.Input
{
    public sealed class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        [SerializeField] private RectTransform background;
        [SerializeField] private RectTransform handle;
        [SerializeField, Range(0.1f, 1f)] private float handleRange = 0.65f;

        private void Awake()
        {
            if (background == null) background = transform as RectTransform;
        }

        public void OnPointerDown(PointerEventData eventData) => OnDrag(eventData);

        public void OnDrag(PointerEventData eventData)
        {
            if (background == null || handle == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    background, eventData.position, eventData.pressEventCamera, out Vector2 local))
                return;

            Vector2 half = background.rect.size * 0.5f;
            Vector2 normalized = new Vector2(
                half.x > 0 ? local.x / half.x : 0,
                half.y > 0 ? local.y / half.y : 0);
            MobileInputBridge.Move = Vector2.ClampMagnitude(normalized, 1f);
            handle.anchoredPosition = MobileInputBridge.Move * (Mathf.Min(half.x, half.y) * handleRange);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            MobileInputBridge.Move = Vector2.zero;
            if (handle != null) handle.anchoredPosition = Vector2.zero;
        }
    }
}
