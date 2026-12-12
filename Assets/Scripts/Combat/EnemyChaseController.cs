using UnityEngine;
using OverPeakRecreation.Combat;
using OverPeak.Player;

namespace OverPeakRecreation.AI
{
    /// <summary>Simple local enemy prototype. Uses direct movement; production navigation needs a baked NavMesh.</summary>
    [RequireComponent(typeof(Collider))]
    public sealed class EnemyChaseController : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private float detectRange = 18f;
        [SerializeField] private float attackRange = 1.8f;
        [SerializeField] private float moveSpeed = 3.2f;
        [SerializeField] private float turnSpeed = 8f;
        [SerializeField] private float attackDamage = 8f;
        [SerializeField] private float attackCooldown = 1.4f;
        [SerializeField] private float targetHeight = 1f;
        private float nextAttackTime;

        private void Update()
        {
            if (target == null)
            {
                var player = GameObject.FindGameObjectWithTag("Player");
                if (player != null) target = player.transform;
                if (target == null) return;
            }

            Vector3 delta = target.position - transform.position;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance > detectRange || distance < 0.001f) return;

            Quaternion facing = Quaternion.LookRotation(delta.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, facing, turnSpeed * Time.deltaTime);

            if (distance > attackRange)
                transform.position += delta.normalized * (moveSpeed * Time.deltaTime);
            else if (Time.time >= nextAttackTime)
            {
                nextAttackTime = Time.time + attackCooldown;
                var health = target.GetComponentInParent<HeroHealth>();
                if (health != null) health.TakeDamage(attackDamage);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, detectRange);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, attackRange);
        }
    }
}