using System.Collections.Generic;
using RogueTPS.Enemies;
using RogueTPS.Game;
using UnityEngine;

namespace RogueTPS.Waves
{
    /// <summary>按波次生成敌人：数量和强度随波次增长，同时存活的敌人有上限。</summary>
    public sealed class WaveSpawner : MonoBehaviour
    {
        [SerializeField] private GameObject[] enemyPrefabs;
        [SerializeField] private int baseCount = 3;
        [SerializeField] private int countPerWave = 2;
        [SerializeField] private int maxAlive = 6;
        [SerializeField] private float spawnInterval = 0.6f;
        [SerializeField] private float healthPerWave = 8f;
        [SerializeField] private float speedPerWave = 0.15f;
        [SerializeField] private float maxSpeed = 5.2f;

        private readonly List<EnemyHealth> _alive = new List<EnemyHealth>();
        private float _spawnTimer;
        private bool _running;

        public int Pending { get; private set; }
        public int Alive => _alive.Count;
        public bool IsWaveCleared => _running && Pending == 0 && _alive.Count == 0;

        public void StartWave(int wave)
        {
            Pending = baseCount + countPerWave * (wave - 1);
            _spawnTimer = 0f;
            _running = true;
        }

        private void Update()
        {
            if (!_running || Pending <= 0 || _alive.Count >= maxAlive) return;
            _spawnTimer -= Time.deltaTime;
            if (_spawnTimer > 0f) return;
            _spawnTimer = spawnInterval;
            SpawnOne();
        }

        private void SpawnOne()
        {
            GameDirector game = GameDirector.Instance;
            if (game == null || game.Arena == null || enemyPrefabs == null || enemyPrefabs.Length == 0) return;

            // 即使找不到完全空的位置也照常生成，避免这一波卡住。
            game.Arena.TryGetSpawnPoint(game.PlayerTransform, 10f, out Vector3 point);

            GameObject prefab = enemyPrefabs[Random.Range(0, enemyPrefabs.Length)];
            GameObject go = Instantiate(prefab, point, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.name = prefab.name;
            SetLayer(go, LayerMask.NameToLayer("Enemy"));

            int wave = Mathf.Max(1, game.Wave);
            var health = go.GetComponent<EnemyHealth>();
            if (health != null)
            {
                health.SetMaxHealth(health.MaxHealth + healthPerWave * (wave - 1));
                health.Died += OnEnemyDied;
                _alive.Add(health);
            }

            var controller = go.GetComponent<EnemyController>();
            if (controller != null)
                controller.MoveSpeed = Mathf.Min(maxSpeed, controller.MoveSpeed + speedPerWave * (wave - 1));

            Pending--;
        }

        private void OnEnemyDied(EnemyHealth enemy)
        {
            enemy.Died -= OnEnemyDied;
            _alive.Remove(enemy);
        }

        private static void SetLayer(GameObject go, int layer)
        {
            if (layer < 0) return;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }
    }
}
