using System;
using System.Collections;
using System.Collections.Generic;
using RogueTPS.Arena;
using RogueTPS.Audio;
using RogueTPS.Cameras;
using RogueTPS.Characters;
using RogueTPS.Enemies;
using RogueTPS.Inputs;
using RogueTPS.Maps;
using RogueTPS.Player;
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
    public sealed class GameDirector : MonoBehaviour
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
            Transition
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

        private float _phaseTimer;
        private bool _exitPending;
        private bool _talentsApplied;
        private UpgradeDefinition[] _offer;
        private CharacterVisual _visual;
        private ConditionalBuffs _conditionalBuffs;
        private List<UpgradeDefinition> _forcedOffer;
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

        private void Awake()
        {
            Instance = this;
            RerollsRemaining = Mathf.Max(0, rerollsPerRun);

            // 场景重载后玩法输入必须恢复：过场期间是关掉的，而 GameInput 的静态值不会随场景重置。
            GameInput.GameplayEnabled = true;
            if (arena == null) arena = GetComponent<ArenaBuilder>();
            if (spawner == null) spawner = GetComponent<WaveSpawner>();
            if (hud == null) hud = GetComponent<HudController>();
            if (cameraRig == null) cameraRig = FindObjectOfType<TpsCameraRig>();

            // 场景重载后读回本局状态：没有就是新一局，从地图 1 开始。
            RunState run = RunState.Instance;
            MapIndex = run != null ? Mathf.Max(0, run.MapIndex) : 0;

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

            // 先读回本局状态（血量 / 武器 / 改装等级 / 增益），再在新一局的第一张图上叠加天赋加成：
            // 顺序反了，RestoreFrom 会把天赋给的血量、武器等级和通用修正全部覆盖回存档值。
            // 换图时 TalentsApplied 已为 true，不重复应用（天赋效果已随 RunState 存档带到下一张图）。
            if (run != null) RestoreFrom(run);

            bool talentsApplied = run != null && run.TalentsApplied;
            if (!talentsApplied)
            {
                UpgradeCatalog.ResetRarityBonuses();
                RogueTPS.Talents.TalentTree.ApplyTo(this);
                if (run != null) run.TalentsApplied = true;
            }
            _talentsApplied = true;

            // 换枪 / 改装卡的权重倍数挂在本实例上、不进 RunState 存档：换图后的新实例要按天赋等级重设，
            // 否则「寻宝者 / 改装匠」只在第一张图生效（其余天赋效果已随存档带到下一张图）。
            WeaponSwapCardWeightMultiplier = RogueTPS.Talents.TalentTree.WeaponCardWeightMultiplier;
            WeaponUpgradeCardWeightMultiplier = RogueTPS.Talents.TalentTree.UpgradeCardWeightMultiplier;

            if (hud != null) hud.Bind(this);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Time.timeScale = 1f;
        }

        private void Start()
        {
            CurrentPhase = Phase.Intro;
            _phaseTimer = 1.5f;
            SetCursorLocked(true);
            SfxPlayer.PlayBgmLoop();
            if (hud != null) hud.OnMapEntered(MapIndex + 1, MapTitle);
        }

        private void Update()
        {
            // 调试快捷键：M = 直接跳到地图 2（下标 1）；N = 循环跳到下一张地图。
            bool jumpToMap2 = GameInput.ReadDebugJumpPressed();
            bool jumpToNext = GameInput.ReadDebugJumpNextPressed();
            if (jumpToMap2) JumpToMapForDebug(DebugJumpMapIndex);
            else if (jumpToNext) JumpToMapForDebug((MapIndex + 1) % MapCount);

            switch (CurrentPhase)
            {
                case Phase.Intro:
                    _phaseTimer -= Time.deltaTime;
                    if (_phaseTimer <= 0f) StartWave();
                    break;

                case Phase.Fighting:
                    if (spawner == null || spawner.IsWaveCleared)
                    {
                        CurrentPhase = Phase.Upgrade;
                        _phaseTimer = 1f;
                        _offer = null;
                        // 清完本图最后一波且不是末位地图：选完卡开入口（末位地图继续无尽尾段）。
                        _exitPending = CurrentMap != null
                            && Wave >= Mathf.Max(1, CurrentMap.waves)
                            && !IsLastMap;
                    }
                    break;

                case Phase.Upgrade:
                    if (_offer == null)
                    {
                        _phaseTimer -= Time.unscaledDeltaTime;
                        if (_phaseTimer <= 0f) OfferUpgrades();
                    }
                    else
                    {
                        int pick = GameInput.ReadPickPressed();
                        if (pick >= 0) ChooseUpgrade(pick);
                    }
                    break;

                case Phase.Dead:
                    if (GameInput.ReadRestartPressed()) Restart();
                    break;
            }

            UpdateCursor();
        }

        public void ChooseUpgrade(int index)
        {
            if (CurrentPhase != Phase.Upgrade || _offer == null) return;
            if (index < 0 || index >= _offer.Length) return;

            UpgradeDefinition chosen = _offer[index];
            ApplyUpgrade(chosen);

            // 层数字典只记非武器卡（武器卡靠"当前武器卡不出"排除，没有叠满的概念；改装卡靠改装等级过滤）。
            // 武器卡的 BuffsChanged 由换枪事件发出，改装卡的由 SetWeaponLevel 发出，这里不重复触发。
            if (!chosen.IsWeapon && !chosen.IsWeaponUpgrade)
            {
                if (_stacks.TryGetValue(chosen, out int stacks)) _stacks[chosen] = stacks + 1;
                else
                {
                    _stacks[chosen] = 1;
                    _buffOrder.Add(chosen);
                }
                BuffsChanged?.Invoke();
            }

            SfxPlayer.PlayUpgrade();
            _offer = null;
            Time.timeScale = 1f;
            GameInput.GameplayEnabled = true;
            SetCursorLocked(true);
            if (hud != null) hud.HideUpgrades();

            if (_exitPending)
            {
                _exitPending = false;
                OpenExit();
                return;
            }

            CurrentPhase = Phase.Intro;
            _phaseTimer = 1.5f;
        }

        private void StartWave()
        {
            Wave++;
            if (spawner != null) spawner.StartWave(Wave);
            CurrentPhase = Phase.Fighting;
            if (hud != null) hud.OnWaveStarted(Wave);
        }

        private void OfferUpgrades()
        {
            UpgradeDefinition[] offer = NextOffer();
            if (offer.Length == 0)
            {
                // R5：候选池被过滤空了，跳过本次发牌直接进入下一波，绝不停在 timeScale = 0 的选卡界面。
                // Boss 波清空的标记在清波时已经记下，不依赖选卡是否发生：入口照样要开。
                if (_exitPending)
                {
                    _exitPending = false;
                    OpenExit();
                    return;
                }

                CurrentPhase = Phase.Intro;
                _phaseTimer = 1.5f;
                return;
            }

            _offer = offer;
            Time.timeScale = 0f;
            GameInput.GameplayEnabled = false;
            SetCursorLocked(false);
            if (hud != null) hud.ShowUpgrades(_offer);
        }

        /// <summary>发牌：优先用测试强制指定的候选，否则走 DrawOffer（过滤 + 保底 + 空池兜底）。</summary>
        private UpgradeDefinition[] NextOffer()
        {
            if (_forcedOffer != null && _forcedOffer.Count > 0)
            {
                UpgradeDefinition[] forced = _forcedOffer.ToArray();
                _forcedOffer = null;
                return forced;
            }

            return DrawOffer(null, null);
        }

        /// <summary>
        /// 发牌（S4 规则）：random &lt; weaponCardChance 时含恰好 1 张武器类卡（改装卡 : 换枪卡 = 3 : 1，
        /// 改装卡不可用时才给换枪卡），其余为 Buff；否则 3 张全是 Buff。保留「全是武器卡」整体重抽兜底，
        /// Buff 池被过滤空时逐级放宽（先放叠满、再放类别），仍无法凑出候选则返回空数组由调用方跳过本次发牌（R5）。
        /// </summary>
        private UpgradeDefinition[] DrawOffer(IReadOnlyList<UpgradeDefinition> source, IReadOnlyList<UpgradeDefinition> previous)
        {
            IReadOnlyList<UpgradeDefinition> candidates = source ?? UpgradeCatalog.All;

            var exclude = new List<UpgradeDefinition>();
            if (previous != null) exclude.AddRange(previous);
            UpgradeDefinition currentCard = UpgradeCatalog.FindWeaponCard(CurrentWeaponName);
            if (currentCard != null && !exclude.Contains(currentCard)) exclude.Add(currentCard);

            var offer = new List<UpgradeDefinition>();
            int draws = 0;
            float chance = Mathf.Clamp01(weaponCardChance);
            do
            {
                offer.Clear();
                bool wantWeapon = UnityEngine.Random.value < chance;
                int buffCount = wantWeapon ? 2 : 3;

                var buffFilter = new OfferFilter
                {
                    CurrentWeaponType = CurrentWeaponType,
                    Stacks = _stacks,
                    Exclude = exclude,
                    BuffOnly = true,
                    MaxWeaponCards = 0,
                };

                List<UpgradeDefinition> buffs = UpgradeCatalog.PickRandom(buffCount, buffFilter, candidates);
                if (buffs.Count == 0)
                {
                    buffFilter.IgnoreStacks = true;
                    buffs = UpgradeCatalog.PickRandom(buffCount, buffFilter, candidates);
                }
                if (buffs.Count == 0)
                {
                    buffFilter.IgnoreScope = true;
                    buffs = UpgradeCatalog.PickRandom(buffCount, buffFilter, candidates);
                }
                offer.AddRange(buffs);

                if (wantWeapon)
                {
                    UpgradeDefinition weaponCard = PickWeaponCardForOffer(candidates, exclude);
                    if (weaponCard != null) offer.Add(weaponCard);
                }
                draws++;
            }
            while (IsAllWeapons(offer) && draws <= 1 + MaxWeaponOnlyRedraws);
            LastOfferRedrawCount = draws - 1;

            if (offer.Count == 0) return new UpgradeDefinition[0];

            if (IsAllWeapons(offer))
            {
                var buffFilter = new OfferFilter
                {
                    CurrentWeaponType = CurrentWeaponType,
                    Stacks = _stacks,
                    Exclude = exclude,
                    BuffOnly = true,
                    MaxWeaponCards = 0,
                };
                List<UpgradeDefinition> buff = UpgradeCatalog.PickRandom(1, buffFilter, candidates);
                if (buff.Count > 0) offer[offer.Count - 1] = buff[0];
            }
            return offer.ToArray();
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
            };
            var swapFilter = new OfferFilter
            {
                CurrentWeaponType = CurrentWeaponType,
                Stacks = _stacks,
                Exclude = exclude,
                MaxWeaponCards = 1,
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
        /// 重掷当前的三选一：每局只有 RerollsRemaining 次（rerollsPerRun 默认 3 次）。
        /// 成功返回 true：候选换成新的一批（不含上一批，也不含当前已经拿着的枪），剩余次数减 1。
        /// 返回 false：没有剩余次数、当前不在选卡阶段、或没有可换的候选——这三种情况都不扣次数。
        /// </summary>
        public bool RerollUpgrades()
        {
            if (RerollsRemaining <= 0) return false;
            if (CurrentPhase != Phase.Upgrade || _offer == null) return false;

            // 重掷走同一套过滤；上一批候选进 Exclude。
            UpgradeDefinition[] next = DrawOffer(null, _offer);
            if (next.Length == 0) return false;

            _offer = next;
            RerollsRemaining--;
            if (hud != null) hud.ShowUpgrades(_offer);
            return true;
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
                    ApplyWeapon(upgrade.Weapon);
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
            }

            if (upgrade.HasSecondary) ApplySecondaryEffect(upgrade.SecondaryEffect, upgrade.SecondaryValue);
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

            int clamped = Mathf.Clamp(level, 1, MaxWeaponLevel);
            _weaponLevels[weaponName] = clamped;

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

            // R3：先改导演上的武器名，再触发换枪——WeaponSwapped 的订阅者读到的已经是新枪。
            CurrentWeaponName = weapon.Name;
            if (PlayerWeapon != null)
            {
                PlayerWeapon.ApplyBase(weapon);
                PlayerWeapon.SetLevelModifier(BuildLevelModifier(GetWeaponLevel(weapon.Name)));
            }

            if (_visual != null) _visual.ShowOnlyWeapon(weapon.Name);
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
            _conditionalBuffs.Bind(PlayerWeapon, PlayerHealth);

            if (PlayerWeapon != null)
            {
                // 开局按当前武器的数值表对齐（预制体上的值和 AK 行一致，这里数值零变化）；初始化不触发 WeaponSwapped。
                WeaponDefinition startWeapon = WeaponCatalog.Find(CurrentWeaponName);
                if (startWeapon != null) PlayerWeapon.ApplyBase(startWeapon, notifySwap: false);
                PlayerWeapon.SetLevelModifier(BuildLevelModifier(GetWeaponLevel(CurrentWeaponName)));
                PlayerWeapon.BindConditional(_conditionalBuffs);
                PlayerWeapon.PerTargetDamageMultiplier = ResolvePerTargetDamageMultiplier;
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

        /// <summary>压制：同一目标连续命中逐次增伤（换目标重置），由 PlayerWeapon.PerTargetDamageMultiplier 调用。</summary>
        private float ResolvePerTargetDamageMultiplier(EnemyHealth target)
        {
            return _conditionalBuffs != null ? _conditionalBuffs.GetSuppressionMultiplier(target) : 1f;
        }

        /// <summary>玩家受伤时震屏一次；幅度在 TpsCameraRig 里 0.3 秒内衰减到 0。</summary>
        private void OnPlayerDamaged(float amount)
        {
            if (cameraRig != null) cameraRig.AddShake(hurtShake);
        }

        private void OnPlayerDied()
        {
            CurrentPhase = Phase.Dead;
            GameInput.GameplayEnabled = false;
            SetCursorLocked(false);
            RogueTPS.Talents.TalentTree.AwardRun(MapIndex + 1, Wave);
            if (hud != null) hud.ShowGameOver(MapIndex, MapTitle, Wave);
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
            if (PlayerController != null) state.MoveSpeed = PlayerController.MoveSpeed;

            state.Rerolls = RerollsRemaining;

            if (_conditionalBuffs != null)
            {
                state.LowHealthDamageBonus = _conditionalBuffs.LowHealthDamageBonus;
                state.KillFrenzyBonus = _conditionalBuffs.KillFrenzyBonus;
                _conditionalBuffs.ExportState(out float[] conditionalState);
                state.ConditionalState = conditionalState;
            }
        }

        /// <summary>
        /// 按 RunState 恢复本局状态（场景重载后调用）。顺序：武器修正 → 改装等级/武器 → 血量与防御 → 移速 → 重掷 → 条件加成。
        /// 进图时按地图的 healOnEnter 回复生命上限的一部分（向下取整，最少 10，封顶上限）。
        /// 状态对象没有任何本局数据（例如营地刚创建的空壳 RunState）时只同步天赋标记，不覆盖玩家初始值。
        /// </summary>
        public void RestoreFrom(RunState state)
        {
            if (state == null) return;

            bool blankState = state.MaxHealth <= 0f
                && string.IsNullOrEmpty(state.WeaponName)
                && (state.BuffOrder == null || state.BuffOrder.Count == 0);
            if (blankState)
            {
                _talentsApplied = state.TalentsApplied;
                return;
            }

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

            WeaponDefinition weapon = WeaponCatalog.Find(state.WeaponName);
            if (weapon != null) ApplyWeapon(weapon);
            else if (!string.IsNullOrEmpty(state.WeaponName))
            {
                CurrentWeaponName = state.WeaponName;
                if (PlayerWeapon != null) PlayerWeapon.SetLevelModifier(BuildLevelModifier(GetWeaponLevel(CurrentWeaponName)));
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

            if (PlayerController != null && state.MoveSpeed > 0f) PlayerController.MoveSpeed = state.MoveSpeed;
            RerollsRemaining = Mathf.Max(0, state.Rerolls);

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
                _conditionalBuffs.ResetTransient();
            }

            BuffsChanged?.Invoke();
        }

        /// <summary>在场地的出口位置生成入口并进入 ExitOpen 阶段；玩法输入保持开启。</summary>
        public void OpenExit()
        {
            Vector3 position = arena != null
                ? arena.ExitPosition
                : (CurrentMap != null ? CurrentMap.exitPosition : Vector3.zero);
            Color color = CurrentMap != null ? CurrentMap.portalColor : new Color(1f, 0.694f, 0.231f, 1f);
            GameObject prefab = CurrentMap != null ? CurrentMap.exitPrefab : null;

            MapExit exit;
            if (prefab != null)
            {
                GameObject go = Instantiate(prefab, position, Quaternion.identity);
                go.name = prefab.name;
                exit = go.GetComponent<MapExit>();
                if (exit == null) exit = go.AddComponent<MapExit>();
                exit.Configure(color);
            }
            else
            {
                exit = MapExit.Create(position, color);
            }

            CurrentPhase = Phase.ExitOpen;
            GameInput.GameplayEnabled = true;
            SetCursorLocked(true);
            if (hud != null) hud.OnExitOpened();
        }

        /// <summary>玩家走进入口：淡出 → 保存本局状态 → 切到下一张地图。</summary>
        public void EnterExit()
        {
            if (CurrentPhase != Phase.ExitOpen) return;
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

            RunState state = RunState.Create();
            CaptureTo(state);
            state.MapIndex = MapIndex + 1;
            SceneManager.LoadScene(gameObject.scene.name);
        }

        /// <summary>自动化测试用：不走入口，直接保存本局状态并切到下一张地图。</summary>
        public void LoadNextMapForTest()
        {
            RunState state = RunState.Create();
            CaptureTo(state);
            state.MapIndex = MapIndex + 1;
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
