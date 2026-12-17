using System;
using UnityEngine;

namespace OverPeak.Player
{
    /// <summary>Small local progression wallet and completed-mission ledger for the offline prototype.</summary>
    public sealed class PlayerProgressionSave : MonoBehaviour
    {
        [SerializeField] private string keyPrefix = "overpeak.progression.v1";
        public int Credits { get; private set; }
        private string CreditsKey => keyPrefix + ".credits";
        private string CompletedKey => keyPrefix + ".completed";

        private void Awake()
        {
            Credits = Mathf.Max(0, PlayerPrefs.GetInt(CreditsKey, 0));
        }

        public void AddCredits(int amount)
        {
            if (amount <= 0) return;
            Credits = (int)Math.Min(int.MaxValue, (long)Credits + amount);
            PlayerPrefs.SetInt(CreditsKey, Credits);
            PlayerPrefs.Save();
        }

        public bool HasCompletedMission(string missionId)
        {
            if (string.IsNullOrWhiteSpace(missionId)) return false;
            string[] ids = PlayerPrefs.GetString(CompletedKey, "").Split('|');
            foreach (string id in ids) if (string.Equals(id, missionId, StringComparison.Ordinal)) return true;
            return false;
        }

        public void RecordMissionComplete(string missionId)
        {
            if (string.IsNullOrWhiteSpace(missionId) || HasCompletedMission(missionId)) return;
            string stored = PlayerPrefs.GetString(CompletedKey, "");
            PlayerPrefs.SetString(CompletedKey, string.IsNullOrEmpty(stored) ? missionId : stored + "|" + missionId);
            PlayerPrefs.Save();
        }
    }
}