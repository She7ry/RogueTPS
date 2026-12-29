using System.Collections.Generic;
using RogueTPS.Combat;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Maps;
using RogueTPS.Props;
using RogueTPS.Progression;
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

        /// <summary>悬赏蜂群移速倍率（血猎悬赏）。</summary>
        private const float BountySpeedMultiplier = 1.1f;
        private static readonly Color BountyGoldColor = new Color(1f, 0.82f, 0.25f, 1f);
        private static readonly Color TargetRedColor = new Color(1f, 0.18f, 0.16f, 1f);

        /// <summary>同屏存活敌人硬上限（F5 性能红线，队列排队等待，不影响清波账本）。</summary>
        public const int MaxConcurrentEnemies = 60;

        /// <summary>EnemyKind 的成员个数：按类型计数的数组按它定长度，枚举加成员时不用再改这里。</summary>
        private static readonly int KindCount = System.Enum.GetValues(typeof(EnemyKind)).Length;

        private readonly List<SpawnedEnemy> _alive = new List<SpawnedEnemy>();
        private readonly List<EnemyKind> _queue = new List<EnemyKind>();
        private readonly List<PendingSpawn> _reinforcementQueue = new List<PendingSpawn>();
        private readonly int[] _planned = new int[KindCount]; // 下标 = (int)EnemyKind
        private readonly int[] _reinforcements = new int[KindCount]; // 下标 = (int)EnemyKind
        private readonly int[] _eliteQuota = new int[KindCount]; // 本波各怪种还要刷几只精英
        private readonly List<AffixType> _waveAffixTypes = new List<AffixType>();

        // D2 新战术敌人：本波各战术变体已刷数量（配额按地图与波次）。
        private int _shielderSpawned;
        private int _chargerSpawned;
        private int _sniperSpawned;
        // F5 无尽：双 Boss 与 Boss 计数、词条轮替。
        private bool _dualBossThisWave;
        private int _bossSpawnCount;
        private WaveMutation _lastMutation = WaveMutation.None;

        /// <summary>地图 1 Boss 的最低血量（配合 Boss 技能轮盘，避免技能没放两轮就死）。</summary>
        private const float Map1BossMinHealth = 1400f;
        private WaveTable _table;
        private MapDefinition _map;
        private float _spawnTimer;
        private bool _running;
        private bool _warnedMissingPrefab;
        private bool _warnedBossReinforcement;

        /// <summary>本波是否处于运行中（ClearRemainingEnemiesSilently 后为 false）。</summary>
        public bool IsRunning => _running;

        /// <summary>本波无尽变异词条（F5；非无尽波为 None）。</summary>
        public WaveMutation CurrentMutation { get; private set; } = WaveMutation.None;

        /// <summary>本波还没刷出来的敌人数（配表队列 + 增援队列）。</summary>
        public int Pending => _queue.Count + _reinforcementQueue.Count;

        /// <summary>本波已请求的悬赏蜂群数量（血猎悬赏；每波开始重置）。</summary>
        public int BountyRequested { get; private set; }

        /// <summary>本波已实际刷出的悬赏蜂群数量（每波开始重置）。</summary>
        public int BountySpawnedCount { get; private set; }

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

        /// <summary>Boss 是否在场（双 Boss 时所有 Boss 都死前保持 true）。</summary>
        public bool BossAlive
        {
            get
            {
                for (int i = 0; i < _alive.Count; i++)
                {
                    if (_alive[i].Kind == EnemyKind.Boss && _alive[i].Health != null && !_alive[i].Health.IsDead) return true;
                }
                if (_running)
                {
                    for (int i = 0; i < _queue.Count; i++)
                    {
                        if (_queue[i] == EnemyKind.Boss) return true;
                    }
                }
                return false;
            }
        }

        /// <summary>当前在场的第一个存活 Boss（不在场为 null）。</summary>
        public EnemyHealth Boss
        {
            get
            {
                for (int i = 0; i < _alive.Count; i++)
                {
                    if (_alive[i].Kind == EnemyKind.Boss && _alive[i].Health != null && !_alive[i].Health.IsDead) return _alive[i].Health;
                }
                return null;
            }
        }

        /// <summary>所有在场 Boss 的当前总血量（不在场为 0）。</summary>
        public float BossHealth
        {
            get
            {
                float total = 0f;
                for (int i = 0; i < _alive.Count; i++)
                {
                    if (_alive[i].Kind == EnemyKind.Boss && _alive[i].Health != null && !_alive[i].Health.IsDead) total += _alive[i].Health.Health;
                }
                return total;
            }
        }

        /// <summary>所有在场 Boss 的最大总血量（不在场为 0）。</summary>
        public float BossMaxHealth
        {
            get
            {
                float total = 0f;
                for (int i = 0; i < _alive.Count; i++)
                {
                    if (_alive[i].Kind == EnemyKind.Boss && _alive[i].Health != null && !_alive[i].Health.IsDead) total += _alive[i].Health.MaxHealth;
                }
                return total;
            }
        }

        /// <summary>本波是否无尽尾段（末位地图超出主波次后）。</summary>
        public bool IsEndlessWave(int wave)
        {
            GameDirector game = GameDirector.Instance;
            return game != null && game.IsLastMap && _map != null && wave > Mathf.Max(1, _map.waves);
        }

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
                if (_reinforcementQueue[i].Kind == kind) count++;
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

            for (int i = 0; i < count; i++) _reinforcementQueue.Add(new PendingSpawn(kind, false));

            int index = (int)kind;
            if (index >= 0 && index < _reinforcements.Length) _reinforcements[index] += count;
            return count;
        }

        /// <summary>
        /// 请求悬赏增援（血猎悬赏）：和普通增援共用 WaveSpawner 账本（Pending / Alive 计入清波条件），
        /// 刷出时额外附加移速 ×1.1、金色标记与必掉血包。Boss 不走增援通道。
        /// </summary>
        public int SpawnBountyReinforcements(EnemyKind kind, int count)
        {
            if (count <= 0) return 0;
            if (kind == EnemyKind.Boss)
            {
                if (!_warnedBossReinforcement)
                {
                    _warnedBossReinforcement = true;
                    Debug.LogWarning("[WaveSpawner] Boss 不走增援通道（由波次配表控制），本次悬赏增援请求已忽略。");
                }
                return 0;
            }

            for (int i = 0; i < count; i++) _reinforcementQueue.Add(new PendingSpawn(kind, true));

            int index = (int)kind;
            if (index >= 0 && index < _reinforcements.Length) _reinforcements[index] += count;
            BountyRequested += count;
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
            _alive.Clear();
            _queue.Clear();
            _reinforcementQueue.Clear();
            for (int i = 0; i < _planned.Length; i++) _planned[i] = 0;
            for (int i = 0; i < _reinforcements.Length; i++) _reinforcements[i] = 0;
            for (int i = 0; i < _eliteQuota.Length; i++) _eliteQuota[i] = 0;
            _waveAffixTypes.Clear();
            _lastMutation = WaveMutation.None;
            CurrentMutation = WaveMutation.None;
            _dualBossThisWave = false;
            _bossSpawnCount = 0;
            _shielderSpawned = 0;
            _chargerSpawned = 0;
            _sniperSpawned = 0;
            BountyRequested = 0;
            BountySpawnedCount = 0;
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
            for (int i = 0; i < _eliteQuota.Length; i++) _eliteQuota[i] = 0;
            _waveAffixTypes.Clear();
            _shielderSpawned = 0;
            _chargerSpawned = 0;
            _sniperSpawned = 0;
            _bossSpawnCount = 0;
            BountyRequested = 0;
            BountySpawnedCount = 0;

            // F5 无尽词条轮替：仅末位地图无尽尾段生效，不连续重复上一波词条。
            if (IsEndlessWave(wave) && _map != null && wave > Mathf.Max(1, _map.waves))
            {
                CurrentMutation = EndlessRules.Pick(_lastMutation);
                _lastMutation = CurrentMutation;
            }
            else
            {
                CurrentMutation = WaveMutation.None;
            }

            WaveRow row = _table.GetRow(wave);
            if (row == null) row = new WaveRow { wave = wave };

            // Boss 先出场，其余打乱顺序。按枚举遍历到 Boss 之前，新增敌人类型时不用再改这里。
            for (int i = 0; i < _planned.Length; i++) _planned[i] = 0;
            bool bossWave = _table.IsBossWave(wave);
            _dualBossThisWave = bossWave && ShouldSpawnDualBoss(wave);
            if (bossWave)
            {
                _queue.Add(EnemyKind.Boss);
                if (_dualBossThisWave) _queue.Add(EnemyKind.Boss);
            }
            float countMultiplier = Mathf.Max(0.1f, RunModifiers.TotalEnemyCountMultiplier);
            var rest = new List<EnemyKind>();
            for (int k = 0; k < (int)EnemyKind.Boss; k++)
            {
                EnemyKind kind = (EnemyKind)k;
                int count = row.GetCount(kind);
                if (count > 0) count = Mathf.CeilToInt(count * countMultiplier);
                AddToQueue(rest, kind, count);
                _planned[k] = count;
            }

            // 精英配额按优先 Heavy → Swarm → Ranged → Bomber 分配（Boss 不挂普通词缀）。
            int elitesLeft = GetDesiredEliteCount(wave);
            int[] priority = { (int)EnemyKind.Heavy, (int)EnemyKind.Swarm, (int)EnemyKind.Ranged, (int)EnemyKind.Bomber };
            for (int p = 0; p < priority.Length && elitesLeft > 0; p++)
            {
                int kindIndex = priority[p];
                int available = 0;
                for (int i = 0; i < rest.Count; i++)
                {
                    if ((int)rest[i] == kindIndex) available++;
                }
                int take = Mathf.Min(elitesLeft, available);
                _eliteQuota[kindIndex] = take;
                elitesLeft -= take;
            }

            for (int i = rest.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                EnemyKind swap = rest[i];
                rest[i] = rest[j];
                rest[j] = swap;
            }
            _queue.AddRange(rest);
            _planned[(int)EnemyKind.Boss] = bossWave ? (_dualBossThisWave ? 2 : 1) : 0;

            _spawnTimer = 0f;
            _running = true;
        }

        /// <summary>无尽双 Boss（F5）：第 20 波起每隔一次 Boss 波有 30% 概率双 Boss 同场。</summary>
        private bool ShouldSpawnDualBoss(int wave)
        {
            if (_table == null || _table.BossEveryWaves <= 0) return false;
            if (!IsEndlessWave(wave)) return false;
            if (wave < 20) return false;
            int bossIndex = wave / _table.BossEveryWaves;
            if (bossIndex % 2 != 0) return false;
            return Random.value < 0.3f;
        }

        private void Update()
        {
            CleanupDestroyed();
            if (!_running) return;

            _spawnTimer -= Time.deltaTime;
            if (_spawnTimer > 0f) return;

            int reinforcementCap = Mathf.Min(maxAlive + Mathf.Max(0, reinforcementAliveBonus), MaxConcurrentEnemies);
            int normalCap = Mathf.Min(maxAlive, MaxConcurrentEnemies);

            // 增援优先于配表：空位出现时先把增援队列里的刷出来。
            if (_reinforcementQueue.Count > 0 && _alive.Count < reinforcementCap)
            {
                _spawnTimer = spawnInterval * Mathf.Max(0.1f, RunModifiers.EnemySpawnIntervalMultiplier);
                PendingSpawn request = _reinforcementQueue[0];
                if (SpawnOne(request.Kind, request.Bounty, false)) _reinforcementQueue.RemoveAt(0);
                return;
            }

            if (_queue.Count > 0 && _alive.Count < normalCap)
            {
                _spawnTimer = spawnInterval * Mathf.Max(0.1f, RunModifiers.EnemySpawnIntervalMultiplier);
                if (SpawnOne(_queue[0], false, true)) _queue.RemoveAt(0);
            }
        }

        /// <summary>本波应刷多少只精英：地图 1 不出；地图 2 第 2 波起 1 只；地图 3 每波 2 只；无尽尾段 3 只；再加 Heat/R 路线额外精英。</summary>
        private int GetDesiredEliteCount(int wave)
        {
            GameDirector game = GameDirector.Instance;
            int mapIndex = game != null ? game.MapIndex : 0;
            int baseCount;
            if (_map != null && wave > Mathf.Max(1, _map.waves))
            {
                baseCount = 3;
            }
            else if (mapIndex <= 0)
            {
                baseCount = 0;
            }
            else if (mapIndex == 1)
            {
                baseCount = wave >= 2 ? 1 : 0;
            }
            else
            {
                baseCount = 2; // 第 3 张地图每波 2 只精英
            }

            // 精英横行 / 险径 · 精英潮只作用于非首图。
            if (mapIndex > 0) baseCount += Mathf.Max(0, RunModifiers.ExtraElitesPerWave);
            return baseCount;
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
        private bool SpawnOne(EnemyKind kind, bool bounty, bool allowElite)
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
            bool isBoss = kind == EnemyKind.Boss;
            int bossIndex = isBoss ? _bossSpawnCount++ : 0;

            Vector3 point;
            Quaternion rotation;
            if (isBoss)
            {
                // Boss 固定刷在自己的出生点（迷宫 = Boss 房中心，竞技场 = 入口位置），面朝玩家出生方向。
                point = game.Arena.BossSpawnPosition;
                if (bossIndex > 0)
                {
                    // 双 Boss：第二只错开站位，迷宫内钳制在 Boss 房范围。
                    point += new Vector3(5.5f, 0f, 3.0f);
                    MazeGrid maze = MazeGrid.Current;
                    if (maze != null && maze.HasBossRoom)
                    {
                        Bounds bounds = maze.BossRoomBounds;
                        point.x = Mathf.Clamp(point.x, bounds.min.x + 1.5f, bounds.max.x - 1.5f);
                        point.z = Mathf.Clamp(point.z, bounds.min.z + 1.5f, bounds.max.z - 1.5f);
                    }
                }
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
            tag.Initialize(kind, wave, bounty);

            // 占位换色：地图配了 enemyTint 时给共用预制体染色（白色 = 不染色）。
            if (_map != null)
            {
                var visual = go.GetComponent<RogueTPS.Characters.CharacterVisual>();
                if (visual != null) visual.SetTint(_map.enemyTint);
            }

            WaveMutation mutation = CurrentMutation;
            var health = go.GetComponent<EnemyHealth>();
            if (health != null)
            {
                float maxHealth = health.MaxHealth * config.healthScale + config.healthPerWave * (wave - 1);
                if (_map != null) maxHealth *= _map.healthMultiplier;
                maxHealth *= Mathf.Max(0.05f, RunModifiers.EnemyHealthMultiplier * RunModifiers.UnitHealthMultiplier);
                if (wave > EndlessRules.EndlessGrowthStartWave)
                {
                    maxHealth *= EndlessRules.GeometricHealthMultiplier(wave);
                }
                if (mutation == WaveMutation.ThickShell) maxHealth *= EndlessRules.ThickShellHealthMultiplier;
                if (mutation == WaveMutation.Giant) maxHealth *= EndlessRules.GiantHealthMultiplier;
                if (isBoss && _dualBossThisWave) maxHealth *= 0.65f;
                if (isBoss && game.MapIndex == 0)
                {
                    maxHealth = Mathf.Max(maxHealth, Map1BossMinHealth + Mathf.Max(0, wave - 5) * 120f);
                }
                health.SetMaxHealth(Mathf.Max(1f, maxHealth));
                health.Died += OnEnemyDied;
                _alive.Add(new SpawnedEnemy(health, kind));

                float shield = RunModifiers.EnemyStartingShield;
                if (mutation == WaveMutation.EnergyShield) shield += EndlessRules.EnergyShieldAmount;
                if (shield > 0f) health.AddShield(shield);
                if (mutation == WaveMutation.ThickShell)
                {
                    health.AddDamageModifier((amount, _) =>
                        Mathf.Max(amount - EndlessRules.ThickShellArmorFlat, amount * 0.5f));
                }
            }

            var controller = go.GetComponent<EnemyController>();
            if (controller != null)
            {
                float speed = config.moveSpeed > 0f ? config.moveSpeed : controller.MoveSpeed;
                speed += config.speedPerWave * (wave - 1);
                if (config.maxSpeed > 0f) speed = Mathf.Min(config.maxSpeed, speed);
                speed *= Mathf.Max(0.1f, RunModifiers.EnemySpeedMultiplier);
                if (mutation == WaveMutation.SwiftWind) speed *= EndlessRules.SwiftSpeedMultiplier;
                if (bounty) speed *= BountySpeedMultiplier;
                controller.MoveSpeed = speed;
                controller.KnockbackScale = config.knockbackScale;
                if (mutation == WaveMutation.Giant) controller.KnockbackScale *= EndlessRules.GiantKnockbackScale;
                float damage = controller.AttackDamage * config.attackDamageScale;
                if (_map != null) damage *= _map.damageMultiplier;
                damage *= Mathf.Max(0.05f, RunModifiers.EnemyDamageMultiplier * RunModifiers.AllDamageMultiplier);
                controller.AttackDamage = damage;
                controller.SetAttackRateMultiplier(this, 1f / Mathf.Max(0.1f, RunModifiers.EnemyAttackIntervalMultiplier));

                if (isBoss && RunModifiers.BossRageDelaySeconds > 0f)
                {
                    EnemyRageGrowth rage = go.GetComponent<EnemyRageGrowth>();
                    if (rage == null) rage = go.AddComponent<EnemyRageGrowth>();
                    rage.Configure(RunModifiers.BossRageDelaySeconds, RunModifiers.BossRageGrowthPerSecond, RunModifiers.BossRageMaxBonus);
                }
                if (!isBoss && RunModifiers.BerserkFury && RunModifiers.BerserkThreshold > 0f)
                {
                    EnemyBerserkModifier berserk = go.GetComponent<EnemyBerserkModifier>();
                    if (berserk == null) berserk = go.AddComponent<EnemyBerserkModifier>();
                    berserk.Configure(RunModifiers.BerserkThreshold, RunModifiers.BerserkSpeedBonus, RunModifiers.BerserkDamageBonus);
                }
                if (!isBoss && mutation == WaveMutation.VolatileDeath)
                {
                    EnemyVolatileOnDeath volatileDeath = go.GetComponent<EnemyVolatileOnDeath>();
                    if (volatileDeath == null) volatileDeath = go.AddComponent<EnemyVolatileOnDeath>();
                    volatileDeath.Configure();
                }

                // 迷宫 Boss 在玩家进房前锁在 Boss 房内；玩家进门后 BossRoomGate 会把 LeashBounds 置空。
                MazeGrid grid = MazeGrid.Current;
                if (isBoss && grid != null && grid.HasBossRoom)
                {
                    controller.LeashBounds = grid.BossRoomBounds;
                }
            }

            if (bounty)
            {
                BountySpawnedCount++;
                var bountyVisual = go.GetComponent<RogueTPS.Characters.CharacterVisual>();
                if (bountyVisual != null) bountyVisual.SetTint(BountyGoldColor);
                AttachBountyMarker(go);
                var dropper = go.GetComponent<HealthPickupDropper>();
                if (dropper != null) dropper.ForceAlwaysDrop();
            }

            if (mutation == WaveMutation.Giant) scale *= EndlessRules.GiantScaleMultiplier;
            if (scale > 0f && !Mathf.Approximately(scale, 1f))
                go.transform.localScale = go.transform.localScale * scale;

            AttachBrain(go, kind);
            if (kind == EnemyKind.Bomber)
            {
                BomberEnemyBrain bomber = go.GetComponent<BomberEnemyBrain>();
                if (bomber != null)
                {
                    bomber.ExplosionRadius *= RunModifiers.BomberRadiusMultiplier;
                    bomber.FuseTime *= RunModifiers.BomberFuseMultiplier;
                }
            }
            if (!isBoss) TryAttachTactical(go, kind, game);

            // 远程弹丸 / 自爆爆炸的伤害在 Brain 的序列化字段上，按地图倍率与修正缩放一次。
            if (_map != null)
            {
                var brain = go.GetComponent<EnemyBrainBase>();
                if (brain != null)
                {
                    brain.ScaleDamage(_map.damageMultiplier * Mathf.Max(0.05f, RunModifiers.EnemyDamageMultiplier * RunModifiers.AllDamageMultiplier));
                }
            }

            // 精英词缀：按本波配额消耗并附着（Boss 永不精英化）。
            if (allowElite && !isBoss && _eliteQuota[(int)kind] > 0)
            {
                _eliteQuota[(int)kind]--;
                AffixType affix = PickAffixType();
                _waveAffixTypes.Add(affix);
                EnemyAffix.Attach(go, kind, affix);
            }

            // D1 精英 / Boss / 普通怪的晶币掉落（E1）：组件在死亡时按 EnemyTag 与 EnemyAffix 判定。
            CoinDropper.Ensure(go);

            // Boss 必掉血包（R6）：Boss 和普通敌人共用预制体，只能运行时覆盖这一只的掉落概率。
            if (isBoss)
            {
                var dropper = go.GetComponent<HealthPickupDropper>();
                if (dropper != null) dropper.ForceAlwaysDrop();

                BossSkillProfile profile = ResolveBossProfile(game, wave, bossIndex);
                BossSkillController skill = go.GetComponent<BossSkillController>();
                if (skill == null) skill = go.AddComponent<BossSkillController>();
                skill.Configure(profile);

                // 地图开关：只有配了半血召唤的地图才挂 BossSummonOnce（地图 1 不挂）。
                if (_map != null && _map.bossSummonOnHalfHealth)
                {
                    BossSummonOnce summon = go.GetComponent<BossSummonOnce>();
                    if (summon == null) summon = go.AddComponent<BossSummonOnce>();
                    if (profile == BossSkillProfile.Sand)
                    {
                        summon.Configure(EnemyKind.Swarm, 2, EnemyKind.Bomber, 2);
                    }
                }
            }

            return true;
        }

        /// <summary>D2 新战术敌人：按地图与波次把部分重装/远程替换为盾卫兵、冲锋兵、激光狙击兵。</summary>
        private void TryAttachTactical(GameObject go, EnemyKind kind, GameDirector game)
        {
            if (game == null) return;
            int mapIndex = game.MapIndex;
            int wave = CurrentWave;
            if (kind == EnemyKind.Heavy && mapIndex >= 1 && wave >= 2)
            {
                int shielderQuota = mapIndex >= 2 ? 2 : 1;
                int chargerQuota = wave >= 3 ? (mapIndex >= 2 ? 2 : 1) : 0;
                if (_shielderSpawned < shielderQuota)
                {
                    _shielderSpawned++;
                    TacticalEnemyFactory.Attach(go, TacticalRole.Shielder);
                }
                else if (_chargerSpawned < chargerQuota)
                {
                    _chargerSpawned++;
                    TacticalEnemyFactory.Attach(go, TacticalRole.Charger);
                }
            }
            else if (kind == EnemyKind.Ranged && mapIndex >= 1 && wave >= 3)
            {
                int sniperQuota = mapIndex >= 2 ? 2 : 1;
                if (_sniperSpawned < sniperQuota)
                {
                    _sniperSpawned++;
                    TacticalEnemyFactory.Attach(go, TacticalRole.Sniper);
                }
            }
        }

        /// <summary>
        /// 独立生成一只不进入主战场波次账本的敌人（E4 藏宝室挑战房用）：不加入 _queue / _alive / _reinforcementQueue，
        /// 调用方自行持有引用并负责清理。ForceActiveForChallenge 让它在非 Fighting 阶段也照常行动。
        /// </summary>
        public EnemyHealth SpawnStandaloneEnemy(EnemyKind kind, Vector3 position, float healthMultiplier = 1f)
        {
            GameDirector game = GameDirector.Instance;
            if (game == null) return null;
            GameObject prefab = ResolvePrefab(kind);
            if (prefab == null) return null;
            EnsureTable();

            EnemyTypeConfig config = _table.GetType(kind) ?? new EnemyTypeConfig { kind = kind };
            int wave = Mathf.Max(1, CurrentWave > 0 ? CurrentWave : game.Wave);
            float scale = _table.GetSpawnScale(kind, wave);

            GameObject go = Instantiate(prefab, position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.name = prefab.name;
            SetLayer(go, LayerMask.NameToLayer("Enemy"));

            EnemyTag tag = go.GetComponent<EnemyTag>();
            if (tag == null) tag = go.AddComponent<EnemyTag>();
            tag.Initialize(kind, wave, false);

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
                maxHealth *= Mathf.Max(0.05f, RunModifiers.EnemyHealthMultiplier * RunModifiers.UnitHealthMultiplier);
                maxHealth *= Mathf.Max(0.05f, healthMultiplier);
                health.SetMaxHealth(Mathf.Max(1f, maxHealth));
                if (RunModifiers.EnemyStartingShield > 0f) health.AddShield(RunModifiers.EnemyStartingShield);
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
                damage *= Mathf.Max(0.05f, RunModifiers.EnemyDamageMultiplier * RunModifiers.AllDamageMultiplier);
                controller.AttackDamage = damage;
                controller.ForceActiveForChallenge = true;
            }

            if (scale > 0f && !Mathf.Approximately(scale, 1f))
                go.transform.localScale = go.transform.localScale * scale;

            AttachBrain(go, kind);
            if (_map != null)
            {
                var brain = go.GetComponent<EnemyBrainBase>();
                if (brain != null)
                {
                    brain.ScaleDamage(_map.damageMultiplier * Mathf.Max(0.05f, RunModifiers.EnemyDamageMultiplier * RunModifiers.AllDamageMultiplier));
                }
            }

            CoinDropper.Ensure(go);
            return health;
        }

        /// <summary>
        /// 波次目标专用精英头目（D4 斩首猎杀波）：直接生成并登记进本波存活账本（清波/清场能一并处理），
        /// 带指定词缀与红色头顶标记。
        /// </summary>
        public EnemyHealth SpawnObjectiveTarget(EnemyKind kind, AffixType affix, float healthMultiplier = 1f)
        {
            GameDirector game = GameDirector.Instance;
            if (game == null || _map == null) return null;
            GameObject prefab = ResolvePrefab(kind);
            if (prefab == null) return null;
            EnsureTable();

            EnemyTypeConfig config = _table.GetType(kind) ?? new EnemyTypeConfig { kind = kind };
            int wave = Mathf.Max(1, CurrentWave);
            float scale = _table.GetSpawnScale(kind, wave);
            Vector3 point = FindSpawnPoint(game, scale);

            GameObject go = Instantiate(prefab, point, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.name = prefab.name;
            SetLayer(go, LayerMask.NameToLayer("Enemy"));

            EnemyTag tag = go.GetComponent<EnemyTag>();
            if (tag == null) tag = go.AddComponent<EnemyTag>();
            tag.Initialize(kind, wave, false);

            var visual = go.GetComponent<RogueTPS.Characters.CharacterVisual>();
            if (visual != null) visual.SetTint(_map.enemyTint);

            var health = go.GetComponent<EnemyHealth>();
            if (health != null)
            {
                float maxHealth = health.MaxHealth * config.healthScale + config.healthPerWave * (wave - 1);
                maxHealth *= _map.healthMultiplier;
                maxHealth *= Mathf.Max(0.05f, RunModifiers.EnemyHealthMultiplier * RunModifiers.UnitHealthMultiplier);
                maxHealth *= Mathf.Max(0.05f, healthMultiplier);
                health.SetMaxHealth(Mathf.Max(1f, maxHealth));
                health.Died += OnEnemyDied;
                _alive.Add(new SpawnedEnemy(health, kind));
                if (RunModifiers.EnemyStartingShield > 0f) health.AddShield(RunModifiers.EnemyStartingShield);
            }

            var controller = go.GetComponent<EnemyController>();
            if (controller != null)
            {
                float speed = config.moveSpeed > 0f ? config.moveSpeed : controller.MoveSpeed;
                speed += config.speedPerWave * (wave - 1);
                if (config.maxSpeed > 0f) speed = Mathf.Min(config.maxSpeed, speed);
                speed *= Mathf.Max(0.1f, RunModifiers.EnemySpeedMultiplier);
                controller.MoveSpeed = speed;
                controller.KnockbackScale = config.knockbackScale;
                float damage = controller.AttackDamage * config.attackDamageScale * _map.damageMultiplier;
                damage *= Mathf.Max(0.05f, RunModifiers.EnemyDamageMultiplier * RunModifiers.AllDamageMultiplier);
                controller.AttackDamage = damage;
            }

            if (scale > 0f && !Mathf.Approximately(scale, 1f))
                go.transform.localScale = go.transform.localScale * scale;

            AttachBrain(go, kind);
            if (_map != null)
            {
                var brain = go.GetComponent<EnemyBrainBase>();
                if (brain != null)
                {
                    brain.ScaleDamage(_map.damageMultiplier * Mathf.Max(0.05f, RunModifiers.EnemyDamageMultiplier * RunModifiers.AllDamageMultiplier));
                }
            }

            EnemyAffix.Attach(go, kind, affix);
            CoinDropper.Ensure(go);
            AttachObjectiveMarker(go);
            return health;
        }

        /// <summary>
        /// 立即移除本波所有残余敌人与刷怪队列，不触发死亡掉落与自爆（D4 占点 / 生存 / 斩首完成后清场）。
        /// 直接销毁物体而不是 Kill()，避免自爆怪死亡爆炸伤到玩家。
        /// </summary>
        public void ClearRemainingEnemiesSilently()
        {
            for (int i = 0; i < _alive.Count; i++)
            {
                EnemyHealth health = _alive[i].Health;
                if (health == null) continue;
                health.Died -= OnEnemyDied;
                health.gameObject.SetActive(false);
                Destroy(health.gameObject);
            }
            _alive.Clear();
            _queue.Clear();
            _reinforcementQueue.Clear();
            for (int i = 0; i < _planned.Length; i++) _planned[i] = 0;
            for (int i = 0; i < _reinforcements.Length; i++) _reinforcements[i] = 0;
            for (int i = 0; i < _eliteQuota.Length; i++) _eliteQuota[i] = 0;
            _waveAffixTypes.Clear();
            _running = false;
        }

        private static void AttachObjectiveMarker(GameObject enemy)
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.name = "ObjectiveMarker";
            marker.transform.SetParent(enemy.transform, false);
            marker.transform.localPosition = new Vector3(0f, 2.5f, 0f);
            marker.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            marker.transform.localScale = Vector3.one * 0.42f;
            Collider markerCollider = marker.GetComponent<Collider>();
            if (markerCollider != null)
            {
                markerCollider.enabled = false;
                Destroy(markerCollider);
            }
            MeshRenderer markerRenderer = marker.GetComponent<MeshRenderer>();
            if (markerRenderer != null) markerRenderer.sharedMaterial = FxMaterials.Unlit(TargetRedColor);
        }

        /// <summary>解析 Boss 技能主题：普通地图按资产/下标，无尽 Boss 轮换三种主题，双 Boss 第二只顺延下一个主题。</summary>
        private BossSkillProfile ResolveBossProfile(GameDirector game, int wave, int bossIndex)
        {
            BossSkillProfile baseProfile;
            if (_map != null && _map.bossSkillProfile != BossSkillProfile.Auto)
            {
                baseProfile = _map.bossSkillProfile;
            }
            else if (game == null)
            {
                baseProfile = BossSkillProfile.Frost;
            }
            else
            {
                switch (game.MapIndex)
                {
                    case 0: baseProfile = BossSkillProfile.Frost; break;
                    case 1: baseProfile = BossSkillProfile.Sand; break;
                    default: baseProfile = BossSkillProfile.Grove; break;
                }
            }

            if (!IsEndlessWave(wave)) return baseProfile;

            int bossEvery = _table != null ? Mathf.Max(1, _table.BossEveryWaves) : 5;
            int mainBossWaves = _map != null ? Mathf.Max(1, _map.waves / bossEvery) : 1;
            int step = wave / bossEvery - mainBossWaves + bossIndex;
            if (step <= 0) return baseProfile;
            int index = ((ProfileIndex(baseProfile) + step) % 3 + 3) % 3;
            return ProfileFromIndex(index);
        }

        private static int ProfileIndex(BossSkillProfile profile)
        {
            switch (profile)
            {
                case BossSkillProfile.Frost: return 0;
                case BossSkillProfile.Sand: return 1;
                default: return 2;
            }
        }

        private static BossSkillProfile ProfileFromIndex(int index)
        {
            switch (((index % 3) + 3) % 3)
            {
                case 0: return BossSkillProfile.Frost;
                case 1: return BossSkillProfile.Sand;
                default: return BossSkillProfile.Grove;
            }
        }

        /// <summary>本波精英词缀选择：优先不重复；同一波「战旗光环」最多 1 个。</summary>
        private AffixType PickAffixType()
        {
            var unused = new List<AffixType>(6);
            var all = new List<AffixType>
            {
                AffixType.Swift, AffixType.Armored, AffixType.Splitting,
                AffixType.Volatile, AffixType.Barrier, AffixType.Banner,
            };
            for (int i = 0; i < all.Count; i++)
            {
                AffixType type = all[i];
                if (type == AffixType.Banner && _waveAffixTypes.Contains(AffixType.Banner)) continue;
                if (!_waveAffixTypes.Contains(type)) unused.Add(type);
            }
            if (unused.Count > 0) return unused[Random.Range(0, unused.Count)];

            // 6 种都用过且还有更多精英：允许非 Banner 重复。
            all.Remove(AffixType.Banner);
            return all[Random.Range(0, all.Count)];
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

        /// <summary>悬赏怪头顶的金色标记（自制小球，不依赖美术资产；随敌人一起销毁）。</summary>
        private static void AttachBountyMarker(GameObject enemy)
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = "BountyMarker";
            marker.transform.SetParent(enemy.transform, false);
            marker.transform.localPosition = new Vector3(0f, 2.15f, 0f);
            marker.transform.localScale = Vector3.one * 0.32f;

            Collider markerCollider = marker.GetComponent<Collider>();
            if (markerCollider != null)
            {
                markerCollider.enabled = false;
                Destroy(markerCollider);
            }
            MeshRenderer markerRenderer = marker.GetComponent<MeshRenderer>();
            if (markerRenderer != null) markerRenderer.sharedMaterial = FxMaterials.Unlit(BountyGoldColor);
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

        /// <summary>增援队列里的一条请求：普通增援或悬赏增援（后者刷出时加标记与必掉血包）。</summary>
        private readonly struct PendingSpawn
        {
            public readonly EnemyKind Kind;
            public readonly bool Bounty;

            public PendingSpawn(EnemyKind kind, bool bounty)
            {
                Kind = kind;
                Bounty = bounty;
            }
        }
    }
}
