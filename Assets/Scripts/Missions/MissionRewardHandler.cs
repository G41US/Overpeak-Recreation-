using UnityEngine;
using OverPeak.Player;
using OverPeakRecreation.Character;

namespace OverPeakRecreation.Missions
{
    /// <summary>Applies a mission's configured one-time rewards when the mission completes.</summary>
    public sealed class MissionRewardHandler : MonoBehaviour
    {
        [SerializeField] private MissionProgress missionProgress;
        [SerializeField] private PlayerProgressionSave progression;
        [SerializeField] private CharacterWardrobeSaveData wardrobe;

        private void Awake()
        {
            if (missionProgress == null) missionProgress = GetComponent<MissionProgress>();
            if (progression == null) progression = GetComponent<PlayerProgressionSave>();
            if (wardrobe == null) wardrobe = GetComponent<CharacterWardrobeSaveData>();
        }

        private void OnEnable()
        {
            if (missionProgress != null) missionProgress.MissionCompleted += GrantRewards;
        }

        private void OnDisable()
        {
            if (missionProgress != null) missionProgress.MissionCompleted -= GrantRewards;
        }

        private void GrantRewards(MissionDefinition mission)
        {
            if (mission == null || progression == null || progression.HasCompletedMission(mission.MissionId)) return;
            progression.AddCredits(mission.CreditReward);
            if (wardrobe != null && !string.IsNullOrWhiteSpace(mission.CostumeUnlockId))
                wardrobe.Unlock(mission.CostumeUnlockId);
            progression.RecordMissionComplete(mission.MissionId);
        }
    }
}