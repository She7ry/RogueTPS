using System.Collections.Generic;
using RogueTPS.Enemies;
using RogueTPS.Game;
using RogueTPS.Maps;
using RogueTPS.Props;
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

        [Tooltip("增援可以在 maxAlive 之上额外放宽的同屏数量。0 = 增援和配表敌人共用 maxAlive。")]
        [SerializeField] private int reinforcementAliveBonus = 0;

        [Tooltip("刷怪点离玩家的最小距离。")]
        [SerializeField] private float minSpawnDistance = 10f;

        /// <summary>EnemyKind 的成员个数：按类型计数的数组按它定长度，枚举加成员时不用再改这里。</summary>
        private static readonly int KindCount = System.Enum.GetValues(typeof(EnemyKind)).Length;

        private readonly List<SpawnedEnemy> _alive = new List<SpawnedEnemy>();
        private readonly List<EnemyKind> _queue = new List<EnemyKind>();
        private readonly List<EnemyKind> _reinforcementQueue = new List<EnemyKind>();
        private readonly int[] _planned = new int[KindCount]; // 下标 = (int)EnemyKind
        private readonly int[] _reinforcements = new int[KindCount]; // 下标 = (int)EnemyKind
        private WaveTable _table;
        private MapDefinition _map;
        private float _spawnTimer;
        private bool _running;
        private EnemyHealth _boss;
        private bool _warnedMissingPrefab;
        private bool _warnedBossReinforcement;

        /// <summary>本波还没刷出来的敌人数（配表队列 + 增援队列）。</summary>
        public int Pending => _queue.Count + _reinforcementQueue.Count;

        /// <summary>当前存活的敌人数。</summary>
        public int Alive => _alive.Count;

        /// <summary>按序号取一只存活的敌人（配合 Alive 遍历，小地图画红点用）；下标越界返回 null。</summary>
        public EnemyHealth GetAlive(int index)
        {
            return index >= 0 && index < _alive.Count ? _alive[index].Health : null;
        }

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

        /// <summary>本波还没刷出来的某类敌人数（配表队列 + 增援队列）。</summary>
        public int GetPendingCount(EnemyKind kind)
        {
            int count = 0;
            for (int i = 0; i < _queue.Count; i++)
            {
                if (_queue[i] == kind) count++;
            }
            for (int i = 0; i < _reinforcementQueue.Count; i++)
            {
                if (_reinforcementQueue[i] == kind) count++;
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

        /// <summary>本波已经请求的某类增援数量（请求即计入，不随刷出或击杀变化）。</summary>
        public int GetReinforcementCount(EnemyKind kind)
        {
            int index = (int)kind;
            return index >= 0 && index < _reinforcements.Length ? _reinforcements[index] : 0;
        }

        /// <summary>
        /// 请求增援：把 count 只指定类型的敌人排进增援队列，返回实际排进去的数量。
        /// 请求即计入 Pending 和 HUD 剩余数；增援优先于配表敌人出场，同屏上限是 maxAlive + reinforcementAliveBonus。
        /// Boss 不走增援通道（由波次配表控制），请求 Boss 增援返回 0。
        /// </summary>
        public int SpawnReinforcements(EnemyKind kind, int count)
        {
            if (count <= 0) return 0;
            if (kind == EnemyKind.Boss)
            {
                if (!_warnedBossReinforcement)
                {
                    _warnedBossReinforcement = true;
                    Debug.LogWarning("[WaveSpawner] Boss 不走增援通道（由波次配表控制），本次增援请求已忽略。");
                }
                return 0;
            }

            for (int i = 0; i < count; i++) _reinforcementQueue.Add(kind);

            int index = (int)kind;
            if (index >= 0 && index < _reinforcements.Length) _reinforcements[index] += count;
            return count;
        }

        /// <summary>
        /// 把一只不是刷怪器生成的敌人登记进本波（外部系统生成的敌人、Boss 召唤物等）。
        /// 已经在册或已经死亡时返回 false，不重复登记；登记后计入 Alive 和 HUD 剩余数，死亡后自动销账。
        /// 类型优先取已经初始化过的 EnemyTag，没有（或预制体上没初始化过）时用 fallbackKind。
        /// </summary>
        public bool Register(EnemyHealth enemy, EnemyKind fallbackKind = EnemyKind.Swarm)
        {
            if (enemy == null) return false;
            if (enemy.IsDead) return false; // 冲刺 0 质量门应修项：已死亡的敌人不登记，避免计数虚高
            for (int i = 0; i < _alive.Count; i++)
            {
                if (_alive[i].Health == enemy) return false;
            }

            EnemyKind kind = fallbackKind;
            var tag = enemy.GetComponent<EnemyTag>();
            if (tag != null && tag.Wave > 0) kind = tag.Kind;

            enemy.Died += OnEnemyDied;
            _alive.Add(new SpawnedEnemy(enemy, kind));
            if (kind == EnemyKind.Boss) _boss = enemy;
            return true;
        }

        /// <summary>当前地图（GameDirector 在 Awake 里设置）；没设置时按场景字段和默认表走。</summary>
        public MapDefinition Map => _map;

        private void Awake()
        {
            EnsureTable();
        }

        /// <summary>
        /// 换地图：记录地图、清掉上一张图留下的波次状态，配表在下次读取时按新地图懒解析。
        /// 地图为空时退回场景上的 waveTable 字段，再空则用代码默认表。
        /// </summary>
        public void SetMap(MapDefinition map)
        {
            _map = map;
            _table = null;
            _warnedMissingPrefab = false;
            _boss = null;
            _alive.Clear();
            _queue.Clear();
            _reinforcementQueue.Clear();
            for (int i = 0; i < _planned.Length; i++) _planned[i] = 0;
            for (int i = 0; i < _reinforcements.Length; i++) _reinforcements[i] = 0;
            _running = false;
        }

        public void StartWave(int wave)
        {
            wave = Mathf.Max(1, wave);
            EnsureTable();
            CurrentWave = wave;

            _queue.Clear();
            _reinforcementQueue.Clear();
            for (int i = 0; i < _reinforcements.Length; i++) _reinforcements[i] = 0;
            WaveRow row = _table.GetRow(wave);
            if (row == null) row = new WaveRow { wave = wave };

            // Boss 先出场，其余打乱顺序。按枚举遍历到 Boss 之前，新增敌人类型时不用再改这里。
            for (int i = 0; i < _planned.Length; i++) _planned[i] = 0;
            if (_table.IsBossWave(wave)) _queue.Add(EnemyKind.Boss);
            var rest = new List<EnemyKind>();
            for (int k = 0; k < (int)EnemyKind.Boss; k++)
            {
                EnemyKind kind = (EnemyKind)k;
                int count = row.GetCount(kind);
                AddToQueue(rest, kind, count);
                _planned[k] = count;
            }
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
            CleanupDestroyed();
            if (!_running) return;

            _spawnTimer -= Time.deltaTime;
            if (_spawnTimer > 0f) return;

            // 增援优先于配表：空位出现时先把增援队列里的刷出来。
            if (_reinforcementQueue.Count > 0 && _alive.Count < maxAlive + Mathf.Max(0, reinforcementAliveBonus))
            {
                _spawnTimer = spawnInterval;
                if (SpawnOne(_reinforcementQueue[0])) _reinforcementQueue.RemoveAt(0);
                return;
            }

            if (_queue.Count > 0 && _alive.Count < maxAlive)
            {
                _spawnTimer = spawnInterval;
                if (SpawnOne(_queue[0])) _queue.RemoveAt(0);
            }
        }

        /// <summary>清掉已经被销毁、却没来得及触发 Died 的登记项，避免这一波永远清不掉。</summary>
        private void CleanupDestroyed()
        {
            for (int i = _alive.Count - 1; i >= 0; i--)
            {
                if (_alive[i].Health != null) continue;
                _alive.RemoveAt(i);
            }
        }

        private static void AddToQueue(List<EnemyKind> list, EnemyKind kind, int count)
        {
            for (int i = 0; i < count; i++) list.Add(kind);
        }

        private void EnsureTable()
        {
            if (_table != null) return;
            if (_map != null && _map.waveTable != null) _table = _map.waveTable;
            else _table = waveTable != null ? waveTable : WaveTable.CreateDefault();
        }

        /// <summary>
        /// 按配表参数生成一只指定类型的敌人。成功生成（或因没有可用预制体而跳过）时返回 true，调用方据此把它从队列里移除；
        /// 场景没准备好（没有 GameDirector / Arena）时返回 false，留在队列里下次再试。
        /// </summary>
        private bool SpawnOne(EnemyKind kind)
        {
            GameDirector game = GameDirector.Instance;
            if (game == null || game.Arena == null) return false;

            GameObject prefab = ResolvePrefab(kind);
            if (prefab == null)
            {
                // 配表里这类敌人没有可用预制体：跳过它，不能让这一波卡住。
                if (!_warnedMissingPrefab)
                {
                    _warnedMissingPrefab = true;
                    Debug.LogWarning($"[WaveSpawner] 第 {CurrentWave} 波的 {kind} 没有可用预制体（地图未配置造型且兜底数组为空），已跳过。");
                }
                return true;
            }

            EnemyTypeConfig config = _table.GetType(kind) ?? new EnemyTypeConfig { kind = kind };
            float scale = _table.GetSpawnScale(kind, CurrentWave);
            int wave = CurrentWave;

            Vector3 point;
            Quaternion rotation;
            if (kind == EnemyKind.Boss)
            {
                // Boss 固定刷在自己的出生点（迷宫 = Boss 房中心，竞技场 = 入口位置），面朝玩家出生方向。
                point = game.Arena.BossSpawnPosition;
                Vector3 towardSpawn = game.Arena.PlayerSpawn - point;
                towardSpawn.y = 0f;
                rotation = towardSpawn.sqrMagnitude > 0.01f
                    ? Quaternion.LookRotation(towardSpawn)
                    : Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            }
            else
            {
                point = FindSpawnPoint(game, scale);
                rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            }

            GameObject go = Instantiate(prefab, point, rotation);
            go.name = prefab.name;
            SetLayer(go, LayerMask.NameToLayer("Enemy"));

            var tag = go.GetComponent<EnemyTag>();
            if (tag == null) tag = go.AddComponent<EnemyTag>();
            tag.Initialize(kind, wave);

            // 占位换色：地图配了 enemyTint 时给共用预制体染色（白色 = 不染色）。
            if (_map != null)
            {
                var visual = go.GetComponent<RogueTPS.Characters.CharacterVisual>();
                if (visual != null) visual.SetTint(_map.enemyTint);
            }

            var health = go.GetComponent<EnemyHealth>();
            if (health != null)
            {
                float maxHealth = health.MaxHealth * config.healthScale + config.healthPerWave * (wave - 1);
                if (_map != null) maxHealth *= _map.healthMultiplier;
                health.SetMaxHealth(Mathf.Max(1f, maxHealth));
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
                float damage = controller.AttackDamage * config.attackDamageScale;
                if (_map != null) damage *= _map.damageMultiplier;
                controller.AttackDamage = damage;

                // 迷宫 Boss 在玩家进房前锁在 Boss 房内；玩家进门后 BossRoomGate 会把 LeashBounds 置空。
                MazeGrid grid = MazeGrid.Current;
                if (kind == EnemyKind.Boss && grid != null && grid.HasBossRoom)
                {
                    controller.LeashBounds = grid.BossRoomBounds;
                }
            }

            AttachBrain(go, kind);

            // 远程弹丸 / 自爆爆炸的伤害在 Brain 的序列化字段上，按地图倍率缩放一次。
            if (_map != null)
            {
                var brain = go.GetComponent<EnemyBrainBase>();
                if (brain != null) brain.ScaleDamage(_map.damageMultiplier);
            }

            if (scale > 0f && !Mathf.Approximately(scale, 1f))
                go.transform.localScale = go.transform.localScale * scale;

            // Boss 必掉血包（R6）：Boss 和普通敌人共用预制体，只能运行时覆盖这一只的掉落概率。
            if (kind == EnemyKind.Boss)
            {
                var dropper = go.GetComponent<HealthPickupDropper>();
                if (dropper != null) dropper.ForceAlwaysDrop();

                // 地图开关：只有配了半血召唤的地图才挂 BossSummonOnce（地图 1 不挂）。
                if (_map != null && _map.bossSummonOnHalfHealth && go.GetComponent<BossSummonOnce>() == null)
                {
                    go.AddComponent<BossSummonOnce>();
                }
            }

            return true;
        }

        /// <summary>地图上配的造型优先；没有就按类型序号从兜底数组里取；都没有返回 null。</summary>
        private GameObject ResolvePrefab(EnemyKind kind)
        {
            if (_map != null)
            {
                GameObject fromMap = _map.PrefabFor(kind);
                if (fromMap != null) return fromMap;
            }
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
