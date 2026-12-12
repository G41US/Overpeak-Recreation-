using UnityEngine;

namespace OverPeak.Core
{
    /// <summary>Minimal scene bootstrap. Keep global initialization explicit and small.</summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class GameBootstrap : MonoBehaviour
    {
        [SerializeField] private bool keepAliveAcrossScenes;

        private void Awake()
        {
            if (keepAliveAcrossScenes)
                DontDestroyOnLoad(gameObject);

            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
        }
    }
}
