using UnityEngine;
using OverPeakRecreation.NPC;

namespace OverPeakRecreation.World
{
    [RequireComponent(typeof(Collider))]
    public sealed class NPCDialogueInteractable : MonoBehaviour
    {
        [SerializeField] private DialogueSequence dialogue;
        [SerializeField] private DialogueUI dialogueUI;
        [SerializeField, Min(0.5f)] private float interactionRange = 3.5f;

        public bool Interact(Transform interactor)
        {
            if (interactor == null || dialogueUI == null || dialogue == null) return false;
            if (Vector3.Distance(interactor.position, transform.position) > interactionRange) return false;
            dialogueUI.Open(dialogue);
            return true;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.75f, 0.15f);
            Gizmos.DrawWireSphere(transform.position, interactionRange);
        }
    }
}