using System;
using System.Collections;
using System.Collections.Generic;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Maps;
using RogueTPS.Player;
using RogueTPS.Props;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Arena
{
    /// <summary>藏宝室四种特殊挑战（每道裂隙门随机一种并在门提示里公示）。</summary>
    public enum ChallengeKind
    {
        /// <summary>60 秒内累计击杀 35 只敌人。</summary>
        TimedHunt = 0,
        /// <summary>开启诅咒宝箱后击杀 20 只敌人，期间每次受击直接扣真实生命。</summary>
        CursedChest = 1,
        /// <summary>击杀整波敌人且全程未受击。</summary>
        FlawlessTrial = 2,
        /// <summary>80 秒内沿 10 级浮空台登顶开启天空秘宝箱。</summary>
        Parkour = 3
    }

    /// <summary>
    /// E4 藏宝室挑战房：在主场景远端 (0,0,-400) 的独立 60m 平台里运行四种规则之一。
    /// 挑战敌人全部由 WaveSpawner.SpawnStandaloneEnemy 生成并只记在本控制器自己的列表里，
    /// 不进主战场波次账本；结束时在黑幕内清场并把玩家传送回裂隙门。
    /// </summary>
    public sealed class ChallengeRoomController : MonoBehaviour
    {
        public const float RoomSize = 60f;
        public const float TimedHuntDuration = 60f;
        public const int TimedHuntTarget = 35;
        public const float ParkourDuration = 80f;

        private const int TimedHuntSpawnBatch = 3;
        private const float TimedHuntSpawnInterval = 2f;
        private const int TimedHuntAliveCap = 15;
        private const float TimedHuntWarnSeconds = 10f;

        private const int CursedTotalEnemies = 25;
        private const int CursedBatchSize = 5;
        private const int CursedAliveCap = 15;
        private const float CursedSpawnInterval = 2f;

        private const int FlawlessSwarmCount = 20;
        private const int FlawlessRangedCount = 6;
        private const int FlawlessBomberCount = 2;
        private const float FlawlessScatterHalf = 22f;

        private const int ParkourPlatformCount = 10;
        private const float ParkourPlatformSize = 3f;
        private const float ParkourPlatformThickness = 0.3f;
        private const float ParkourStepDistance = 4.5f;
        private const float ParkourHeightStep = 1.2f;
        private const float ParkourArcRadius = 25f;
        private const float ParkourMoveAmplitude = 1.5f;
        private const float ParkourMovePeriod = 3f;
        private const int ParkourMovingIndexA = 3;
        private const int ParkourMovingIndexB = 7;
        private const float ParkourWarnSeconds = 10f;

        private const float CoverOffset = 18f;
        private const float WallThickness = 0.5f;
        private const float WallHeight = 5f;
        private const float ScatterHalfExtent = 24f;
        private const float ReturnHeightOffset = 0.1f;
        private const float FadeOutWait = 0.3f;

        private static readonly Color FloorColor = new Color(0.08f, 0.09f, 0.12f, 1f);
        private static readonly Color WallColor = new Color(0.16f, 0.17f, 0.24f, 1f);
        private static readonly Color CoverColor = new Color(0.22f, 0.23f, 0.30f, 1f);
        private static readonly Color PlatformColor = new Color(0.38f, 0.40f, 0.46f, 1f);
        private static readonly Color MovingPlatformColor = new Color(0.30f, 0.42f, 0.58f, 1f);
        private static readonly Color GoldColor = new Color(1f, 0.78f, 0.22f, 1f);
        private static readonly Color GoldTrimColor = new Color(1f, 0.92f, 0.55f, 1f);
        private static readonly Color OpenedGoldColor = new Color(0.42f, 0.30f, 0.12f, 1f);
        private static readonly Color RiftColor = new Color(0.55f, 0.32f, 0.95f, 1f);
        private static readonly Color SkyChestColor = new Color(1f, 0.85f, 0.35f, 1f);
        private static readonly Color OpenedChestColor = new Color(0.32f, 0.32f, 0.36f, 1f);
        private static readonly Color RedFrameColor = new Color(1f, 0.16f, 0.16f, 1f);

        public static readonly Vector3 RoomCenter = new Vector3(0f, 0f, -400f);
        public static readonly Vector3 RoomSpawnPoint = new Vector3(0f, 0.1f, -415f);

        /// <summary>10 个跳台基准台面中心的世界坐标（移动台取不含水平偏移的基准位）。</summary>
        public static Vector3[] ParkourPlatformPositions { get; } = BuildParkourPositions();

        private static readonly Vector3[] TimedHuntSpawnLocal =
        {
            new Vector3(-24f, 0.1f, -24f),
            new Vector3(24f, 0.1f, -24f),
            new Vector3(-24f, 0.1f, 24f),
            new Vector3(24f, 0.1f, 24f),
            new Vector3(0f, 0.1f, -24f),
            new Vector3(0f, 0.1f, 24f),
            new Vector3(-24f, 0.1f, 0f),
            new Vector3(24f, 0.1f, 0f)
        };

        public static ChallengeRoomController Instance { get; private set; }

        /// <summary>挑战房是否正在进行。</summary>
        public static bool IsActive => Instance != null;

        public ChallengeKind Kind { get; private set; }
        public bool IsCompleted { get; private set; }
        public float TimeRemaining { get; private set; }
        public int Kills { get; private set; }
        public int KillProgress { get; private set; }
        public int CurseTarget = 20;
        public bool CursedActivated { get; private set; }
        public bool TookDamage { get; private set; }
        public int RemainingEnemies => _enemies.Count;

        /// <summary>每个跳台的台面基准高度（1.2、2.4 … 12.0），相邻高差恒为 1.2 m。</summary>
        public float[] PlatformBaseHeights { get; } = BuildParkourHeights();

        /// <summary>跳台基准台面中心世界坐标。</summary>
        public IReadOnlyList<Vector3> PlatformPositions => ParkourPlatformPositions;

        private readonly List<EnemyHealth> _enemies = new List<EnemyHealth>();
        private readonly List<Vector3> _scatterUsed = new List<Vector3>(32);
        private readonly List<MovingPlatform> _movingPlatforms = new List<MovingPlatform>(2);

        private GameDirector _game;
        private Transform _root;
        private Vector3 _portalPosition;
        private MazeGrid _savedMazeGrid;
        private Coroutine _ruleRoutine;
        private ChallengeRoomInteractable _cursedChest;
        private ChallengeRoomInteractable _evacuatePoint;
        private ChallengeRoomInteractable _skyChest;
        private Renderer _cursedChestRenderer;
        private Renderer _skyChestRenderer;
        private GameObject _redFrame;
        private bool _challengeEntered;
        private bool _finishStarted;
        private bool _cleanedUp;
        private bool _rewardGranted;
        private bool _flawlessSpawned;
        private bool _playerSubscribed;
        private bool _parkourBuilt;
        private bool _parkourWarned;
        private bool _skyChestOpened;
        private float _parkourPhase;
        private float _redBlinkTimer;
        private int _cursedSpawned;

        private sealed class MovingPlatform
        {
            public Transform Transform;
            public Vector3 BaseLocalPosition;
        }

        /// <summary>挑战类型的中文名称（裂隙门提示与测试共用）。</summary>
        public static string GetChallengeName(ChallengeKind kind)
        {
            switch (kind)
            {
                case ChallengeKind.TimedHunt: return "限时猎杀";
                case ChallengeKind.CursedChest: return "诅咒宝箱";
                case ChallengeKind.FlawlessTrial: return "无伤试炼";
                case ChallengeKind.Parkour: return "立体跑酷台";
                default: return "未知挑战";
            }
        }

        /// <summary>兼容入口：每张地图刷 1 道裂隙门（实现位于 RiftPortalInteractable）。</summary>
        public static void SpawnForMap(GameDirector game, int mapIndex)
        {
            RiftPortalInteractable.SpawnForMap(game, mapIndex);
        }

        /// <summary>开始一场挑战：创建独立控制器对象并执行进场流程。</summary>
        public static void StartChallenge(GameDirector game, ChallengeKind kind, Vector3 portalPosition)
        {
            if (game == null || Instance != null) return;
            var go = new GameObject("ChallengeRoomController");
            ChallengeRoomController controller = go.AddComponent<ChallengeRoomController>();
            controller._game = game;
            controller.Kind = kind;
            controller._portalPosition = portalPosition;
            controller.StartCoroutine(controller.EnterRoutine());
        }

        /// <summary>结束挑战（成功/失败/放弃统一入口）：黑幕、清场、传送回裂隙门。</summary>
        public void Finish(bool success)
        {
            if (_finishStarted) return;
            _finishStarted = true;
            IsCompleted = success;
            if (_ruleRoutine != null)
            {
                StopCoroutine(_ruleRoutine);
                _ruleRoutine = null;
            }
            UnsubscribePlayerDamaged();
            StartCoroutine(FinishRoutine());
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            UnsubscribePlayerDamaged();
            if (!_cleanedUp)
            {
                for (int i = 0; i < _enemies.Count; i++)
                {
                    EnemyHealth enemy = _enemies[i];
                    if (enemy != null) enemy.Died -= OnEnemyDied;
                }
                _enemies.Clear();
            }
        }

        private IEnumerator EnterRoutine()
        {
            if (_game == null || _game.PlayerController == null || _game.PlayerHealth == null
                || _game.PlayerHealth.IsDead
                || _game.CurrentPhase == GameDirector.Phase.Dead
                || _game.CurrentPhase == GameDirector.Phase.Transition)
            {
                DestroySelf();
                yield break;
            }

            _game.OnChallengeRoomEntered();
            _challengeEntered = true;
            SuspendMazeGrid();

            if (_game.Hud != null) _game.Hud.FadeOut(0.25f);
            yield return WaitUnscaled(FadeOutWait);
            if (_finishStarted) yield break;
            if (_game == null || _game.PlayerController == null || _game.PlayerHealth == null || _game.PlayerHealth.IsDead)
            {
                AbortOnDeath();
                yield break;
            }

            BuildPlatform();
            Physics.SyncTransforms();
            _game.PlayerController.TeleportTo(RoomSpawnPoint);
            InitializeRule();
            Physics.SyncTransforms();
            yield return null;
            if (_finishStarted) yield break;
            if (_game != null && _game.Hud != null) _game.Hud.FadeIn();
        }

        private IEnumerator FinishRoutine()
        {
            if (_game != null && _game.Hud != null) _game.Hud.FadeOut(0.25f);
            yield return WaitUnscaled(FadeOutWait);

            CleanupRoom();
            RestoreMazeGrid();

            if (_game != null)
            {
                if (_game.PlayerController != null)
                {
                    _game.PlayerController.TeleportTo(_portalPosition + Vector3.up * ReturnHeightOffset);
                }
                if (_challengeEntered)
                {
                    _challengeEntered = false;
                    _game.OnChallengeRoomLeft();
                }
                if (_game.Hud != null) _game.Hud.FadeIn();
            }

            if (Instance == this) Instance = null;
            Destroy(gameObject);
        }

        /// <summary>玩家死亡或主流程切场景：不传送、不复活，直接静默清场。</summary>
        private void AbortOnDeath()
        {
            if (_finishStarted) return;
            _finishStarted = true;
            if (_ruleRoutine != null)
            {
                StopCoroutine(_ruleRoutine);
                _ruleRoutine = null;
            }
            UnsubscribePlayerDamaged();
            CleanupRoom();
            RestoreMazeGrid();
            if (_challengeEntered && _game != null)
            {
                _challengeEntered = false;
                _game.OnChallengeRoomLeft();
            }
            if (Instance == this) Instance = null;
            Destroy(gameObject);
        }

        private void DestroySelf()
        {
            if (Instance == this) Instance = null;
            Destroy(gameObject);
        }

        private void Update()
        {
            if (!_cleanedUp) UpdateMovingPlatforms();
            UpdateRedFrame();
            if (_finishStarted || !_challengeEntered) return;
            if (_game == null)
            {
                AbortOnDeath();
                return;
            }
            PlayerHealth health = _game.PlayerHealth;
            if (health == null || health.IsDead
                || _game.CurrentPhase == GameDirector.Phase.Dead
                || _game.CurrentPhase == GameDirector.Phase.Transition)
            {
                AbortOnDeath();
            }
        }

        private void InitializeRule()
        {
            switch (Kind)
            {
                case ChallengeKind.TimedHunt:
                    TimeRemaining = TimedHuntDuration;
                    BuildRedFrame();
                    _ruleRoutine = StartCoroutine(RunTimedHunt());
                    break;
                case ChallengeKind.CursedChest:
                    BuildCursedChest();
                    _ruleRoutine = StartCoroutine(RunCursedChest());
                    break;
                case ChallengeKind.FlawlessTrial:
                    _scatterUsed.Clear();
                    _ruleRoutine = StartCoroutine(RunFlawlessTrial());
                    break;
                case ChallengeKind.Parkour:
                    TimeRemaining = ParkourDuration;
                    _parkourWarned = false;
                    _parkourPhase = 0f;
                    BuildParkour();
                    BuildParkourChest();
                    _ruleRoutine = StartCoroutine(RunParkour());
                    break;
            }
        }

        // —— 限时猎杀 ——

        private IEnumerator RunTimedHunt()
        {
            TimeRemaining = TimedHuntDuration;
            float spawnTimer = 0f;
            bool warned = false;
            while (!_finishStarted)
            {
                float dt = Time.deltaTime;
                if (dt > 0f) TimeRemaining -= dt;
                if (Kills >= TimedHuntTarget)
                {
                    CompleteTimedHunt();
                    yield break;
                }
                if (TimeRemaining <= 0f)
                {
                    TimeRemaining = 0f;
                    if (!_rewardGranted && _game != null)
                    {
                        _rewardGranted = true;
                        _game.AddCoins(20, true);
                        _game.ShowToast("限时猎杀结束：未达成目标");
                    }
                    Finish(false);
                    yield break;
                }
                if (!warned && TimeRemaining <= TimedHuntWarnSeconds)
                {
                    warned = true;
                    if (_game != null) _game.ShowToast("剩余 10 秒");
                }
                if (_game != null && _game.Spawner != null)
                {
                    spawnTimer -= dt;
                    if (spawnTimer <= 0f)
                    {
                        spawnTimer = TimedHuntSpawnInterval;
                        SpawnTimedHuntBatch();
                    }
                }
                yield return null;
            }
        }

        private void SpawnTimedHuntBatch()
        {
            int room = TimedHuntAliveCap - _enemies.Count;
            if (room <= 0) return;
            int count = Mathf.Min(TimedHuntSpawnBatch, room);
            for (int i = 0; i < count; i++)
            {
                Vector3 local = TimedHuntSpawnLocal[UnityEngine.Random.Range(0, TimedHuntSpawnLocal.Length)];
                local.x += UnityEngine.Random.Range(-2f, 2f);
                local.z += UnityEngine.Random.Range(-2f, 2f);
                SpawnChallengeEnemy(RollTimedHuntKind(), RoomCenter + local, 1f);
            }
        }

        private static EnemyKind RollTimedHuntKind()
        {
            int roll = UnityEngine.Random.Range(0, 4);
            if (roll <= 1) return EnemyKind.Swarm;
            return roll == 2 ? EnemyKind.Ranged : EnemyKind.Bomber;
        }

        private void CompleteTimedHunt()
        {
            if (_rewardGranted) return;
            _rewardGranted = true;
            if (_game != null)
            {
                _game.ShowToast("限时猎杀成功");
                _game.OpenRewardOffer(RewardOfferKind.RareOrEpic);
                _game.AddCoins(60, true);
            }
            Finish(true);
        }

        private void BuildRedFrame()
        {
            if (_root == null || _redFrame != null) return;
            var frameRoot = new GameObject("TimedHuntRedFrame");
            frameRoot.transform.SetParent(_root, false);
            Material red = FxMaterials.Unlit(RedFrameColor);
            float edge = RoomSize * 0.5f - 0.7f;
            CreateBox(frameRoot.transform, "RedNorth", new Vector3(0f, 0.35f, edge), new Vector3(RoomSize - 1.4f, 0.16f, 0.16f), red, false);
            CreateBox(frameRoot.transform, "RedSouth", new Vector3(0f, 0.35f, -edge), new Vector3(RoomSize - 1.4f, 0.16f, 0.16f), red, false);
            CreateBox(frameRoot.transform, "RedEast", new Vector3(edge, 0.35f, 0f), new Vector3(0.16f, 0.16f, RoomSize - 1.4f), red, false);
            CreateBox(frameRoot.transform, "RedWest", new Vector3(-edge, 0.35f, 0f), new Vector3(0.16f, 0.16f, RoomSize - 1.4f), red, false);
            _redFrame = frameRoot;
            _redFrame.SetActive(false);
        }

        private void UpdateRedFrame()
        {
            if (_redFrame == null) return;
            bool shouldShow = !_finishStarted && Kind == ChallengeKind.TimedHunt && TimeRemaining > 0f && TimeRemaining <= TimedHuntWarnSeconds;
            if (!shouldShow)
            {
                if (_redFrame.activeSelf) _redFrame.SetActive(false);
                return;
            }
            _redBlinkTimer += Time.unscaledDeltaTime;
            bool visible = Mathf.Repeat(_redBlinkTimer, 0.5f) < 0.3f;
            if (_redFrame.activeSelf != visible) _redFrame.SetActive(visible);
        }

        // —— 诅咒宝箱 ——

        private IEnumerator RunCursedChest()
        {
            while (!_finishStarted && !CursedActivated) yield return null;
            if (_finishStarted) yield break;

            float spawnTimer = 0f;
            while (!_finishStarted)
            {
                float dt = Time.deltaTime;
                spawnTimer -= dt;
                if (spawnTimer <= 0f && _cursedSpawned < CursedTotalEnemies)
                {
                    spawnTimer = CursedSpawnInterval;
                    SpawnCursedBatch();
                }
                yield return null;
            }
        }

        private void BuildCursedChest()
        {
            _cursedChest = CreateInteractable("CursedChest", Vector3.zero, "按 E 开启诅咒宝箱", OnCursedChestInteract);
            GameObject box = CreateBox(_cursedChest.transform, "CursedChestBody", new Vector3(0f, 0.55f, 0f), new Vector3(1.3f, 1f, 0.9f), FxMaterials.Unlit(GoldColor), false);
            _cursedChestRenderer = box.GetComponent<Renderer>();
            CreateBox(_cursedChest.transform, "CursedChestTrim", new Vector3(0f, 1.08f, 0f), new Vector3(1.42f, 0.12f, 1.02f), FxMaterials.Unlit(GoldTrimColor), false);

            _evacuatePoint = CreateInteractable("EvacuateRift", new Vector3(8f, 0f, -15f), "按 E 撤离藏宝室", OnEvacuateInteract);
            CreateBox(_evacuatePoint.transform, "EvacuatePillar", new Vector3(0f, 1.1f, 0f), new Vector3(0.8f, 2.2f, 0.8f), FxMaterials.Unlit(RiftColor), false);
        }

        private void OnCursedChestInteract()
        {
            if (_finishStarted || CursedActivated) return;
            CursedActivated = true;
            if (_cursedChest != null)
            {
                _cursedChest.SetCanInteract(false);
                _cursedChest.SetPrompt(string.Empty);
            }
            if (_cursedChestRenderer != null) _cursedChestRenderer.sharedMaterial = FxMaterials.Unlit(OpenedGoldColor);
            SubscribePlayerDamaged();
            if (_game != null) _game.ShowToast($"诅咒宝箱已开启：击杀目标 0 / {CurseTarget}");
        }

        private void OnEvacuateInteract()
        {
            if (_finishStarted) return;
            if (_game != null) _game.ShowToast("已撤离藏宝室");
            Finish(false);
        }

        private void SpawnCursedBatch()
        {
            int remainingTotal = CursedTotalEnemies - _cursedSpawned;
            if (remainingTotal <= 0) return;
            int room = CursedAliveCap - _enemies.Count;
            if (room <= 0) return;
            int count = Mathf.Min(CursedBatchSize, Mathf.Min(remainingTotal, room));
            for (int i = 0; i < count; i++)
            {
                Vector3 point = RandomRoomPoint(2.2f, 4.5f);
                EnemyHealth enemy = SpawnChallengeEnemy(RollCursedKind(), point, 1f);
                if (enemy != null) _cursedSpawned++;
            }
        }

        private static EnemyKind RollCursedKind()
        {
            int roll = UnityEngine.Random.Range(0, 3);
            if (roll == 0) return EnemyKind.Swarm;
            return roll == 1 ? EnemyKind.Ranged : EnemyKind.Bomber;
        }

        private void CompleteCursedChest()
        {
            if (_rewardGranted) return;
            _rewardGranted = true;
            if (_game != null)
            {
                _game.ShowToast("解咒成功");
                _game.OpenRewardOffer(RewardOfferKind.DoubleNormal);
                _game.AddCoins(80, true);
            }
            Finish(true);
        }

        // —— 无伤试炼 ——

        private IEnumerator RunFlawlessTrial()
        {
            SubscribePlayerDamaged();
            SpawnFlawlessWave();
            _flawlessSpawned = true;
            if (_enemies.Count == 0)
            {
                CompleteFlawless();
                yield break;
            }
            while (!_finishStarted) yield return null;
        }

        private void SpawnFlawlessWave()
        {
            float multiplier = 1f + Mathf.Max(0, _game != null ? _game.Wave : 0) * 0.05f;
            List<Vector3> points = BuildScatterGrid();
            int index = 0;
            for (int i = 0; i < FlawlessSwarmCount; i++) SpawnScattered(EnemyKind.Swarm, multiplier, points, ref index);
            for (int i = 0; i < FlawlessRangedCount; i++) SpawnScattered(EnemyKind.Ranged, multiplier, points, ref index);
            for (int i = 0; i < FlawlessBomberCount; i++) SpawnScattered(EnemyKind.Bomber, multiplier, points, ref index);
        }

        private void SpawnScattered(EnemyKind kind, float multiplier, List<Vector3> points, ref int index)
        {
            Vector3 point;
            if (index < points.Count)
            {
                point = points[index];
                index++;
            }
            else
            {
                point = RandomRoomPoint(2.2f, 4.5f);
            }
            SpawnChallengeEnemy(kind, point, multiplier);
        }

        /// <summary>在平台内铺一张 5.5 m 间距的打乱网格，取前 28 个点保证落点互不重叠。</summary>
        private List<Vector3> BuildScatterGrid()
        {
            var points = new List<Vector3>(96);
            for (float x = -FlawlessScatterHalf; x <= FlawlessScatterHalf + 0.01f; x += 5.5f)
            {
                for (float z = -FlawlessScatterHalf; z <= FlawlessScatterHalf + 0.01f; z += 5.5f)
                {
                    float jitterX = UnityEngine.Random.Range(-0.8f, 0.8f);
                    float jitterZ = UnityEngine.Random.Range(-0.8f, 0.8f);
                    Vector3 candidate = RoomCenter + new Vector3(x + jitterX, 0.1f, z + jitterZ);
                    if (IsNearCover(candidate)) continue;
                    if (_game != null && _game.PlayerTransform != null && !IsFarFromPlayer(candidate, 4.5f)) continue;
                    points.Add(candidate);
                }
            }
            for (int i = points.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                Vector3 swap = points[i];
                points[i] = points[j];
                points[j] = swap;
            }
            return points;
        }

        private void CompleteFlawless()
        {
            if (_rewardGranted) return;
            _rewardGranted = true;
            if (_game != null)
            {
                if (!TookDamage)
                {
                    _game.ShowToast("完美无伤！");
                    _game.OpenRewardOffer(RewardOfferKind.PerfectChallenge);
                }
                else
                {
                    _game.AddCoins(30, true);
                    _game.ShowToast("挑战完成：基础奖励");
                }
            }
            Finish(true);
        }

        // —— 立体跑酷台 ——

        private IEnumerator RunParkour()
        {
            TimeRemaining = ParkourDuration;
            _parkourWarned = false;
            while (!_finishStarted)
            {
                float dt = Time.deltaTime;
                if (dt > 0f) TimeRemaining -= dt;
                if (!_parkourWarned && TimeRemaining <= ParkourWarnSeconds)
                {
                    _parkourWarned = true;
                    if (_game != null) _game.ShowToast("剩余 10 秒");
                }
                if (TimeRemaining <= 0f)
                {
                    TimeRemaining = 0f;
                    if (_game != null)
                    {
                        _game.AddCoins(10, true);
                        _game.ShowToast("跑酷超时：参与奖励");
                    }
                    Finish(false);
                    yield break;
                }
                yield return null;
            }
        }

        private void BuildParkour()
        {
            _parkourBuilt = true;
            _movingPlatforms.Clear();
            Material platformMaterial = FxMaterials.Unlit(PlatformColor);
            Material movingMaterial = FxMaterials.Unlit(MovingPlatformColor);
            for (int i = 0; i < ParkourPlatformPositions.Length; i++)
            {
                Vector3 world = ParkourPlatformPositions[i];
                Vector3 localPosition = new Vector3(
                    world.x - RoomCenter.x,
                    world.y - ParkourPlatformThickness * 0.5f,
                    world.z - RoomCenter.z);
                bool moving = i == ParkourMovingIndexA || i == ParkourMovingIndexB;
                GameObject block = CreateBox(
                    _root,
                    moving ? "MovingPlatform" : "ParkourPlatform",
                    localPosition,
                    new Vector3(ParkourPlatformSize, ParkourPlatformThickness, ParkourPlatformSize),
                    moving ? movingMaterial : platformMaterial,
                    true);
                if (!moving) continue;
                _movingPlatforms.Add(new MovingPlatform { Transform = block.transform, BaseLocalPosition = localPosition });
            }
        }

        private void BuildParkourChest()
        {
            Vector3 top = ParkourPlatformPositions[ParkourPlatformPositions.Length - 1];
            Vector3 localPosition = new Vector3(top.x - RoomCenter.x, top.y - RoomCenter.y, top.z - RoomCenter.z);
            _skyChest = CreateInteractable("SkyChest", localPosition, "按 E 开启天空秘宝箱", OnSkyChestInteract);
            GameObject box = CreateBox(_skyChest.transform, "SkyChestBody", new Vector3(0f, 0.5f, 0f), new Vector3(0.9f, 1f, 0.9f), FxMaterials.Unlit(SkyChestColor), false);
            _skyChestRenderer = box.GetComponent<Renderer>();
        }

        private void OnSkyChestInteract()
        {
            if (_finishStarted || _skyChestOpened) return;
            _skyChestOpened = true;
            if (_skyChest != null)
            {
                _skyChest.SetCanInteract(false);
                _skyChest.SetPrompt(string.Empty);
            }
            if (_skyChestRenderer != null) _skyChestRenderer.sharedMaterial = FxMaterials.Unlit(OpenedChestColor);
            if (_game != null)
            {
                UpgradeDefinition card = _game.GrantRandomBuffCard(UpgradeRarity.Epic);
                if (_game.WeaponLevel >= GameDirector.MaxWeaponLevel) _game.AddCoins(100, true);
                else _game.GrantWeaponLevels(1);
                if (card != null) _game.ShowToast("天空秘宝：" + card.Title);
                else _game.ShowToast("天空秘宝已开启");
            }
            Finish(true);
        }

        private void UpdateMovingPlatforms()
        {
            if (!_parkourBuilt || _movingPlatforms.Count == 0) return;
            _parkourPhase += Time.deltaTime;
            float offset = Mathf.Sin(_parkourPhase * (Mathf.PI * 2f / ParkourMovePeriod)) * ParkourMoveAmplitude;
            for (int i = 0; i < _movingPlatforms.Count; i++)
            {
                MovingPlatform platform = _movingPlatforms[i];
                if (platform.Transform == null) continue;
                platform.Transform.localPosition = platform.BaseLocalPosition + new Vector3(offset, 0f, 0f);
            }
        }

        // —— 敌人与事件 ——

        private EnemyHealth SpawnChallengeEnemy(EnemyKind kind, Vector3 worldPosition, float healthMultiplier)
        {
            if (_game == null || _game.Spawner == null) return null;
            EnemyHealth enemy = _game.Spawner.SpawnStandaloneEnemy(kind, worldPosition, healthMultiplier);
            if (enemy == null) return null;
            _enemies.Add(enemy);
            enemy.Died += OnEnemyDied;
            return enemy;
        }

        private void OnEnemyDied(EnemyHealth enemy)
        {
            if (enemy != null) enemy.Died -= OnEnemyDied;
            if (!_enemies.Remove(enemy)) return;
            if (_finishStarted) return;

            Kills++;
            switch (Kind)
            {
                case ChallengeKind.TimedHunt:
                    if (Kills >= TimedHuntTarget) CompleteTimedHunt();
                    break;
                case ChallengeKind.CursedChest:
                    if (!CursedActivated) break;
                    KillProgress = Kills;
                    if (_game != null) _game.ShowToast($"诅咒进度：{KillProgress} / {CurseTarget}");
                    if (KillProgress >= CurseTarget) CompleteCursedChest();
                    break;
                case ChallengeKind.FlawlessTrial:
                    if (_flawlessSpawned && _enemies.Count == 0) CompleteFlawless();
                    break;
            }
        }

        private void SubscribePlayerDamaged()
        {
            if (_playerSubscribed || _game == null || _game.PlayerHealth == null) return;
            _game.PlayerHealth.Damaged += OnPlayerDamaged;
            _playerSubscribed = true;
        }

        private void UnsubscribePlayerDamaged()
        {
            if (!_playerSubscribed) return;
            _playerSubscribed = false;
            if (_game != null && _game.PlayerHealth != null) _game.PlayerHealth.Damaged -= OnPlayerDamaged;
        }

        private void OnPlayerDamaged(float amount)
        {
            if (_finishStarted) return;
            if (Kind == ChallengeKind.FlawlessTrial)
            {
                TookDamage = true;
                return;
            }
            if (Kind != ChallengeKind.CursedChest || !CursedActivated) return;
            PlayerHealth health = _game != null ? _game.PlayerHealth : null;
            if (health == null || health.IsDead) return;
            health.LoseHealthDirect(health.Health * 0.3f, 1f);
        }

        // —— 场地与工具 ——

        private void SuspendMazeGrid()
        {
            MazeGrid grid = MazeGrid.Current;
            if (grid == null) return;
            _savedMazeGrid = grid;
            MazeGrid.Clear();
        }

        private void RestoreMazeGrid()
        {
            if (_savedMazeGrid == null) return;
            MazeGrid.Register(_savedMazeGrid);
            _savedMazeGrid = null;
        }

        private void BuildPlatform()
        {
            if (_root != null) return;
            var rootGo = new GameObject("ChallengeRoomRoot");
            rootGo.transform.SetPositionAndRotation(RoomCenter, Quaternion.identity);
            _root = rootGo.transform;

            Material floorMaterial = FxMaterials.Unlit(FloorColor);
            Material wallMaterial = FxMaterials.Unlit(WallColor);
            Material coverMaterial = FxMaterials.Unlit(CoverColor);

            CreateBox(_root, "Floor", new Vector3(0f, -0.5f, 0f), new Vector3(RoomSize, 1f, RoomSize), floorMaterial, true);

            float wallOffset = RoomSize * 0.5f + WallThickness * 0.5f;
            float wallLength = RoomSize + WallThickness * 2f;
            CreateBox(_root, "WallNorth", new Vector3(0f, WallHeight * 0.5f, wallOffset), new Vector3(wallLength, WallHeight, WallThickness), wallMaterial, true);
            CreateBox(_root, "WallSouth", new Vector3(0f, WallHeight * 0.5f, -wallOffset), new Vector3(wallLength, WallHeight, WallThickness), wallMaterial, true);
            CreateBox(_root, "WallEast", new Vector3(wallOffset, WallHeight * 0.5f, 0f), new Vector3(WallThickness, WallHeight, wallLength), wallMaterial, true);
            CreateBox(_root, "WallWest", new Vector3(-wallOffset, WallHeight * 0.5f, 0f), new Vector3(WallThickness, WallHeight, wallLength), wallMaterial, true);

            CreateBox(_root, "CoverNE", new Vector3(CoverOffset, 1f, CoverOffset), new Vector3(2f, 2f, 2f), coverMaterial, true);
            CreateBox(_root, "CoverNW", new Vector3(-CoverOffset, 1f, CoverOffset), new Vector3(2f, 2f, 2f), coverMaterial, true);
            CreateBox(_root, "CoverSE", new Vector3(CoverOffset, 1f, -CoverOffset), new Vector3(2f, 2f, 2f), coverMaterial, true);
            CreateBox(_root, "CoverSW", new Vector3(-CoverOffset, 1f, -CoverOffset), new Vector3(2f, 2f, 2f), coverMaterial, true);
        }

        private ChallengeRoomInteractable CreateInteractable(string name, Vector3 localPosition, string prompt, Action onInteract)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root, false);
            go.transform.localPosition = localPosition;
            ChallengeRoomInteractable interactable = go.AddComponent<ChallengeRoomInteractable>();
            interactable.Configure(prompt, onInteract, true);
            interactable.Register();
            return interactable;
        }

        private static GameObject CreateBox(Transform parent, string name, Vector3 localPosition, Vector3 size, Material material, bool withCollider)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = size;
            if (!withCollider)
            {
                Collider collider = go.GetComponent<Collider>();
                if (collider != null) Destroy(collider);
            }
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null && material != null) renderer.sharedMaterial = material;
            return go;
        }

        private Vector3 RandomRoomPoint(float minSpacing, float minPlayerDistance)
        {
            Vector3 fallback = RoomCenter + new Vector3(0f, 0.1f, 10f);
            Vector3 lastCandidate = fallback;
            for (int attempt = 0; attempt < 60; attempt++)
            {
                Vector3 candidate = RoomCenter + new Vector3(
                    UnityEngine.Random.Range(-ScatterHalfExtent, ScatterHalfExtent),
                    0.1f,
                    UnityEngine.Random.Range(-ScatterHalfExtent, ScatterHalfExtent));
                lastCandidate = candidate;
                if (IsNearCover(candidate)) continue;
                if (minPlayerDistance > 0f && !IsFarFromPlayer(candidate, minPlayerDistance)) continue;
                bool blocked = false;
                if (minSpacing > 0f)
                {
                    for (int i = 0; i < _scatterUsed.Count; i++)
                    {
                        Vector3 used = _scatterUsed[i];
                        float dx = candidate.x - used.x;
                        float dz = candidate.z - used.z;
                        if (dx * dx + dz * dz < minSpacing * minSpacing)
                        {
                            blocked = true;
                            break;
                        }
                    }
                }
                if (blocked) continue;
                if (minSpacing > 0f) _scatterUsed.Add(candidate);
                return candidate;
            }
            if (minSpacing > 0f) _scatterUsed.Add(lastCandidate);
            return lastCandidate;
        }

        private bool IsFarFromPlayer(Vector3 point, float minDistance)
        {
            if (_game == null || _game.PlayerTransform == null) return true;
            Vector3 player = _game.PlayerTransform.position;
            float dx = point.x - player.x;
            float dz = point.z - player.z;
            return dx * dx + dz * dz >= minDistance * minDistance;
        }

        private static bool IsNearCover(Vector3 worldPosition)
        {
            float lx = Mathf.Abs(worldPosition.x - RoomCenter.x);
            float lz = Mathf.Abs(worldPosition.z - RoomCenter.z);
            return Mathf.Abs(lx - CoverOffset) < 1.8f && Mathf.Abs(lz - CoverOffset) < 1.8f;
        }

        private void CleanupRoom()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;
            UnsubscribePlayerDamaged();

            // 先退订再销毁：残敌被摧毁时不能触发击杀计数、奖励或失败判定。
            for (int i = 0; i < _enemies.Count; i++)
            {
                EnemyHealth enemy = _enemies[i];
                if (enemy == null) continue;
                enemy.Died -= OnEnemyDied;
                Destroy(enemy.gameObject);
            }
            _enemies.Clear();

            // 血包与晶币由掉落组件直接生成在根节点，按平台范围一次性清掉，不碰主场地掉落。
            HealthPickup[] pickups = FindObjectsOfType<HealthPickup>();
            for (int i = 0; i < pickups.Length; i++)
            {
                HealthPickup pickup = pickups[i];
                if (pickup == null || !IsInsideRoomArea(pickup.transform.position)) continue;
                Destroy(pickup.gameObject);
            }
            CoinPickup[] coins = FindObjectsOfType<CoinPickup>();
            for (int i = 0; i < coins.Length; i++)
            {
                CoinPickup coin = coins[i];
                if (coin == null || !IsInsideRoomArea(coin.transform.position)) continue;
                Destroy(coin.gameObject);
            }

            UnregisterInteractable(ref _cursedChest);
            UnregisterInteractable(ref _evacuatePoint);
            UnregisterInteractable(ref _skyChest);

            _cursedChestRenderer = null;
            _skyChestRenderer = null;
            _redFrame = null;
            _movingPlatforms.Clear();
            _parkourBuilt = false;

            if (_root != null)
            {
                Destroy(_root.gameObject);
                _root = null;
            }
        }

        private static void UnregisterInteractable(ref ChallengeRoomInteractable interactable)
        {
            if (interactable == null) return;
            interactable.Unregister();
            interactable = null;
        }

        private static bool IsInsideRoomArea(Vector3 position)
        {
            float dx = position.x - RoomCenter.x;
            float dz = position.z - RoomCenter.z;
            return Mathf.Abs(dx) <= RoomSize * 0.5f + 2f
                && Mathf.Abs(dz) <= RoomSize * 0.5f + 2f
                && position.y <= 30f;
        }

        private static IEnumerator WaitUnscaled(float seconds)
        {
            float remaining = seconds;
            while (remaining > 0f)
            {
                remaining -= Time.unscaledDeltaTime;
                yield return null;
            }
        }

        private static Vector3[] BuildParkourPositions()
        {
            Vector2 chordDir = new Vector2(20f, 30f).normalized;
            Vector2 normal = new Vector2(-chordDir.y, chordDir.x);
            float stepAngle = 2f * Mathf.Asin(ParkourStepDistance / (2f * ParkourArcRadius));
            float halfTotal = stepAngle * (ParkourPlatformCount - 1) * 0.5f;
            Vector2 arcCenter = -normal * (ParkourArcRadius * Mathf.Cos(halfTotal));
            var positions = new Vector3[ParkourPlatformCount];
            for (int i = 0; i < ParkourPlatformCount; i++)
            {
                float angle = (i - (ParkourPlatformCount - 1) * 0.5f) * stepAngle;
                Vector2 local = arcCenter + (normal * Mathf.Cos(angle) + chordDir * Mathf.Sin(angle)) * ParkourArcRadius;
                positions[i] = new Vector3(
                    RoomCenter.x + local.x,
                    ParkourHeightStep * (i + 1),
                    RoomCenter.z + local.y);
            }
            return positions;
        }

        private static float[] BuildParkourHeights()
        {
            var heights = new float[ParkourPlatformCount];
            for (int i = 0; i < heights.Length; i++) heights[i] = ParkourHeightStep * (i + 1);
            return heights;
        }
    }
}
