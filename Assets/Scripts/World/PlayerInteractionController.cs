using UnityEngine;
using UnityEngine.InputSystem;
using OverPeakRecreation.Missions;

namespace OverPeakRecreation.World
{
    public sealed class PlayerInteractionController : MonoBehaviour
    {
        [SerializeField] private Camera viewCamera;
        [SerializeField] private float interactDistance = 3.5f;
        [SerializeField] private Key interactionKey = Key.E;

        private void Awake()
        {
            if (viewCamera == null) viewCamera = Camera.main;
        }

        private void Update()
        {
            if (Keyboard.current == null || !Keyboard.current[interactionKey].wasPressedThisFrame || viewCamera == null) return;
            Ray ray = new Ray(viewCamera.transform.position, viewCamera.transform.forward);
            if (!Physics.Raycast(ray, out RaycastHit hit, interactDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return;

            var missionGiver = hit.collider.GetComponentInParent<MissionGiverInteractable>();
            if (missionGiver != null && missionGiver.Interact(transform)) return;

            var npc = hit.collider.GetComponentInParent<NPCDialogueInteractable>();
            if (npc != null && npc.Interact(transform)) return;

            var interactable = hit.collider.GetComponentInParent<InteractableObject>();
            if (interactable != null) interactable.Interact(transform);
        }
    }
}