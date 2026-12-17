using UnityEditor;
using UnityEngine;
using OverPeakRecreation.Character;

namespace OverPeak.EditorTools
{
    public static class CharacterCostumeValidator
    {
        [MenuItem("OverPeak/Characters/Validate Selected Costume")]
        public static void ValidateSelected()
        {
            var costume = Selection.activeObject as CharacterCostumeDefinition;
            if (costume == null)
            {
                Debug.LogWarning("Select a CharacterCostumeDefinition asset first.");
                return;
            }

            int errors = 0;
            CheckPiece(costume.TorsoPrefab, "Torso", ref errors);
            CheckPiece(costume.LegsPrefab, "Legs", ref errors);
            CheckPiece(costume.ArmsPrefab, "Arms", ref errors);
            CheckPiece(costume.BootsPrefab, "Boots", ref errors);
            CheckPiece(costume.CapePrefab, "Cape", ref errors);

            if (string.IsNullOrWhiteSpace(costume.CostumeId))
            {
                Debug.LogError("Costume ID is empty.", costume);
                errors++;
            }

            if (errors == 0)
                Debug.Log("Costume validation passed structural checks. Confirm skeleton compatibility, skin weights, materials and Android performance manually.", costume);
            else
                Debug.LogError("Costume validation found " + errors + " issue(s).", costume);
        }

        private static void CheckPiece(GameObject prefab, string label, ref int errors)
        {
            if (prefab == null) return;
            if (prefab.GetComponentInChildren<SkinnedMeshRenderer>(true) == null &&
                prefab.GetComponentInChildren<MeshRenderer>(true) == null)
            {
                Debug.LogError(label + " prefab has no visible renderer.", prefab);
                errors++;
            }
        }
    }
}