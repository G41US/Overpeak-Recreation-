using UnityEngine;
using OverPeakRecreation.Combat;

namespace OverPeakRecreation.Missions
{
    [RequireComponent(typeof(SimpleDamageable))]
    public sealed class EnemyObjectiveReporter : MonoBehaviour
    {
        [SerializeField] private MissionProgress missionProgress;
        [SerializeField] private string objectiveId = "defeat-enemies";
        private SimpleDamageable damageable;

        private void Awake()
        {
            damageable = GetComponent<SimpleDamageable>();
            if (missionProgress == null) missionProgress = FindObjectOfType<MissionProgress>();
        }

        private void OnEnable()
        {
            if (damageable == null) damageable = GetComponent<SimpleDamageable>();
            damageable.Died += ReportDefeat;
        }

        private void OnDisable()
        {
            if (damageable != null) damageable.Died -= ReportDefeat;
        }

        private void ReportDefeat()
        {
            if (missionProgress != null && !string.IsNullOrWhiteSpace(objectiveId))
                missionProgress.AddProgress(objectiveId);
        }
    }
}