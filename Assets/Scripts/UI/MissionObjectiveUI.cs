using UnityEngine;
using UnityEngine.UI;
using OverPeakRecreation.Missions;

namespace OverPeak.UI
{
    public sealed class MissionObjectiveUI : MonoBehaviour
    {
        [SerializeField] private MissionProgress missionProgress;
        [SerializeField] private Text missionTitle;
        [SerializeField] private Text missionBriefing;
        [SerializeField] private Text objectiveList;

        private void OnEnable()
        {
            if (missionProgress == null) missionProgress = FindObjectOfType<MissionProgress>();
            if (missionProgress == null) return;
            missionProgress.MissionStarted += OnMissionStarted;
            missionProgress.ObjectiveProgress += OnObjectiveProgress;
            missionProgress.MissionCompleted += OnMissionCompleted;
            if (missionProgress.ActiveMission != null) OnMissionStarted(missionProgress.ActiveMission);
        }

        private void OnDisable()
        {
            if (missionProgress == null) return;
            missionProgress.MissionStarted -= OnMissionStarted;
            missionProgress.ObjectiveProgress -= OnObjectiveProgress;
            missionProgress.MissionCompleted -= OnMissionCompleted;
        }

        private void OnMissionStarted(MissionDefinition mission)
        {
            if (missionTitle != null) missionTitle.text = mission.Title;
            if (missionBriefing != null) missionBriefing.text = mission.Briefing;
            if (objectiveList != null)
            {
                objectiveList.text = "";
                foreach (var objective in mission.Objectives)
                    if (objective != null) objectiveList.text += "• " + objective.Title + " 0/" + objective.RequiredCount + "\n";
            }
        }

        private void OnObjectiveProgress(MissionObjective changed, int current, int required)
        {
            if (objectiveList == null || missionProgress == null || missionProgress.ActiveMission == null) return;
            objectiveList.text = "";
            foreach (var objective in missionProgress.ActiveMission.Objectives)
            {
                if (objective == null) continue;
                int value = objective == changed ? current : 0;
                objectiveList.text += "• " + objective.Title + " " + value + "/" + objective.RequiredCount + "\n";
            }
        }

        private void OnMissionCompleted(MissionDefinition mission)
        {
            if (missionTitle != null) missionTitle.text = mission.Title + " — COMPLETE";
        }
    }
}