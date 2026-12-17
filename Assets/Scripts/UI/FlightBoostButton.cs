using UnityEngine;
using UnityEngine.EventSystems;
using OverPeak.Input;

namespace OverPeak.UI
{
    public sealed class FlightBoostButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public void OnPointerDown(PointerEventData eventData) => MobileInputBridge.BoostHeld = true;
        public void OnPointerUp(PointerEventData eventData) => MobileInputBridge.BoostHeld = false;
        public void OnPointerExit(PointerEventData eventData) => MobileInputBridge.BoostHeld = false;
        private void OnDisable() => MobileInputBridge.BoostHeld = false;
    }
}