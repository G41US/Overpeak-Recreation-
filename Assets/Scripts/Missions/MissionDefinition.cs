using UnityEngine;

namespace OverPeakRecreation.Missions
{
    [CreateAssetMenu(fileName = "Mission", menuName = "OverPeak/Missions/Mission")]
    public sealed class MissionDefinition : ScriptableObject
    {
        [SerializeField] private string missionId;
        [SerializeField] private string title;
        [TextArea] [SerializeField] private string briefing;
        [SerializeField] private MissionObjective[] objectives;
        [Header("Completion rewards")]
        [SerializeField, Min(0)] private int creditReward;
        [SerializeField] private string costumeUnlockId;

        public string MissionId => missionId;
        public string Title => title;
        public string Briefing => briefing;
        public MissionObjective[] Objectives => objectives;
        public int CreditReward => creditReward;
        public string CostumeUnlockId => costumeUnlockId;
    }
}