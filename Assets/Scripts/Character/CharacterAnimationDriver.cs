using UnityEngine;

namespace OverPeakRecreation.Character
{
    /// <summary>
    /// Stable animation parameter contract for the hero rig.
    /// Imported animation controllers should use these exact parameter names.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class CharacterAnimationDriver : MonoBehaviour
    {
        private static readonly int MoveSpeed = Animator.StringToHash("MoveSpeed");
        private static readonly int Grounded = Animator.StringToHash("Grounded");
        private static readonly int VerticalSpeed = Animator.StringToHash("VerticalSpeed");
        private static readonly int Hovering = Animator.StringToHash("Hovering");
        private static readonly int Flying = Animator.StringToHash("Flying");
        private static readonly int FlightBoost = Animator.StringToHash("FlightBoost");
        private static readonly int Attack = Animator.StringToHash("Attack");
        private static readonly int Ability = Animator.StringToHash("Ability");

        [SerializeField] private Animator animator;

        private void Reset() => animator = GetComponent<Animator>();

        public void SetLocomotion(float normalizedSpeed, bool grounded, float verticalSpeed)
        {
            if (animator == null) return;
            animator.SetFloat(MoveSpeed, Mathf.Clamp01(normalizedSpeed));
            animator.SetBool(Grounded, grounded);
            animator.SetFloat(VerticalSpeed, verticalSpeed);
        }

        public void SetFlight(bool hovering, bool flying, bool boosted)
        {
            if (animator == null) return;
            animator.SetBool(Hovering, hovering);
            animator.SetBool(Flying, flying);
            animator.SetBool(FlightBoost, boosted);
        }

        public void TriggerAttack(int abilityIndex = 0)
        {
            if (animator == null) return;
            animator.SetInteger(Ability, abilityIndex);
            animator.SetTrigger(Attack);
        }
    }
}
