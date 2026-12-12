using UnityEngine;
using UnityEngine.EventSystems;

namespace OverPeak.UI
{
    public sealed class HeroAbilityButton : MonoBehaviour, IPointerDownHandler
    {
        public enum ActionType { ChargePunch, ToggleLaser, ToggleTelekinesis, ThrowTelekinesis }
        [SerializeField] private OverPeak.Player.HeroAbilityController abilities;
        [SerializeField] private ActionType action;

        public void Configure(OverPeak.Player.HeroAbilityController controller, ActionType actionType)
        {
            abilities = controller;
            action = actionType;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (abilities == null) return;
            switch (action)
            {
                case ActionType.ChargePunch: abilities.ChargePunch(); break;
                case ActionType.ToggleLaser: abilities.ToggleLaser(); break;
                case ActionType.ToggleTelekinesis: abilities.ToggleTelekinesis(); break;
                case ActionType.ThrowTelekinesis: abilities.ThrowTelekinesisObject(); break;
            }
        }
    }
}