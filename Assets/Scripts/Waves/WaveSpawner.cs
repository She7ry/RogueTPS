using System.Collections.Generic;
using RogueTPS.Enemies;
using RogueTPS.Game;
using UnityEngine;

namespace RogueTPS.Waves
{
    /// <summary>
    /// 按波次配表生成敌人：每一波各类出几只、每类的血量 / 速度 / 缩放都来自 WaveTable，
    /// Boss 每 bossEveryWaves 波一只，同时存活的敌人有上限。
    /// 没指定 WaveTable 资产时用代码里的默认表。
    /// </summary>
    public sealed class WaveSpawner : MonoBehaviour
    {
        [Tooltip("波次配表资产。留空时用代码里的默认表。")]
        [SerializeField] private WaveTable waveTable;

        [Tooltip("兜底预制体：配表里某类没指定专属预制体时，按类型序号（蜂群 0 / 重装 1 / 远程 2 / 自爆 3 / Boss 4）取模。")]
        [SerializeField] private GameObject[] enemyPrefabs;

        [SerializeField] private int maxAlive = 6;
        [SerializeField] private float spawnInterval = 0.6f;

        [Tooltip("刷怪点离玩家的最小距离。")]
        [SerializeField] private float minSpawnDistance = 10f;

        private readonly List<SpawnedEnemy> _alive = new List<SpawnedEnemy>();
        private readonly List<EnemyKind> _queue = new List<EnemyKind>();
        private readonly int[] _planned = new int[5]; // 下标 = (int)EnemyKind
        private WaveTable _table;
        private float _spawnTimer;
        private bool _running;
        private EnemyHealth _boss;
        private bool _warnedMissingPrefab;

        /// <summary>本波还没刷出来的敌人数。</summary>
        public int Pending => _queue.Count;

        /// <summary>当前存活的敌人数。</summary>
        public int Alive => _alive.Count;

        public bool IsWaveCleared => _running && Pending == 0 && _alive.Count == 0;

        /// <summary>最近一次 StartWave 的波次号。</summary>
        public int CurrentWave { get; private set; }

        /// <summary>实际在用的配表（没指定资产时是代码默认表）。</summary>
        public WaveTable Table
        {
            get
            {
                EnsureTable();
                return _table;
            }
        }

        /// <summary>当前波是不是 Boss 波。</summary>
        public bool IsBossWave => _table != null && _table.IsBossWave(CurrentWave);

        /// <summary>Boss 是否在场（已生成且没死）。</summary>
        public bool BossAlive => _boss != null && !_boss.IsDead;

        /// <summary>当前在场的 Boss（不在场为 null）。</summary>
        public EnemyHealth Boss => BossAlive ? _boss : null;

        /// <summary>Boss 当前血量（不在场为 0）。</summary>
        public float BossHealth => Boss != null ? Boss.Health : 0f;

        /// <summary>Boss 最大血量（不在场为 0）。</summary>
        public float BossMaxHealth => Boss != null ? Boss.MaxHealth : 0f;

        /// <summary>本波还没刷出来的某类敌人数。</summary>
        public int GetPendingCount(EnemyKind kind)
        {
            int count = 0;
            for (int i = 0; i < _queue.Count; i++)
            {
                if (_queue[i] == kind) count++;
            }
            return count;
        }

        /// <summary>当前存活的某类敌人数。</summary>
        public int GetAliveCount(EnemyKind kind)
        {
            int count = 0;
            for (int i = 0; i < _alive.Count; i++)
            {
                if (_alive[i].Kind == kind) count++;
            }
            return count;
        }

        /// <summary>本波某类敌人总数（没刷出来的 + 存活的）。</summary>
        public int GetWaveCount(EnemyKind kind)
        {
            return GetPendingCount(kind) + GetAliveCount(kind);
        }

        /// <summary>本波配表计划出多少只某类敌人（StartWave 时定下，不随击杀变化）。</summary>
        public int GetPlannedCount(EnemyKind kind)
        {
            int index = (int)kind;
            return index >= 0 && index < _planned.Length ? _planned[index] : 0;
        }

        private void Awake()
        {
            EnsureTable();
        }

        public void StartWave(int wave)
        {
            wave = Mathf.Max(1, wave);
            EnsureTable();
            CurrentWave = wave;

            _queue.Clear();
            WaveRow row = _table.GetRow(wave);
            if (row == null) row = new WaveRow { wave = wave };

            // Boss 先出场，其余打乱顺序。
            for (int i = 0; i < _planned.Length; i++) _planned[i] = 0;
            if (_table.IsBossWave(wave)) _queue.Add(EnemyKind.Boss);
            var rest = new List<EnemyKind>();
            AddToQueue(rest, EnemyKind.Swarm, row.swarm);
            AddToQueue(rest, EnemyKind.Heavy, row.heavy);
            AddToQueue(rest, EnemyKind.Ranged, row.ranged);
            AddToQueue(rest, EnemyKind.Bomber, row.bomber);
            for (int i = 0; i < rest.Count; i++) _planned[(int)rest[i]]++;
            for (int i = rest.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                EnemyKind swap = rest[i];
                rest[i] = rest[j];
                rest[j] = swap;
            }
            _queue.AddRange(rest);
            _planned[(int)EnemyKind.Boss] = _table.IsBossWave(wave) ? 1 : 0;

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

        private static void AddToQueue(List<EnemyKind> list, EnemyKind kind, int count)
        {
            for (int i = 0; i < count; i++) list.Add(kind);
        }

        private void EnsureTable()
        {
            if (_table == null) _table = waveTable != null ? waveTable : WaveTable.CreateDefault();
        }

        private void SpawnOne()
        {
            GameDirector game = GameDirector.Instance;
            if (game == null || game.Arena == null || _queue.Count == 0) return;

            EnemyKind kind = _queue[0];
            GameObject prefab = ResolvePrefab(kind);
            if (prefab == null)
            {
                // 配表里这类敌人没有可用预制体：跳过它，不能让这一波卡住。
                _queue.RemoveAt(0);
                if (!_warnedMissingPrefab)
                {
                    _warnedMissingPrefab = true;
                    Debug.LogWarning($"[WaveSpawner] 第 {CurrentWave} 波的 {kind} 没有可用预制体（配表 prefab 为空且 enemyPrefabs 数组为空），已跳过。");
                }
                return;
            }

            EnemyTypeConfig config = _table.GetType(kind) ?? new EnemyTypeConfig { kind = kind };
            float scale = _table.GetSpawnScale(kind, CurrentWave);
            int wave = CurrentWave;

            Vector3 point = FindSpawnPoint(game, scale);
            GameObject go = Instantiate(prefab, point, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.name = prefab.name;
            SetLayer(go, LayerMask.NameToLayer("Enemy"));

            var tag = go.GetComponent<EnemyTag>();
            if (tag == null) tag = go.AddComponent<EnemyTag>();
            tag.Initialize(kind, wave);

            var health = go.GetComponent<EnemyHealth>();
            if (health != null)
            {
                health.SetMaxHealth(Mathf.Max(1f, health.MaxHealth * config.healthScale + config.healthPerWave * (wave - 1)));
                health.Died += OnEnemyDied;
                _alive.Add(new SpawnedEnemy(health, kind));
                if (kind == EnemyKind.Boss) _boss = health;
            }

            var controller = go.GetComponent<EnemyController>();
            if (controller != null)
            {
                float speed = config.moveSpeed > 0f ? config.moveSpeed : controller.MoveSpeed;
                speed += config.speedPerWave * (wave - 1);
                if (config.maxSpeed > 0f) speed = Mathf.Min(config.maxSpeed, speed);
                controller.MoveSpeed = speed;
                controller.KnockbackScale = config.knockbackScale;
                controller.AttackDamage = controller.AttackDamage * config.attackDamageScale;
            }

            AttachBrain(go, kind);

            if (scale > 0f && !Mathf.Approximately(scale, 1f))
                go.transform.localScale = go.transform.localScale * scale;

            _queue.RemoveAt(0);
        }

        /// <summary>专属预制体优先；没有就按类型序号从兜底数组里取。</summary>
        private GameObject ResolvePrefab(EnemyKind kind)
        {
            EnemyTypeConfig config = _table != null ? _table.GetType(kind) : null;
            if (config != null && config.prefab != null) return config.prefab;
            if (enemyPrefabs == null || enemyPrefabs.Length == 0) return null;
            return enemyPrefabs[(int)kind % enemyPrefabs.Length];
        }

        /// <summary>远程 / 自爆要有对应的 AI 组件；预制体上没挂就补一个（用组件上的默认参数）。</summary>
        private static void AttachBrain(GameObject go, EnemyKind kind)
        {
            switch (kind)
            {
                case EnemyKind.Ranged:
                    if (go.GetComponent<RangedEnemyBrain>() == null) go.AddComponent<RangedEnemyBrain>();
                    break;
                case EnemyKind.Bomber:
                    if (go.GetComponent<BomberEnemyBrain>() == null) go.AddComponent<BomberEnemyBrain>();
                    break;
            }
        }

        /// <summary>
        /// 找刷怪点。体型大的敌人多试几次，避免刷进掩体里；试完还是找不到也照常用最后一个点。
        /// </summary>
        private Vector3 FindSpawnPoint(GameDirector game, float scale)
        {
            Vector3 point = Vector3.zero;
            float radius = 0.45f * scale + 0.3f;
            for (int i = 0; i < 6; i++)
            {
                game.Arena.TryGetSpawnPoint(game.PlayerTransform, minSpawnDistance, out point);
                if (scale <= 1.05f) break;
                if (!Physics.CheckSphere(point + Vector3.up * (radius + 0.1f), radius, ~0, QueryTriggerInteraction.Ignore)) break;
            }
            return point;
        }

        private void OnEnemyDied(EnemyHealth enemy)
        {
            enemy.Died -= OnEnemyDied;
            for (int i = _alive.Count - 1; i >= 0; i--)
            {
                if (_alive[i].Health != enemy) continue;
                _alive.RemoveAt(i);
                break;
            }
            if (_boss == enemy) _boss = null;
        }

        private static void SetLayer(GameObject go, int layer)
        {
            if (layer < 0) return;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        private struct SpawnedEnemy
        {
            public readonly EnemyHealth Health;
            public readonly EnemyKind Kind;

            public SpawnedEnemy(EnemyHealth health, EnemyKind kind)
            {
                Health = health;
                Kind = kind;
            }
        }
    }
}
