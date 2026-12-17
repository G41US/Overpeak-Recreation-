using UnityEngine;
using OverPeakRecreation.Missions;

namespace OverPeakRecreation.NPC
{
    /// <summary>Simple escort civilian: interact to begin following, then guide them into an extraction trigger.</summary>
    [RequireComponent(typeof(Collider))]
    public sealed class CivilianRescueController : MonoBehaviour
    {
        private enum RescueState { Waiting, Following, Rescued }

        [SerializeField] private Transform followTarget;
        [SerializeField] private string playerTag = "Player";
        [SerializeField, Min(0.5f)] private float interactionRange = 3f;
        [SerializeField, Min(0.5f)] private float followDistance = 2f;
        [SerializeField, Min(0f)] private float moveSpeed = 2.4f;
        [SerializeField, Min(0f)] private float turnSpeed = 6f;
        [SerializeField] private string rescueObjectiveId = "rescue-civilians";
        [SerializeField] private MissionProgress missionProgress;
        [SerializeField] private Animator animator;
        [SerializeField] private string rescuedAnimationTrigger = "Rescued";

        private RescueState state;

        public bool IsFollowing => state == RescueState.Following;
        public bool IsRescued => state == RescueState.Rescued;

        private void Awake()
        {
            if (missionProgress == null) missionProgress = FindObjectOfType<MissionProgress>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
        }

        public bool Interact(Transform interactor)
        {
            if (state != RescueState.Waiting || interactor == null ||
                Vector3.Distance(transform.position, interactor.position) > interactionRange) return false;

            followTarget = interactor;
            state = RescueState.Following;
            return true;
        }

        private void Update()
        {
            if (state != RescueState.Following || followTarget == null) return;

            Vector3 offset = transform.position - followTarget.position;
            offset.y = 0f;
            if (offset.magnitude <= followDistance) return;

            Vector3 destination = followTarget.position + offset.normalized * followDistance;
            Vector3 direction = destination - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f) return;

            transform.position += direction.normalized * (moveSpeed * Time.deltaTime);
            Quaternion facing = Quaternion.LookRotation(direction.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, facing, turnSpeed * Time.deltaTime);
        }

        public bool CompleteRescue()
        {
            if (state != RescueState.Following) return false;
            state = RescueState.Rescued;
            if (missionProgress != null) missionProgress.AddProgress(rescueObjectiveId);
            if (animator != null && !string.IsNullOrEmpty(rescuedAnimationTrigger))
                animator.SetTrigger(rescuedAnimationTrigger);
            return true;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position, interactionRange);
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(transform.position, followDistance);
        }
    }
}
