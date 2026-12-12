using UnityEngine;
using UnityEngine.UI;
using OverPeak.Player;

namespace OverPeak.UI
{
    public sealed class HeroHealthBarUI : MonoBehaviour
    {
        [SerializeField] private HeroHealth health;
        [SerializeField] private Slider slider;
        [SerializeField] private Text valueLabel;

        private void OnEnable()
        {
            if (health == null) health = FindObjectOfType<HeroHealth>();
            if (health != null) health.HealthChanged += Refresh;
            Refresh(health != null ? health.CurrentHealth : 0f, health != null ? health.MaxHealth : 1f);
        }

        private void OnDisable()
        {
            if (health != null) health.HealthChanged -= Refresh;
        }

        private void Refresh(float current, float maximum)
        {
            if (slider != null)
            {
                slider.minValue = 0f;
                slider.maxValue = Mathf.Max(1f, maximum);
                slider.value = current;
            }
            if (valueLabel != null)
                valueLabel.text = Mathf.CeilToInt(current) + " / " + Mathf.CeilToInt(maximum);
        }
    }
}