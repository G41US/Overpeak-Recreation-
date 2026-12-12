using UnityEngine;
using UnityEngine.Events;

namespace OverPeakRecreation.World
{
    [RequireComponent(typeof(Collider))]
    public sealed class InteractableObject : MonoBehaviour
    {
        [SerializeField] private UnityEvent onInteract;
        [SerializeField] private string prompt = "Interact";
        [SerializeField] private float interactionRange = 3f;
        private Transform player;
        public string Prompt => prompt;

        private void Update()
        {
            if (player == null)
            {
                var found = GameObject.FindGameObjectWithTag("Player");
                if (found != null) player = found.transform;
            }
        }

        public bool CanInteract(Transform interactor)
        {
            return interactor != null && Vector3.Distance(interactor.position, transform.position) <= interactionRange;
        }

        public void Interact(Transform interactor)
        {
            if (CanInteract(interactor)) onInteract?.Invoke();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position, interactionRange);
        }
    }
}