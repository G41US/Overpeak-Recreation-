using UnityEngine;
using OverPeak.Player;

namespace OverPeakRecreation.World
{
    [RequireComponent(typeof(Collider))]
    public sealed class HealthPickup : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float healAmount = 35f;
        [SerializeField] private bool destroyOnPickup = true;

        private void Reset() => GetComponent<Collider>().isTrigger = true;

        private void OnTriggerEnter(Collider other)
        {
            if (!other.CompareTag("Player")) return;
            var health = other.GetComponentInParent<HeroHealth>();
            if (health == null || health.CurrentHealth >= health.MaxHealth) return;
            health.Heal(healAmount);
            if (destroyOnPickup) Destroy(gameObject);
        }
    }
}