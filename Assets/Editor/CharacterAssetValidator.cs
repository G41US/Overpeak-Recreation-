using UnityEditor;
using UnityEngine;

namespace OverPeakRecreation.EditorTools
{
    public static class CharacterAssetValidator
    {
        [MenuItem("OverPeak/Phase 2/Validate Selected Hero Prefab")]
        private static void ValidateSelectedPrefab()
        {
            GameObject selected = Selection.activeObject as GameObject;
            if (selected == null)
            {
                Debug.LogError("Select a hero prefab in the Project window first.");
                return;
            }

            Animator animator = selected.GetComponentInChildren<Animator>(true);
            if (animator == null)
            {
                Debug.LogError("Hero validation failed: no Animator found.", selected);
                return;
            }

            if (animator.avatar == null)
            {
                Debug.LogError("Hero validation failed: Animator has no Avatar.", selected);
                return;
            }

            if (!animator.avatar.isValid || !animator.avatar.isHuman)
            {
                Debug.LogError("Hero validation failed: Avatar is not a valid Humanoid.", selected);
                return;
            }

            SkinnedMeshRenderer[] skinnedMeshes = selected.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (skinnedMeshes.Length == 0)
                Debug.LogWarning("No SkinnedMeshRenderer found. Confirm the character is intentionally static.", selected);

            foreach (SkinnedMeshRenderer renderer in skinnedMeshes)
            {
                if (renderer.sharedMesh == null)
                    Debug.LogError("Skinned mesh renderer has no mesh: " + renderer.name, renderer);
                if (renderer.sharedMaterials.Length == 0)
                    Debug.LogWarning("No materials assigned: " + renderer.name, renderer);
            }

            Debug.Log("Hero prefab validation passed basic Humanoid Avatar checks. Review materials, scale, cape anchors, and animation clips manually.", selected);
        }
    }
}
