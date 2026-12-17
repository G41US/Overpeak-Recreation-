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
            RefreshObjectives();
        }

        private void OnObjectiveProgress(MissionObjective changed, int current, int required) => RefreshObjectives();

        private void RefreshObjectives()
        {
            if (objectiveList == null || missionProgress == null || missionProgress.ActiveMission == null) return;
            objectiveList.text = "";
            var objectives = missionProgress.ActiveMission.Objectives;
            for (int i = 0; i < objectives.Length; i++)
            {
                var objective = objectives[i];
                if (objective == null) continue;
                int value = missionProgress.GetObjectiveProgress(i);
                objectiveList.text += "• " + objective.Title + " " + value + "/" + objective.RequiredCount + "\n";
            }
        }

        private void OnMissionCompleted(MissionDefinition mission)
        {
            if (missionTitle != null) missionTitle.text = mission.Title + " — COMPLETE";
        }
    }
}