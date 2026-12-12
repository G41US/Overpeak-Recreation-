using UnityEngine;
using OverPeak.Player;

namespace OverPeakRecreation.World
{
    [RequireComponent(typeof(Collider))]
    public sealed class Checkpoint : MonoBehaviour
    {
        [SerializeField] private bool oneShot;
        [SerializeField] private bool restoreHealth = true;
        private bool activated;

        private void Reset() => GetComponent<Collider>().isTrigger = true;

        private void OnTriggerEnter(Collider other)
        {
            if (activated || !other.CompareTag("Player")) return;
            var save = other.GetComponent<PlayerCheckpointSave>();
            if (save == null) save = other.gameObject.AddComponent<PlayerCheckpointSave>();
            save.SetCheckpoint(transform.position, transform.rotation, restoreHealth);
            if (oneShot) activated = true;
        }
    }
}