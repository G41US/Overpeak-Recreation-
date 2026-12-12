using UnityEngine;
using UnityEngine.EventSystems;

namespace OverPeak.Input
{
    public sealed class JumpButton : MonoBehaviour, IPointerDownHandler
    {
        public void OnPointerDown(PointerEventData eventData) => MobileInputBridge.PressJump();
    }
}
