using UnityEngine;

namespace OverPeakRecreation.Missions
{
    [RequireComponent(typeof(Collider))]
    public sealed class MissionProgressTrigger : MonoBehaviour
    {
        [SerializeField] private MissionProgress missionProgress;
        [SerializeField] private string objectiveId;
        [SerializeField, Min(1)] private int progressAmount = 1;
        [SerializeField] private bool oneShot = true;
        private bool activated;

        private void Reset()
        {
            var trigger = GetComponent<Collider>();
            trigger.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (activated || !other.CompareTag("Player") || missionProgress == null) return;
            missionProgress.AddProgress(objectiveId, progressAmount);
            if (oneShot) activated = true;
        }
    }
}