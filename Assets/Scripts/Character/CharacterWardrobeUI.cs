using UnityEngine;
using UnityEngine.UI;

namespace OverPeakRecreation.Character
{
    /// <summary>Small runtime wardrobe panel. Assign a catalog, costume controller and UI container.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class CharacterWardrobeUI : MonoBehaviour
    {
        [SerializeField] private CharacterCostumeCatalog catalog;
        [SerializeField] private CharacterCostumeController costumeController;
        [SerializeField] private CharacterWardrobeSaveData saveData;
        [SerializeField] private Transform buttonContainer;
        [SerializeField] private Button buttonPrefab;
        [SerializeField] private Text selectedCostumeLabel;

        private void Start()
        {
            Rebuild();
            if (saveData != null && catalog != null && costumeController != null)
            {
                var saved = catalog.Find(saveData.EquippedCostumeId);
                if (saved != null && saveData.IsUnlocked(saved.CostumeId)) Select(saved);
            }
        }

        public void Rebuild()
        {
            if (catalog == null || costumeController == null || buttonContainer == null || buttonPrefab == null)
            {
                Debug.LogWarning("Wardrobe UI is not fully configured.", this);
                return;
            }

            for (int i = buttonContainer.childCount - 1; i >= 0; i--)
                Destroy(buttonContainer.GetChild(i).gameObject);

            if (catalog.Costumes == null) return;
            foreach (var costume in catalog.Costumes)
            {
                if (costume == null) continue;
                var button = Instantiate(buttonPrefab, buttonContainer);
                bool unlocked = saveData == null || saveData.IsUnlocked(costume.CostumeId);
                button.interactable = unlocked;
                var label = button.GetComponentInChildren<Text>();
                if (label != null) label.text = costume.DisplayName;
                CharacterCostumeDefinition selected = costume;
                button.onClick.AddListener(() => Select(selected));
            }
        }

        private void Select(CharacterCostumeDefinition costume)
        {
            if (!costumeController.Apply(costume)) return;
            if (saveData != null && !saveData.SetEquipped(costume.CostumeId)) return;
            if (selectedCostumeLabel != null)
                selectedCostumeLabel.text = "Equipped: " + costume.DisplayName;
        }
    }
}