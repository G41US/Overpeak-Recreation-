using UnityEngine;

namespace OverPeakRecreation.Character
{
    /// <summary>
    /// Spawns a licensed/original character prefab under a stable visual anchor.
    /// Keep gameplay movement on the root object; imported model scale and rig offsets
    /// should be corrected on the prefab, not by changing the CharacterController.
    /// </summary>
    public sealed class CharacterAppearanceLoader : MonoBehaviour
    {
        [SerializeField] private Transform visualAnchor;
        [SerializeField] private CharacterAppearanceDefinition appearance;
        [SerializeField] private bool loadOnStart = true;

        private GameObject currentInstance;

        public GameObject CurrentInstance => currentInstance;

        private void Start()
        {
            if (loadOnStart && appearance != null)
                Apply(appearance);
        }

        public void Apply(CharacterAppearanceDefinition definition)
        {
            if (definition == null || definition.CharacterPrefab == null)
            {
                Debug.LogWarning("Character appearance is missing a prefab.", this);
                return;
            }

            if (visualAnchor == null)
            {
                Debug.LogWarning("Character visual anchor is not assigned.", this);
                return;
            }

            if (currentInstance != null)
                Destroy(currentInstance);

            currentInstance = Instantiate(
                definition.CharacterPrefab,
                visualAnchor,
                false);

            currentInstance.transform.localPosition = Vector3.zero;
            currentInstance.transform.localRotation = Quaternion.identity;
            currentInstance.transform.localScale = Vector3.one;

            var animator = currentInstance.GetComponentInChildren<Animator>(true);
            if (animator != null && definition.AnimatorController != null)
                animator.runtimeAnimatorController = definition.AnimatorController;
        }
    }
}
