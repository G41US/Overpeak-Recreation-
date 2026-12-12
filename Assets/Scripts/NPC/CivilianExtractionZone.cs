using UnityEngine;

namespace OverPeakRecreation.NPC
{
    /// <summary>Place on a trigger collider at the safe extraction point.</summary>
    [RequireComponent(typeof(Collider))]
    public sealed class CivilianExtractionZone : MonoBehaviour
    {
        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            var civilian = other.GetComponentInParent<CivilianRescueController>();
            if (civilian != null) civilian.CompleteRescue();
        }
    }
}
