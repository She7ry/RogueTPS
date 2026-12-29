using System;
using System.Collections;
using System.Collections.Generic;
using RogueTPS.Arena;
using RogueTPS.Audio;
using RogueTPS.Cameras;
using RogueTPS.Characters;
using RogueTPS.Combat;
using RogueTPS.Enemies;
using RogueTPS.Inputs;
using RogueTPS.Maps;
using RogueTPS.Player;
using RogueTPS.Progression;
using RogueTPS.Props;
using RogueTPS.UI;
using RogueTPS.Upgrades;
using RogueTPS.Waves;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RogueTPS.Game
{
    /// <summary>
    /// 一局游戏的流程：开场 → 打波次 → 选增益 → 下一波；玩家死亡后按 R 重开。
    /// </summary>
    public sealed partial class GameDirector : MonoBehaviour
    {
        public enum Phase
        {
            Intro,
            Fighting,
            Upgrade,
            Dead,
            /// <summary>入口已开启，等玩家走进光柱。</summary>
            ExitOpen,
            /// <summary>正在切图（淡出中）：不响应玩法输入，也不抢鼠标。</summary>
            Transition,
            /// <summary>波间整备阶段（E2-0）：可开箱 / 逛行脚商 / 进挑战房，倒计时结束或按 G 提前开战。</summary>
            Breather
        }

        [SerializeField] private ArenaBuilder arena;
        [SerializeField] private WaveSpawner spawner;
        [SerializeField] private TpsCameraRig cameraRig;
        [SerializeField] private HudController hud;
        [SerializeField] private GameObject playerPrefab;
        [SerializeField] private float hurtShake = 0.25f;
        [SerializeField] private int rerollsPerRun = 3;
        [Tooltip("每批候选出现 1 张武器类卡（改装卡 / 换枪卡）的概率；否则 3 张全是 Buff。")]
        [SerializeField, Range(0f, 1f)] private float weaponCardChance = 0.3f;
        [Tooltip("每批候选出现 1 张主动装备卡（新装备 / 替换 / 升星）的概率；单独占位，不占武器卡名额。")]
        [SerializeField, Range(0f, 1f)] private float equipmentCardChance = 0.18f;
        [Tooltip("流派软定向：已持有同 Tag ≥2 层时，同稀有度内该 Tag 的卡权重提高；不改变稀有度总权重。")]
        [SerializeField] private bool softArchetypeWeighting = true;
        [Tooltip("流派软定向倍率（1.3~2.0，默认 1.5）。")]
        [SerializeField, Range(1.3f, 2f)] private float softTagWeightMultiplier = 1.5f;
        [Tooltip("玩家死亡后按 R 回营地（false = 重载当前地图）。")]
        [SerializeField] private bool returnToHubOnDeath = true;
        [SerializeField] private string hubSceneName = "Hub";

        [Tooltip("按顺序排列的地图。第 1 张留空时用代码默认的「冰封科研站」；整张数组留空时只有这一张。")]
        [SerializeField] private MapDefinition[] maps;

        /// <summary>武器改装等级上限（Mk.V）。</summary>
        public const int MaxWeaponLevel = 5;
        /// <summary>每升 1 级（Mk）的伤害加成比例。</summary>
        private const float WeaponLevelDamageBonus = 0.12f;
        /// <summary>每升 1 级（Mk）的射速加成比例。</summary>
        private const float WeaponLevelFireRateBonus = 0.06f;
        /// <summary>武器类卡里改装卡 : 换枪卡 的权重比。</summary>
        private const float WeaponUpgradeToSwapWeight = 3f;

        // —— 冲刺 5A 卡片数值（与规划锚点一致）——
        private const int DoubleBarrelPelletBonus = 2;
        private const float DoubleBarrelSpreadBonus = 1f;
        private const float WideSweepArcBonus = 40f;
        private const int WideSweepHitBonus = 2;
        private const int PiercingCountBonus = 1;
        private const float PiercingRetentionBonus = 0.10f;
        private const float ThermobaricRadiusBonus = 1.5f;
        private const float ThermobaricRatioBonus = 0.15f;
        private const float ThermobaricDirectDamageBonus = 0.10f;
        private const float BlastKnockbackBonus = 0.8f;
        private const int BountySwarmPerStack = 2;

        private float _phaseTimer;
        private bool _exitPending;
        private bool _talentsApplied;
        private UpgradeDefinition[] _offer;
        private CharacterVisual _visual;
        private ConditionalBuffs _conditionalBuffs;
        private List<UpgradeDefinition> _forcedOffer;
        private string _coreRelicId;
        private static readonly UpgradeDefinition[] NoOffer = new UpgradeDefinition[0];
        private readonly Dictionary<UpgradeDefinition, int> _stacks = new Dictionary<UpgradeDefinition, int>();
        private readonly List<UpgradeDefinition> _buffOrder = new List<UpgradeDefinition>();
        private readonly Dictionary<string, int> _weaponLevels = new Dictionary<string, int>();

        /// <summary>三选一全是武器卡时，最多整体重抽几次。</summary>
        private const int MaxWeaponOnlyRedraws = 3;

        /// <summary>调试快捷键跳到哪张地图（下标 1 = 地图 2）。</summary>
        private const int DebugJumpMapIndex = 1;

        public static GameDirector Instance { get; private set; }

        public ArenaBuilder Arena => arena;

        /// <summary>刷怪器（入口召唤、Bridge 验证用）。</summary>
        public WaveSpawner Spawner => spawner;

        private MapDefinition _defaultMap;

        /// <summary>当前地图；没配资产时是代码默认的「冰封科研站」实例。</summary>
        public MapDefinition CurrentMap { get; private set; }

        /// <summary>当前地图在 maps 数组里的下标（从 0 起）。</summary>
        public int MapIndex { get; private set; }

        /// <summary>当前地图名（HUD 用）。</summary>
        public string MapTitle => CurrentMap != null ? CurrentMap.title : MapDefinition.DefaultTitle;

        /// <summary>一共几张地图（没配数组时按 1 张算）。</summary>
        public int MapCount => maps != null && maps.Length > 0 ? maps.Length : 1;

        /// <summary>当前是不是最后一张地图：末位地图不开入口，继续无尽尾段。</summary>
        public bool IsLastMap => MapIndex >= MapCount - 1;

        /// <summary>按序号取地图；这一格没配资产时返回代码默认的「冰封科研站」。</summary>
        private MapDefinition ResolveMap(int index)
        {
            if (maps != null && index >= 0 && index < maps.Length && maps[index] != null) return maps[index];
            if (_defaultMap == null) _defaultMap = MapDefinition.CreateDefaultIceStation();
            return _defaultMap;
        }

        public Transform PlayerTransform { get; private set; }
        public PlayerHealth PlayerHealth { get; private set; }
        public PlayerController PlayerController { get; private set; }
        public PlayerWeapon PlayerWeapon { get; private set; }
        public PlayerEquipment Equipment { get; private set; }
        public Phase CurrentPhase { get; private set; } = Phase.Intro;
        public int Wave { get; private set; }
        public int EnemiesRemaining => spawner != null ? spawner.Pending + spawner.Alive : 0;

        /// <summary>当前武器的模型名，和 CharacterVisual.WeaponNames / WeaponCatalog.All[i].Name 是同一套名字。</summary>
        public string CurrentWeaponName { get; private set; } = "AK";

        /// <summary>当前武器的数值表；名字对不上时为 null。</summary>
        public WeaponDefinition CurrentWeapon => WeaponCatalog.Find(CurrentWeaponName);

        /// <summary>当前武器的类别（冲刺 1 发牌过滤专有卡时用）；名字对不上时为 Undefined。</summary>
        public WeaponType CurrentWeaponType => CurrentWeapon != null ? CurrentWeapon.WeaponType : WeaponType.Undefined;

        /// <summary>当前武器的改装等级（1 = Mk.I，最高 MaxWeaponLevel）。</summary>
        public int WeaponLevel => GetWeaponLevel(CurrentWeaponName);

        /// <summary>某把枪的改装等级；没记录的枪按 1 级算。</summary>
        public int GetWeaponLevel(string weaponName)
        {
            if (string.IsNullOrEmpty(weaponName)) return 1;
            return _weaponLevels.TryGetValue(weaponName, out int level) ? Mathf.Clamp(level, 1, MaxWeaponLevel) : 1;
        }

        /// <summary>当前武器标题（HUD 用），2 级以上带 Mk 后缀，如「突击步枪 Mk.III」；Mk.I 不显示后缀。</summary>
        public string CurrentWeaponTitle
        {
            get
            {
                string title = CurrentWeapon != null ? CurrentWeapon.Title : CurrentWeaponName;
                int level = WeaponLevel;
                return level <= 1 ? title : $"{title} Mk.{RomanLevel(level)}";
            }
        }

        /// <summary>天赋用：开局把当前武器的改装等级提高 levels 级（封顶 MaxWeaponLevel）。</summary>
        public void GrantWeaponLevels(int levels)
        {
            int add = Mathf.Max(0, levels);
            if (add <= 0 || string.IsNullOrEmpty(CurrentWeaponName)) return;
            SetWeaponLevel(CurrentWeaponName, GetWeaponLevel(CurrentWeaponName) + add);
        }

        /// <summary>天赋用：本局重掷次数 +count。</summary>
        public void AddRerolls(int count)
        {
            RerollsRemaining += Mathf.Max(0, count);
        }

        /// <summary>死亡面板的提示文案：回营地还是重开当前地图。</summary>
        public string RestartHint => returnToHubOnDeath ? "按 R 返回营地" : "按 R 重新开始";

        /// <summary>武器类卡里，换枪卡 / 改装卡的权重倍数（天赋「寻宝者 / 改装匠」可改）。</summary>
        public float WeaponSwapCardWeightMultiplier { get; set; } = 1f;
        public float WeaponUpgradeCardWeightMultiplier { get; set; } = 1f;

        /// <summary>流派软定向开关（默认开；关掉后同稀有度内不再按 Tag 加权）。</summary>
        public bool SoftArchetypeWeighting
        {
            get => softArchetypeWeighting;
            set => softArchetypeWeighting = value;
        }

        /// <summary>流派软定向倍率（1 = 关闭）。</summary>
        public float SoftTagWeightMultiplier
        {
            get => softTagWeightMultiplier;
            set => softTagWeightMultiplier = Mathf.Max(1f, value);
        }

        /// <summary>当前发牌实际使用的软定向倍率（开关关掉时为 1）。</summary>
        public float EffectiveSoftTagWeightMultiplier => softArchetypeWeighting ? Mathf.Max(1f, softTagWeightMultiplier) : 1f;

        /// <summary>本局还能重掷几次。</summary>
        public int RerollsRemaining { get; private set; }

        /// <summary>上一次发牌为"全是武器卡"整体重抽了几次（0～3）。</summary>
        public int LastOfferRedrawCount { get; private set; }

        /// <summary>已获得的一张 Buff 卡及其状态。</summary>
        public readonly struct AcquiredBuff
        {
            public readonly UpgradeDefinition Card;
            public readonly int Stacks;
            /// <summary>专有卡在当前武器类别下是否生效；通用卡恒为 true。</summary>
            public readonly bool IsActive;

            public AcquiredBuff(UpgradeDefinition card, int stacks, bool isActive)
            {
                Card = card;
                Stacks = stacks;
                IsActive = isActive;
            }
        }

        /// <summary>本局已获得的 Buff 卡（按获得顺序，不含武器卡）。</summary>
        public IReadOnlyList<AcquiredBuff> AcquiredBuffs
        {
            get
            {
                var list = new List<AcquiredBuff>(_buffOrder.Count);
                for (int i = 0; i < _buffOrder.Count; i++)
                {
                    UpgradeDefinition card = _buffOrder[i];
                    list.Add(new AcquiredBuff(card, GetStacks(card), card.AppliesTo(CurrentWeaponType)));
                }
                return list;
            }
        }

        /// <summary>某张卡已经叠了几层；没拿过返回 0。</summary>
        public int GetStacks(UpgradeDefinition card)
        {
            if (card == null) return 0;
            return _stacks.TryGetValue(card, out int stacks) ? stacks : 0;
        }

        /// <summary>Buff 获得、层数变化，或换枪（影响专有卡的休眠状态）时触发。</summary>
        public event Action BuffsChanged;

        private void OnWeaponSwapped()
        {
            BuffsChanged?.Invoke();
        }

        /// <summary>当前三选一的候选（只读）；没在发牌时是空列表，不会是 null。</summary>
        public IReadOnlyList<UpgradeDefinition> CurrentOffer => _offer != null ? _offer : NoOffer;

        /// <summary>当前是否正显示着三选一面板。</summary>
        public bool IsOfferingUpgrades => _offer != null;

        /// <summary>条件型增益的运行时（挂在玩家物体上）；玩家没生成时为 null。</summary>
        public ConditionalBuffs ConditionalBuffs => _conditionalBuffs;

        /// <summary>本局已选核心异能 ID；未选为 null/空。</summary>
        public string CoreRelicId => _coreRelicId;

        /// <summary>本局核心异能显示名；未选为空串。</summary>
        public string CoreRelicTitle
        {
            get
            {
                CoreRelicDefinition relic = CoreRelicCatalog.Find(_coreRelicId);
                return relic != null ? relic.Title : string.Empty;
            }
        }

        /// <summary>本局是否持有指定核心异能。</summary>
        public bool HasCoreRelic(string id)
        {
            return !string.IsNullOrEmpty(id) && string.Equals(_coreRelicId, id, StringComparison.Ordinal);
        }

        /// <summary>
        /// 孤狼核心异能：每张生效中的专有 Buff +4%，每张普通通用 Buff +1.5%（在其它武器倍率之后最后乘算）。
        /// 休眠中的专有卡不计入。
        /// </summary>
        public float GetLoneWolfDamageMultiplier(WeaponType weaponType)
        {
            if (!HasCoreRelic(CoreRelicCatalog.LoneWolfId)) return 1f;

            int activeExclusive = 0;
            int general = 0;
            for (int i = 0; i < _buffOrder.Count; i++)
            {
                UpgradeDefinition card = _buffOrder[i];
                if (card == null || GetStacks(card) <= 0) continue;
                if (card.IsEvolution || card.IsWeapon || card.IsEquipment) continue;
                if (card.Scope == UpgradeScope.Exclusive)
                {
                    if (card.AppliesTo(weaponType)) activeExclusive++;
                }
                else
                {
                    general++;
                }
            }
            return 1f + activeExclusive * 0.04f + general * 0.015f;
        }

        private void Awake()
        {
            Instance = this;
            BossBullet.ResetPool(); // 清掉上一张地图残留的 Boss 弹幕，避免跨场景命中
            RerollsRemaining = Mathf.Max(0, rerollsPerRun);
            InteractableManager.Clear();
            CoinPickup.ClearAll();

            // 场景重载后玩法输入必须恢复：过场期间是关掉的，而 GameInput 的静态值不会随场景重置。
            GameInput.GameplayEnabled = true;
            if (arena == null) arena = GetComponent<ArenaBuilder>();
            if (spawner == null) spawner = GetComponent<WaveSpawner>();
            if (hud == null) hud = GetComponent<HudController>();
            if (cameraRig == null) cameraRig = FindObjectOfType<TpsCameraRig>();

            // 场景重载后读回本局状态：没有就是新一局，从地图 1 开始。
            RunState run = RunState.Instance;
            MapIndex = run != null ? Mathf.Max(0, run.MapIndex) : 0;

            // E3/F2：先根据 RunState 重建本图的路线与契约修正（刷怪与场景道具都依赖它）。
            bool hasPendingRoute = run != null && !string.IsNullOrEmpty(run.PendingRouteModifier);
            string routeString = hasPendingRoute
                ? run.PendingRouteModifier
                : (run != null ? run.ActiveRouteModifier : null);
            RouteModifier activeRoute = RunModifiers.ParseRoute(routeString);
            if (run != null)
            {
                if (hasPendingRoute)
                {
                    run.PendingRouteModifier = null;
                    run.ActiveRouteModifier = activeRoute.ToString();
                }
                else if (string.IsNullOrEmpty(run.ActiveRouteModifier))
                {
                    run.ActiveRouteModifier = activeRoute.ToString();
                }
            }
            RunModifiers.Reset();
            RunModifiers.ApplyRoute(activeRoute);
            ChallengePactCatalog.Apply(
                run != null ? run.ActivePactIds : null,
                run != null ? run.ActiveChallengePackId : null);
            if (RunModifiers.ActivePack != ChallengePackId.None) RunModifiers.RewardPointMultiplier = 1.3f;
            else if (RunModifiers.ActiveHeat > 0) RunModifiers.RewardPointMultiplier = 1f + RunModifiers.ActiveHeat * 0.1f;
            else RunModifiers.RewardPointMultiplier = 1f;
            // 惩罚契约 Heat 每点同时提供 +8% 晶币获取（与面板文案一致）。
            if (RunModifiers.ActiveHeat > 0)
            {
                RunModifiers.CoinsDropMultiplier *= 1f + RunModifiers.ActiveHeat * 0.08f;
            }

            CurrentMap = ResolveMap(MapIndex);
            if (arena != null)
            {
                // 竞技场才需要入口周围 5 m 留空（掩体和树不压在入口上）；迷宫没有散落物，入口位置由布局决定。
                if (CurrentMap == null || CurrentMap.layout != MapLayoutKind.Maze)
                {
                    if (CurrentMap != null) arena.ReserveArea(CurrentMap.exitPosition, 5f);
                }
                arena.Build(CurrentMap);
            }
            if (spawner != null) spawner.SetMap(CurrentMap);
            Vector3 playerSpawn = arena != null
                ? arena.PlayerSpawn
                : (CurrentMap != null ? CurrentMap.playerSpawn : new Vector3(0f, 0.1f, 0f));
            SpawnPlayer(playerSpawn);

            // 先读回本局状态（血量 / 武器 / 改装等级 / 增益），再在新一局的第一张图上叠加角色与天赋加成：
            // 顺序反了，RestoreFrom 会把天赋给的血量、武器等级和通用修正全部覆盖回存档值。
            // 换图时 TalentsApplied 已为 true，不重复应用（效果已随 RunState 存档带到下一张图）。
            if (run != null) RestoreFrom(run);

            bool talentsApplied = run != null && run.TalentsApplied;
            bool newRun = !talentsApplied;
            if (newRun)
            {
                UnlockManager.BeginRun();
                _archetypeId = ArchetypeCatalog.GetSelectedId();
                if (!UnlockManager.IsArchetypeUnlocked(_archetypeId) || ArchetypeCatalog.Find(_archetypeId) == null)
                {
                    _archetypeId = ArchetypeCatalog.Default.Id;
                }
                if (run != null)
                {
                    run.ArchetypeId = _archetypeId;
                    if (run.StartMapIndex < 0 || (run.StartMapIndex == 0 && run.MapIndex != 0))
                    {
                        // 由营门直接进第 1 图时 StartMapIndex 保持 0；选图进入时由 HubDirector 写入。
                    }
                }
                ApplyArchetypeStartingLoadout();
                UpgradeCatalog.ResetRarityBonuses();
                if (RunModifiers.SealedTalentRanks > 0)
                {
                    Dictionary<string, int> sealedRanks = ChallengePactCatalog.BuildSealedTalentRanks(RunModifiers.SealedTalentRanks);
                    RogueTPS.Talents.TalentTree.ApplyTo(this, sealedRanks);
                }
                else
                {
                    RogueTPS.Talents.TalentTree.ApplyTo(this);
                }
                if (run != null) run.TalentsApplied = true;
                ApplyArchetypePassiveAndRunStartModifiers();
            }
            else if (run != null)
            {
                _archetypeId = !string.IsNullOrEmpty(run.ArchetypeId) ? run.ArchetypeId : ArchetypeCatalog.GetSelectedId();
                ApplyRunStartModifiersForLoadedRun();
            }
            else
            {
                _archetypeId = ArchetypeCatalog.GetSelectedId();
            }
            _talentsApplied = true;

            // 换枪 / 改装卡的权重倍数挂在本实例上、不进 RunState 存档：换图后的新实例要按天赋等级重设，
            // 否则「寻宝者 / 改装匠」只在第一张图生效（其余天赋效果已随存档带到下一张图）。
            WeaponSwapCardWeightMultiplier = RogueTPS.Talents.TalentTree.WeaponCardWeightMultiplier;
            WeaponUpgradeCardWeightMultiplier = RogueTPS.Talents.TalentTree.UpgradeCardWeightMultiplier;

            // 新一局 / 空白存档默认携带集束手雷；跨图时 RestoreFrom 已恢复原装备。
            if (Equipment != null && Equipment.Equipment == null) EquipDefault();

            EnsurePanelsAndWorld(run, hasPendingRoute);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            UnlockManager.Unlocked -= OnUnlockUnlocked;
            EnemyHealth.AnyDied -= OnAnyEnemyDied;
            EnemyHealth.AnyDamaged -= OnAnyEnemyDamaged;
            if (PlayerController != null) PlayerController.DashStarted -= OnPlayerDashStarted;
            if (Equipment != null) Equipment.Used -= OnEquipmentUsed;
            Time.timeScale = 1f;
        }

        private void Start()
        {
            CurrentPhase = Phase.Intro;
            _phaseTimer = 1.5f;
            SetCursorLocked(true);
            SfxPlayer.PlayBgmLoop();
            if (hud != null) hud.OnMapEntered(MapIndex + 1, MapTitle);

            EnsurePanels();
            RunState run = RunState.Instance;
            if (_pendingRouteRareOffer)
            {
                _pendingRouteRareOffer = false;
                _queuedOfferModes.Enqueue(OfferMode.RareOrEpic);
            }

            // 新开局第一次进图：弹出一次核心异能三选一，选完才开始 Intro。
            bool needCoreRelic = run != null && !run.CoreRelicOffered && string.IsNullOrEmpty(run.CoreRelicId);
            if (needCoreRelic)
            {
                OfferCoreRelics();
            }
            else
            {
                TryGrantFortuneBoxCards();
                if (_queuedOfferModes.Count > 0 && _offer == null) PresentNextExternal();
            }
        }

        private void Update()
        {
            // —— F6：结局回顾 / 暂停菜单 / 图鉴（面板打开时独占输入）——
            if (_summaryOpen)
            {
                if (GameInput.ReadRestartPressed()) ReturnToHubNow();
                else if (GameInput.ReadQuickRestartPressed()) QuickRestartNow();
                UpdateCursor();
                return;
            }
            if (_pauseOpen)
            {
                if (GameInput.ReadPausePressed()) ClosePauseMenu();
                UpdateCursor();
                return;
            }
            if (_compendiumOpen)
            {
                bool closeRequested = GameInput.ReadCompendiumPressed() || GameInput.ReadPausePressed();
                if (closeRequested || _compendiumPanel == null || !_compendiumPanel.IsOpen) CloseCompendium();
                UpdateCursor();
                return;
            }

            // —— 弹出选择面板：任意阶段（波间 / 整备 / 宝箱 / 挑战奖励）统一处理 ——
            if (_offer != null)
            {
                int pick = GameInput.ReadPickPressed();
                bool reroll = GameInput.ReadRerollPressed();
                if (pick >= 0) ChooseUpgrade(pick);
                else if (reroll) RerollUpgrades();
                RefreshDynamicPlayerState();
                UpdateCursor();
                return;
            }

            // 调试快捷键：M = 直接跳到地图 2（下标 1）；N = 循环跳到下一张地图。
            bool jumpToMap2 = GameInput.ReadDebugJumpPressed();
            bool jumpToNext = GameInput.ReadDebugJumpNextPressed();
            if (jumpToMap2) JumpToMapForDebug(DebugJumpMapIndex);
            else if (jumpToNext) JumpToMapForDebug((MapIndex + 1) % MapCount);

            // 暂停 / 图鉴（死亡与过场阶段不可打开）。
            if (CurrentPhase != Phase.Dead && CurrentPhase != Phase.Transition)
            {
                if (GameInput.ReadCompendiumPressed())
                {
                    OpenCompendium();
                    UpdateCursor();
                    return;
                }
                if (GameInput.ReadPausePressed())
                {
                    OpenPauseMenu();
                    UpdateCursor();
                    return;
                }
            }

            HandleWeaponSwitchInput();
            HandleRouteExitHint();

            switch (CurrentPhase)
            {
                case Phase.Intro:
                    _phaseTimer -= Time.deltaTime;
                    if (_phaseTimer <= 0f) StartWave();
                    break;

                case Phase.Fighting:
                    if (_objectiveKind != WaveObjectiveKind.KillAll)
                    {
                        TickWaveObjective();
                    }
                    else if (spawner == null || spawner.IsWaveCleared)
                    {
                        CompleteWaveClear();
                    }
                    break;

                case Phase.Upgrade:
                    if (_offer == null)
                    {
                        _phaseTimer -= Time.unscaledDeltaTime;
                        if (_phaseTimer <= 0f) OfferUpgrades();
                    }
                    break;

                case Phase.Breather:
                    if (!_inChallengeRoom)
                    {
                        if (GameInput.ReadEarlyStartPressed()) EndBreather();
                        else
                        {
                            _breatherRemaining -= Time.deltaTime;
                            if (_breatherRemaining <= 0f) EndBreather();
                        }
                    }
                    break;

                case Phase.Dead:
                    if (GameInput.ReadRestartPressed()) Restart();
                    else if (GameInput.ReadQuickRestartPressed()) QuickRestartNow();
                    break;
            }

            // 场景交互物（E 开箱 / 商店 / 铁砧 / 裂隙门 / 挑战房交互）；选卡与面板打开时由提前返回挡住。
            if (CurrentPhase != Phase.Upgrade && CurrentPhase != Phase.Dead && CurrentPhase != Phase.Transition)
            {
                InteractableManager.Tick(PlayerTransform);
            }

            if (CurrentPhase != Phase.Dead && CurrentPhase != Phase.Transition)
            {
                _runTimeSeconds += Time.deltaTime;
            }
            RefreshDynamicPlayerState();
            UpdateCursor();
        }

        /// <summary>核心异能开局三选一：复用三选一面板，卡片为展示用（不进 Stacks）。</summary>
        private void OfferCoreRelics()
        {
            PresentOffer(OfferMode.CoreRelic, false);
        }

        /// <summary>应用核心异能：永久属性在选中时写入并随 RunState 快照存档，动态效果按 CoreRelicId 实时读取。</summary>
        private void ApplyCoreRelic(CoreRelicDefinition relic)
        {
            if (relic == null) return;
            _coreRelicId = relic.Id;
            RunState live = RunState.Instance;
            if (live != null)
            {
                live.CoreRelicId = relic.Id;
                live.CoreRelicOffered = true;
            }

            switch (relic.Id)
            {
                case CoreRelicCatalog.BarrageOverlordId:
                    if (PlayerWeapon != null)
                    {
                        WeaponModifiers gunModifier = new WeaponModifiers { DamageAdd = -0.12f, PelletCountAdd = 1 };
                        PlayerWeapon.AddExclusiveModifier(WeaponType.Rifle, gunModifier);
                        PlayerWeapon.AddExclusiveModifier(WeaponType.Pistol, gunModifier);
                        PlayerWeapon.AddExclusiveModifier(WeaponType.Sniper, gunModifier);
                        PlayerWeapon.AddExclusiveModifier(WeaponType.Explosive, gunModifier);
                        PlayerWeapon.AddExclusiveModifier(WeaponType.Shotgun, new WeaponModifiers { DamageAdd = -0.12f, PelletCountAdd = 2 });
                    }
                    break;
                case CoreRelicCatalog.BladeMasterId:
                    if (PlayerWeapon != null)
                    {
                        PlayerWeapon.AddExclusiveModifier(WeaponType.Rifle, new WeaponModifiers { DamageAdd = -0.65f });
                        PlayerWeapon.AddExclusiveModifier(WeaponType.Pistol, new WeaponModifiers { DamageAdd = -0.65f });
                        PlayerWeapon.AddExclusiveModifier(WeaponType.Shotgun, new WeaponModifiers { DamageAdd = -0.65f });
                        PlayerWeapon.AddExclusiveModifier(WeaponType.Sniper, new WeaponModifiers { DamageAdd = -0.65f });
                        PlayerWeapon.AddExclusiveModifier(WeaponType.Explosive, new WeaponModifiers { DamageAdd = -0.65f });
                        PlayerWeapon.AddExclusiveModifier(WeaponType.Melee, new WeaponModifiers
                        {
                            DamageAdd = 1.2f,
                            MeleeArcDegreesAdd = 96f,
                        });
                    }
                    break;
                case CoreRelicCatalog.MagnetShieldId:
                    if (PlayerHealth != null)
                    {
                        float delta = Mathf.Min(25f, Mathf.Max(0f, PlayerHealth.MaxHealth - 50f));
                        if (delta > 0f) PlayerHealth.AddMaxHealth(-delta, false);
                        PlayerHealth.AddShield(80f);
                        PlayerHealth.AddShieldRegenPerSecond(8f);
                    }
                    break;
            }
        }

        private void StartWave()
        {
            Wave++;
            _waveDamaged = false;
            PrepareWaveObjectiveForWave(Wave);
            if (spawner != null)
            {
                spawner.StartWave(Wave);

                // 血猎悬赏：每波开始额外刷 2 只/层悬赏蜂群，走增援账本计入清波条件。
                int bountyStacks = CountOwnedEffectStacks(UpgradeEffect.BountyHunt);
                if (bountyStacks > 0) spawner.SpawnBountyReinforcements(EnemyKind.Swarm, BountySwarmPerStack * bountyStacks);

                StartWaveObjectiveAfterSpawn();
                if (spawner.CurrentMutation != WaveMutation.None)
                {
                    ShowToast($"无尽第 {Wave} 波 · 本波变异：{EndlessRules.DisplayName(spawner.CurrentMutation)}");
                }
            }
            CurrentPhase = Phase.Fighting;
            UpdateBestEndlessWave(Wave);
            UpdateElementalStormForWave();
            if (hud != null) hud.OnWaveStarted(Wave);
        }

        /// <summary>已获得某效果卡的合计层数（只统计 Buff 卡的 _stacks 账本）。</summary>
        private int CountOwnedEffectStacks(UpgradeEffect effect)
        {
            int total = 0;
            foreach (var pair in _stacks)
            {
                if (pair.Key != null && pair.Key.Effect == effect) total += pair.Value;
            }
            return total;
        }

        /// <summary>对外的效果层数查询（PlayerEquipment 读冷却 / 充能 / 自动释放等被动）。</summary>
        public int GetOwnedEffectStacks(UpgradeEffect effect)
        {
            return CountOwnedEffectStacks(effect);
        }

        private void OfferUpgrades()
        {
            PresentOffer(OfferMode.Normal, true);
        }

        /// <summary>
        /// 从卡池里挑 1 张装备卡：当前装备未满 3 星时 50% 优先给当前装备卡（升星），其余在其它可用装备里随机。
        /// 叠满 3 星的装备卡被 OfferFilter 的叠加上限过滤掉。
        /// </summary>
        private UpgradeDefinition PickEquipmentCardForOffer(IReadOnlyList<UpgradeDefinition> candidates, List<UpgradeDefinition> exclude)
        {
            var filter = new OfferFilter
            {
                CurrentWeaponType = CurrentWeaponType,
                Stacks = _stacks,
                Exclude = exclude,
                TagWeightMultiplier = EffectiveSoftTagWeightMultiplier,
            };
            UpgradeDefinition currentEquipmentCard = Equipment != null && Equipment.Equipment != null
                ? UpgradeCatalog.FindEquipmentCard(Equipment.Equipment.Id)
                : null;

            var others = new List<UpgradeDefinition>();
            for (int i = 0; i < candidates.Count; i++)
            {
                UpgradeDefinition candidate = candidates[i];
                if (!candidate.IsEquipment || candidate == currentEquipmentCard) continue;
                if (!filter.Allows(candidate)) continue;
                others.Add(candidate);
            }

            bool currentAllowed = currentEquipmentCard != null && filter.Allows(currentEquipmentCard);
            if (currentAllowed && (others.Count == 0 || UnityEngine.Random.value < 0.5f)) return currentEquipmentCard;
            if (others.Count > 0) return others[UnityEngine.Random.Range(0, others.Count)];
            return currentAllowed ? currentEquipmentCard : null;
        }

        /// <summary>
        /// 挑本批的武器类卡：改装卡与换枪卡按 3:1 权重二选一；改装卡必须匹配当前武器且未到 MaxWeaponLevel，
        /// 没有可用的改装卡时才轮到换枪卡。两边都不可用时返回 null（本批全是 Buff）。
        /// </summary>
        private UpgradeDefinition PickWeaponCardForOffer(IReadOnlyList<UpgradeDefinition> candidates, List<UpgradeDefinition> exclude)
        {
            var upgradeCards = new List<UpgradeDefinition>();
            var swapCards = new List<UpgradeDefinition>();
            for (int i = 0; i < candidates.Count; i++)
            {
                UpgradeDefinition candidate = candidates[i];
                if (candidate.IsWeaponUpgrade) upgradeCards.Add(candidate);
                else if (candidate.IsWeapon) swapCards.Add(candidate);
            }

            var upgradeFilter = new OfferFilter
            {
                CurrentWeaponType = CurrentWeaponType,
                Stacks = _stacks,
                Exclude = exclude,
                WeaponUpgradeOnly = true,
                CurrentWeaponName = CurrentWeaponName,
                WeaponLevel = WeaponLevel,
                MaxWeaponLevel = MaxWeaponLevel,
                MaxWeaponCards = 1,
                TagWeightMultiplier = EffectiveSoftTagWeightMultiplier,
            };
            var swapFilter = new OfferFilter
            {
                CurrentWeaponType = CurrentWeaponType,
                Stacks = _stacks,
                Exclude = exclude,
                MaxWeaponCards = 1,
                TagWeightMultiplier = EffectiveSoftTagWeightMultiplier,
            };

            bool hasUpgrade = AnyAllowed(upgradeCards, upgradeFilter);
            bool hasSwap = AnyAllowed(swapCards, swapFilter);
            if (!hasUpgrade && !hasSwap) return null;

            float upgradeWeight = hasUpgrade ? WeaponUpgradeToSwapWeight * Mathf.Max(0f, WeaponUpgradeCardWeightMultiplier) : 0f;
            float swapWeight = hasSwap ? Mathf.Max(0f, WeaponSwapCardWeightMultiplier) : 0f;

            bool pickUpgrade;
            if (upgradeWeight <= 0f && swapWeight <= 0f) pickUpgrade = hasUpgrade;
            else if (swapWeight <= 0f) pickUpgrade = true;
            else if (upgradeWeight <= 0f) pickUpgrade = false;
            else pickUpgrade = UnityEngine.Random.value < upgradeWeight / (upgradeWeight + swapWeight);

            List<UpgradeDefinition> picked = pickUpgrade
                ? UpgradeCatalog.PickRandom(1, upgradeFilter, upgradeCards)
                : UpgradeCatalog.PickRandom(1, swapFilter, swapCards);

            // 权重筛完后若一侧意外为空，退回另一侧，保证「有可用武器卡就尽量给」。
            if (picked.Count == 0)
            {
                picked = pickUpgrade
                    ? UpgradeCatalog.PickRandom(1, swapFilter, swapCards)
                    : UpgradeCatalog.PickRandom(1, upgradeFilter, upgradeCards);
            }
            return picked.Count > 0 ? picked[0] : null;
        }

        private static bool AnyAllowed(List<UpgradeDefinition> cards, OfferFilter filter)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                if (filter.Allows(cards[i])) return true;
            }
            return false;
        }

        private static bool IsAllWeapons(List<UpgradeDefinition> offer)
        {
            if (offer == null || offer.Count == 0) return false;
            for (int i = 0; i < offer.Count; i++)
            {
                if (!offer[i].IsWeaponCard) return false;
            }
            return true;
        }

        /// <summary>自动化测试用：按当前状态抽一批候选，只观测，不改阶段和当前候选。</summary>
        public UpgradeDefinition[] DrawOfferForTest(IReadOnlyList<UpgradeDefinition> source, IReadOnlyList<UpgradeDefinition> previous = null)
        {
            return DrawOffer(source, previous);
        }

        /// <summary>
        /// 自动化测试用：把候选换成指定的几张，不消耗重掷次数。
        /// 正在显示候选时立即替换并刷新界面；否则留给下一次发牌。
        /// </summary>
        public void ForceOfferForTest(IReadOnlyList<UpgradeDefinition> offer)
        {
            if (offer == null || offer.Count == 0) return;

            if (_offer == null)
            {
                _forcedOffer = new List<UpgradeDefinition>(offer);
                return;
            }

            var copy = new UpgradeDefinition[offer.Count];
            for (int i = 0; i < offer.Count; i++) copy[i] = offer[i];
            _offer = copy;
            if (hud != null) hud.ShowUpgrades(_offer);
        }

        private void ApplyUpgrade(UpgradeDefinition upgrade)
        {
            switch (upgrade.Effect)
            {
                // 武器数值类（伤害 / 射速 / 散布 / 暴击率 / 暴击伤害 / 多重射击 / 每层弹丸 / 击杀回血 / 击退 / 溅射）：统一走数值模型。
                case UpgradeEffect.Damage:
                case UpgradeEffect.FireRate:
                case UpgradeEffect.Spread:
                case UpgradeEffect.CritChance:
                case UpgradeEffect.CritDamage:
                case UpgradeEffect.Multishot:
                case UpgradeEffect.PelletPerMultishot:
                case UpgradeEffect.LifeOnKill:
                case UpgradeEffect.Knockback:
                case UpgradeEffect.Splash:
                    ApplyWeaponStatUpgrade(upgrade);
                    break;
                case UpgradeEffect.MaxHealth:
                    if (PlayerHealth != null) PlayerHealth.AddMaxHealth(upgrade.Value, true);
                    break;
                case UpgradeEffect.MoveSpeed:
                    if (PlayerController != null) PlayerController.MoveSpeed *= 1f + upgrade.Value;
                    break;
                case UpgradeEffect.Weapon:
                    AcquireWeaponFromCard(upgrade.Weapon);
                    break;
                case UpgradeEffect.WeaponUpgrade:
                    if (upgrade.UpgradeTargetWeaponName == CurrentWeaponName)
                    {
                        SetWeaponLevel(CurrentWeaponName, GetWeaponLevel(CurrentWeaponName) + 1);
                    }
                    break;
                case UpgradeEffect.LowHealthDamage:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddLowHealthDamage(upgrade.Value);
                    break;
                case UpgradeEffect.KillFrenzy:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddKillFrenzy(upgrade.Value);
                    break;
                case UpgradeEffect.HuntInstinct:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddHuntInstinct(upgrade.Value);
                    break;
                case UpgradeEffect.KillShockwave:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddShockwave(upgrade.Value);
                    break;
                case UpgradeEffect.LifeSteal:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddLifeSteal(upgrade.Value);
                    break;
                case UpgradeEffect.Suppression:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddSuppression(upgrade.Value);
                    break;
                case UpgradeEffect.Shield:
                    if (PlayerHealth != null) PlayerHealth.AddShield(upgrade.Value);
                    break;
                case UpgradeEffect.Thorns:
                    if (PlayerHealth != null) PlayerHealth.AddThorns(upgrade.Value);
                    break;
                case UpgradeEffect.Armor:
                    if (PlayerHealth != null) PlayerHealth.AddArmor(upgrade.Value);
                    break;
                case UpgradeEffect.DoubleBarrel:
                    ApplyModifierByScope(upgrade, new WeaponModifiers
                    {
                        PelletCountAdd = DoubleBarrelPelletBonus,
                        SpreadDegreesAdd = DoubleBarrelSpreadBonus,
                    });
                    break;
                case UpgradeEffect.WideSweep:
                    ApplyModifierByScope(upgrade, new WeaponModifiers
                    {
                        MeleeArcDegreesAdd = WideSweepArcBonus,
                        MeleeMaxHitTargetsAdd = WideSweepHitBonus,
                    });
                    break;
                case UpgradeEffect.PiercingRound:
                    ApplyModifierByScope(upgrade, new WeaponModifiers
                    {
                        PierceCountAdd = PiercingCountBonus,
                        PierceRetentionAdd = PiercingRetentionBonus,
                    });
                    break;
                case UpgradeEffect.Thermobaric:
                    ApplyModifierByScope(upgrade, new WeaponModifiers
                    {
                        SplashRadiusAdd = ThermobaricRadiusBonus,
                        SplashRatioAdd = ThermobaricRatioBonus,
                        DamageAdd = ThermobaricDirectDamageBonus,
                    });
                    break;
                case UpgradeEffect.BlastSlow:
                    ApplyModifierByScope(upgrade, new WeaponModifiers { KnockbackAdd = BlastKnockbackBonus });
                    if (_conditionalBuffs != null) _conditionalBuffs.AddBlastSlow(upgrade.Value);
                    break;
                case UpgradeEffect.RifleFocus:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddFocus(upgrade.Value);
                    break;
                case UpgradeEffect.RapidDraw:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddRapidDraw(upgrade.Value);
                    break;
                case UpgradeEffect.ClusterBomb:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddClusterBomb(upgrade.Value);
                    break;
                case UpgradeEffect.BountyHunt:
                    // 悬赏增援在每波开始时按层数请求（见 StartWave），这里不需要额外运行时状态。
                    break;
                case UpgradeEffect.DashShockwave:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddDashShockwave(upgrade.Value);
                    break;
                case UpgradeEffect.DashFireTrail:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddDashFireTrail(upgrade.Value);
                    break;
                case UpgradeEffect.DashTrigger:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddDashTrigger(upgrade.Value);
                    break;
                case UpgradeEffect.DashRenewal:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddDashRenewal(upgrade.Value);
                    break;
                case UpgradeEffect.DoubleJump:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddDoubleJump(upgrade.Value);
                    break;
                case UpgradeEffect.Equipment:
                    ApplyEquipmentCard(upgrade);
                    break;
                case UpgradeEffect.EquipmentCooldown:
                case UpgradeEffect.EquipmentMaxCharge:
                case UpgradeEffect.EquipmentAutoRelease:
                    // 这三张被动由 PlayerEquipment 直接读 _stacks 层数，这里不用额外挂载运行时。
                    break;
                case UpgradeEffect.PistolTempo:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddPistolTempo(upgrade.Value);
                    break;
                case UpgradeEffect.CloseDeterrent:
                    ApplyModifierByScope(upgrade, new WeaponModifiers { KnockbackAdd = upgrade.Value });
                    if (_conditionalBuffs != null) _conditionalBuffs.AddCloseDeterrent(upgrade.Value);
                    break;
                case UpgradeEffect.MeleeRecover:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddMeleeRecover(upgrade.Value);
                    break;
                case UpgradeEffect.SteadyAim:
                    if (_conditionalBuffs != null) _conditionalBuffs.AddSteadyAim(upgrade.Value);
                    break;
                case UpgradeEffect.FireBullet:
                case UpgradeEffect.FrostBullet:
                case UpgradeEffect.ThunderBullet:
                case UpgradeEffect.ElementalAmplify:
                case UpgradeEffect.ChainLightningUpgrade:
                case UpgradeEffect.ReactorCore:
                    // 元素卡获得情况由 ElementalStatus 直接查询 _stacks 层数，这里不需要额外运行时状态。
                    break;
                case UpgradeEffect.EvolutionStarRain:
                case UpgradeEffect.EvolutionWeaknessBreak:
                case UpgradeEffect.EvolutionBloodWave:
                case UpgradeEffect.EvolutionMetalStorm:
                case UpgradeEffect.EvolutionReflectionField:
                case UpgradeEffect.EvolutionBerserkerBlood:
                case UpgradeEffect.EvolutionStormEye:
                    if (_conditionalBuffs != null) _conditionalBuffs.EnableEvolution(upgrade.Effect);
                    break;
                case UpgradeEffect.EvolutionShieldBurst:
                    if (_conditionalBuffs != null) _conditionalBuffs.EnableEvolution(upgrade.Effect);
                    if (PlayerHealth != null && PlayerHealth.MaxShield < PlayerHealth.ShieldBurstBaseShield)
                    {
                        PlayerHealth.AddShield(PlayerHealth.ShieldBurstBaseShield - PlayerHealth.MaxShield);
                    }
                    break;
                case UpgradeEffect.CoreRelic:
                    // 核心异能走独立开局三选一与 ApplyCoreRelic，不经过这里。
                    break;

                // —— B6 召唤：由玩家身上的 SummonManager 按层数实时管理 ——
                case UpgradeEffect.SummonDrone:
                case UpgradeEffect.SummonTurret:
                case UpgradeEffect.SummonEmpower:
                case UpgradeEffect.SummonResonance:
                    break;

                // —— C3 弹匣：由 PlayerWeapon 读取层数 ——
                case UpgradeEffect.MagExtend:
                case UpgradeEffect.MagReloadSpeed:
                case UpgradeEffect.LastRound:
                case UpgradeEffect.TacticalReload:
                case UpgradeEffect.ReloadStorm:
                    break;

                // —— C4 超频：选择时由 ApplyOverclockChoice 处理，不进入这里 ——
                case UpgradeEffect.WeaponOverclock:
                    break;

                // —— F3 月相 / 诅咒卡：一次性上限类在此结算，动态倍率由 CursedCardEffects 读取 ——
                case UpgradeEffect.CursedGlass:
                    if (PlayerHealth != null) PlayerHealth.MultiplyMaxHealth(CursedCardCatalog.ShapeGlassMaxHealthFactor, true);
                    break;
                case UpgradeEffect.CursedStoneShoulder:
                    if (PlayerHealth != null)
                    {
                        PlayerHealth.AddMaxHealth(CursedCardCatalog.StoneShoulderHealthAdd, false);
                        PlayerHealth.Heal(CursedCardCatalog.StoneShoulderHeal);
                    }
                    break;
                case UpgradeEffect.CursedLightShoulder:
                case UpgradeEffect.CursedBloodThirst:
                case UpgradeEffect.CursedBloodBoil:
                case UpgradeEffect.CursedHeavySight:
                case UpgradeEffect.CursedGreedCore:
                    break;
                case UpgradeEffect.CursedRetaliate:
                    if (PlayerHealth != null && PlayerHealth.MaxHealth > 30f)
                    {
                        PlayerHealth.AddMaxHealth(-CursedCardCatalog.RetaliateMaxHealthCost, false);
                    }
                    break;
                case UpgradeEffect.CursedAllIn:
                case UpgradeEffect.CursedOverdrive:
                    break;

                // —— F4 觉醒卡：动态效果由 ArchetypeRuntime 按 SpecialId 读取 ——
                case UpgradeEffect.ArchetypeAwakening:
                    break;
            }

            if (upgrade.HasSecondary) ApplySecondaryEffect(upgrade.SecondaryEffect, upgrade.SecondaryValue);
        }

        /// <summary>
        /// 装备卡：与当前装备相同则升星（最多 3 星，层数 = 星级）；不同则替换旧装备并清掉旧装备卡层数。
        /// 装备卡不进 _buffOrder（不占 HUD 的 Buff 条，由装备槽单独展示）。
        /// </summary>
        private void ApplyEquipmentCard(UpgradeDefinition card)
        {
            if (card == null || card.Equipment == null || Equipment == null) return;

            EquipmentDefinition next = card.Equipment;
            EquipmentDefinition current = Equipment.Equipment;
            bool same = current != null && current.Id == next.Id;

            if (same)
            {
                int stars = Mathf.Min(EquipmentCatalog.MaxStars, Equipment.Stars + 1);
                _stacks[card] = stars;
                Equipment.SetStars(stars);
                return;
            }

            if (current != null)
            {
                UpgradeDefinition oldCard = UpgradeCatalog.FindEquipmentCard(current.Id);
                if (oldCard != null) _stacks.Remove(oldCard);
            }
            _stacks[card] = 1;
            Equipment.SetEquipment(next, 1, true);
        }

        /// <summary>新开局 / 空白存档默认携带集束手雷 1 星。</summary>
        private void EquipDefault()
        {
            if (Equipment == null) return;
            EquipmentDefinition definition = EquipmentCatalog.Default;
            Equipment.SetEquipment(definition, 1, true);
            UpgradeDefinition card = UpgradeCatalog.FindEquipmentCard(definition.Id);
            if (card != null && GetStacks(card) < 1) _stacks[card] = 1;
        }

        /// <summary>
        /// 组合卡的第二条效果。次效果与主效果同为 Splash / Shield 时含义固定：
        /// Splash 次效果 = 溅射半径加成（米），Shield 次效果 = 护盾回复延迟减少（秒）；
        /// 其余（多重射击、暴击伤害、击杀回血等）按普通武器数值效果走通用层。
        /// </summary>
        private void ApplySecondaryEffect(UpgradeEffect effect, float value)
        {
            switch (effect)
            {
                case UpgradeEffect.Splash:
                    if (PlayerWeapon != null) PlayerWeapon.AddGeneralModifier(new WeaponModifiers { SplashRadiusAdd = value });
                    break;
                case UpgradeEffect.Shield:
                    if (PlayerHealth != null) PlayerHealth.AddShieldRegenDelay(-value);
                    break;
                default:
                    if (PlayerWeapon != null && WeaponModifiers.TryFromEffect(effect, value, out WeaponModifiers modifier))
                    {
                        PlayerWeapon.AddGeneralModifier(modifier);
                    }
                    break;
            }
        }

        /// <summary>按作用范围把一条修正加到通用层或专有层（专有层只对绑定类别生效，换枪自动休眠）。</summary>
        private void ApplyModifierByScope(UpgradeDefinition upgrade, WeaponModifiers modifier)
        {
            if (PlayerWeapon == null || modifier == null) return;
            if (upgrade.Scope == UpgradeScope.Exclusive) PlayerWeapon.AddExclusiveModifier(upgrade.WeaponType, modifier);
            else PlayerWeapon.AddGeneralModifier(modifier);
        }

        /// <summary>
        /// 武器数值类增益：翻译成 WeaponModifiers，按 Scope 路由——通用进通用层，专有进它绑定类别的专有槽。
        /// 同名修正加法累加、通用层与专有层与等级层相乘，都由 PlayerWeapon 里的数值模型负责。
        /// </summary>
        private void ApplyWeaponStatUpgrade(UpgradeDefinition upgrade)
        {
            if (PlayerWeapon == null) return;
            if (!WeaponModifiers.TryFromEffect(upgrade.Effect, upgrade.Value, out WeaponModifiers modifier)) return;

            if (upgrade.Scope == UpgradeScope.Exclusive) PlayerWeapon.AddExclusiveModifier(upgrade.WeaponType, modifier);
            else PlayerWeapon.AddGeneralModifier(modifier);
        }

        /// <summary>设定某把枪的改装等级；它是当前武器时同步换掉等级修正层（天赋 / 改装卡 / 换图恢复共用）。</summary>
        private void SetWeaponLevel(string weaponName, int level)
        {
            if (string.IsNullOrEmpty(weaponName)) return;

            int previous = GetWeaponLevel(weaponName);
            int clamped = Mathf.Clamp(level, 1, MaxWeaponLevel);
            _weaponLevels[weaponName] = clamped;

            if (clamped >= MaxWeaponLevel && previous < MaxWeaponLevel)
            {
                UnlockManager.RecordWeaponLevelMaxed(weaponName);
            }

            if (weaponName == CurrentWeaponName && PlayerWeapon != null)
            {
                PlayerWeapon.SetLevelModifier(BuildLevelModifier(clamped));
                BuffsChanged?.Invoke();
            }
        }

        /// <summary>每升 1 级（Mk）叠一层等级修正：伤害 +12%、射速 +6%，Mk.I 为 0。</summary>
        private static WeaponModifiers BuildLevelModifier(int level)
        {
            int upgrades = Mathf.Max(0, Mathf.Clamp(level, 1, MaxWeaponLevel) - 1);
            return new WeaponModifiers
            {
                DamageAdd = WeaponLevelDamageBonus * upgrades,
                FireRateAdd = WeaponLevelFireRateBonus * upgrades,
            };
        }

        private static string RomanLevel(int level)
        {
            switch (level)
            {
                case 2: return "II";
                case 3: return "III";
                case 4: return "IV";
                case 5: return "V";
                default: return "I";
            }
        }

        /// <summary>
        /// 武器卡：按数值表整项改写枪的伤害 / 射速 / 射程 / 散布 / 击退，并切到同名模型。
        /// 通用修正保留；专有修正按武器类别切槽（换到别的类别休眠、换回恢复）；暴击率、多重射击、击杀回血是玩家固有基线，换枪不动。
        /// 换枪后换成新枪自己的改装等级修正层。
        /// </summary>
        public void ApplyWeapon(WeaponDefinition weapon)
        {
            if (weapon == null) return;
            if (_visual != null && !_visual.HasWeapon(weapon.Name))
            {
                Debug.LogWarning($"[GameDirector] 预制体里没有武器模型 {weapon.Name}，本次换枪跳过。");
                return;
            }

            // 初始装备 / 天赋军械库 / 恢复等直接设定当前槽武器。
            _weaponSlots[_activeSlot] = weapon.Name;
            if (string.IsNullOrEmpty(_weaponSlots[0])) _weaponSlots[0] = weapon.Name;
            EquipWeaponOnActiveSlot(weapon, -1, 0f, true);
        }

        /// <summary>把指定武器装到当前激活槽：先改武器名再触发换枪，订阅者读到的是新枪。</summary>
        private void EquipWeaponOnActiveSlot(WeaponDefinition weapon, int ammoOverride, float reloadOverride, bool notifySwap)
        {
            if (weapon == null) return;
            CurrentWeaponName = weapon.Name;
            if (PlayerWeapon != null)
            {
                PlayerWeapon.ApplyBase(weapon, notifySwap, ammoOverride, reloadOverride);
                PlayerWeapon.SetLevelModifier(BuildLevelModifier(GetWeaponLevel(weapon.Name)));
                PlayerWeapon.SetActiveOverclocks(GetOverclockIdsFor(weapon.Name));
            }
            if (_visual != null) _visual.ShowOnlyWeapon(weapon.Name);
        }

        /// <summary>
        /// B2 双武器槽：拿到换枪卡时，副槽为空则进副槽保留主手；两槽已满则替换当前手持槽。
        /// </summary>
        private void AcquireWeaponFromCard(WeaponDefinition weapon)
        {
            if (weapon == null) return;
            if (_visual != null && !_visual.HasWeapon(weapon.Name))
            {
                Debug.LogWarning($"[GameDirector] 预制体里没有武器模型 {weapon.Name}，本次换枪跳过。");
                return;
            }
            if (string.IsNullOrEmpty(_weaponSlots[0])) _weaponSlots[0] = CurrentWeaponName;

            if (_weaponSlots[0] == weapon.Name || _weaponSlots[1] == weapon.Name)
            {
                int heldSlot = _weaponSlots[0] == weapon.Name ? 0 : 1;
                if (heldSlot != _activeSlot)
                {
                    SaveActiveWeaponAmmo();
                    _activeSlot = heldSlot;
                    EquipWeaponOnActiveSlot(weapon, GetSavedAmmo(weapon.Name), 0f, true);
                    if (PlayerWeapon != null) PlayerWeapon.LockFire(GetSwitchLockDuration());
                }
                BuffsChanged?.Invoke();
                return;
            }

            if (string.IsNullOrEmpty(_weaponSlots[1]))
            {
                _weaponAmmo.Remove(weapon.Name);
                _weaponSlots[1] = weapon.Name;
                ShowToast("获得副武器：" + weapon.Title);
                BuffsChanged?.Invoke();
                return;
            }

            SaveActiveWeaponAmmo();
            _weaponAmmo.Remove(weapon.Name);
            _weaponSlots[_activeSlot] = weapon.Name;
            EquipWeaponOnActiveSlot(weapon, -1, 0f, true);
            BuffsChanged?.Invoke();
        }

        private void SaveActiveWeaponAmmo()
        {
            if (PlayerWeapon != null && !string.IsNullOrEmpty(CurrentWeaponName))
            {
                _weaponAmmo[CurrentWeaponName] = PlayerWeapon.ExportAmmoInMag();
            }
        }

        private int GetSavedAmmo(string weaponName)
        {
            return !string.IsNullOrEmpty(weaponName) && _weaponAmmo.TryGetValue(weaponName, out int ammo) ? ammo : -1;
        }

        /// <summary>B2：在主手 / 副手之间切换手持武器，保留各自弹匣余量并施加切枪锁定。</summary>
        private bool TrySwitchWeapon(int direction)
        {
            if (string.IsNullOrEmpty(_weaponSlots[0]) || string.IsNullOrEmpty(_weaponSlots[1])) return false;
            int target = _activeSlot == 0 ? 1 : 0;
            string nextName = _weaponSlots[target];
            WeaponDefinition next = WeaponCatalog.Find(nextName);
            if (next == null) return false;

            SaveActiveWeaponAmmo();
            _activeSlot = target;
            EquipWeaponOnActiveSlot(next, GetSavedAmmo(nextName), 0f, true);
            if (PlayerWeapon != null) PlayerWeapon.LockFire(GetSwitchLockDuration());
            BuffsChanged?.Invoke();
            return true;
        }

        /// <summary>B2 切枪输入：非选卡、非面板打开且战斗中响应滚轮 / C。</summary>
        private void HandleWeaponSwitchInput()
        {
            int request = GameInput.ReadWeaponSwitchRequest();
            if (request == 0) return;
            if (!GameInput.GameplayEnabled) return;
            if (CurrentPhase != Phase.Fighting && !_inChallengeRoom) return;
            if (HasSecondaryWeapon) TrySwitchWeapon(request);
        }

        private void SpawnPlayer(Vector3 position)
        {
            if (playerPrefab == null) return;

            GameObject go = Instantiate(playerPrefab, position, Quaternion.identity);
            go.name = "Player";
            PlayerTransform = go.transform;
            PlayerHealth = go.GetComponent<PlayerHealth>();
            PlayerController = go.GetComponent<PlayerController>();
            PlayerWeapon = go.GetComponent<PlayerWeapon>();

            _visual = go.GetComponent<CharacterVisual>();
            if (_visual != null && !string.IsNullOrEmpty(_visual.CurrentWeaponName)) CurrentWeaponName = _visual.CurrentWeaponName;

            // 条件型增益的运行时挂在玩家物体上，不改预制体。
            _conditionalBuffs = go.GetComponent<ConditionalBuffs>();
            if (_conditionalBuffs == null) _conditionalBuffs = go.AddComponent<ConditionalBuffs>();
            _conditionalBuffs.Bind(PlayerWeapon, PlayerHealth, PlayerController);

            // 主动装备槽同理：运行时挂载，不改预制体。
            Equipment = go.GetComponent<PlayerEquipment>();
            if (Equipment == null) Equipment = go.AddComponent<PlayerEquipment>();
            Equipment.Bind(this, PlayerWeapon, PlayerHealth);

            // B6 召唤 / F3 月相 / F4 角色运行时：同样运行时挂载。
            _summonManager = go.GetComponent<SummonManager>();
            if (_summonManager == null) _summonManager = go.AddComponent<SummonManager>();
            _summonManager.Bind(this, PlayerWeapon);

            _cursedEffects = go.GetComponent<CursedCardEffects>();
            if (_cursedEffects == null) _cursedEffects = go.AddComponent<CursedCardEffects>();
            _cursedEffects.Bind(this, PlayerWeapon, PlayerHealth, PlayerController);

            _archetypeRuntime = go.GetComponent<ArchetypeRuntime>();
            if (_archetypeRuntime == null) _archetypeRuntime = go.AddComponent<ArchetypeRuntime>();
            _archetypeRuntime.Bind(this, PlayerWeapon, PlayerHealth, PlayerController);

            if (string.IsNullOrEmpty(_weaponSlots[0])) _weaponSlots[0] = CurrentWeaponName;
            _activeSlot = 0;

            if (PlayerWeapon != null)
            {
                // 开局按当前武器的数值表对齐（预制体上的值和 AK 行一致，这里数值零变化）；初始化不触发 WeaponSwapped。
                WeaponDefinition startWeapon = WeaponCatalog.Find(CurrentWeaponName);
                if (startWeapon != null) PlayerWeapon.ApplyBase(startWeapon, notifySwap: false);
                PlayerWeapon.SetLevelModifier(BuildLevelModifier(GetWeaponLevel(CurrentWeaponName)));
                PlayerWeapon.BindConditional(_conditionalBuffs);
                PlayerWeapon.PerTargetDamageMultiplier = ResolvePerTargetDamageMultiplier;
                PlayerWeapon.ExternalDamageMultiplier = ResolveExternalDamageMultiplier;
                PlayerWeapon.ExternalFireRateMultiplier = ResolveExternalFireRateMultiplier;
                PlayerWeapon.ExternalCritChanceAdd = ResolveExternalCritChanceAdd;
                PlayerWeapon.ExternalCritDamageAdd = ResolveExternalCritDamageAdd;
                PlayerWeapon.ExternalSpreadMultiplier = ResolveExternalSpreadMultiplier;
                PlayerWeapon.ExternalRangeMultiplier = ResolveExternalRangeMultiplier;
                PlayerWeapon.ExternalKnockbackMultiplier = ResolveExternalKnockbackMultiplier;
                PlayerWeapon.ShotHit += OnPlayerWeaponShotHit;
                PlayerWeapon.WeaponSwapped += OnWeaponSwapped;
            }

            if (cameraRig != null)
            {
                cameraRig.SetTarget(go.transform);
                if (PlayerController != null) PlayerController.SetCamera(cameraRig.transform);
                if (PlayerWeapon != null) PlayerWeapon.SetAimCamera(cameraRig.GetComponent<Camera>());
            }
            if (PlayerHealth != null)
            {
                PlayerHealth.Died += OnPlayerDied;
                PlayerHealth.Damaged += OnPlayerDamaged;
            }
        }

        /// <summary>
        /// 单目标增伤聚合器（PlayerWeapon.PerTargetDamageMultiplier 唯一入口）：压制 × 步枪聚焦 × 处刑时刻相乘，
        /// 其他按目标增伤都接到这里，不让多个系统互相覆盖委托。
        /// </summary>
        private float ResolvePerTargetDamageMultiplier(EnemyHealth target)
        {
            float suppression = _conditionalBuffs != null ? _conditionalBuffs.GetSuppressionMultiplier(target) : 1f;
            float focus = _conditionalBuffs != null ? _conditionalBuffs.GetFocusMultiplier(target) : 1f;
            float execution = 1f;
            if (HasCoreRelic(CoreRelicCatalog.ExecutionHourId) && target != null && !target.IsDead && target.MaxHealth > 0f)
            {
                float ratio = target.Health / target.MaxHealth;
                EnemyTag tag = target.GetComponent<EnemyTag>();
                bool boss = tag != null && tag.IsBoss;
                if (boss)
                {
                    if (ratio < 0.15f) execution = 1.25f;
                }
                else if (ratio < 0.20f)
                {
                    execution = 1.5f;
                }
            }
            return suppression * focus * execution;
        }

        /// <summary>武器直击命中：把元素异常判定转交给 ElementalStatus（ShotHit 已保证同枪同目标只触发一次），
        /// 并记录 F6 统计与 F1 解锁计数（最高单次直击、单发 400、近战多目标）。</summary>
        private void OnPlayerWeaponShotHit(IDamageable target, float amount, bool crit)
        {
            if (target is EnemyHealth enemy && !enemy.IsDead)
            {
                ElementalStatus.OnWeaponHit(enemy, PlayerWeapon);
            }

            if (amount > _bestSingleHit) _bestSingleHit = amount;
            UnlockManager.RecordSingleHitDamage(amount);

            if (PlayerWeapon != null && PlayerWeapon.CurrentWeaponType == WeaponType.Melee)
            {
                if (_meleeMultiFrame != Time.frameCount)
                {
                    _meleeMultiFrame = Time.frameCount;
                    _meleeMultiCount = 0;
                }
                _meleeMultiCount++;
                if (_meleeMultiCount >= 3) UnlockManager.RecordMeleeMultiHit(_meleeMultiCount);
            }
        }

        /// <summary>玩家受伤时震屏一次；幅度在 TpsCameraRig 里 0.3 秒内衰减到 0。同时标记本波已受伤。</summary>
        private void OnPlayerDamaged(float amount)
        {
            if (cameraRig != null) cameraRig.AddShake(hurtShake);
            if (!_inChallengeRoom && CurrentPhase == Phase.Fighting) _waveDamaged = true;
        }

        private void OnPlayerDied()
        {
            if (CurrentPhase == Phase.Dead) return;
            CurrentPhase = Phase.Dead;
            GameInput.GameplayEnabled = false;
            SetCursorLocked(false);
            if (hud != null) hud.SetInteractPrompt(string.Empty);
            EnterRunEndedSummary(false);
        }

        /// <summary>把本局状态写进 RunState（进入口、切图前调用）。</summary>
        public void CaptureTo(RunState state)
        {
            if (state == null) return;

            state.MapIndex = MapIndex;
            state.WeaponName = CurrentWeaponName;
            state.WeaponLevels = new Dictionary<string, int>(_weaponLevels);
            state.TalentsApplied = _talentsApplied;

            if (PlayerWeapon != null) PlayerWeapon.ExportModifiers(out state.General, out state.Exclusive);

            state.BuffOrder = new List<UpgradeDefinition>(_buffOrder);
            state.Stacks = new Dictionary<UpgradeDefinition, int>(_stacks);

            if (PlayerHealth != null)
            {
                state.MaxHealth = PlayerHealth.MaxHealth;
                state.Health = PlayerHealth.Health;
                state.MaxShield = PlayerHealth.MaxShield;
                state.Shield = PlayerHealth.Shield;
                state.ShieldRegenPerSecond = PlayerHealth.ShieldRegenPerSecond;
                state.ShieldRegenDelay = PlayerHealth.ShieldRegenDelay;
                state.Armor = PlayerHealth.Armor;
                state.ThornsDamage = PlayerHealth.ThornsDamage;
            }
            if (PlayerController != null)
            {
                state.MoveSpeed = PlayerController.MoveSpeed;
                state.DashCharges = PlayerController.DashCharges;
                state.DashRechargeTimer = PlayerController.DashRechargeTimer;
            }
            if (Equipment != null)
            {
                state.EquipmentId = Equipment.Equipment != null ? Equipment.Equipment.Id : null;
                state.EquipmentStars = Equipment.Stars;
                state.EquipmentCooldownRemaining = Equipment.PrimaryCooldownRemaining;
                state.EquipmentChargeTimers = Equipment.ExportTimers();
            }

            state.Rerolls = RerollsRemaining;
            state.CoreRelicId = _coreRelicId;
            if (!string.IsNullOrEmpty(_coreRelicId)) state.CoreRelicOffered = true;

            if (_conditionalBuffs != null)
            {
                state.LowHealthDamageBonus = _conditionalBuffs.LowHealthDamageBonus;
                state.KillFrenzyBonus = _conditionalBuffs.KillFrenzyBonus;
                _conditionalBuffs.ExportState(out float[] conditionalState);
                state.ConditionalState = conditionalState;
            }

            // —— 扩展状态（E1/B2/C3/C4/E3/F2/F4/F6）——
            state.Coins = _coins;
            state.CoinsEarned = _coinsEarned;
            if (string.IsNullOrEmpty(_weaponSlots[0])) _weaponSlots[0] = CurrentWeaponName;
            if (string.IsNullOrEmpty(_weaponSlots[_activeSlot])) _weaponSlots[_activeSlot] = CurrentWeaponName;
            state.WeaponSlots = new List<string> { _weaponSlots[0], _weaponSlots[1] };
            state.ActiveWeaponSlot = _activeSlot;
            SaveActiveWeaponAmmo();
            state.WeaponAmmo = new Dictionary<string, int>(_weaponAmmo);
            state.ReloadRemaining = PlayerWeapon != null ? PlayerWeapon.ExportReloadRemaining() : 0f;
            state.OverclockKeys = new List<string>(_overclockKeys);

            state.ArchetypeId = _archetypeId;
            state.PendingAwakenings = _pendingAwakenings;
            state.EndlessBossBonusPoints = _endlessBossBonusPoints;
            state.AwakeningIds = new List<string>();
            foreach (var pair in _stacks)
            {
                if (pair.Value > 0 && pair.Key != null && pair.Key.IsAwakening && !string.IsNullOrEmpty(pair.Key.SpecialId))
                {
                    state.AwakeningIds.Add(pair.Key.SpecialId);
                }
            }
            if (RunState.Instance != null)
            {
                state.FortuneBoxGranted = RunState.Instance.FortuneBoxGranted;
            }

            state.RunTime = _runTimeSeconds;
            state.TotalKills = _totalKills;
            state.TotalDamageDealt = _totalDamageDealt;
            state.BestSingleHit = _bestSingleHit;
            state.BossesKilled = _bossesKilled;
            state.NewlyUnlockedIds = new List<string>(_newlyUnlockedTitles);
            state.HoardBaseMaxHealth = _hoardBaseMaxHealth;
            state.HoardAppliedPenalty = _hoardAppliedPenalty;
            state.ActiveRouteModifier = RunModifiers.ActiveRoute.ToString();
            state.ActiveHeat = RunModifiers.ActiveHeat;
        }

        /// <summary>
        /// 按 RunState 恢复本局状态（场景重载后调用）。顺序：武器修正 → 改装等级/武器 → 血量与防御 → 移速 → 重掷 → 条件加成。
        /// 进图时按地图的 healOnEnter 回复生命上限的一部分（向下取整，最少 10，封顶上限）。
        /// 状态对象没有任何本局数据（例如营地刚创建的空壳 RunState）时只同步天赋标记，不覆盖玩家初始值。
        /// </summary>
        public void RestoreFrom(RunState state)
        {
            if (state == null) return;

            _coreRelicId = state.CoreRelicId;
            if (!string.IsNullOrEmpty(_coreRelicId)) state.CoreRelicOffered = true;

            bool blankState = state.MaxHealth <= 0f
                && string.IsNullOrEmpty(state.WeaponName)
                && (state.BuffOrder == null || state.BuffOrder.Count == 0);
            if (blankState)
            {
                _talentsApplied = state.TalentsApplied;
                return;
            }

            _coins = Mathf.Max(0, state.Coins);
            _coinsEarned = Mathf.Max(0, state.CoinsEarned);
            SyncCoinsToRunState();
            _weaponAmmo.Clear();
            if (state.WeaponAmmo != null)
            {
                foreach (var pair in state.WeaponAmmo) _weaponAmmo[pair.Key] = pair.Value;
            }
            _overclockKeys.Clear();
            if (state.OverclockKeys != null) _overclockKeys.AddRange(state.OverclockKeys);
            _pendingAwakenings = Mathf.Max(0, state.PendingAwakenings);
            _endlessBossBonusPoints = Mathf.Max(0, state.EndlessBossBonusPoints);
            _runTimeSeconds = Mathf.Max(0f, state.RunTime);
            _totalKills = Mathf.Max(0, state.TotalKills);
            _totalDamageDealt = Mathf.Max(0f, state.TotalDamageDealt);
            _bestSingleHit = Mathf.Max(0f, state.BestSingleHit);
            _bossesKilled = Mathf.Max(0, state.BossesKilled);
            _newlyUnlockedTitles.Clear();
            if (state.NewlyUnlockedIds != null) _newlyUnlockedTitles.AddRange(state.NewlyUnlockedIds);
            _hoardBaseMaxHealth = state.HoardBaseMaxHealth;
            _hoardAppliedPenalty = state.HoardAppliedPenalty;
            if (!string.IsNullOrEmpty(state.ArchetypeId)) _archetypeId = state.ArchetypeId;

            _buffOrder.Clear();
            _stacks.Clear();
            if (state.BuffOrder != null) _buffOrder.AddRange(state.BuffOrder);
            if (state.Stacks != null)
            {
                foreach (var pair in state.Stacks) _stacks[pair.Key] = pair.Value;
            }

            _weaponLevels.Clear();
            if (state.WeaponLevels != null)
            {
                foreach (var pair in state.WeaponLevels) _weaponLevels[pair.Key] = Mathf.Clamp(pair.Value, 1, MaxWeaponLevel);
            }
            _talentsApplied = state.TalentsApplied;

            if (PlayerWeapon != null) PlayerWeapon.ImportModifiers(state.General, state.Exclusive);

            // B2：恢复双武器槽与当前激活槽。新局空白 RunState 没有武器槽时不覆盖预制体初始武器。
            if (state.WeaponSlots != null && state.WeaponSlots.Count > 0)
            {
                _weaponSlots[0] = state.WeaponSlots[0];
                _weaponSlots[1] = state.WeaponSlots.Count > 1 ? state.WeaponSlots[1] : null;
            }
            else
            {
                if (!string.IsNullOrEmpty(state.WeaponName)) _weaponSlots[0] = state.WeaponName;
                _weaponSlots[1] = null;
            }
            if (string.IsNullOrEmpty(_weaponSlots[0]) && !string.IsNullOrEmpty(state.WeaponName)) _weaponSlots[0] = state.WeaponName;
            _activeSlot = state.WeaponSlots != null && state.WeaponSlots.Count > 0 ? Mathf.Clamp(state.ActiveWeaponSlot, 0, 1) : 0;
            if (string.IsNullOrEmpty(_weaponSlots[_activeSlot])) _activeSlot = 0;
            string activeWeaponName = !string.IsNullOrEmpty(_weaponSlots[_activeSlot]) ? _weaponSlots[_activeSlot] : state.WeaponName;

            WeaponDefinition weapon = WeaponCatalog.Find(activeWeaponName);
            if (weapon != null)
            {
                int savedAmmo = _weaponAmmo.TryGetValue(weapon.Name, out int ammo) ? ammo : -1;
                float savedReload = state.ReloadRemaining;
                if (state.WeaponSlots == null || state.WeaponSlots.Count == 0) savedReload = 0f;
                EquipWeaponOnActiveSlot(weapon, savedAmmo, savedReload, false);
            }
            else if (!string.IsNullOrEmpty(activeWeaponName))
            {
                CurrentWeaponName = activeWeaponName;
                if (PlayerWeapon != null)
                {
                    PlayerWeapon.SetLevelModifier(BuildLevelModifier(GetWeaponLevel(CurrentWeaponName)));
                    PlayerWeapon.SetActiveOverclocks(GetOverclockIdsFor(CurrentWeaponName));
                }
            }

            if (PlayerHealth != null)
            {
                PlayerHealth.Restore(state.MaxHealth, state.Health);
                PlayerHealth.RestoreDefense(state.MaxShield, state.Shield, state.ShieldRegenPerSecond,
                    state.ShieldRegenDelay, state.Armor, state.ThornsDamage);

                float fraction = CurrentMap != null ? CurrentMap.healOnEnter : 0f;
                if (fraction > 0f)
                {
                    float heal = Mathf.Max(10f, Mathf.Floor(PlayerHealth.MaxHealth * fraction));
                    PlayerHealth.Heal(heal);
                }
            }

            if (PlayerController != null)
            {
                if (state.MoveSpeed > 0f) PlayerController.MoveSpeed = state.MoveSpeed;
                int charges = state.DashCharges >= 0 ? state.DashCharges : PlayerController.MaxDashCharges;
                PlayerController.RestoreDashState(charges, state.DashRechargeTimer);
            }
            RerollsRemaining = Mathf.Max(0, state.Rerolls);

            // 主动装备：切图保留装备、星级与剩余冷却（防止切图刷雷）；没有存档装备时由 Awake 兜底默认。
            if (Equipment != null && !string.IsNullOrEmpty(state.EquipmentId))
            {
                EquipmentDefinition equipment = EquipmentCatalog.Find(state.EquipmentId);
                if (equipment != null)
                {
                    Equipment.RestoreState(equipment, state.EquipmentStars, state.EquipmentCooldownRemaining, state.EquipmentChargeTimers);
                }
            }

            if (_conditionalBuffs != null)
            {
                if (state.ConditionalState != null && state.ConditionalState.Length >= ConditionalBuffs.StateLength)
                {
                    _conditionalBuffs.ImportState(state.ConditionalState);
                }
                else
                {
                    _conditionalBuffs.SetBonuses(state.LowHealthDamageBonus, state.KillFrenzyBonus);
                }
                // 进化标记不单独存档，按已恢复的 Stacks 重建（与卡牌静态引用一致）。
                _conditionalBuffs.ResetEvolutions();
                foreach (var pair in _stacks)
                {
                    if (pair.Value <= 0 || pair.Key == null) continue;
                    if (pair.Key.IsEvolution) _conditionalBuffs.EnableEvolution(pair.Key.Effect);
                }
                _conditionalBuffs.ResetTransient();
            }

            BuffsChanged?.Invoke();
            if (RunModifiers.HoardCurseHealthPenalty) ApplyHoardCurseBaseline();
        }

        /// <summary>
        /// E3 分支光柱二选一：中心广场生成左右两扇光柱（常规推进 / 随机岔路契约），
        /// 玩家靠近光柱查看路线详情并在 2.5 m 内触发进入。
        /// </summary>
        public void OpenExit()
        {
            Vector3 position = arena != null
                ? arena.ExitPosition
                : (CurrentMap != null ? CurrentMap.exitPosition : Vector3.zero);
            Color baseColor = CurrentMap != null ? CurrentMap.portalColor : new Color(1f, 0.694f, 0.231f, 1f);
            Color routeColor = new Color(0.78f, 0.42f, 1f, 1f);

            RouteModifier[] routes = { RouteModifier.EliteGauntlet, RouteModifier.TreasurePath, RouteModifier.BloodRush };
            RouteModifier chosenRoute = routes[UnityEngine.Random.Range(0, routes.Length)];
            _exitRoutes[0] = RouteModifier.Normal;
            _exitRoutes[1] = chosenRoute;
            _exitPositions[0] = position + new Vector3(-6f, 0f, 0f);
            _exitPositions[1] = position + new Vector3(6f, 0f, 0f);
            _exitTitles[0] = "常规推进";
            _exitTitles[1] = RouteDisplayName(chosenRoute);
            SpawnExitPortal(_exitPositions[0], baseColor, RouteModifier.Normal, _exitTitles[0]);
            SpawnExitPortal(_exitPositions[1], routeColor, chosenRoute, _exitTitles[1]);
            _exitRouteHint = "选择一扇光柱进入下一程：左 · 常规推进 ｜ 右 · " + _exitTitles[1];

            CurrentPhase = Phase.ExitOpen;
            GameInput.GameplayEnabled = true;
            SetCursorLocked(true);
            if (hud != null) hud.OnExitOpened();
            ShowToast("两扇光柱：靠近查看路线详情并二选一进入");
        }

        private void SpawnExitPortal(Vector3 position, Color color, RouteModifier route, string routeTitle)
        {
            GameObject prefab = CurrentMap != null ? CurrentMap.exitPrefab : null;
            if (prefab != null)
            {
                GameObject go = Instantiate(prefab, position, Quaternion.identity);
                go.name = prefab.name;
                MapExit exit = go.GetComponent<MapExit>();
                if (exit == null) exit = go.AddComponent<MapExit>();
                exit.Configure(color, route, routeTitle);
            }
            else
            {
                MapExit.Create(position, color, route, routeTitle);
            }
        }

        /// <summary>玩家走进入口：淡出 → 保存本局状态 → 切到下一张地图。</summary>
        public void EnterExit()
        {
            EnterExit(RouteModifier.Normal);
        }

        /// <summary>E3：带着所选路线（常规 / 岔路契约）进入下一张地图。</summary>
        public void EnterExit(RouteModifier route)
        {
            if (CurrentPhase != Phase.ExitOpen) return;
            _chosenExitRoute = route;
            StartCoroutine(EnterExitRoutine());
        }

        private IEnumerator EnterExitRoutine()
        {
            CurrentPhase = Phase.Transition;
            GameInput.GameplayEnabled = false;
            SetCursorLocked(false);

            // 过场不冻结时间：timeScale 保持 1，相机继续跟随。
            if (hud != null) hud.FadeOut(0.5f);
            float wait = 0.5f;
            while (wait > 0f)
            {
                wait -= Time.unscaledDeltaTime;
                yield return null;
            }

            // E1：进入光柱前自动吸取全场剩余晶币入账，避免漏捡。
            CoinPickup.AutoCollectAll();

            RunState state = RunState.Create();
            CaptureTo(state);
            state.MapIndex = MapIndex + 1;
            state.PendingRouteModifier = _chosenExitRoute.ToString();
            state.ActiveRouteModifier = RouteModifier.Normal.ToString();
            SceneManager.LoadScene(gameObject.scene.name);
        }

        /// <summary>自动化测试用：不走入口，直接保存本局状态并切到下一张地图。</summary>
        public void LoadNextMapForTest()
        {
            RunState state = RunState.Create();
            CaptureTo(state);
            state.MapIndex = MapIndex + 1;
            state.PendingRouteModifier = RouteModifier.Normal.ToString();
            state.ActiveRouteModifier = RouteModifier.Normal.ToString();
            SceneManager.LoadScene(gameObject.scene.name);
        }

        /// <summary>
        /// 调试快捷键（默认 M）：直接跳到指定地图，保留当前构筑和血量。
        /// 玩家已死亡或正在切图时不响应；已经在目标地图时等于重开这一张。
        /// </summary>
        public void JumpToMapForDebug(int mapIndex)
        {
            if (CurrentPhase == Phase.Transition || CurrentPhase == Phase.Dead) return;
            if (PlayerHealth == null || PlayerHealth.IsDead) return;

            RunState state = RunState.Create();
            CaptureTo(state);
            state.MapIndex = Mathf.Max(0, mapIndex);
            state.PendingRouteModifier = RouteModifier.Normal.ToString();
            state.ActiveRouteModifier = RouteModifier.Normal.ToString();
            SceneManager.LoadScene(gameObject.scene.name);
        }

        private void Restart()
        {
            Time.timeScale = 1f;
            GameInput.GameplayEnabled = true;
            RunState.Reset();

            // 冲刺 4：默认死亡后返回营地（场景存在时）；否则照旧重载当前地图。
            if (returnToHubOnDeath && Application.CanStreamedLevelBeLoaded(hubSceneName))
            {
                SceneManager.LoadScene(hubSceneName);
                return;
            }
            SceneManager.LoadScene(gameObject.scene.name);
        }

        /// <summary>
        /// 玩法进行时锁定鼠标；选增益和死亡时解锁，方便点击界面。
        /// </summary>
        private void UpdateCursor()
        {
            // 切图过场：不锁也不解锁，交给淡出遮罩。
            if (CurrentPhase == Phase.Transition) return;

            if (GameInput.GameplayEnabled && CurrentPhase != Phase.Dead)
            {
                // 按 Esc 会被系统解锁，再点一下画面就重新锁定。
                if (Cursor.lockState != CursorLockMode.Locked && GameInput.ReadFirePressed()) SetCursorLocked(true);
            }
            else
            {
                SetCursorLocked(false);
            }
        }

        private static void SetCursorLocked(bool locked)
        {
            if (GameInput.OverrideEnabled) return; // 自动化测试时不锁用户的鼠标
            CursorLockMode mode = locked ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != mode) Cursor.lockState = mode;
        }
    }
}
