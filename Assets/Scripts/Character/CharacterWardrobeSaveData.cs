using UnityEngine;

namespace OverPeakRecreation.Character
{
    /// <summary>Persists unlocked costume IDs and the last equipped costume locally on device.</summary>
    public sealed class CharacterWardrobeSaveData : MonoBehaviour
    {
        [SerializeField] private string saveKey = "overpeak.wardrobe.v1";
        [SerializeField] private string startingCostumeId = "vanguard";

        public string EquippedCostumeId { get; private set; }
        private string UnlockedKey => saveKey + ".unlocked";

        private void Awake()
        {
            EquippedCostumeId = PlayerPrefs.GetString(saveKey + ".equipped", startingCostumeId);
        }

        public bool IsUnlocked(string costumeId)
        {
            if (string.IsNullOrWhiteSpace(costumeId)) return false;
            if (costumeId == startingCostumeId) return true;
            string stored = PlayerPrefs.GetString(UnlockedKey, startingCostumeId);
            foreach (string id in stored.Split('|'))
                if (id == costumeId) return true;
            return false;
        }

        public void Unlock(string costumeId)
        {
            if (string.IsNullOrWhiteSpace(costumeId) || IsUnlocked(costumeId)) return;
            string stored = PlayerPrefs.GetString(UnlockedKey, startingCostumeId);
            PlayerPrefs.SetString(UnlockedKey, stored + "|" + costumeId);
            PlayerPrefs.Save();
        }

        public bool SetEquipped(string costumeId)
        {
            if (!IsUnlocked(costumeId)) return false;
            EquippedCostumeId = costumeId;
            PlayerPrefs.SetString(saveKey + ".equipped", costumeId);
            PlayerPrefs.Save();
            return true;
        }

        public void ResetLocalWardrobe()
        {
            PlayerPrefs.DeleteKey(saveKey + ".equipped");
            PlayerPrefs.DeleteKey(UnlockedKey);
            EquippedCostumeId = startingCostumeId;
            PlayerPrefs.Save();
        }
    }
}