using UnityEngine;
using UnityEngine.InputSystem;
using OverPeakRecreation.Missions;
using OverPeakRecreation.NPC;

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
            if (Keyboard.current != null && Keyboard.current[interactionKey].wasPressedThisFrame)
                InteractNow();
        }

        /// <summary>Call from a mobile interaction button or an input action.</summary>
        public bool InteractNow()
        {
            if (viewCamera == null) return false;
            Ray ray = new Ray(viewCamera.transform.position, viewCamera.transform.forward);
            if (!Physics.Raycast(ray, out RaycastHit hit, interactDistance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;

            var missionGiver = hit.collider.GetComponentInParent<MissionGiverInteractable>();
            if (missionGiver != null && missionGiver.Interact(transform)) return true;

            var civilian = hit.collider.GetComponentInParent<CivilianRescueController>();
            if (civilian != null && civilian.Interact(transform)) return true;

            var npc = hit.collider.GetComponentInParent<NPCDialogueInteractable>();
            if (npc != null && npc.Interact(transform)) return true;

            var interactable = hit.collider.GetComponentInParent<InteractableObject>();
            return interactable != null && interactable.Interact(transform);
        }

        public void SetViewCamera(Camera camera) => viewCamera = camera;
    }
}