using System;
using UnityEngine;

namespace OverPeakRecreation.Missions
{
    public sealed class MissionProgress : MonoBehaviour
    {
        public event Action<MissionDefinition> MissionStarted;
        public event Action<MissionObjective, int, int> ObjectiveProgress;
        public event Action<MissionDefinition> MissionCompleted;

        public MissionDefinition ActiveMission { get; private set; }
        public int GetObjectiveProgress(int index) => counts != null && index >= 0 && index < counts.Length ? counts[index] : 0;
        private int[] counts;
        private bool completed;

        public bool StartMission(MissionDefinition mission)
        {
            if (mission == null || mission.Objectives == null || mission.Objectives.Length == 0) return false;
            for (int i = 0; i < mission.Objectives.Length; i++)
                if (mission.Objectives[i] == null || string.IsNullOrWhiteSpace(mission.Objectives[i].ObjectiveId) || mission.Objectives[i].RequiredCount < 1)
                    return false;
            ActiveMission = mission;
            counts = new int[mission.Objectives.Length];
            completed = false;
            MissionStarted?.Invoke(mission);
            return true;
        }

        public void AddProgress(string objectiveId, int amount = 1)
        {
            if (ActiveMission == null || completed || amount <= 0) return;
            var objectives = ActiveMission.Objectives;
            for (int i = 0; i < objectives.Length; i++)
            {
                if (objectives[i] == null || objectives[i].ObjectiveId != objectiveId) continue;
                counts[i] = Mathf.Min(objectives[i].RequiredCount, counts[i] + amount);
                ObjectiveProgress?.Invoke(objectives[i], counts[i], objectives[i].RequiredCount);
                CheckComplete();
                return;
            }
        }

        private void CheckComplete()
        {
            for (int i = 0; i < counts.Length; i++)
                if (counts[i] < ActiveMission.Objectives[i].RequiredCount) return;
            completed = true;
            MissionCompleted?.Invoke(ActiveMission);
        }
    }
}