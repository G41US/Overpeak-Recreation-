using UnityEngine;

namespace OverPeakRecreation.Missions
{
    [RequireComponent(typeof(Collider))]
    public sealed class MissionGiverInteractable : MonoBehaviour
    {
        [SerializeField] private MissionDefinition mission;
        [SerializeField] private MissionProgress missionProgress;
        [SerializeField] private string prompt = "Accept mission";
        [SerializeField, Min(0.5f)] private float interactionRange = 3.5f;

        public string Prompt => prompt;

        private void Awake()
        {
            if (missionProgress == null) missionProgress = FindObjectOfType<MissionProgress>();
        }

        public bool Interact(Transform interactor)
        {
            if (interactor == null || mission == null || missionProgress == null) return false;
            if (Vector3.Distance(interactor.position, transform.position) > interactionRange) return false;
            return missionProgress.StartMission(mission);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(transform.position, interactionRange);
        }
    }
}