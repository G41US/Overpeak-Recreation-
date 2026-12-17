using System;
using UnityEngine;

namespace OverPeakRecreation.Combat
{
    /// <summary>Simple health receiver for enemies and destructible props in the prototype.</summary>
    public sealed class SimpleDamageable : MonoBehaviour, IDamageable
    {
        [SerializeField, Min(1f)] private float maxHealth = 100f;
        [SerializeField] private bool destroyOnZero = true;
        private float health;
        public float Health => health;
        public event Action Died;

        private void Awake() => health = maxHealth;

        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDirection)
        {
            if (health <= 0f || amount <= 0f) return;
            health = Mathf.Max(0f, health - amount);
            if (health <= 0f)
            {
                Died?.Invoke();
                if (destroyOnZero) Destroy(gameObject);
            }
        }
    }
}