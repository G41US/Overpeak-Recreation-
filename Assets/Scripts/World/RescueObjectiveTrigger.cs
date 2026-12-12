using UnityEngine;
using OverPeakRecreation.Missions;

namespace OverPeakRecreation.World
{
    [RequireComponent(typeof(Collider))]
    public sealed class RescueObjectiveTrigger : MonoBehaviour
    {
        [SerializeField] private MissionProgress missionProgress;
        [SerializeField] private string objectiveId = "rescue-civilians";
        [SerializeField] private bool oneShot = true;
        private bool activated;

        private void Reset() => GetComponent<Collider>().isTrigger = true;

        private void OnTriggerEnter(Collider other)
        {
            if (activated || !other.CompareTag("Player") || missionProgress == null) return;
            missionProgress.AddProgress(objectiveId);
            if (oneShot) activated = true;
        }
    }
}