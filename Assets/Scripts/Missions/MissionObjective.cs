using UnityEngine;

namespace OverPeakRecreation.Missions
{
    [CreateAssetMenu(fileName = "MissionObjective", menuName = "OverPeak/Missions/Objective")]
    public sealed class MissionObjective : ScriptableObject
    {
        [SerializeField] private string objectiveId;
        [SerializeField] private string title;
        [TextArea] [SerializeField] private string description;
        [SerializeField, Min(1)] private int requiredCount = 1;

        public string ObjectiveId => objectiveId;
        public string Title => title;
        public string Description => description;
        public int RequiredCount => requiredCount;
    }
}