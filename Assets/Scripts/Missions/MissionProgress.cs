using System;
using System.Collections.Generic;
using UnityEngine;

namespace OverPeakRecreation.Missions
{
    public sealed class MissionProgress : MonoBehaviour
    {
        public event Action<MissionDefinition> MissionStarted;
        public event Action<MissionObjective, int, int> ObjectiveProgress;
        public event Action<MissionDefinition> MissionCompleted;

        public MissionDefinition ActiveMission { get; private set; }
        public bool IsMissionActive => ActiveMission != null && !completed;
        public int GetObjectiveProgress(int index) => counts != null && index >= 0 && index < counts.Length ? counts[index] : 0;

        private int[] counts;
        private bool completed;

        public bool StartMission(MissionDefinition mission)
        {
            if (IsMissionActive || !IsValid(mission)) return false;

            ActiveMission = mission;
            counts = new int[mission.Objectives.Length];
            completed = false;
            MissionStarted?.Invoke(mission);
            return true;
        }

        private static bool IsValid(MissionDefinition mission)
        {
            if (mission == null || string.IsNullOrWhiteSpace(mission.MissionId) ||
                mission.Objectives == null || mission.Objectives.Length == 0) return false;

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var objective in mission.Objectives)
            {
                if (objective == null || string.IsNullOrWhiteSpace(objective.ObjectiveId) ||
                    objective.RequiredCount < 1 || !ids.Add(objective.ObjectiveId)) return false;
            }
            return true;
        }

        public void AddProgress(string objectiveId, int amount = 1)
        {
            if (!IsMissionActive || string.IsNullOrWhiteSpace(objectiveId) || amount <= 0) return;

            var objectives = ActiveMission.Objectives;
            for (int i = 0; i < objectives.Length; i++)
            {
                if (objectives[i].ObjectiveId != objectiveId) continue;
                counts[i] = (int)Math.Min(objectives[i].RequiredCount, (long)counts[i] + amount);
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

        public void ClearCompletedMission()
        {
            if (!completed) return;
            ActiveMission = null;
            counts = null;
            completed = false;
        }
    }
}