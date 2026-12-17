using UnityEngine;

namespace OverPeakRecreation.Character
{
    [CreateAssetMenu(
        fileName = "CharacterAppearance",
        menuName = "OverPeak/Character/Appearance Definition")]
    public sealed class CharacterAppearanceDefinition : ScriptableObject
    {
        [Header("Model")]
        [SerializeField] private GameObject characterPrefab;
        [SerializeField] private RuntimeAnimatorController animatorController;

        [Header("Attachment points (must exist on the model prefab)")]
        [SerializeField] private string capeSocketName = "CapeSocket";
        [SerializeField] private string backAccessorySocketName = "BackAccessorySocket";

        public GameObject CharacterPrefab => characterPrefab;
        public RuntimeAnimatorController AnimatorController => animatorController;
        public string CapeSocketName => capeSocketName;
        public string BackAccessorySocketName => backAccessorySocketName;
    }
}
