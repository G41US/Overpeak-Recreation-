using UnityEngine;
using OverPeak.Player;

namespace OverPeakRecreation.World
{
    public sealed class PlayerCheckpointSave : MonoBehaviour
    {
        [SerializeField] private string keyPrefix = "overpeak.checkpoint.";
        private Vector3 checkpointPosition;
        private Quaternion checkpointRotation = Quaternion.identity;
        private bool hasCheckpoint;
        private bool restoreHealth = true;

        private void Start()
        {
            if (!PlayerPrefs.HasKey(keyPrefix + "x")) return;
            checkpointPosition = new Vector3(
                PlayerPrefs.GetFloat(keyPrefix + "x"),
                PlayerPrefs.GetFloat(keyPrefix + "y"),
                PlayerPrefs.GetFloat(keyPrefix + "z"));
            checkpointRotation = Quaternion.Euler(0f, PlayerPrefs.GetFloat(keyPrefix + "yaw"), 0f);
            hasCheckpoint = true;
        }

        public void SetCheckpoint(Vector3 position, Quaternion rotation, bool heal)
        {
            checkpointPosition = position;
            checkpointRotation = rotation;
            restoreHealth = heal;
            hasCheckpoint = true;
            PlayerPrefs.SetFloat(keyPrefix + "x", position.x);
            PlayerPrefs.SetFloat(keyPrefix + "y", position.y);
            PlayerPrefs.SetFloat(keyPrefix + "z", position.z);
            PlayerPrefs.SetFloat(keyPrefix + "yaw", rotation.eulerAngles.y);
            PlayerPrefs.Save();
        }

        public void Respawn()
        {
            if (!hasCheckpoint) return;
            var controller = GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            transform.SetPositionAndRotation(checkpointPosition, checkpointRotation);
            if (controller != null) controller.enabled = true;
            if (restoreHealth)
            {
                var health = GetComponent<HeroHealth>();
                if (health != null) health.RestoreFullHealth();
            }
        }
    }
}