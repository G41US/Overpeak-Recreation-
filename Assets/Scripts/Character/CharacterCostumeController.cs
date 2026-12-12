using UnityEngine;

namespace OverPeakRecreation.Character
{
    /// <summary>
    /// Replaces modular costume pieces beneath named sockets on the currently loaded hero.
    /// Costume prefabs must be rig-compatible with the selected hero skeleton.
    /// </summary>
    public sealed class CharacterCostumeController : MonoBehaviour
    {
        [SerializeField] private CharacterAppearanceLoader appearanceLoader;
        [SerializeField] private string torsoSocket = "TorsoCostumeSocket";
        [SerializeField] private string legsSocket = "LegsCostumeSocket";
        [SerializeField] private string armsSocket = "ArmsCostumeSocket";
        [SerializeField] private string bootsSocket = "BootsCostumeSocket";
        [SerializeField] private string capeSocket = "CapeSocket";

        private GameObject torsoInstance, legsInstance, armsInstance, bootsInstance, capeInstance;
        public CharacterCostumeDefinition CurrentCostume { get; private set; }

        public bool Apply(CharacterCostumeDefinition costume)
        {
            if (costume == null || appearanceLoader == null || appearanceLoader.CurrentInstance == null)
            {
                Debug.LogWarning("Cannot apply costume: costume or loaded hero is missing.", this);
                return false;
            }

            Transform root = appearanceLoader.CurrentInstance.transform;
            Transform torso = FindSocket(root, torsoSocket);
            Transform legs = FindSocket(root, legsSocket);
            Transform arms = FindSocket(root, armsSocket);
            Transform boots = FindSocket(root, bootsSocket);
            Transform cape = FindSocket(root, capeSocket);

            if (!HasRequiredSocket(costume.TorsoPrefab, torso, torsoSocket) ||
                !HasRequiredSocket(costume.LegsPrefab, legs, legsSocket) ||
                !HasRequiredSocket(costume.ArmsPrefab, arms, armsSocket) ||
                !HasRequiredSocket(costume.BootsPrefab, boots, bootsSocket) ||
                !HasRequiredSocket(costume.CapePrefab, cape, capeSocket))
                return false;

            torsoInstance = Replace(torsoInstance, costume.TorsoPrefab, torso);
            legsInstance = Replace(legsInstance, costume.LegsPrefab, legs);
            armsInstance = Replace(armsInstance, costume.ArmsPrefab, arms);
            bootsInstance = Replace(bootsInstance, costume.BootsPrefab, boots);
            capeInstance = Replace(capeInstance, costume.CapePrefab, cape);

            ApplyMaterialOverrides(root, costume.MaterialOverrides);
            CurrentCostume = costume;
            return true;
        }

        private static Transform FindSocket(Transform root, string socketName)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == socketName) return child;
            return null;
        }

        private bool HasRequiredSocket(GameObject prefab, Transform socket, string socketName)
        {
            if (prefab != null && socket == null)
            {
                Debug.LogWarning("Costume piece requires missing model socket: " + socketName, this);
                return false;
            }
            return true;
        }

        private static GameObject Replace(GameObject previous, GameObject prefab, Transform socket)
        {
            if (previous != null) Destroy(previous);
            return prefab == null || socket == null ? null : Instantiate(prefab, socket, false);
        }

        private static void ApplyMaterialOverrides(Transform root, Material[] materials)
        {
            if (materials == null || materials.Length == 0) return;
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            foreach (var renderer in renderers)
            {
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length && i < materials.Length; i++)
                    if (materials[i] != null) slots[i] = materials[i];
                renderer.sharedMaterials = slots;
            }
        }
    }
}