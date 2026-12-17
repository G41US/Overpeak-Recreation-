using UnityEngine;
using OverPeakRecreation.World;

namespace OverPeak.Player
{
    [RequireComponent(typeof(HeroHealth))]
    public sealed class HeroRespawnController : MonoBehaviour
    {
        [SerializeField] private float respawnDelay = 2f;
        [SerializeField] private bool disableMovementOnDeath = true;
        private HeroHealth health;
        private ThirdPersonMotor motor;
        private HeroAbilityController abilities;
        private bool respawning;

        private void Awake()
        {
            health = GetComponent<HeroHealth>();
            motor = GetComponent<ThirdPersonMotor>();
            abilities = GetComponent<HeroAbilityController>();
        }

        private void OnEnable()
        {
            if (health == null) health = GetComponent<HeroHealth>();
            health.Died += OnDied;
        }

        private void OnDisable()
        {
            if (health != null) health.Died -= OnDied;
        }

        private void OnDied()
        {
            if (respawning) return;
            respawning = true;
            if (disableMovementOnDeath && motor != null) motor.enabled = false;
            if (abilities != null) abilities.enabled = false;
            Invoke(nameof(Respawn), respawnDelay);
        }

        private void Respawn()
        {
            var checkpoint = GetComponent<PlayerCheckpointSave>();
            if (checkpoint != null) checkpoint.Respawn();
            else
            {
                var controller = GetComponent<CharacterController>();
                if (controller != null) controller.enabled = false;
                transform.SetPositionAndRotation(Vector3.up, Quaternion.identity);
                if (controller != null) controller.enabled = true;
            }
            health.RestoreFullHealth();
            if (motor != null) motor.enabled = true;
            if (abilities != null) abilities.enabled = true;
            respawning = false;
        }
    }
}