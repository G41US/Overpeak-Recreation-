using UnityEngine;
using UnityEngine.UI;
using OverPeakRecreation.Combat;

namespace OverPeak.UI
{
    public sealed class EnemyWaveHUD : MonoBehaviour
    {
        [SerializeField] private EnemyWaveDirector director;
        [SerializeField] private Text statusLabel;

        private void OnEnable()
        {
            if (director == null) director = FindObjectOfType<EnemyWaveDirector>();
            if (director == null) return;
            director.WaveStarted += OnWaveStarted;
            director.WaveCleared += OnWaveCleared;
            director.AllWavesCleared += OnAllWavesCleared;
        }

        private void OnDisable()
        {
            if (director == null) return;
            director.WaveStarted -= OnWaveStarted;
            director.WaveCleared -= OnWaveCleared;
            director.AllWavesCleared -= OnAllWavesCleared;
        }

        private void OnWaveStarted(int current, int total)
        {
            if (statusLabel != null) statusLabel.text = "WAVE " + current + " / " + total;
        }

        private void OnWaveCleared(int current)
        {
            if (statusLabel != null) statusLabel.text = "WAVE " + current + " CLEARED";
        }

        private void OnAllWavesCleared()
        {
            if (statusLabel != null) statusLabel.text = "AREA SECURED";
        }
    }
}