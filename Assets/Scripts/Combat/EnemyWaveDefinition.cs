using UnityEngine;

namespace OverPeakRecreation.Combat
{
    [CreateAssetMenu(fileName = "EnemyWave", menuName = "OverPeak/Combat/Enemy Wave")]
    public sealed class EnemyWaveDefinition : ScriptableObject
    {
        [SerializeField] private string waveName = "Wave";
        [SerializeField, Min(1)] private int enemyCount = 3;
        [SerializeField, Min(0f)] private float spawnInterval = 1.25f;
        public string WaveName => waveName;
        public int EnemyCount => enemyCount;
        public float SpawnInterval => spawnInterval;
    }
}