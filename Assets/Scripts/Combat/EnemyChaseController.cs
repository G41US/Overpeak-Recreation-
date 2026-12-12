using UnityEngine;
using OverPeakRecreation.Combat;
using OverPeak.Player;

namespace OverPeakRecreation.AI
{
    /// <summary>Prototype enemy combat loop with readable wind-up and recovery windows.</summary>
    [RequireComponent(typeof(Collider))]
    public sealed class EnemyChaseController : MonoBehaviour
    {
        private enum CombatState { Searching, Chasing, WindingUp, Recovering }

        [SerializeField] private Transform target;
        [SerializeField, Min(1f)] private float detectRange = 18f;
        [SerializeField, Min(0.5f)] private float attackRange = 1.8f;
        [SerializeField, Min(0f)] private float moveSpeed = 3.2f;
        [SerializeField, Min(0f)] private float turnSpeed = 8f;
        [SerializeField, Min(0f)] private float attackDamage = 8f;
        [SerializeField, Min(0.1f)] private float attackCooldown = 1.4f;
        [SerializeField, Min(0f)] private float attackWindup = 0.65f;
        [SerializeField, Min(0f)] private float attackRecovery = 0.45f;
        [SerializeField] private Animator animator;
        [SerializeField] private string attackTrigger = "Attack";
        [SerializeField] private string windupParameter = "AttackWindup";

        private CombatState state;
        private float stateEndsAt;
        private float nextAttackTime;

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
        }

        private void Update()
        {
            if (!ResolveTarget()) { state = CombatState.Searching; return; }

            Vector3 delta = target.position - transform.position;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance > detectRange || distance < 0.001f)
            {
                state = CombatState.Searching;
                SetWindup(false);
                return;
            }

            Quaternion facing = Quaternion.LookRotation(delta.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, facing, turnSpeed * Time.deltaTime);

            if (state == CombatState.WindingUp)
            {
                SetWindup(true);
                if (Time.time >= stateEndsAt) PerformAttack();
                return;
            }
            if (state == CombatState.Recovering)
            {
                if (Time.time >= stateEndsAt) state = CombatState.Chasing;
                else return;
            }

            if (distance > attackRange)
            {
                state = CombatState.Chasing;
                transform.position += delta.normalized * (moveSpeed * Time.deltaTime);
            }
            else if (Time.time >= nextAttackTime)
            {
                state = CombatState.WindingUp;
                stateEndsAt = Time.time + attackWindup;
                SetWindup(true);
            }
        }

        private bool ResolveTarget()
        {
            if (target != null) return true;
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) return false;
            target = player.transform;
            return true;
        }

        private void PerformAttack()
        {
            SetWindup(false);
            if (target != null && Vector3.Distance(transform.position, target.position) <= attackRange + 0.35f)
            {
                var health = target.GetComponentInParent<HeroHealth>();
                if (health != null) health.TakeDamage(attackDamage);
                if (animator != null && !string.IsNullOrEmpty(attackTrigger)) animator.SetTrigger(attackTrigger);
            }
            nextAttackTime = Time.time + attackCooldown;
            state = CombatState.Recovering;
            stateEndsAt = Time.time + attackRecovery;
        }

        private void SetWindup(bool value)
        {
            if (animator != null && !string.IsNullOrEmpty(windupParameter))
                animator.SetBool(windupParameter, value);
        }

        private void OnDisable() => SetWindup(false);

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, detectRange);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, attackRange);
        }
    }
}