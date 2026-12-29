using System.Collections;
using System.Collections.Generic;
using RogueTPS.Arena;
using RogueTPS.Combat;
using RogueTPS.Enemies;
using RogueTPS.Fx;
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
    /// <summary>波次目标类型（D4）。</summary>
    public enum WaveObjectiveKind
    {
        KillAll,
        HoldZone,
        SurviveTime,
        EliminateTargets
    }

    /// <summary>
    /// 流程扩展：整备阶段（E2-0）、分支光柱与路线提示（E3）、波次目标（D4）、
    /// 挑战房进出状态（E4）、暂停/图鉴/结算回顾（F6）、解锁与统计事件钩子（F1/F6）及战斗开始初始化。
    /// </summary>
    public sealed partial class GameDirector
    {
        // —— 分支光柱（E3）——
        private readonly Vector3[] _exitPositions = new Vector3[2];
        private readonly RouteModifier[] _exitRoutes = new RouteModifier[2];
        private readonly string[] _exitTitles = new string[2];
        private string _exitRouteHint = string.Empty;
        private RouteModifier _chosenExitRoute = RouteModifier.Normal;

        // —— 波次目标（D4）——
        private WaveObjectiveKind _objectiveKind = WaveObjectiveKind.KillAll;
        private float _objectiveTimer;
        private float _objectiveProgress;
        private float _objectiveAddTimer;
        private bool _objectiveCompleted;
        private bool _runSettledLocal;
        private GameObject _objectiveVisual;
        private Vector3 _objectiveCenter;
        private readonly List<EnemyHealth> _objectiveTargets = new List<EnemyHealth>();
        private string _objectiveAnnouncement = string.Empty;

        /// <summary>HUD 顶部第二行的目标/路线提示文案（空串时由 HUD 显示默认剩余敌人数）。</summary>
        public string ObjectiveStatusText
        {
            get
            {
                if (CurrentPhase == Phase.ExitOpen)
                {
                    return string.IsNullOrEmpty(_exitRouteHint) ? string.Empty : _exitRouteHint;
                }
                if (_objectiveKind == WaveObjectiveKind.KillAll) return string.Empty;
                switch (_objectiveKind)
                {
                    case WaveObjectiveKind.HoldZone:
                        return $"占领光柱：充能 {Mathf.Clamp01(_objectiveProgress) * 100f:0}% · 站在蓝色光柱圈内充能";
                    case WaveObjectiveKind.SurviveTime:
                        return $"生存剩余 {Mathf.Max(0f, _objectiveTimer):0} 秒";
                    case WaveObjectiveKind.EliminateTargets:
                        return $"猎杀目标剩余 {_objectiveTargets.Count}";
                    default:
                        return string.Empty;
                }
            }
        }

        public WaveObjectiveKind CurrentObjectiveKind => _objectiveKind;

        public static string RouteDisplayName(RouteModifier route)
        {
            switch (route)
            {
                case RouteModifier.EliteGauntlet: return "险径 · 精英潮";
                case RouteModifier.TreasurePath: return "宝藏迷径";
                case RouteModifier.BloodRush: return "血战速推";
                default: return "常规推进";
            }
        }

        private static string RouteDescription(RouteModifier route)
        {
            switch (route)
            {
                case RouteModifier.EliteGauntlet:
                    return "险径 · 精英潮：下一图每波额外 +1 只精英 ｜ 奖励：进入下一图赠送高稀有三选一 + 40 晶币";
                case RouteModifier.TreasurePath:
                    return "宝藏迷径：下一图额外 3 个免费宝箱 + 1 个行商（首件半价） ｜ 代价：敌人数量 +25%";
                case RouteModifier.BloodRush:
                    return "血战速推：下一图刷怪间隔 -30%、敌人移速 +15% ｜ 奖励：稀有权重 +10 / 史诗 +8，通关 Boss 额外三选一";
                default:
                    return "常规推进 → 下一张地图（无额外词缀）";
            }
        }

        /// <summary>整备阶段或 Boss 后光柱阶段：靠近任一扇光柱 8 m 内显示详细路线说明。</summary>
        private void HandleRouteExitHint()
        {
            if (CurrentPhase != Phase.ExitOpen)
            {
                if (!string.IsNullOrEmpty(_exitRouteHint)) _exitRouteHint = string.Empty;
                return;
            }
            string generic = $"选择一扇光柱进入下一程：左 · {(_exitTitles[0] ?? "常规推进")} ｜ 右 · {(_exitTitles[1] ?? "岔路")}";
            if (PlayerTransform == null)
            {
                _exitRouteHint = generic;
                return;
            }
            Vector3 p = PlayerTransform.position;
            int nearest = -1;
            float best = 8f * 8f;
            for (int i = 0; i < 2; i++)
            {
                float dx = p.x - _exitPositions[i].x;
                float dz = p.z - _exitPositions[i].z;
                float sqr = dx * dx + dz * dz;
                if (sqr <= best)
                {
                    best = sqr;
                    nearest = i;
                }
            }
            _exitRouteHint = nearest >= 0 ? RouteDescription(_exitRoutes[nearest]) : generic;
        }

        /// <summary>整备阶段（E2-0）：普通非 Boss 波选卡后进入，15 秒倒计时 / 按 G 提前开战。</summary>
        private void StartBreather(float duration)
        {
            CurrentPhase = Phase.Breather;
            _breatherRemaining = Mathf.Max(1f, duration);
            GameInput.GameplayEnabled = true;
            SetCursorLocked(true);
            ShowToast($"整备阶段 · {Mathf.CeilToInt(_breatherRemaining)} 秒后可开箱 / 逛行脚商，按 G 立即开战");
        }

        private void EndBreather()
        {
            if (CurrentPhase != Phase.Breather) return;
            CurrentPhase = Phase.Intro;
            _phaseTimer = 1.5f;
        }

        // —— E4 挑战房状态 ——
        public void OnChallengeRoomEntered()
        {
            _inChallengeRoom = true;
        }

        public void OnChallengeRoomLeft()
        {
            _inChallengeRoom = false;
            if (CurrentPhase == Phase.Breather)
            {
                _breatherRemaining = Mathf.Max(1f, challengeReturnBreatherReset);
            }
        }

        // —— 波次清空后的统一收尾（D4 目标完成 / 普通清波共用）——
        private void CompleteWaveClear()
        {
            CleanupWaveObjective();
            if (Wave >= 2 && !_waveDamaged) UnlockManager.RecordWaveClearedNoDamage(Wave);

            bool bossWave = spawner != null && spawner.IsBossWave;
            bool endless = IsLastMap && CurrentMap != null && Wave > Mathf.Max(1, CurrentMap.waves);

            if (bossWave)
            {
                _pendingAwakenings++;
                if (RunState.Instance != null) RunState.Instance.PendingAwakenings = _pendingAwakenings;
                _queuedOfferModes.Enqueue(OfferMode.Awakening);
                if (endless)
                {
                    _endlessBossBonusPoints += 3;
                    ShowToast("无尽里程碑：击败 Boss，结算天赋点 +3");
                }
            }
            else if (endless)
            {
                int nonBossIndex = Wave - Mathf.Max(1, CurrentMap.waves);
                if (nonBossIndex > 0 && nonBossIndex % 3 == 0)
                {
                    // F5 补给喘息：无尽每清完 3 波非 Boss 波额外送一次普通三选一。
                    _queuedOfferModes.Enqueue(OfferMode.Normal);
                    ShowToast("无尽补给：额外一次三选一");
                }
            }

            if (bossWave && RunModifiers.RouteGrantBossExtraOffer && !_routeBossExtraQueued)
            {
                _routeBossExtraQueued = true;
                _queuedOfferModes.Enqueue(OfferMode.Normal);
            }

            CurrentPhase = Phase.Upgrade;
            _phaseTimer = 1f;
            _offer = null;
            _exitPending = CurrentMap != null
                && Wave >= Mathf.Max(1, CurrentMap.waves)
                && !IsLastMap;
        }

        // —— D4 波次目标 ——
        private WaveObjectiveKind? _forcedObjectiveForTest;

        /// <summary>自动化测试用：强制下一波使用指定目标类型（下一次 StartWave 生效后自动清除）。</summary>
        public void ForceNextWaveObjectiveForTest(WaveObjectiveKind kind)
        {
            _forcedObjectiveForTest = kind;
        }

        private void PrepareWaveObjectiveForWave(int wave)
        {
            _objectiveKind = WaveObjectiveKind.KillAll;
            _objectiveProgress = 0f;
            _objectiveTimer = 0f;
            _objectiveCompleted = false;
            _objectiveAnnouncement = string.Empty;
            _objectiveTargets.Clear();
            _objectiveKind = WaveObjectiveKind.KillAll;

            if (spawner == null || spawner.Table == null) return;
            if (spawner.Table.IsBossWave(wave)) return;
            if (_forcedObjectiveForTest.HasValue)
            {
                _objectiveKind = _forcedObjectiveForTest.Value;
                _forcedObjectiveForTest = null;
                SetObjectiveAnnouncement(_objectiveKind);
                return;
            }
            if (wave != 2 && wave != 3) return;
            if (MapIndex == 0 && wave != 3) return;
            if (UnityEngine.Random.value >= 0.5f) return;

            int pick = UnityEngine.Random.Range(1, 4);
            _objectiveKind = (WaveObjectiveKind)pick;
            SetObjectiveAnnouncement(_objectiveKind);
        }

        private void SetObjectiveAnnouncement(WaveObjectiveKind kind)
        {
            switch (kind)
            {
                case WaveObjectiveKind.HoldZone:
                    _objectiveAnnouncement = "特殊波 · 充能占领：站进蓝色光柱圈内充能到 100%";
                    break;
                case WaveObjectiveKind.SurviveTime:
                    _objectiveTimer = 40f;
                    _objectiveAddTimer = 8f;
                    _objectiveAnnouncement = "特殊波 · 限时生存：坚持 40 秒";
                    break;
                case WaveObjectiveKind.EliminateTargets:
                    _objectiveAnnouncement = "特殊波 · 斩首猎杀：击杀 2 只头顶红色标记的精英头目";
                    break;
                default:
                    _objectiveAnnouncement = string.Empty;
                    break;
            }
        }

        private void StartWaveObjectiveAfterSpawn()
        {
            if (_objectiveKind == WaveObjectiveKind.KillAll)
            {
                if (!string.IsNullOrEmpty(_objectiveAnnouncement)) ShowToast(_objectiveAnnouncement);
                return;
            }
            ShowToast(_objectiveAnnouncement);

            switch (_objectiveKind)
            {
                case WaveObjectiveKind.HoldZone:
                    _objectiveProgress = 0f;
                    _objectiveAddTimer = 2.5f;
                    _objectiveCenter = ResolveHoldZoneCenter();
                    CreateHoldZoneVisual(_objectiveCenter);
                    break;
                case WaveObjectiveKind.SurviveTime:
                    _objectiveTimer = 40f;
                    _objectiveAddTimer = 8f;
                    break;
                case WaveObjectiveKind.EliminateTargets:
                    _objectiveTargets.Clear();
                    _objectiveAddTimer = 12f;
                    EnemyHealth first = spawner != null ? spawner.SpawnObjectiveTarget(EnemyKind.Heavy, AffixType.Swift, 1.15f) : null;
                    EnemyHealth second = spawner != null ? spawner.SpawnObjectiveTarget(EnemyKind.Ranged, AffixType.Barrier, 1.15f) : null;
                    if (first != null) _objectiveTargets.Add(first);
                    if (second != null) _objectiveTargets.Add(second);
                    if (_objectiveTargets.Count == 0)
                    {
                        // 没有可用预制体时退化为普通清波，避免目标波永远无法完成。
                        _objectiveKind = WaveObjectiveKind.KillAll;
                        _objectiveAnnouncement = string.Empty;
                    }
                    break;
            }
        }

        /// <summary>占领波光柱中心：竞技场取中心广场，迷宫取玩家当前所在的可走格中心（当前战斗房间）。</summary>
        private Vector3 ResolveHoldZoneCenter()
        {
            if (MazeGrid.Current != null && PlayerTransform != null)
            {
                return MazeGrid.Current.NearestWalkable(PlayerTransform.position);
            }
            return arena != null ? arena.ExitPosition : Vector3.zero;
        }

        private void CreateHoldZoneVisual(Vector3 center)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "HoldZoneVisual";
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
                Destroy(col);
            }
            go.transform.position = new Vector3(center.x, 0.06f, center.z);
            go.transform.localScale = new Vector3(14f, 0.03f, 14f);
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = FxMaterials.Unlit(new Color(0.25f, 0.62f, 1f, 0.35f));
            _objectiveVisual = go;
        }

        private void TickWaveObjective()
        {
            if (_objectiveCompleted) return;
            float dt = Time.deltaTime;
            Vector3 playerPos = PlayerTransform != null ? PlayerTransform.position : Vector3.zero;

            switch (_objectiveKind)
            {
                case WaveObjectiveKind.HoldZone:
                    _objectiveAddTimer -= dt;
                    if (_objectiveAddTimer <= 0f)
                    {
                        _objectiveAddTimer = 2.5f;
                        if (spawner != null && spawner.Pending + spawner.Alive < 16)
                        {
                            EnemyKind kind = UnityEngine.Random.value < 0.6f ? EnemyKind.Swarm : EnemyKind.Heavy;
                            spawner.SpawnReinforcements(kind, UnityEngine.Random.Range(1, 3));
                        }
                    }

                    Vector3 center = _objectiveCenter;
                    float dx = playerPos.x - center.x;
                    float dz = playerPos.z - center.z;
                    bool inZone = dx * dx + dz * dz <= 7f * 7f && Mathf.Abs(playerPos.y - center.y) < 3f;
                    if (inZone && (PlayerHealth == null || !PlayerHealth.IsDead))
                    {
                        _objectiveProgress = Mathf.Clamp01(_objectiveProgress + 0.05f * dt);
                    }
                    if (_objectiveProgress >= 1f) FinishObjective();
                    break;

                case WaveObjectiveKind.SurviveTime:
                    _objectiveTimer -= dt;
                    _objectiveAddTimer -= dt;
                    if (_objectiveAddTimer <= 0f)
                    {
                        _objectiveAddTimer = 8f;
                        if (spawner != null)
                        {
                            int count = UnityEngine.Random.Range(6, 11);
                            for (int i = 0; i < count; i++)
                            {
                                EnemyKind kind = (EnemyKind)UnityEngine.Random.Range(0, 4);
                                spawner.SpawnReinforcements(kind, 1);
                            }
                        }
                    }
                    if (_objectiveTimer <= 0f) FinishObjective();
                    break;

                case WaveObjectiveKind.EliminateTargets:
                    _objectiveAddTimer -= dt;
                    if (_objectiveAddTimer <= 0f)
                    {
                        _objectiveAddTimer = 12f;
                        if (spawner != null) spawner.SpawnReinforcements(EnemyKind.Swarm, 3);
                    }
                    break;
            }
        }

        private void OnObjectiveTargetDied(EnemyHealth enemy)
        {
            if (enemy == null) return;
            int removed = _objectiveTargets.RemoveAll(t => t == null || t == enemy);
            if (removed <= 0) return;
            if (_objectiveKind == WaveObjectiveKind.EliminateTargets && _objectiveTargets.Count == 0 && !_objectiveCompleted)
            {
                FinishObjective();
            }
        }

        private void FinishObjective()
        {
            if (_objectiveCompleted) return;
            _objectiveCompleted = true;
            CleanupWaveObjective();
            if (spawner != null) spawner.ClearRemainingEnemiesSilently();
            CompleteWaveClear();
        }

        private void CleanupWaveObjective()
        {
            if (_objectiveVisual != null)
            {
                Destroy(_objectiveVisual);
                _objectiveVisual = null;
            }
            _objectiveTargets.Clear();
        }

        // —— 元素风暴（F2 规则包）：由 ElementalStatus 的静态倍率读取 ——
        private void InitElementalStormForMap()
        {
            if (!RunModifiers.ElementalStorm)
            {
                ElementalStatus.SetElementRules(1f, 1f, 1f, false, false, false);
                return;
            }
            if (MapIndex < 2)
            {
                int enhanced = UnityEngine.Random.Range(0, 3);
                int disabled = (enhanced + UnityEngine.Random.Range(1, 3)) % 3;
                ApplyElementalStormRule(enhanced, disabled);
                ShowToast($"本图元素法则：{ElementName(enhanced)}强化 ×2 · {ElementName(disabled)}失效");
            }
            else
            {
                UpdateElementalStormForWave();
            }
        }

        private void UpdateElementalStormForWave()
        {
            if (!RunModifiers.ElementalStorm) return;
            if (MapIndex < 2) return;
            int enhanced = (Wave + MapIndex) % 3;
            int disabled = (enhanced + 1) % 3;
            ApplyElementalStormRule(enhanced, disabled);
            if (Wave > 0) ShowToast($"本波元素法则：{ElementName(enhanced)}强化 ×2 · {ElementName(disabled)}失效");
        }

        private static void ApplyElementalStormRule(int enhanced, int disabled)
        {
            ElementalStatus.SetElementRules(
                enhanced == 0 ? 2f : 1f, enhanced == 1 ? 2f : 1f, enhanced == 2 ? 2f : 1f,
                disabled == 0, disabled == 1, disabled == 2);
        }

        private static string ElementName(int index)
        {
            switch (index)
            {
                case 0: return "火焰";
                case 1: return "寒冰";
                default: return "雷霆";
            }
        }

        // —— 玩家开局 / 角色被动 / 契约一次性修正 ——
        private void ApplyArchetypeStartingLoadout()
        {
            ArchetypeDefinition def = ArchetypeCatalog.Find(_archetypeId);
            if (def == null) return;

            WeaponDefinition weapon = WeaponCatalog.Find(def.StartingWeaponName);
            if (weapon != null && (_visual == null || _visual.HasWeapon(weapon.Name)))
            {
                _weaponSlots[0] = weapon.Name;
                _weaponSlots[1] = null;
                _activeSlot = 0;
                EquipWeaponOnActiveSlot(weapon, -1, 0f, false);
            }

            EquipmentDefinition equipment = EquipmentCatalog.Find(def.StartingEquipmentId);
            if (equipment != null && Equipment != null)
            {
                GrantEquipment(equipment);
            }
        }

        private void ApplyArchetypePassiveAndRunStartModifiers()
        {
            ArchetypeRuntime.ApplyStartingPassive(this, _archetypeId);
            if (_archetypeRuntime != null) _archetypeRuntime.Bind(this, PlayerWeapon, PlayerHealth, PlayerController);
            _appliedArchetypeRegenAdd = _archetypeRuntime != null ? _archetypeRuntime.GetIncomingShieldRegenAdd() : 0f;
            _appliedDashChargeBonus = 0;

            if (PlayerHealth != null)
            {
                if (RunModifiers.UnitHealthMultiplier != 1f)
                {
                    PlayerHealth.MultiplyMaxHealth(RunModifiers.UnitHealthMultiplier, true);
                    PlayerHealth.MultiplyMaxShield(RunModifiers.UnitHealthMultiplier);
                }
                if (RunModifiers.ExtraShieldRegenDelaySeconds > 0f)
                {
                    PlayerHealth.AddShieldRegenDelay(RunModifiers.ExtraShieldRegenDelaySeconds);
                }
            }
            if (RunModifiers.HoardCurseHealthPenalty)
            {
                _hoardBaseMaxHealth = PlayerHealth != null ? PlayerHealth.MaxHealth : 100f;
                _hoardAppliedPenalty = 0f;
                RefreshHoardCurse();
            }
        }

        private void ApplyRunStartModifiersForLoadedRun()
        {
            if (_archetypeRuntime != null)
            {
                _archetypeRuntime.SetArchetype(_archetypeId);
                _archetypeRuntime.Bind(this, PlayerWeapon, PlayerHealth, PlayerController);
                // 跨图快照已包含已点亮的「能量循环」护盾回复加成，避免每张图重复叠加。
                _appliedArchetypeRegenAdd = _archetypeRuntime.GetIncomingShieldRegenAdd();
            }
            if (RunModifiers.ExtraShieldRegenDelaySeconds > 0f && PlayerHealth != null)
            {
                // 跨图恢复时补充延迟已包含在 RunState 快照中；只在未包含时补一次。
                if (PlayerHealth.ShieldRegenDelay < PlayerHealth.DefaultShieldRegenDelay + RunModifiers.ExtraShieldRegenDelaySeconds - 0.01f)
                {
                    PlayerHealth.AddShieldRegenDelay(RunModifiers.ExtraShieldRegenDelaySeconds);
                }
            }
        }

        // —— 事件钩子：解锁 / 统计 / 特殊装备 ——
        private void EnsurePanelsAndWorld(RunState run, bool grantRouteEntryRewards)
        {
            if (_worldExtensionsInitialized) return;
            _worldExtensionsInitialized = true;

            EnsurePanels();

            UnlockManager.Unlocked += OnUnlockUnlocked;
            EnemyHealth.AnyDied += OnAnyEnemyDied;
            EnemyHealth.AnyDamaged += OnAnyEnemyDamaged;
            if (PlayerController != null) PlayerController.DashStarted += OnPlayerDashStarted;
            if (Equipment != null) Equipment.Used += OnEquipmentUsed;

            // E3：新进入一张地图且带路线修正时，发放一次性进入奖励。
            if (grantRouteEntryRewards && RunModifiers.ActiveRoute != RouteModifier.Normal)
            {
                if (RunModifiers.RouteGrantCoins > 0)
                {
                    AddCoins(RunModifiers.RouteGrantCoins, true);
                    ShowToast($"路线奖励：晶币 +{RunModifiers.RouteGrantCoins}");
                }
                if (RunModifiers.RouteGrantHighRarityOffer) _pendingRouteRareOffer = true;
            }

            InitElementalStormForMap();

            // E2 / E5 / E4：场景交互物、环境道具、藏宝室裂隙门与迷宫隐藏密室。
            EconomySceneSpawner.Spawn(this, RunModifiers.RouteExtraFreeChests, RunModifiers.RouteExtraVendorStands, RunModifiers.RouteVendorFirstDiscount);
            ExtraWorldBuilder.Build(this);
            ChallengeRoomController.SpawnForMap(this, MapIndex);
            ExtraMazeSecrets.TryBuild(this);

            if (hud != null) hud.Bind(this);
        }

        private void EnsurePanels()
        {
            if (_panelsBuilt) return;
            _panelsBuilt = true;

            _pausePanel = gameObject.AddComponent<PauseMenuPanel>();
            _pausePanel.Initialize(null);
            _pausePanel.ResumeRequested += ClosePauseMenu;
            _pausePanel.RetreatRequested += OnRetreatRequested;
            _pausePanel.RestartRequested += QuickRestartNow;

            _compendiumPanel = gameObject.AddComponent<CompendiumPanel>();
            _compendiumPanel.Initialize(null);

            _summaryPanel = gameObject.AddComponent<RunSummaryPanel>();
            _summaryPanel.Initialize(null);
            _summaryPanel.ReturnHubRequested += ReturnToHubNow;
            _summaryPanel.QuickRestartRequested += QuickRestartNow;
        }

        private void OpenPauseMenu()
        {
            if (_pauseOpen || _summaryOpen || CurrentPhase == Phase.Dead || CurrentPhase == Phase.Transition) return;
            EnsurePanels();
            _pauseOpen = true;
            Time.timeScale = 0f;
            GameInput.GameplayEnabled = false;
            SetCursorLocked(false);
            if (hud != null) hud.SetInteractPrompt(string.Empty);
            if (_pausePanel != null) _pausePanel.Show();
        }

        private void ClosePauseMenu()
        {
            if (!_pauseOpen) return;
            _pauseOpen = false;
            if (_pausePanel != null) _pausePanel.Hide();
            if (!_summaryOpen && !_compendiumOpen && _offer == null)
            {
                Time.timeScale = 1f;
                GameInput.GameplayEnabled = true;
                SetCursorLocked(true);
            }
        }

        private void OpenCompendium()
        {
            if (_compendiumOpen || _summaryOpen || CurrentPhase == Phase.Dead || CurrentPhase == Phase.Transition) return;
            EnsurePanels();
            _compendiumOpen = true;
            Time.timeScale = 0f;
            GameInput.GameplayEnabled = false;
            SetCursorLocked(false);
            if (hud != null) hud.SetInteractPrompt(string.Empty);
            if (_compendiumPanel != null) _compendiumPanel.Open();
        }

        private void CloseCompendium()
        {
            if (!_compendiumOpen) return;
            _compendiumOpen = false;
            if (_compendiumPanel != null) _compendiumPanel.Close();
            if (!_summaryOpen && !_pauseOpen && _offer == null)
            {
                Time.timeScale = 1f;
                GameInput.GameplayEnabled = true;
                SetCursorLocked(true);
            }
        }

        private void OnRetreatRequested()
        {
            if (CurrentPhase == Phase.Dead) return;
            _pauseOpen = false;
            if (_pausePanel != null) _pausePanel.Hide();
            CurrentPhase = Phase.Dead;
            GameInput.GameplayEnabled = false;
            SetCursorLocked(false);
            EnterRunEndedSummary(true);
        }

        private void EnterRunEndedSummary(bool retreated)
        {
            _pauseOpen = false;
            if (_pausePanel != null) _pausePanel.Hide();
            EnsurePanels();
            SettleRunRewards(retreated);
            Time.timeScale = 0f;
            GameInput.GameplayEnabled = false;
            SetCursorLocked(false);
            if (hud != null) hud.SetInteractPrompt(string.Empty);

            RunSummaryData data = RunSummaryBuilder.Build(this, retreated);
            _summaryOpen = true;
            if (_summaryPanel != null) _summaryPanel.Show(data);
        }

        /// <summary>F6 统一结算：公式 base = MapIndex*3 + (Wave-1)/2 + BossesKilled*2 (+大赢家/无尽Boss奖励)，乘契约Heat/试炼倍率向下取整。</summary>
        private int SettleRunRewards(bool retreated)
        {
            RunState run = RunState.Instance;
            if (_runSettledLocal || (run != null && run.TalentSettled)) return 0;
            _runSettledLocal = true;

            int basePoints = Mathf.Max(0, MapIndex) * 3
                + Mathf.Max(0, Wave - 1) / 2
                + Mathf.Max(0, _bossesKilled) * 2
                + Mathf.Max(0, _bossesKilled) * RogueTPS.Talents.TalentTree.BigWinnerBonusPerBoss
                + Mathf.Max(0, _endlessBossBonusPoints);
            if (basePoints <= 0 && _totalKills >= 20) basePoints = 1;

            float multiplier = RunModifiers.RewardPointMultiplier;
            if (multiplier <= 0f) multiplier = 1f;
            int points = Mathf.FloorToInt(basePoints * multiplier);

            int granted = points > 0 ? RogueTPS.Talents.TalentTree.GrantPoints(points) : 0;
            if (run != null)
            {
                run.TalentSettled = true;
                run.RunEndedByRetreat = retreated;
                run.RunTime = _runTimeSeconds;
                run.TotalKills = _totalKills;
                run.TotalDamageDealt = _totalDamageDealt;
                run.BestSingleHit = _bestSingleHit;
                run.BossesKilled = _bossesKilled;
                run.NewlyUnlockedIds = new List<string>(_newlyUnlockedTitles);
            }
            LastSettlementPoints = granted;
            return granted;
        }

        /// <summary>最近一次结算发放的天赋点（测试观察）。</summary>
        public int LastSettlementPoints { get; private set; }

        public void ReturnToHubNow()
        {
            Time.timeScale = 1f;
            GameInput.GameplayEnabled = true;
            _summaryOpen = false;
            _pauseOpen = false;
            RunState.Reset();
            if (Application.CanStreamedLevelBeLoaded(hubSceneName))
            {
                SceneManager.LoadScene(hubSceneName);
                return;
            }
            SceneManager.LoadScene(gameObject.scene.name);
        }

        /// <summary>F6：跳过营地，直接以起始地图新开一局。</summary>
        public void QuickRestartNow()
        {
            Time.timeScale = 1f;
            GameInput.GameplayEnabled = true;
            _summaryOpen = false;
            _pauseOpen = false;

            int startMap = 0;
            if (RunState.Instance != null) startMap = Mathf.Max(0, RunState.Instance.StartMapIndex);

            ChallengePactCatalog.EnsureSelectionLoaded();
            var pactIds = new List<string>(ChallengePactCatalog.SelectedPactIds);
            string packId = ChallengePactCatalog.SelectedPackId;

            RunState.Reset();
            RunState run = RunState.Create();
            run.MapIndex = startMap;
            run.StartMapIndex = startMap;
            run.MaxHealth = 100f;
            run.Health = 100f;
            run.Rerolls = rerollsPerRun;
            run.ActivePactIds = pactIds;
            run.ActiveChallengePackId = packId;
            run.ArchetypeId = ArchetypeCatalog.GetSelectedId();
            SceneManager.LoadScene(gameObject.scene.name);
        }

        private void OnUnlockUnlocked(UnlockDefinition definition)
        {
            if (definition == null) return;
            if (!_newlyUnlockedTitles.Contains(definition.Title)) _newlyUnlockedTitles.Add(definition.Title);
            ShowToast("新内容解锁：" + definition.Title + " — " + definition.Description);
        }

        private void OnAnyEnemyDied(EnemyHealth enemy)
        {
            if (enemy == null) return;
            _totalKills++;

            DamageSourceTag source = enemy.LastDamageSource;
            if (source == DamageSourceTag.Melee) UnlockManager.RecordMeleeKill();
            if (source == DamageSourceTag.Splash || source == DamageSourceTag.Explosion)
            {
                UnlockManager.RecordExplosionKill();
                if (Time.time - _lastExplosionKillTime > 0.15f)
                {
                    _lastExplosionKillTime = Time.time;
                    _explosionKillWindowCount = 1;
                }
                else
                {
                    _explosionKillWindowCount++;
                }
                if (_explosionKillWindowCount >= 6) UnlockManager.RecordExplosionMultiKill(_explosionKillWindowCount);
            }
            if (enemy.LastHitCrit) UnlockManager.RecordCriticalKill();

            EnemyTag tag = enemy.GetComponent<EnemyTag>();
            if (tag != null && tag.IsBoss)
            {
                _bossesKilled++;
                float ratio = PlayerHealth != null && PlayerHealth.MaxHealth > 0f
                    ? PlayerHealth.Health / PlayerHealth.MaxHealth
                    : 1f;
                UnlockManager.RecordBossKilled(MapIndex, ratio);
                if (CurrentMap != null && Wave == Mathf.Max(1, CurrentMap.waves))
                {
                    UnlockManager.RecordMapCleared(MapIndex);
                }
            }

            if (_objectiveTargets.Count > 0) OnObjectiveTargetDied(enemy);
        }

        private void OnAnyEnemyDamaged(EnemyHealth enemy, float dealt)
        {
            if (dealt <= 0f) return;
            _totalDamageDealt += dealt;
        }

        private void OnPlayerDashStarted(Vector3 direction)
        {
            UnlockManager.RecordDash();
        }

        private void OnEquipmentUsed()
        {
            UnlockManager.RecordEquipmentUse();
        }
    }
}
