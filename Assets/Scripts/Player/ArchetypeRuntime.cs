using System.Collections.Generic;
using RogueTPS.Combat;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Maps;
using RogueTPS.Progression;
using RogueTPS.Upgrades;
using UnityEngine;
using UnityEngine.Rendering;

namespace RogueTPS.Player
{
    /// <summary>
    /// F4 角色战术原型运行时：每帧读取角色被动与觉醒卡层数，向 GameDirector / PlayerWeapon 暴露聚合倍率，
    /// 并处理觉醒带来的事件效果（冲刺、暴击击杀、焦土、连锁爆炸、寒霜足迹、盾击等）。
    /// </summary>
    public sealed class ArchetypeRuntime : MonoBehaviour
    {
        private const float ComboDuration = 1.5f;
        private const int ComboMaxStacks = 8;
        private const float ComboFireRatePerStack = 0.05f;
        private const float CritKillMoveDuration = 2f;
        private const float CritKillMoveBonus = 0.20f;
        private const float RangerMoveBonus = 0.15f;
        private const float RangerCritBonus = 0.05f;
        private const float RangerSpeedBonus = 0.10f;
        private const float RangerInstinctHealthThreshold = 0.4f;
        private const float RangerInstinctCritBonus = 0.20f;
        private const float RangerCritDamageBonus = 0.40f;
        private const float RangerSteadyDuration = 1f;
        private const float RangerSteadyDamageBonus = 0.15f;
        private const float RangerStillSpeedThreshold = 0.2f;

        private const float TrailSpawnInterval = 0.5f;
        private const float TrailSpawnMinDistance = 0.5f;
        private const float TrailZoneDuration = 1.5f;
        private const float TrailZoneRadius = 1.5f;
        private const float TrailScanInterval = 0.15f;
        private const float TrailSlowMultiplier = 0.7f;

        private const float ScorchDuration = 3f;
        private const float ScorchRadius = 2.2f;
        private const float ScorchTickInterval = 0.5f;
        private const float ScorchDamageRatio = 0.5f;
        private const float ScorchSpawnCooldown = 0.4f;

        private const float ChainRadius = 2.5f;
        private const float ChainChance = 0.4f;
        private const float ChainDamageRatio = 0.6f;
        private const int ChainMaxDepth = 2;

        private const float BlastWindowSeconds = 0.15f;
        private const int BlastShieldHitThreshold = 4;
        private const float BlastShieldHeal = 15f;
        private const float BlastShieldCooldown = 1f;

        private const float BashRadius = 4f;
        private const float BashKnockback = 4f;
        private const float BashShield = 20f;
        private const float GuardDuration = 3f;
        private const float GuardCooldown = 10f;
        private const float GuardDamageTakenMultiplier = 0.6f;
        private const float BulwarkShieldThreshold = 0.5f;
        private const float BulwarkDamageBonus = 0.12f;

        private const float VanguardRifleDamageBonus = 0.20f;
        private const float VanguardVeteranPerKill = 0.04f;
        private const float VanguardDashShotMultiplier = 1.6f;
        private const float VanguardFireRateBonus = 0.15f;
        private const float VanguardArmorBonus = 0.10f;
        private const float VanguardCritBonus = 0.10f;
        private const int VanguardGrenadeExtraBomblets = 4;

        private const float DemoDamageBonus = 0.20f;
        private const float DemoBoreFireRateMultiplier = 0.9f;
        private const float DemoBoreSplashRatioAdd = 0.40f;
        private const float DemoRadiusAdd = 1f;
        private const float DemoCooldownMultiplier = 0.85f;
        private const float DemoHealthBonus = 30f;
        private const float DemoPassiveSplashRatioAdd = 0.15f;
        private const float DemoPassiveSplashRadiusAdd = 0.5f;
        private const float DemoExplosionDamageTakenMultiplier = 0.65f;

        private const float BulwarkStartingShield = 40f;
        private const float BulwarkWallShield = 50f;
        private const float BulwarkWallDurationBonus = 2f;
        private const float BulwarkShieldBonus = 40f;
        private const float BulwarkArmorBonus = 0.10f;
        private const float BulwarkRegenBonus = 5f;
        private const float BulwarkMeleeDamageBonus = 0.30f;
        private const float BulwarkKnockbackTakenMultiplier = 0.5f;

        private const float UniversalFissionDamageBonus = 0.15f;
        private const float UniversalVitalityHealthBonus = 20f;
        private const float UniversalBastionShieldBonus = 30f;
        private const float EquipmentSwitchLockFast = 0.05f;

        private static int _veteranStacks;
        private static RunState _scopedRunState;
        private static readonly HashSet<string> AppliedStartingPassives = new HashSet<string>();
        private static readonly HashSet<string> AppliedAwakeningOneShots = new HashSet<string>();

        private GameDirector _game;
        private PlayerWeapon _weapon;
        private PlayerHealth _health;
        private PlayerController _controller;
        private string _archetypeId = string.Empty;
        private bool _bound;

        private float _waveStartTime = -999f;
        private int _lastWave = -1;
        private float _critKillMoveTimer;
        private float _comboTimer;
        private int _comboStacks;
        private bool _dashShotReady;
        private float _stillTimer;
        private Vector3 _lastSteadyPosition;
        private bool _hasSteadyPosition;
        private float _guardTimer;
        private float _guardCooldown;
        private float _lastShield;
        private float _trailSpawnTimer;
        private Vector3 _lastTrailPosition;
        private float _scorchCooldown;
        private float _blastShieldCooldown;
        private float _blastWindowStart = -999f;
        private int _chainDepth;

        private readonly HashSet<EnemyHealth> _blastHits = new HashSet<EnemyHealth>();
        private readonly List<FrostZone> _frostZones = new List<FrostZone>();
        private readonly List<ScorchZone> _scorchZones = new List<ScorchZone>();
        private readonly Collider[] _overlapBuffer = new Collider[64];
        private readonly HashSet<EnemyController> _currentControllers = new HashSet<EnemyController>();
        private readonly List<EnemyController> _removeControllers = new List<EnemyController>();

        private sealed class FrostZone
        {
            public GameObject Root;
            public LineRenderer Ring;
            public Vector3 Center;
            public float Remaining;
            public float ScanTimer;
            public object Source;
            public readonly HashSet<EnemyController> Affected = new HashSet<EnemyController>();
        }

        private sealed class ScorchZone
        {
            public GameObject Root;
            public LineRenderer Ring;
            public Vector3 Center;
            public float Remaining;
            public float TickTimer;
        }

        /// <summary>当前绑定的角色 ID；未绑定时回退到角色目录的当前选择。</summary>
        public string ArchetypeId => !string.IsNullOrEmpty(_archetypeId) ? _archetypeId : ArchetypeCatalog.GetSelectedId();

        /// <summary>本局累计的精英击杀数（战场老兵层数）。</summary>
        public int VeteranStacks => _veteranStacks;

        /// <summary>当前是否已绑定到有效的角色运行时。</summary>
        public bool IsBound => _bound && _game != null;

        /// <summary>把角色前缀与觉醒键拼成 SpecialId 的快捷方法。</summary>
        public static string SpecialIdOf(string archetypeId, string key)
        {
            return ArchetypeCatalog.SpecialIdOf(archetypeId, key);
        }

        /// <summary>新开局时由主控调用：重置战场老兵等跨场景静态状态。</summary>
        public static void ResetRunState()
        {
            _veteranStacks = 0;
            AppliedStartingPassives.Clear();
            AppliedAwakeningOneShots.Clear();
            _scopedRunState = RunState.Instance;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _veteranStacks = 0;
            _scopedRunState = null;
            AppliedStartingPassives.Clear();
            AppliedAwakeningOneShots.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureRuntimeAfterSceneLoad()
        {
            GameDirector game = GameDirector.Instance;
            if (game == null || game.PlayerHealth == null) return;

            RunState run = RunState.Instance;
            if (run == null || !ArchetypeCatalog.IsValid(run.ArchetypeId)) return;

            ArchetypeRuntime runtime = game.PlayerHealth.GetComponent<ArchetypeRuntime>();
            if (runtime == null) runtime = game.PlayerHealth.gameObject.AddComponent<ArchetypeRuntime>();
            if (runtime.IsBound) return;

            runtime.SetArchetype(run.ArchetypeId);
            runtime.Bind(game, game.PlayerWeapon, game.PlayerHealth, game.PlayerController);
        }

        /// <summary>
        /// 角色开局被动一次性应用并绑定 ArchetypeRuntime；同一局内重复调用不会重复叠加被动数值。
        /// </summary>
        public static void ApplyStartingPassive(GameDirector game, string archetypeId)
        {
            if (game == null) return;

            EnsureRunScope();
            RunState run = RunState.Instance;
            string resolved;
            if (ArchetypeCatalog.IsValid(archetypeId)) resolved = archetypeId;
            else if (run != null && ArchetypeCatalog.IsValid(run.ArchetypeId)) resolved = run.ArchetypeId;
            else resolved = ArchetypeCatalog.GetSelectedId();
            if (run != null) run.ArchetypeId = resolved;

            if (AppliedStartingPassives.Add(resolved))
            {
                if (resolved == ArchetypeCatalog.DemolitionistId)
                {
                    if (game.PlayerWeapon != null)
                    {
                        game.PlayerWeapon.AddGeneralModifier(new WeaponModifiers
                        {
                            SplashRatioAdd = DemoPassiveSplashRatioAdd,
                            SplashRadiusAdd = DemoPassiveSplashRadiusAdd,
                        });
                    }
                    if (game.PlayerHealth != null)
                    {
                        game.PlayerHealth.ExplosionDamageTakenMultiplier = DemoExplosionDamageTakenMultiplier;
                    }
                }
                else if (resolved == ArchetypeCatalog.BulwarkId)
                {
                    if (game.PlayerHealth != null)
                    {
                        game.PlayerHealth.AddShield(BulwarkStartingShield);
                    }
                }
            }

            Transform target = game.PlayerHealth != null
                ? game.PlayerHealth.transform
                : (game.PlayerTransform != null ? game.PlayerTransform : game.transform);
            ArchetypeRuntime runtime = target.GetComponent<ArchetypeRuntime>();
            if (runtime == null) runtime = target.gameObject.AddComponent<ArchetypeRuntime>();
            runtime.SetArchetype(resolved);
            runtime.Bind(game, game.PlayerWeapon, game.PlayerHealth, game.PlayerController);
        }

        /// <summary>绑定玩家组件；会先解除旧订阅与旧区域，再重新监听事件。</summary>
        public void Bind(GameDirector game, PlayerWeapon weapon, PlayerHealth health, PlayerController controller)
        {
            DetachRuntime();
            _game = game;
            _weapon = weapon;
            _health = health;
            _controller = controller;

            string resolved = _archetypeId;
            if (!ArchetypeCatalog.IsValid(resolved))
            {
                RunState run = RunState.Instance;
                if (run != null && ArchetypeCatalog.IsValid(run.ArchetypeId)) resolved = run.ArchetypeId;
                else resolved = ArchetypeCatalog.GetSelectedId();
            }
            _archetypeId = resolved;

            ResetTransientState();
            Subscribe();
            _bound = true;

            if (_archetypeId == ArchetypeCatalog.DemolitionistId && _health != null)
            {
                _health.ExplosionDamageTakenMultiplier = DemoExplosionDamageTakenMultiplier;
            }

            ApplyNewAwakenings();
            if (_controller != null) _controller.SetExternalSpeedMultiplier(this, GetMoveSpeedMultiplier());
        }

        /// <summary>在绑定前指定角色 ID（无效 ID 忽略）。</summary>
        public void SetArchetype(string archetypeId)
        {
            if (ArchetypeCatalog.IsValid(archetypeId)) _archetypeId = archetypeId;
        }

        /// <summary>武器伤害倍率（含指挥、精英击杀、低血/静止/护盾条件与觉醒增伤）。</summary>
        public float GetDamageMultiplier(WeaponType currentType)
        {
            float multiplier = 1f;
            if (_archetypeId == ArchetypeCatalog.VanguardId)
            {
                if (currentType == WeaponType.Rifle && HasAwake(ArchetypeCatalog.VanguardRifle.SpecialId))
                {
                    multiplier *= 1f + VanguardRifleDamageBonus;
                }
                if (_veteranStacks > 0 && HasAwake(ArchetypeCatalog.VanguardVeteran.SpecialId))
                {
                    multiplier *= 1f + VanguardVeteranPerKill * _veteranStacks;
                }
                if (_dashShotReady && HasAwake(ArchetypeCatalog.VanguardDashShot.SpecialId))
                {
                    multiplier *= VanguardDashShotMultiplier;
                }
            }
            else if (_archetypeId == ArchetypeCatalog.RangerId)
            {
                if (_stillTimer >= RangerSteadyDuration && HasAwake(ArchetypeCatalog.RangerSteady.SpecialId))
                {
                    multiplier *= 1f + RangerSteadyDamageBonus;
                }
            }
            else if (_archetypeId == ArchetypeCatalog.DemolitionistId)
            {
                if (currentType == WeaponType.Explosive && HasAwake(ArchetypeCatalog.DemoDamage.SpecialId))
                {
                    multiplier *= 1f + DemoDamageBonus;
                }
            }
            else if (_archetypeId == ArchetypeCatalog.BulwarkId)
            {
                if (_health != null && _health.MaxShield > 0f && _health.Shield > _health.MaxShield * BulwarkShieldThreshold)
                {
                    multiplier *= 1f + BulwarkDamageBonus;
                }
                if (currentType == WeaponType.Melee && HasAwake(ArchetypeCatalog.BulwarkMelee.SpecialId))
                {
                    multiplier *= 1f + BulwarkMeleeDamageBonus;
                }
            }

            if (HasAwake(ArchetypeCatalog.UniversalFission.SpecialId))
            {
                multiplier *= 1f + UniversalFissionDamageBonus;
            }
            return multiplier;
        }

        /// <summary>射速倍率（先锋波初、幻影连击、大口径装药等）。</summary>
        public float GetFireRateMultiplier()
        {
            float multiplier = 1f;
            if (_archetypeId == ArchetypeCatalog.VanguardId)
            {
                if (IsWaveOpeningActive()) multiplier *= 1f + VanguardFireRateBonus;
                if (HasAwake(ArchetypeCatalog.VanguardFireRate.SpecialId)) multiplier *= 1f + VanguardFireRateBonus;
            }
            else if (_archetypeId == ArchetypeCatalog.RangerId)
            {
                if (_comboStacks > 0 && _comboTimer > 0f)
                {
                    multiplier *= 1f + ComboFireRatePerStack * _comboStacks;
                }
            }
            else if (_archetypeId == ArchetypeCatalog.DemolitionistId)
            {
                if (HasAwake(ArchetypeCatalog.DemoBore.SpecialId)) multiplier *= DemoBoreFireRateMultiplier;
            }
            return multiplier;
        }

        /// <summary>暴击率加成（绝对比例）。</summary>
        public float GetCritChanceAdd()
        {
            float add = 0f;
            if (_archetypeId == ArchetypeCatalog.RangerId)
            {
                add += RangerCritBonus;
                if (HasAwake(ArchetypeCatalog.RangerInstinct.SpecialId)
                    && _health != null
                    && !_health.IsDead
                    && _health.Health < _health.MaxHealth * RangerInstinctHealthThreshold)
                {
                    add += RangerInstinctCritBonus;
                }
            }
            else if (_archetypeId == ArchetypeCatalog.VanguardId)
            {
                if (HasAwake(ArchetypeCatalog.VanguardCrit.SpecialId)) add += VanguardCritBonus;
            }
            return add;
        }

        /// <summary>暴击伤害加成（0.4 = 暴击倍率 +40%）。</summary>
        public float GetCritDamageAdd()
        {
            return _archetypeId == ArchetypeCatalog.RangerId
                && HasAwake(ArchetypeCatalog.RangerCritDamage.SpecialId)
                ? RangerCritDamageBonus : 0f;
        }

        /// <summary>移动速度倍率（游侠被动/疾影/暴击击杀、先锋波初）。</summary>
        public float GetMoveSpeedMultiplier()
        {
            float multiplier = 1f;
            if (_archetypeId == ArchetypeCatalog.RangerId)
            {
                multiplier *= 1f + RangerMoveBonus;
                if (_critKillMoveTimer > 0f) multiplier *= 1f + CritKillMoveBonus;
                if (HasAwake(ArchetypeCatalog.RangerSpeed.SpecialId)) multiplier *= 1f + RangerSpeedBonus;
            }
            else if (_archetypeId == ArchetypeCatalog.VanguardId)
            {
                if (IsWaveOpeningActive()) multiplier *= 1f + ArchetypeCatalog.VanguardOpeningMoveSpeedBonus;
            }
            return multiplier;
        }

        /// <summary>受到伤害倍率（不屈防线期间 0.6）。</summary>
        public float GetDamageTakenMultiplier()
        {
            if (_archetypeId == ArchetypeCatalog.BulwarkId && _guardTimer > 0f) return GuardDamageTakenMultiplier;
            return 1f;
        }

        /// <summary>护盾每秒回复增量（能量循环）。</summary>
        public float GetIncomingShieldRegenAdd()
        {
            return _archetypeId == ArchetypeCatalog.BulwarkId && HasAwake(ArchetypeCatalog.BulwarkRegen.SpecialId)
                ? BulwarkRegenBonus : 0f;
        }

        /// <summary>换枪锁定时间（游侠双枪之心降至 0.05 秒）。</summary>
        public float GetSwitchLockDuration(float baseLock)
        {
            if (_archetypeId == ArchetypeCatalog.RangerId && HasAwake(ArchetypeCatalog.RangerDual.SpecialId))
            {
                return Mathf.Min(baseLock, EquipmentSwitchLockFast);
            }
            return baseLock;
        }

        /// <summary>玩家受到击退的倍率（重装壁垒被动 0.5）。</summary>
        public float GetKnockbackTakenMultiplier()
        {
            return _archetypeId == ArchetypeCatalog.BulwarkId ? BulwarkKnockbackTakenMultiplier : 1f;
        }

        /// <summary>主动装备冷却倍率（快速装填 0.85）。</summary>
        public float GetEquipmentCooldownMultiplier()
        {
            return _archetypeId == ArchetypeCatalog.DemolitionistId && HasAwake(ArchetypeCatalog.DemoCooldown.SpecialId)
                ? DemoCooldownMultiplier : 1f;
        }

        /// <summary>冲刺最大充能加成（灵巧闪避 +1）；PlayerController 暂无增加最大充能的接口。</summary>
        public int GetMaxDashChargeBonus()
        {
            return _archetypeId == ArchetypeCatalog.RangerId && HasAwake(ArchetypeCatalog.RangerDashCharge.SpecialId) ? 1 : 0;
        }

        /// <summary>能量屏障持续时间加成（厚重壁垒 +2 秒）。</summary>
        public float GetBarrierDurationBonus()
        {
            return _archetypeId == ArchetypeCatalog.BulwarkId && HasAwake(ArchetypeCatalog.BulwarkWall.SpecialId)
                ? BulwarkWallDurationBonus : 0f;
        }

        /// <summary>能量屏障是否具备反弹力场。</summary>
        public bool HasBarrierReflect()
        {
            return _archetypeId == ArchetypeCatalog.BulwarkId && HasAwake(ArchetypeCatalog.BulwarkReflect.SpecialId);
        }

        /// <summary>是否持有焦土政策。</summary>
        public bool HasScorch()
        {
            return _archetypeId == ArchetypeCatalog.DemolitionistId && HasAwake(ArchetypeCatalog.DemoScorch.SpecialId);
        }

        /// <summary>是否持有连锁反应。</summary>
        public bool HasChainExplosion()
        {
            return _archetypeId == ArchetypeCatalog.DemolitionistId && HasAwake(ArchetypeCatalog.DemoChain.SpecialId);
        }

        /// <summary>焦土每次伤害占武器有效伤害的比例。</summary>
        public float GetScorchDamageRatio()
        {
            return ScorchDamageRatio;
        }

        /// <summary>连锁反应触发概率。</summary>
        public float GetChainChance()
        {
            return ChainChance;
        }

        /// <summary>集束手雷额外分裂小弹数量（手雷扩容 +4）。</summary>
        public int GetGrenadeExtraBomblets()
        {
            return _archetypeId == ArchetypeCatalog.VanguardId && HasAwake(ArchetypeCatalog.VanguardGrenade.SpecialId)
                ? VanguardGrenadeExtraBomblets : 0;
        }

        /// <summary>主控在武器爆炸结算处主动通知爆炸中心（可选；不调用时由 AnyDamaged 自动推断）。</summary>
        public void NotifyWeaponExplosion(Vector3 center)
        {
            if (!_bound) return;
            TrySpawnScorch(center);
        }

        private void Update()
        {
            if (!_bound) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            UpdateWaveTracking();
            if (dt > 0f)
            {
                TickTimers(dt);
                TickStill(dt);
                TickTrail(dt);
                UpdateZones(dt);
            }
            ApplyNewAwakenings();

            if (_controller != null)
            {
                _controller.SetExternalSpeedMultiplier(this, GetMoveSpeedMultiplier());
            }
            if (_archetypeId == ArchetypeCatalog.DemolitionistId
                && _health != null
                && !Mathf.Approximately(_health.ExplosionDamageTakenMultiplier, DemoExplosionDamageTakenMultiplier))
            {
                _health.ExplosionDamageTakenMultiplier = DemoExplosionDamageTakenMultiplier;
            }
        }

        private void OnDestroy()
        {
            DetachRuntime();
        }

        private void Subscribe()
        {
            if (_controller != null) _controller.DashEnded += OnDashEnded;
            if (_weapon != null) _weapon.ShotFired += OnShotFired;
            if (_health != null)
            {
                _lastShield = _health.Shield;
                _health.ShieldChanged += OnShieldChanged;
            }
            EnemyHealth.AnyDied += OnEnemyDied;
            EnemyHealth.AnyDamaged += OnEnemyDamaged;
        }

        private void DetachRuntime()
        {
            if (_controller != null)
            {
                _controller.DashEnded -= OnDashEnded;
                _controller.ClearExternalSpeedMultiplier(this);
            }
            if (_weapon != null) _weapon.ShotFired -= OnShotFired;
            if (_health != null) _health.ShieldChanged -= OnShieldChanged;
            EnemyHealth.AnyDied -= OnEnemyDied;
            EnemyHealth.AnyDamaged -= OnEnemyDamaged;
            CleanupFrostZones();
            CleanupScorchZones();
            _bound = false;
        }

        private void ResetTransientState()
        {
            _waveStartTime = -999f;
            _lastWave = -1;
            _critKillMoveTimer = 0f;
            _comboTimer = 0f;
            _comboStacks = 0;
            _dashShotReady = false;
            _stillTimer = 0f;
            _hasSteadyPosition = false;
            _lastSteadyPosition = transform.position;
            _guardTimer = 0f;
            _guardCooldown = 0f;
            _lastShield = _health != null ? _health.Shield : 0f;
            _trailSpawnTimer = 0f;
            _lastTrailPosition = transform.position;
            _scorchCooldown = 0f;
            _blastShieldCooldown = 0f;
            _blastWindowStart = -999f;
            _chainDepth = 0;
            _blastHits.Clear();
        }

        private static void EnsureRunScope()
        {
            RunState run = RunState.Instance;
            if (ReferenceEquals(run, _scopedRunState)) return;
            _scopedRunState = run;
            AppliedStartingPassives.Clear();
            AppliedAwakeningOneShots.Clear();
            _veteranStacks = 0;
        }

        private int AwakeStacks(string specialId)
        {
            if (_game == null || string.IsNullOrEmpty(specialId)) return 0;
            return _game.GetSpecialCardStacks(specialId);
        }

        private bool HasAwake(string specialId)
        {
            return AwakeStacks(specialId) > 0;
        }

        private static bool TryApplyOnce(string specialId)
        {
            EnsureRunScope();
            return AppliedAwakeningOneShots.Add(specialId);
        }

        private void ApplyNewAwakenings()
        {
            if (!_bound) return;
            EnsureRunScope();

            if (_health != null)
            {
                if (HasAwake(ArchetypeCatalog.VanguardArmor.SpecialId)
                    && TryApplyOnce(ArchetypeCatalog.VanguardArmor.SpecialId))
                {
                    _health.AddArmor(VanguardArmorBonus);
                }
                if (HasAwake(ArchetypeCatalog.DemoHealth.SpecialId)
                    && TryApplyOnce(ArchetypeCatalog.DemoHealth.SpecialId))
                {
                    _health.AddMaxHealth(DemoHealthBonus, false);
                }
                if (HasAwake(ArchetypeCatalog.BulwarkWall.SpecialId)
                    && TryApplyOnce(ArchetypeCatalog.BulwarkWall.SpecialId))
                {
                    _health.AddShield(BulwarkWallShield);
                }
                if (HasAwake(ArchetypeCatalog.BulwarkShield.SpecialId)
                    && TryApplyOnce(ArchetypeCatalog.BulwarkShield.SpecialId))
                {
                    _health.AddShield(BulwarkShieldBonus);
                }
                if (HasAwake(ArchetypeCatalog.BulwarkArmor.SpecialId)
                    && TryApplyOnce(ArchetypeCatalog.BulwarkArmor.SpecialId))
                {
                    _health.AddArmor(BulwarkArmorBonus);
                }
                if (HasAwake(ArchetypeCatalog.BulwarkRegen.SpecialId)
                    && TryApplyOnce(ArchetypeCatalog.BulwarkRegen.SpecialId))
                {
                    _health.AddShieldRegenPerSecond(BulwarkRegenBonus);
                }
                if (HasAwake(ArchetypeCatalog.UniversalVitality.SpecialId)
                    && TryApplyOnce(ArchetypeCatalog.UniversalVitality.SpecialId))
                {
                    _health.AddMaxHealth(UniversalVitalityHealthBonus, false);
                }
                if (HasAwake(ArchetypeCatalog.UniversalBastion.SpecialId)
                    && TryApplyOnce(ArchetypeCatalog.UniversalBastion.SpecialId))
                {
                    _health.AddShield(UniversalBastionShieldBonus);
                }
            }

            if (_weapon != null)
            {
                if (HasAwake(ArchetypeCatalog.DemoRadius.SpecialId)
                    && TryApplyOnce(ArchetypeCatalog.DemoRadius.SpecialId))
                {
                    _weapon.AddGeneralModifier(new WeaponModifiers { SplashRadiusAdd = DemoRadiusAdd });
                }
                if (HasAwake(ArchetypeCatalog.DemoBore.SpecialId)
                    && TryApplyOnce(ArchetypeCatalog.DemoBore.SpecialId))
                {
                    _weapon.AddGeneralModifier(new WeaponModifiers { SplashRatioAdd = DemoBoreSplashRatioAdd });
                }
            }
        }

        private void UpdateWaveTracking()
        {
            if (_game == null) return;
            if (_game.CurrentPhase == GameDirector.Phase.Fighting)
            {
                if (_game.Wave != _lastWave)
                {
                    _lastWave = _game.Wave;
                    _waveStartTime = Time.time;
                }
            }
            else
            {
                _lastWave = _game.Wave;
            }
        }

        private bool IsWaveOpeningActive()
        {
            if (_game == null) return false;
            UpdateWaveTracking();
            if (_game.CurrentPhase != GameDirector.Phase.Fighting) return false;
            float window = HasAwake(ArchetypeCatalog.VanguardOpening.SpecialId)
                ? ArchetypeCatalog.VanguardOpeningExtendedWindow
                : ArchetypeCatalog.VanguardOpeningBaseWindow;
            return Time.time - _waveStartTime <= window;
        }

        private void TickTimers(float dt)
        {
            if (_critKillMoveTimer > 0f) _critKillMoveTimer = Mathf.Max(0f, _critKillMoveTimer - dt);
            if (_comboTimer > 0f)
            {
                _comboTimer = Mathf.Max(0f, _comboTimer - dt);
                if (_comboTimer <= 0f) _comboStacks = 0;
            }
            if (_guardTimer > 0f) _guardTimer = Mathf.Max(0f, _guardTimer - dt);
            if (_guardCooldown > 0f) _guardCooldown = Mathf.Max(0f, _guardCooldown - dt);
            if (_trailSpawnTimer > 0f) _trailSpawnTimer = Mathf.Max(0f, _trailSpawnTimer - dt);
            if (_scorchCooldown > 0f) _scorchCooldown = Mathf.Max(0f, _scorchCooldown - dt);
            if (_blastShieldCooldown > 0f) _blastShieldCooldown = Mathf.Max(0f, _blastShieldCooldown - dt);
        }

        private void TickStill(float dt)
        {
            if (_archetypeId != ArchetypeCatalog.RangerId || !HasAwake(ArchetypeCatalog.RangerSteady.SpecialId))
            {
                _stillTimer = 0f;
                _lastSteadyPosition = transform.position;
                _hasSteadyPosition = true;
                return;
            }

            if (!_hasSteadyPosition)
            {
                _lastSteadyPosition = transform.position;
                _hasSteadyPosition = true;
                return;
            }

            Vector3 delta = transform.position - _lastSteadyPosition;
            float speed = dt > 0f ? delta.magnitude / dt : 0f;
            if (speed > RangerStillSpeedThreshold) _stillTimer = 0f;
            else _stillTimer = Mathf.Min(_stillTimer + dt, RangerSteadyDuration);
            _lastSteadyPosition = transform.position;
        }

        private void TickTrail(float dt)
        {
            if (_archetypeId != ArchetypeCatalog.RangerId || !HasAwake(ArchetypeCatalog.RangerTrail.SpecialId))
            {
                _trailSpawnTimer = 0f;
                _lastTrailPosition = transform.position;
                return;
            }

            _trailSpawnTimer -= dt;
            if (_trailSpawnTimer > 0f) return;
            _trailSpawnTimer = TrailSpawnInterval;

            Vector3 position = transform.position;
            Vector3 delta = position - _lastTrailPosition;
            delta.y = 0f;
            if (delta.magnitude < TrailSpawnMinDistance) return;

            _lastTrailPosition = position;
            SpawnFrostZone(position);
        }

        private void OnShotFired()
        {
            _dashShotReady = false;
        }

        private void OnDashEnded(Vector3 position)
        {
            if (_health != null && _health.IsDead) return;

            if (_archetypeId == ArchetypeCatalog.VanguardId && HasAwake(ArchetypeCatalog.VanguardDashShot.SpecialId))
            {
                _dashShotReady = true;
            }

            if (_archetypeId == ArchetypeCatalog.BulwarkId && HasAwake(ArchetypeCatalog.BulwarkBash.SpecialId))
            {
                PerformShieldBash(position);
            }
        }

        private void OnShieldChanged(float current, float max)
        {
            float previous = _lastShield;
            _lastShield = current;
            if (previous > 0f
                && current <= 0f
                && _archetypeId == ArchetypeCatalog.BulwarkId
                && HasAwake(ArchetypeCatalog.BulwarkGuard.SpecialId)
                && _guardCooldown <= 0f)
            {
                _guardTimer = GuardDuration;
                _guardCooldown = GuardCooldown;
            }
        }

        private void OnEnemyDied(EnemyHealth enemy)
        {
            if (enemy == null) return;

            if (_archetypeId == ArchetypeCatalog.RangerId && enemy.LastHitCrit)
            {
                _critKillMoveTimer = CritKillMoveDuration;
                if (HasAwake(ArchetypeCatalog.RangerCombo.SpecialId))
                {
                    _comboStacks = Mathf.Min(ComboMaxStacks, _comboStacks + 1);
                    _comboTimer = ComboDuration;
                }
            }

            if (_archetypeId == ArchetypeCatalog.VanguardId
                && HasAwake(ArchetypeCatalog.VanguardVeteran.SpecialId)
                && enemy.GetComponent<EnemyAffix>() != null)
            {
                _veteranStacks++;
            }

            if (_archetypeId == ArchetypeCatalog.DemolitionistId && HasAwake(ArchetypeCatalog.DemoChain.SpecialId))
            {
                DamageSourceTag source = enemy.LastDamageSource;
                if ((source == DamageSourceTag.Splash || source == DamageSourceTag.Explosion)
                    && Random.value < ChainChance)
                {
                    float baseDamage = _weapon != null ? _weapon.EffectiveDamage : 20f;
                    TriggerChainExplosion(enemy.transform.position, baseDamage);
                }
            }
        }

        private void OnEnemyDamaged(EnemyHealth enemy, float amount)
        {
            if (enemy == null) return;
            DamageSourceTag source = enemy.LastDamageSource;
            if (source != DamageSourceTag.Splash && source != DamageSourceTag.Explosion) return;
            if (_archetypeId != ArchetypeCatalog.DemolitionistId) return;

            if (HasScorch()) TrySpawnScorch(enemy.transform.position);
            if (HasAwake(ArchetypeCatalog.DemoShield.SpecialId)) RegisterBlastHit(enemy);
        }

        private void RegisterBlastHit(EnemyHealth enemy)
        {
            float now = Time.time;
            if (now - _blastWindowStart > BlastWindowSeconds)
            {
                _blastWindowStart = now;
                _blastHits.Clear();
            }
            _blastHits.Add(enemy);

            if (_blastHits.Count >= BlastShieldHitThreshold && _blastShieldCooldown <= 0f)
            {
                _blastShieldCooldown = BlastShieldCooldown;
                _blastHits.Clear();
                if (_health != null) _health.RestoreShieldPoints(BlastShieldHeal, 0f);
            }
        }

        private void PerformShieldBash(Vector3 position)
        {
            var targets = new HashSet<IDamageable>();
            AreaDamage.Collect(position, BashRadius, AreaDamage.EnemyLayerMask, targets, horizontalOnly: true);
            foreach (IDamageable target in targets)
            {
                if (!(target is EnemyHealth enemy) || enemy == null || enemy.IsDead) continue;
                EnemyController controller = enemy.GetComponent<EnemyController>();
                if (controller == null) continue;

                Vector3 push = enemy.transform.position - position;
                push.y = 0f;
                if (push.sqrMagnitude < 0.0001f) push = transform.forward;
                controller.ApplyKnockbackDistance(push, BashKnockback);
            }
            if (_health != null) _health.AddOvershield(BashShield);
        }

        private void TrySpawnScorch(Vector3 center)
        {
            if (!HasScorch()) return;
            if (_scorchCooldown > 0f) return;
            _scorchCooldown = ScorchSpawnCooldown;
            SpawnScorchZone(center);
        }

        private void SpawnScorchZone(Vector3 center)
        {
            var go = new GameObject("ArchetypeScorchZone");
            go.transform.position = new Vector3(center.x, center.y + 0.06f, center.z);

            LineRenderer ring = CreateGroundRing(go.transform, ScorchRadius, new Color(1f, 0.42f, 0.12f, 1f));
            _scorchZones.Add(new ScorchZone
            {
                Root = go,
                Ring = ring,
                Center = center,
                Remaining = ScorchDuration,
                TickTimer = ScorchTickInterval,
            });
        }

        private void SpawnFrostZone(Vector3 center)
        {
            var go = new GameObject("ArchetypeFrostZone");
            go.transform.position = new Vector3(center.x, center.y + 0.05f, center.z);

            LineRenderer ring = CreateGroundRing(go.transform, TrailZoneRadius, new Color(0.55f, 0.86f, 1f, 1f));
            _frostZones.Add(new FrostZone
            {
                Root = go,
                Ring = ring,
                Center = center,
                Remaining = TrailZoneDuration,
                ScanTimer = 0f,
                Source = new object(),
            });
        }

        private static LineRenderer CreateGroundRing(Transform parent, float radius, Color color)
        {
            const int segments = 32;
            var go = new GameObject("Ring");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;

            LineRenderer ring = go.AddComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.alignment = LineAlignment.View;
            ring.textureMode = LineTextureMode.Stretch;
            ring.positionCount = segments;
            ring.widthMultiplier = 0.09f;
            ring.startColor = Color.white;
            ring.endColor = Color.white;
            ring.sharedMaterial = FxMaterials.Unlit(color);
            ring.shadowCastingMode = ShadowCastingMode.Off;
            ring.receiveShadows = false;

            for (int i = 0; i < segments; i++)
            {
                float angle = Mathf.PI * 2f * i / segments;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
            }
            return ring;
        }

        private void UpdateZones(float dt)
        {
            for (int i = _scorchZones.Count - 1; i >= 0; i--)
            {
                ScorchZone zone = _scorchZones[i];
                zone.Remaining -= dt;
                zone.TickTimer -= dt;
                if (zone.Remaining <= 0f)
                {
                    ReleaseScorchZone(zone);
                    _scorchZones.RemoveAt(i);
                    continue;
                }
                if (zone.TickTimer <= 0f)
                {
                    zone.TickTimer += ScorchTickInterval;
                    TickScorchZone(zone);
                }
                if (zone.Ring != null)
                {
                    zone.Ring.widthMultiplier = Mathf.Lerp(0.02f, 0.10f, Mathf.Clamp01(zone.Remaining / ScorchDuration));
                }
            }

            for (int i = _frostZones.Count - 1; i >= 0; i--)
            {
                FrostZone zone = _frostZones[i];
                zone.Remaining -= dt;
                if (zone.Remaining <= 0f)
                {
                    ReleaseFrostZone(zone);
                    _frostZones.RemoveAt(i);
                    continue;
                }
                zone.ScanTimer -= dt;
                if (zone.ScanTimer <= 0f)
                {
                    zone.ScanTimer = TrailScanInterval;
                    ScanFrostZone(zone);
                }
                if (zone.Ring != null)
                {
                    zone.Ring.widthMultiplier = Mathf.Lerp(0.02f, 0.09f, Mathf.Clamp01(zone.Remaining / TrailZoneDuration));
                }
            }
        }

        private void TickScorchZone(ScorchZone zone)
        {
            if (_weapon == null) return;
            float damage = _weapon.EffectiveDamage * ScorchDamageRatio;
            if (damage <= 0f) return;

            var targets = new HashSet<IDamageable>();
            AreaDamage.Collect(zone.Center, ScorchRadius, AreaDamage.EnemyLayerMask, targets, horizontalOnly: true);
            foreach (IDamageable target in targets)
            {
                if (!(target is EnemyHealth enemy) || enemy == null || enemy.IsDead) continue;
                enemy.TakeDamage(damage, enemy.transform.position, DamageSourceTag.Skill, false);
            }
        }

        private void ScanFrostZone(FrostZone zone)
        {
            _currentControllers.Clear();
            Vector3 scanCenter = zone.Center + Vector3.up * 0.1f;
            int count = Physics.OverlapSphereNonAlloc(scanCenter, TrailZoneRadius, _overlapBuffer,
                AreaDamage.EnemyLayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider hit = _overlapBuffer[i];
                if (hit == null) continue;
                EnemyController controller = hit.GetComponentInParent<EnemyController>();
                if (controller == null) continue;
                EnemyHealth enemy = controller.GetComponent<EnemyHealth>();
                if (enemy != null && enemy.IsDead) continue;
                if (!_currentControllers.Add(controller)) continue;

                if (zone.Affected.Contains(controller)) continue;
                controller.SetSpeedMultiplier(zone.Source, TrailSlowMultiplier);
                zone.Affected.Add(controller);
            }

            _removeControllers.Clear();
            foreach (EnemyController controller in zone.Affected)
            {
                if (controller == null || !_currentControllers.Contains(controller))
                {
                    _removeControllers.Add(controller);
                }
            }
            for (int i = 0; i < _removeControllers.Count; i++)
            {
                EnemyController controller = _removeControllers[i];
                if (controller != null) controller.ClearSpeedModifier(zone.Source);
                zone.Affected.Remove(controller);
            }
        }

        private void ReleaseFrostZone(FrostZone zone)
        {
            foreach (EnemyController controller in zone.Affected)
            {
                if (controller != null) controller.ClearSpeedModifier(zone.Source);
            }
            zone.Affected.Clear();
            if (zone.Root != null) Destroy(zone.Root);
        }

        private void ReleaseScorchZone(ScorchZone zone)
        {
            if (zone.Root != null) Destroy(zone.Root);
        }

        private void CleanupFrostZones()
        {
            for (int i = 0; i < _frostZones.Count; i++) ReleaseFrostZone(_frostZones[i]);
            _frostZones.Clear();
        }

        private void CleanupScorchZones()
        {
            for (int i = 0; i < _scorchZones.Count; i++) ReleaseScorchZone(_scorchZones[i]);
            _scorchZones.Clear();
        }

        private void TriggerChainExplosion(Vector3 center, float baseDamage)
        {
            if (_chainDepth >= ChainMaxDepth) return;
            _chainDepth++;
            try
            {
                float damage = baseDamage * ChainDamageRatio;
                if (damage > 0f)
                {
                    var targets = new HashSet<IDamageable>();
                    AreaDamage.Collect(center, ChainRadius, AreaDamage.EnemyLayerMask, targets, horizontalOnly: true);
                    foreach (IDamageable target in targets)
                    {
                        if (!(target is EnemyHealth enemy) || enemy == null || enemy.IsDead) continue;
                        enemy.TakeDamage(damage, enemy.transform.position, DamageSourceTag.Explosion, false);
                    }
                }

                SpawnChainVisual(center);
            }
            finally
            {
                _chainDepth--;
            }
        }

        private static void SpawnChainVisual(Vector3 center)
        {
            var go = new GameObject("ArchetypeChainExplosion");
            go.transform.position = new Vector3(center.x, center.y + 0.06f, center.z);
            CreateGroundRing(go.transform, ChainRadius, new Color(1f, 0.55f, 0.15f, 1f));
            Destroy(go, 0.25f);
            ImpactFlash.Spawn(center + Vector3.up * 0.6f, ChainRadius * 0.6f);
        }
    }
}
