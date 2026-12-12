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
        [SerializeField, Min(0f)] private float delayBetweenWaves = 4f;

        public event Action<int, int> WaveStarted;
        public event Action<int> WaveCleared;
        public event Action AllWavesCleared;

        private readonly HashSet<SimpleDamageable> alive = new HashSet<SimpleDamageable>();
        private Coroutine encounterRoutine;
        private int waveIndex = -1;
        private bool running;

        private void Start()
        {
            if (startOnPlay) BeginEncounter();
        }

        public void BeginEncounter()
        {
            if (running) return;
            if (!ValidateConfiguration()) return;
            running = true;
            waveIndex = -1;
            encounterRoutine = StartCoroutine(RunWaves());
        }

        private bool ValidateConfiguration()
        {
            if (enemyPrefab == null || spawnPoints == null || spawnPoints.Length == 0 || waves == null || waves.Length == 0)
            {
                Debug.LogError("EnemyWaveDirector requires an enemy prefab, spawn points and at least one wave.", this);
                return false;
            }
            if (enemyPrefab.GetComponent<SimpleDamageable>() == null)
            {
                Debug.LogError("Enemy prefab must include SimpleDamageable or the wave cannot complete.", enemyPrefab);
                return false;
            }
            for (int i = 0; i < spawnPoints.Length; i++)
                if (spawnPoints[i] == null)
                {
                    Debug.LogError("EnemyWaveDirector has an unassigned spawn point at index " + i + ".", this);
                    return false;
                }
            foreach (var wave in waves)
                if (wave == null || wave.EnemyCount < 1)
                {
                    Debug.LogError("Every configured wave must exist and spawn at least one enemy.", this);
                    return false;
                }
            return true;
        }

        private IEnumerator RunWaves()
        {
            for (waveIndex = 0; waveIndex < waves.Length; waveIndex++)
            {
                var wave = waves[waveIndex];
                WaveStarted?.Invoke(waveIndex + 1, waves.Length);

                for (int i = 0; i < wave.EnemyCount; i++)
                {
                    Transform point = spawnPoints[i % spawnPoints.Length];
                    var instance = Instantiate(enemyPrefab, point.position, point.rotation);
                    var damageable = instance.GetComponent<SimpleDamageable>();
                    alive.Add(damageable);
                    damageable.Died += OnEnemyDied;
                    if (wave.SpawnInterval > 0f) yield return new WaitForSeconds(wave.SpawnInterval);
                }

                while (alive.Count > 0) yield return null;
                WaveCleared?.Invoke(waveIndex + 1);
                if (waveIndex < waves.Length - 1 && delayBetweenWaves > 0f)
                    yield return new WaitForSeconds(delayBetweenWaves);
            }

            running = false;
            encounterRoutine = null;
            AllWavesCleared?.Invoke();
        }

        private void OnEnemyDied()
        {
            var dead = new List<SimpleDamageable>();
            foreach (var enemy in alive)
                if (enemy == null || enemy.Health <= 0f) dead.Add(enemy);
            foreach (var enemy in dead)
            {
                if (enemy != null) enemy.Died -= OnEnemyDied;
                alive.Remove(enemy);
            }
        }

        private void OnDisable()
        {
            if (encounterRoutine != null) StopCoroutine(encounterRoutine);
            encounterRoutine = null;
            running = false;
            foreach (var enemy in alive)
                if (enemy != null) enemy.Died -= OnEnemyDied;
            alive.Clear();
        }
    }
}