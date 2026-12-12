using UnityEngine;
using UnityEngine.EventSystems;
using OverPeak.Input;

namespace OverPeak.UI
{
    public sealed class FlightToggleButton : MonoBehaviour, IPointerDownHandler
    {
        public void OnPointerDown(PointerEventData eventData) => MobileInputBridge.PressFlightToggle();
    }
}