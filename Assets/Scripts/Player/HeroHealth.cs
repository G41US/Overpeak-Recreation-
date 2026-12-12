using System;
using UnityEngine;

namespace OverPeak.Player
{
    public sealed class HeroHealth : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float maxHealth = 200f;
        public float CurrentHealth { get; private set; }
        public float MaxHealth => maxHealth;
        public event Action<float, float> HealthChanged;
        public event Action Died;

        private void Awake() => CurrentHealth = maxHealth;

        public void TakeDamage(float amount)
        {
            if (CurrentHealth <= 0f || amount <= 0f) return;
            CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
            HealthChanged?.Invoke(CurrentHealth, maxHealth);
            if (CurrentHealth <= 0f) Died?.Invoke();
        }

        public void Heal(float amount)
        {
            if (CurrentHealth <= 0f || amount <= 0f) return;
            CurrentHealth = Mathf.Min(maxHealth, CurrentHealth + amount);
            HealthChanged?.Invoke(CurrentHealth, maxHealth);
        }

        public void RestoreFullHealth()
        {
            CurrentHealth = maxHealth;
            HealthChanged?.Invoke(CurrentHealth, maxHealth);
        }
    }
}