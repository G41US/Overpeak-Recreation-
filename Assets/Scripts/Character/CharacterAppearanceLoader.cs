using UnityEngine;

namespace OverPeakRecreation.Character
{
    /// <summary>
    /// Spawns an original/licensed character prefab under the visual anchor.
    /// Gameplay movement remains on the player root.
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

            currentInstance = Instantiate(definition.CharacterPrefab, visualAnchor, false);
            currentInstance.transform.localPosition = Vector3.zero;
            currentInstance.transform.localRotation = Quaternion.identity;
            currentInstance.transform.localScale = Vector3.one;

            Animator animator = currentInstance.GetComponentInChildren<Animator>(true);
            if (animator == null)
            {
                Debug.LogWarning("Character prefab has no Animator; movement will remain unanimated.", currentInstance);
                return;
            }

            if (definition.AnimatorController != null)
                animator.runtimeAnimatorController = definition.AnimatorController;

            CharacterAnimationDriver driver = animator.GetComponent<CharacterAnimationDriver>();
            if (driver == null)
                driver = animator.gameObject.AddComponent<CharacterAnimationDriver>();
        }
    }
}
