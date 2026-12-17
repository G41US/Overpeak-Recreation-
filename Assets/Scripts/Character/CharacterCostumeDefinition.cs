using UnityEngine;

namespace OverPeakRecreation.Character
{
    [CreateAssetMenu(fileName = "CharacterCostume", menuName = "OverPeak/Character/Costume Definition")]
    public sealed class CharacterCostumeDefinition : ScriptableObject
    {
        [SerializeField] private string costumeId = "costume_id";
        [SerializeField] private string displayName = "New Costume";
        [TextArea] [SerializeField] private string description;
        [SerializeField] private GameObject torsoPrefab;
        [SerializeField] private GameObject legsPrefab;
        [SerializeField] private GameObject armsPrefab;
        [SerializeField] private GameObject bootsPrefab;
        [SerializeField] private GameObject capePrefab;
        [SerializeField] private Material[] materialOverrides;

        public string CostumeId => costumeId;
        public string DisplayName => displayName;
        public string Description => description;
        public GameObject TorsoPrefab => torsoPrefab;
        public GameObject LegsPrefab => legsPrefab;
        public GameObject ArmsPrefab => armsPrefab;
        public GameObject BootsPrefab => bootsPrefab;
        public GameObject CapePrefab => capePrefab;
        public Material[] MaterialOverrides => materialOverrides;
    }
}