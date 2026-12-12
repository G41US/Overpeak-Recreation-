using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OverPeakRecreation.Combat
{
    /// <summary>Local wave encounter director. Assign enemy prefabs and authored spawn transforms.</summary>
    public sealed class EnemyWaveDirector : MonoBehaviour
    {
        [SerializeField] private GameObject enemyPrefab;
        [SerializeField] private Transform[] spawnPoints;
        [SerializeField] private EnemyWaveDefinition[] waves;
        [SerializeField] private bool startOnPlay;
        [SerializeField] private float delayBetweenWaves = 4f;

        public event Action<int, int> WaveStarted;
        public event Action<int> WaveCleared;
        public event Action AllWavesCleared;

        private readonly HashSet<SimpleDamageable> alive = new HashSet<SimpleDamageable>();
        private int waveIndex = -1;
        private bool running;

        private void Start()
        {
            if (startOnPlay) BeginEncounter();
        }

        public void BeginEncounter()
        {
            if (running || enemyPrefab == null || spawnPoints == null || spawnPoints.Length == 0 || waves == null || waves.Length == 0)
                return;
            running = true;
            waveIndex = -1;
            StartCoroutine(RunWaves());
        }

        private IEnumerator RunWaves()
        {
            for (waveIndex = 0; waveIndex < waves.Length; waveIndex++)
            {
                var wave = waves[waveIndex];
                if (wave == null) continue;
                WaveStarted?.Invoke(waveIndex + 1, waves.Length);
                for (int i = 0; i < wave.EnemyCount; i++)
                {
                    Transform point = spawnPoints[i % spawnPoints.Length];
                    var instance = Instantiate(enemyPrefab, point.position, point.rotation);
                    var damageable = instance.GetComponent<SimpleDamageable>();
                    if (damageable != null)
                    {
                        alive.Add(damageable);
                        damageable.Died += OnEnemyDied;
                    }
                    if (wave.SpawnInterval > 0f) yield return new WaitForSeconds(wave.SpawnInterval);
                }

                while (alive.Count > 0) yield return null;
                WaveCleared?.Invoke(waveIndex + 1);
                if (waveIndex < waves.Length - 1 && delayBetweenWaves > 0f)
                    yield return new WaitForSeconds(delayBetweenWaves);
            }
            running = false;
            AllWavesCleared?.Invoke();
        }

        private void OnEnemyDied()
        {
            var dead = new List<SimpleDamageable>();
            foreach (var enemy in alive)
                if (enemy == null || enemy.Health <= 0f) dead.Add(enemy);
            foreach (var enemy in dead) alive.Remove(enemy);
        }

        private void OnDestroy()
        {
            foreach (var enemy in alive)
                if (enemy != null) enemy.Died -= OnEnemyDied;
            alive.Clear();
        }
    }
}