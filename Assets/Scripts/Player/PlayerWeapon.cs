using System.Collections.Generic;
using RogueTPS.Audio;
using RogueTPS.Characters;
using RogueTPS.Combat;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Inputs;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Player
{
    /// <summary>
    /// 即时命中射击：准星固定在屏幕中心，瞄准点是屏幕中心那条射线打到的地方，子弹从枪口飞向瞄准点。
    /// 数值走 WeaponStatModel 的四层模型：基础值 × (1 + 通用) × (1 + 专有[当前类别]) × (1 + 等级) × 条件倍率。
    /// </summary>
    public sealed class PlayerWeapon : MonoBehaviour
    {
        private const string FallbackWeaponName = "PlayerWeaponFallback";
        private const string FallbackWeaponTitle = "初始武器";

        [SerializeField] private Camera aimCamera;
        [SerializeField] private CharacterVisual visual;
        [SerializeField] private Vector3 muzzleOffset = new Vector3(0.35f, 1.35f, 0.6f);
        [SerializeField] private float damage = 20f;
        [SerializeField] private float fireRate = 6f;
        [SerializeField] private float range = 90f;
        [SerializeField] private float spreadDegrees = 1.2f;
        [SerializeField] private float critChance = 0.1f;
        [SerializeField] private float critMultiplier = 2f;
        [SerializeField] private int multishot = 1;
        [SerializeField] private float lifeOnKill;
        [SerializeField] private float knockbackImpulse = 2.5f;
        [SerializeField] private LayerMask hitMask = ~0;
        /// <summary>右键精瞄（ADS）时散布乘率。</summary>
        [SerializeField, Range(0.3f, 0.6f)] private float aimSpreadMultiplier = 0.45f;
        /// <summary>头部弱点伤害倍率（含 Boss；仅远程弹丸直击敌人，不含近战/溅射/训练假人）。</summary>
        [SerializeField, Range(1.2f, 2.0f)] private float headshotDamageMultiplier = 1.5f;
        /// <summary>非飞行敌人弱点球心高度比例（相对胶囊高度，叠加在 cc.center.y 上）。</summary>
        [SerializeField, Range(0.84f, 0.93f)] private float headCenterHeightRatio = 0.89f;
        /// <summary>非飞行敌人弱点球半径比例（局部半径下限 0.15m）。</summary>
        [SerializeField, Range(0.09f, 0.14f)] private float headRadiusRatio = 0.11f;
        /// <summary>飞行敌人（砂眼等）弱点球半径相对胶囊半径的比例（球心与胶囊中心重合）。</summary>
        [SerializeField, Range(0.3f, 0.8f)] private float flyingWeakpointRadiusRatio = 0.55f;

        private PlayerHealth _health;
        private WeaponStatModel _stats;
        private ConditionalBuffs _conditional;
        private float _cooldown;
        private Vector3 _aimPoint;

        // —— 本次开火暂存（Fire 开始时清空）——
        private readonly Dictionary<IDamageable, DirectAccumulator> _direct = new Dictionary<IDamageable, DirectAccumulator>();
        private readonly Dictionary<EnemyHealth, float> _perTargetCache = new Dictionary<EnemyHealth, float>();
        private readonly HashSet<IDamageable> _pelletHits = new HashSet<IDamageable>();
        private readonly List<Vector3> _splashCenters = new List<Vector3>();
        private readonly List<float> _splashAmounts = new List<float>();
        private readonly Dictionary<IDamageable, float> _splash = new Dictionary<IDamageable, float>();
        private readonly List<Vector3> _starRainCenters = new List<Vector3>();
        private readonly List<float> _starRainAmounts = new List<float>();
        private readonly Dictionary<IDamageable, float> _starRain = new Dictionary<IDamageable, float>();
        private readonly RaycastHit[] _hits = new RaycastHit[64];
        private readonly Collider[] _overlaps = new Collider[64];
        private readonly List<(IDamageable Target, float Distance, Vector3 Dir)> _meleeCandidates = new List<(IDamageable, float, Vector3)>();
        private static readonly IComparer<RaycastHit> DistanceComparer = new RaycastHitDistanceComparer();
        private static readonly Color ArcBounceColor = new Color(0.3f, 0.75f, 1f, 1f);

        private WeaponDefinition _fireWeapon;
        private float _fireRange;
        private float _fireSpread;
        private float _fireCritChance;
        private float _fireCritMultiplier;
        private float _fireDamage;
        private float _fireKnockback;
        private bool _fireHasSplash;
        private float _fireSplashRadius;
        private float _fireSplashRatio;
        private int _fireMaxHitTargets = 1;
        private float _firePierceRetention = WeaponStatModel.BasePierceDamageRetention;
        private float _fireMeleeArcDegrees;
        private bool _fireFirstPelletForcedCrit;
        private PlayerController _playerController;
        private float _fireHoldTime;
        private float _lastFireHoldTime = -10f;
        private float _lastShotTime = -1000f;
        private bool _meleeRecoverUsedThisSwing;
        private const float GlassCodexIdleWindow = 5f;
        private const float OverloadCoreThreshold = 1.5f;
        private const float OverloadCoreStopWindow = 1f;
        private const float OverloadCoreBonusPerSecond = 0.15f;
        private const float OverloadCoreMaxBonus = 0.75f;
        private const float BladeMasterSwordQiRange = 12f;
        private const float BladeMasterSwordQiRatio = 0.7f;
        private const float BladeMasterSwordQiRadius = 0.7f;
        private const float StarRainRadius = 1.2f;
        private const float StarRainRatio = 0.25f;

        // —— C3 弹匣与换弹常量 ——
        private const float MagExtendPerStack = 0.25f;
        private const float MagReloadSpeedFactorPerStack = 0.8f;
        private const float MagReloadSpeedMinFactor = 0.2f;
        private const float TacticalReloadDuration = 2.5f;
        private const float TacticalReloadFireRatePerStack = 0.25f;
        private const float LastRoundDamageMultiplier = 2.5f;
        private const float LastRoundExplosionRadius = 3f;
        private const float LastRoundExplosionRatio = 0.5f;
        private const float ReloadStormRadius = 6f;
        private const float ReloadStormDamageRatio = 1.5f;
        private const float ReloadStormCooldown = 0.8f;

        // —— C4 武器超频常量 ——
        private const int BurstShotCount = 3;
        private const float BurstShotInterval = 0.06f;
        private const float BurstRoundCooldownFactor = 0.85f;
        private const float BurstDamageMultiplier = 1.2f;
        private const float SlugDamageRatio = 0.75f;
        private const float SlugRange = 110f;
        private const float SlugSpread = 0.2f;
        private const int SlugExtraPierce = 3;
        private const float DragonSpreadMultiplier = 1.25f;
        private const float DragonBurnDuration = 3f;
        private const float DragonBurnRatio = 0.3f;
        private const float DragonZoneDuration = 2.5f;
        private const float DragonZoneRadius = 1.8f;
        private const float DragonZoneRatio = 0.4f;
        private const float ArcBounceRadius = 7f;
        private const float ArcBounceRatio = 0.65f;
        private const float WhirlwindArcDegrees = 360f;
        private const float WhirlwindDamageMultiplier = 1.15f;
        private const float WhirlwindRangeMultiplier = 0.9f;
        private const float RailFireRateMultiplier = 0.8f;

        // —— C3 弹药 / 换弹 / 开火锁 / 超频运行时状态 ——
        private int _reloadStartAmmo;
        private int _reloadStartMagSize;
        private bool _isReloading;
        private float _reloadRemaining;
        private float _fireLockRemaining;
        private float _tacticalReloadTimer;
        private float _reloadStormReadyTime;
        private int _burstRemaining;
        private float _burstTimer;
        private readonly HashSet<string> _activeOverclocks = new HashSet<string>();
        private readonly HashSet<EnemyHealth> _arcBounceTargets = new HashSet<EnemyHealth>();

        // 本次开火快照（超频 / 最后一发等行为在 Fire 开头写入）。
        private bool _fireLastRound;
        private bool _fireDragon;
        private bool _fireIgnoreFalloff;
        private bool _hasLastRoundExplosionPoint;
        private Vector3 _lastRoundExplosionPoint;

        // 确定性测试覆盖（默认全 null，生产路径与原先逐值等价；FireOnceForTest 用 try/finally 清空）。
        private Vector3? _testAimPoint;
        private float? _testSpreadOverride;
        private float? _testCritChanceOverride;
        private bool _testFiring;

        /// <summary>当前瞄准点（屏幕中心射线打到的地方）。角色朝向也用它。</summary>
        public Vector3 AimPoint => _aimPoint;

        /// <summary>当前武器的类别（专有增益按它分槽）。</summary>
        public WeaponType CurrentWeaponType => Stats.CurrentType;

        // —— 基础值只读视图：前 5 项读当前武器的基础数值表，后 3 项是玩家固有基线。
        //    改数值只能走 ApplyBase（换武器）、AddGeneralModifier / AddExclusiveModifier（增益）。——
        public float Damage => BaseDamage;
        public float FireRate => BaseFireRate;
        public float CritChance => critChance;
        public int Multishot => multishot;
        public float LifeOnKill => lifeOnKill;
        public float Range => BaseRange;
        public float SpreadDegrees => BaseSpread;
        public float KnockbackImpulse => BaseKnockback;

        /// <summary>兼容旧代码的只读视图：条件型增益对伤害的倍率（1 = 无加成）。实际值来自 ConditionalBuffs。</summary>
        public float DamageBonusMultiplier => ConditionalDamageMultiplier;

        /// <summary>兼容旧代码的只读视图：条件型增益对射速的倍率（1 = 无加成）。实际值来自 ConditionalBuffs。</summary>
        public float FireRateBonusMultiplier => ConditionalFireRateMultiplier;

        /// <summary>实际打出去的单发伤害 = 模型伤害 × 条件倍率 × 核心异能/进化倍率 × 外部倍率。</summary>
        public float EffectiveDamage => Stats.Damage
            * ConditionalDamageMultiplier
            * CoreRelicLoneWolfMultiplier
            * ConditionalSteadyAimMultiplier
            * ExternalDamageMultiplierValue;

        /// <summary>实际射击间隔用的射速 = 模型射速 × 条件倍率 × 核心异能倍率 × 战术换弹 × 超频 × 外部倍率。</summary>
        public float EffectiveFireRate => Mathf.Max(0.1f,
            Stats.FireRate * ConditionalFireRateMultiplier * OverloadCoreFireRateMultiplier
            * TacticalReloadFireRateMultiplier * OverclockFireRateMultiplier * ExternalFireRateMultiplierValue);

        /// <summary>实际暴击率 = 模型暴击率 + 猎杀本能层数 + 灵动扳机按发加成 + 外部加成。</summary>
        public float EffectiveCritChance => Mathf.Clamp01(
            Stats.CritChance + ConditionalHuntCritBonus + ConditionalDashCritBonus + ExternalCritChanceAddValue);

        /// <summary>实际暴击倍率（基础 2 倍 × 暴击伤害加成 + 外部暴击伤害加成）。</summary>
        public float EffectiveCritMultiplier => Stats.CritDamageMultiplier + ExternalCritDamageAddValue;

        /// <summary>实际每次开火的多重射击层数口径（固有 1 + 层数）。</summary>
        public int EffectiveMultishot => Stats.Multishot;

        /// <summary>
        /// 实际每次开火的弹丸数 = 基础弹丸 + 层数 × 每层弹丸数（含弹幕风暴加成），
        /// 按 PelletCap 封顶（0 = 不设上限），最小 1。
        /// </summary>
        public int EffectivePelletCount
        {
            get
            {
                WeaponDefinition b = Stats.Base;
                if (b == null) return 1;
                int count = b.PelletCount + Stats.BonusPelletCount + Stats.MultishotStacks * Stats.PelletPerMultishot;
                if (b.PelletCap > 0) count = Mathf.Min(count, b.PelletCap);
                return Mathf.Max(1, count);
            }
        }

        /// <summary>实际击杀回血。</summary>
        public float EffectiveLifeOnKill => Stats.LifeOnKill;

        /// <summary>实际射程（含外部射程倍率）。</summary>
        public float EffectiveRange => Stats.Range * ExternalRangeMultiplierValue;

        /// <summary>实际散布（度）：ADS 期间乘 aimSpreadMultiplier、外部倍率；屏息定点/疾风步窗口为 0。</summary>
        public float EffectiveSpreadDegrees
        {
            get
            {
                if (_conditional != null && (_conditional.SteadyAimZeroSpread || _conditional.CoreRelicZeroSpread)) return 0f;
                return Stats.SpreadDegrees * (IsAimActive ? aimSpreadMultiplier : 1f) * ExternalSpreadMultiplierValue;
            }
        }

        /// <summary>
        /// 当前是否处于右键精瞄（ADS）：纯实时无跨帧缓存表达式，同帧改输入/时间缩放/死活/武器类别立即反映。
        /// 不强绑 aimCamera 非空，保证任何读取时机结果一致。
        /// </summary>
        public bool IsAimActive => GameInput.GameplayEnabled && Time.timeScale > 0f
            && (_health == null || !_health.IsDead)
            && CurrentWeaponType != WeaponType.Melee
            && GameInput.ReadAimHeld();

        /// <summary>当前非冲刺水平移速倍率（ADS 时取 PlayerController.AimMoveSpeedMultiplier，否则 1）。</summary>
        public float CurrentMoveSpeedMultiplier => IsAimActive
            ? (_playerController != null ? _playerController.AimMoveSpeedMultiplier : 0.75f)
            : 1f;

        /// <summary>头部弱点伤害倍率（默认 1.5）。</summary>
        public float HeadshotDamageMultiplier => headshotDamageMultiplier;

        /// <summary>ADS 散布乘率（默认 0.45）。</summary>
        public float AimSpreadMultiplier => aimSpreadMultiplier;

        /// <summary>当前枪口世界坐标（与 Fire 内部 muzzle 计算完全一致）。</summary>
        public Vector3 MuzzlePosition => transform.TransformPoint(muzzleOffset);

        public float HeadCenterHeightRatio => headCenterHeightRatio;
        public float HeadRadiusRatio => headRadiusRatio;
        public float FlyingWeakpointRadiusRatio => flyingWeakpointRadiusRatio;

        /// <summary>实际命中击退冲量（含外部击退倍率）。</summary>
        public float EffectiveKnockbackImpulse => Stats.KnockbackImpulse * ExternalKnockbackMultiplierValue;

        /// <summary>C3：当前弹匣内剩余弹药（无弹匣 / 无限弹药恒为 0）。</summary>
        public int CurrentAmmoInMag { get; private set; }

        /// <summary>C3：当前武器基础弹匣容量（不含扩容弹仓；无弹匣为 0）。</summary>
        public int CurrentMagazineSize => Stats.Base != null ? Mathf.Max(0, Stats.Base.MagazineSize) : 0;

        /// <summary>C3：含扩容弹仓（MagExtend）加成后的当前弹匣上限；无弹匣为 0。</summary>
        public int EffectiveMagazineSize
        {
            get
            {
                int baseSize = CurrentMagazineSize;
                if (baseSize <= 0) return 0;
                int stacks = Mathf.Max(0, OwnedStacks(UpgradeEffect.MagExtend));
                return Mathf.Max(1, Mathf.CeilToInt(baseSize * (1f + MagExtendPerStack * stacks)));
            }
        }

        /// <summary>C3：是否正在换弹。</summary>
        public bool IsReloading => _isReloading;

        /// <summary>C3：当前换弹剩余秒数（未换弹时为 0）。</summary>
        public float ReloadRemaining => _isReloading ? Mathf.Max(0f, _reloadRemaining) : 0f;

        /// <summary>C3：含快速弹匣（MagReloadSpeed）加成后的有效换弹时长（秒）。</summary>
        public float ReloadDuration
        {
            get
            {
                WeaponDefinition weapon = Stats.Base;
                if (weapon == null || weapon.ReloadTime <= 0f || CurrentMagazineSize <= 0) return 0f;
                int stacks = Mathf.Max(0, OwnedStacks(UpgradeEffect.MagReloadSpeed));
                float factor = Mathf.Max(MagReloadSpeedMinFactor,
                    Mathf.Pow(MagReloadSpeedFactorPerStack, stacks));
                return weapon.ReloadTime * factor;
            }
        }

        /// <summary>B2：是否处于切枪开火锁定中。</summary>
        public bool IsFireLocked => _fireLockRemaining > 0f;

        /// <summary>B2：开火锁定剩余秒数。</summary>
        public float FireLockRemaining => Mathf.Max(0f, _fireLockRemaining);

        /// <summary>开始换弹时触发。</summary>
        public event System.Action ReloadStarted;

        /// <summary>换弹完成并补满弹匣后触发。</summary>
        public event System.Action ReloadFinished;

        /// <summary>实际一次开火最多命中目标数（近战命中上限 / 远程穿透数 +1）。</summary>
        public int EffectiveMaxHitTargets => Stats.MaxHitTargets;

        /// <summary>实际近战挥击弧（度）；非近战为 0。</summary>
        public float EffectiveMeleeArcDegrees => Stats.MeleeArcDegrees;

        /// <summary>实际穿透伤害保留率（基础 0.75，贯穿弹 0.85）。</summary>
        public float EffectivePierceDamageRetention => Stats.PierceDamageRetention;

        /// <summary>实际溅射伤害比例（0~1）。</summary>
        public float EffectiveSplashRatio => Stats.SplashRatio;

        /// <summary>实际溅射半径（米）。</summary>
        public float EffectiveSplashRadius => Stats.SplashRadius;

        /// <summary>实际每次开火额外弹丸数（双管齐发等绝对加成，不含多重射击层数）。</summary>
        public int EffectiveBonusPelletCount => Stats.BonusPelletCount;

        /// <summary>玩家武器打死敌人时触发（其它来源的击杀不触发）。</summary>
        public event System.Action EnemyKilled;

        /// <summary>每次扣扳机触发一次（多弹丸时也只触发一次）。冲刺 2 的机制卡可以订阅它。</summary>
        public event System.Action ShotFired;

        /// <summary>每次开火、每个被直接命中的 IDamageable 触发一次：参数是目标、本次开火对该目标的直击合计伤害、是否有过暴击。溅射目标、打墙、打血包不触发。</summary>
        public event System.Action<IDamageable, float, bool> ShotHit;

        /// <summary>换枪完成时触发（开局初始化不触发）。冲刺 1 的瞬态状态（压制层数、待暴击标记、狂热计时）订阅它清零。</summary>
        public event System.Action WeaponSwapped;

        /// <summary>
        /// 按目标给伤害倍率的钩子（冲刺 2 的「持续压制」用）：返回 1 = 不改。
        /// 为 null 或目标不是敌人时按 1 处理。
        /// </summary>
        public System.Func<EnemyHealth, float> PerTargetDamageMultiplier;

        /// <summary>C4 外部倍率钩子：伤害倍率（默认 1），最后乘到 EffectiveDamage。</summary>
        public System.Func<float> ExternalDamageMultiplier = () => 1f;

        /// <summary>C4 外部倍率钩子：射速倍率（默认 1），最后乘到 EffectiveFireRate。</summary>
        public System.Func<float> ExternalFireRateMultiplier = () => 1f;

        /// <summary>C4 外部倍率钩子：暴击率加成（默认 0），加到 EffectiveCritChance 后 Clamp01。</summary>
        public System.Func<float> ExternalCritChanceAdd = () => 0f;

        /// <summary>F3/F4 外部钩子：暴击伤害倍率加成（默认 0，0.5 = 暴击倍率 +50%）。</summary>
        public System.Func<float> ExternalCritDamageAdd = () => 0f;

        /// <summary>F3「鲜血渴望」：普通击杀回血（以战养战 / 收刀回气）失效。</summary>
        public bool SuppressKillHeal { get; set; }

        /// <summary>F3「鲜血渴望」：造成伤害吸血（嗜血）失效。</summary>
        public bool SuppressLifeSteal { get; set; }

        /// <summary>C4 外部倍率钩子：散布倍率（默认 1），乘到 EffectiveSpreadDegrees。</summary>
        public System.Func<float> ExternalSpreadMultiplier = () => 1f;

        /// <summary>C4 外部倍率钩子：射程倍率（默认 1），乘到 EffectiveRange。</summary>
        public System.Func<float> ExternalRangeMultiplier = () => 1f;

        /// <summary>C4 外部倍率钩子：击退倍率（默认 1），乘到 EffectiveKnockbackImpulse。</summary>
        public System.Func<float> ExternalKnockbackMultiplier = () => 1f;

        /// <summary>
        /// 换武器：整体替换基础数值表并切换到它所属类别的专有槽。
        /// 默认切到新枪满弹匣；传入 ammoInMag &gt;= 0 按该值恢复弹药，reloadRemaining &gt; 0 恢复换弹进度。
        /// 换枪立即取消旧枪换弹；开火锁由调用方通过 LockFire 处理。notifySwap 为 false 时不触发 WeaponSwapped。
        /// </summary>
        public void ApplyBase(WeaponDefinition weapon, bool notifySwap = true, int ammoInMag = -1, float reloadRemaining = 0f)
        {
            CancelReload();
            _tacticalReloadTimer = 0f;
            _burstRemaining = 0;
            _burstTimer = 0f;
            Stats.ApplyBase(weapon);

            int mag = EffectiveMagazineSize;
            if (mag <= 0)
            {
                CurrentAmmoInMag = 0;
            }
            else if (ammoInMag >= 0)
            {
                CurrentAmmoInMag = Mathf.Clamp(ammoInMag, 0, mag);
            }
            else
            {
                CurrentAmmoInMag = mag;
            }

            if (mag > 0 && reloadRemaining > 0f)
            {
                float duration = ReloadDuration;
                if (duration > 0f)
                {
                    _isReloading = true;
                    _reloadRemaining = Mathf.Min(reloadRemaining, duration);
                    _reloadStartAmmo = CurrentAmmoInMag;
                    _reloadStartMagSize = mag;
                }
            }

            if (notifySwap) WeaponSwapped?.Invoke();
        }

        /// <summary>立即取消当前换弹（不触发 ReloadFinished）。</summary>
        public void CancelReload()
        {
            _isReloading = false;
            _reloadRemaining = 0f;
            _reloadStartAmmo = 0;
            _reloadStartMagSize = 0;
        }

        /// <summary>立即把当前弹匣补满（并取消进行中的换弹）。</summary>
        public void RefillMagazine()
        {
            int mag = EffectiveMagazineSize;
            if (mag <= 0)
            {
                CurrentAmmoInMag = 0;
                return;
            }
            if (_isReloading) CancelReload();
            CurrentAmmoInMag = mag;
        }

        /// <summary>锁定开火指定秒数（B2 切枪 0.2s 用）；小于等于 0 立即解除。</summary>
        public void LockFire(float seconds)
        {
            _fireLockRemaining = Mathf.Max(0f, seconds);
        }

        /// <summary>导出当前弹匣剩余弹药（跨图保存用）。</summary>
        public int ExportAmmoInMag()
        {
            return CurrentAmmoInMag;
        }

        /// <summary>导出当前换弹剩余秒数（未换弹为 0）。</summary>
        public float ExportReloadRemaining()
        {
            return _isReloading ? Mathf.Max(0f, _reloadRemaining) : 0f;
        }

        /// <summary>推入当前武器可用的超频 ID 列表（整表替换）；传入 null 或空列表清空。</summary>
        public void SetActiveOverclocks(IReadOnlyList<string> ids)
        {
            _activeOverclocks.Clear();
            if (ids != null)
            {
                for (int i = 0; i < ids.Count; i++)
                {
                    string id = ids[i];
                    if (!string.IsNullOrEmpty(id)) _activeOverclocks.Add(id);
                }
            }
            _burstRemaining = 0;
            _burstTimer = 0f;
        }

        /// <summary>当前武器是否启用了指定超频。</summary>
        public bool HasOverclock(string id)
        {
            return !string.IsNullOrEmpty(id) && _activeOverclocks.Contains(id);
        }

        /// <summary>当前启用的超频数量。</summary>
        public int ActiveOverclockCount => _activeOverclocks.Count;

        public void AddGeneralModifier(WeaponModifiers modifier)
        {
            Stats.AddGeneral(modifier);
        }

        public void AddExclusiveModifier(WeaponType type, WeaponModifiers modifier)
        {
            Stats.AddExclusive(type, modifier);
        }

        /// <summary>设定当前武器的等级修正层（改装等级，换枪时由 GameDirector 换成新枪的等级修正）。</summary>
        public void SetLevelModifier(WeaponModifiers modifier)
        {
            Stats.SetLevelModifier(modifier);
        }

        public bool HasExclusiveModifier(WeaponType type)
        {
            return Stats.HasExclusive(type);
        }

        /// <summary>
        /// 导出当前武器的修正快照（换图用）：通用层一份副本，专有层按类别各一份副本。
        /// </summary>
        public void ExportModifiers(out WeaponModifiers general, out Dictionary<WeaponType, WeaponModifiers> exclusive)
        {
            general = new WeaponModifiers();
            general.Add(Stats.General);

            exclusive = new Dictionary<WeaponType, WeaponModifiers>();
            foreach (var pair in Stats.Exclusive)
            {
                var copy = new WeaponModifiers();
                copy.Add(pair.Value);
                exclusive[pair.Key] = copy;
            }
        }

        /// <summary>导入修正快照（换图用）：整体替换通用层和专有层。</summary>
        public void ImportModifiers(WeaponModifiers general, Dictionary<WeaponType, WeaponModifiers> exclusive)
        {
            Stats.ImportSnapshot(general, exclusive);
        }

        /// <summary>绑定条件型增益的运行时；条件倍率由 PlayerWeapon 在读取时拉取。</summary>
        public void BindConditional(ConditionalBuffs source)
        {
            _conditional = source;
        }

        private void Awake()
        {
            _health = GetComponent<PlayerHealth>();
            _playerController = GetComponent<PlayerController>();
            if (visual == null) visual = GetComponent<CharacterVisual>();

            if (aimSpreadMultiplier <= 0f) aimSpreadMultiplier = 0.45f;
            if (headshotDamageMultiplier <= 0f) headshotDamageMultiplier = 1.5f;
            if (headCenterHeightRatio <= 0f) headCenterHeightRatio = 0.89f;
            if (headRadiusRatio <= 0f) headRadiusRatio = 0.11f;
            if (flyingWeakpointRadiusRatio <= 0f) flyingWeakpointRadiusRatio = 0.55f;

            BuildStats();

            // 子弹和准星射线都不能打到玩家自己。
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0 && hitMask.value == -1) hitMask = hitMask.value & ~(1 << playerLayer);
        }

        public void SetAimCamera(Camera value)
        {
            aimCamera = value;
        }

        /// <summary>
        /// 确定性测试射击通道：完全复用生产 Fire() 全链路，临时覆盖瞄准点、散布与暴击率，
        /// 并在 finally 中清空覆盖字段保证不泄漏到后续开火；不扣射击冷却、不绕过物理遮挡。
        /// </summary>
        public void FireOnceForTest(Vector3 aimWorldPoint, float spreadDegrees, float critChance)
        {
            if (_health != null && _health.IsDead) return;

            _testAimPoint = aimWorldPoint;
            _testSpreadOverride = spreadDegrees;
            _testCritChanceOverride = critChance;
            _testFiring = true;
            try
            {
                Fire();
            }
            finally
            {
                _testAimPoint = null;
                _testSpreadOverride = null;
                _testCritChanceOverride = null;
                _testFiring = false;
            }
        }

        private void Update()
        {
            _aimPoint = aimCamera != null
                ? GetAimPoint()
                : transform.position + transform.forward * EffectiveRange;

            if (_health != null && _health.IsDead) return;
            UpdateWeaponTimers();
            UpdateFireHoldTracking();

            bool gameplay = GameInput.GameplayEnabled;
            if (gameplay && GameInput.ReadReloadPressed())
            {
                TryStartReload();
            }

            _cooldown -= Time.deltaTime;

            bool insideScreen = IsMouseInsideScreen();
            bool hasMagazine = EffectiveMagazineSize > 0;

            // 打空后自动换弹：不等射击冷却，下一帧就进入换弹（松开鼠标也继续换弹）。
            if (gameplay && !_isReloading && !IsFireLocked && hasMagazine && CurrentAmmoInMag <= 0)
            {
                TryStartReload();
            }

            if (HasOverclock(OverclockCatalog.AkBurstId))
            {
                UpdateBurstFire(gameplay, insideScreen);
                return;
            }

            if (_cooldown > 0f || aimCamera == null) return;
            if (!gameplay || !GameInput.ReadFireHeld()) return;

            // 鼠标在游戏画面之外（比如点到编辑器面板上）时不开火。
            if (!insideScreen) return;
            if (_isReloading || IsFireLocked) return;
            if (hasMagazine && CurrentAmmoInMag <= 0)
            {
                TryStartReload();
                return;
            }

            _cooldown = 1f / EffectiveFireRate;
            Fire();
        }

        private void UpdateWeaponTimers()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_fireLockRemaining > 0f)
            {
                _fireLockRemaining -= dt;
                if (_fireLockRemaining < 0f) _fireLockRemaining = 0f;
            }
            if (_tacticalReloadTimer > 0f)
            {
                _tacticalReloadTimer -= dt;
                if (_tacticalReloadTimer < 0f) _tacticalReloadTimer = 0f;
            }
            if (_isReloading)
            {
                _reloadRemaining -= dt;
                if (_reloadRemaining <= 0f)
                {
                    _reloadRemaining = 0f;
                    CompleteReload();
                }
            }
        }

        private static bool IsMouseInsideScreen()
        {
            Vector2 mouse = GameInput.ReadMousePosition();
            return mouse.x >= 0f && mouse.y >= 0f && mouse.x <= Screen.width && mouse.y <= Screen.height;
        }

        private void UpdateBurstFire(bool gameplay, bool insideScreen)
        {
            if (_burstRemaining > 0)
            {
                if (!gameplay) return;
                _burstTimer -= Time.deltaTime;
                if (_burstTimer > 0f) return;
                if (_isReloading || IsFireLocked || (_health != null && _health.IsDead))
                {
                    _burstRemaining = 0;
                    _burstTimer = 0f;
                    return;
                }
                if (CurrentAmmoInMag <= 0)
                {
                    _burstRemaining = 0;
                    _burstTimer = 0f;
                    if (EffectiveMagazineSize > 0) TryStartReload();
                    return;
                }
                FireBurstShot();
                return;
            }

            if (_cooldown > 0f || aimCamera == null) return;
            if (!gameplay || !GameInput.ReadFireHeld()) return;
            if (!insideScreen) return;
            if (_isReloading || IsFireLocked) return;
            if (EffectiveMagazineSize > 0 && CurrentAmmoInMag <= 0)
            {
                TryStartReload();
                return;
            }

            _burstRemaining = BurstShotCount;
            _burstTimer = 0f;
            FireBurstShot();
        }

        private void FireBurstShot()
        {
            Fire();
            _burstRemaining--;
            if (_burstRemaining > 0)
            {
                _burstTimer += BurstShotInterval;
            }
            else
            {
                _burstTimer = 0f;
                _cooldown = 1f / Mathf.Max(0.1f, EffectiveFireRate * BurstRoundCooldownFactor);
            }
        }

        private void TryStartReload()
        {
            if (_health != null && _health.IsDead) return;
            if (_isReloading) return;
            int mag = EffectiveMagazineSize;
            if (mag <= 0 || CurrentAmmoInMag >= mag) return;
            float duration = ReloadDuration;
            if (duration <= 0f) return;

            _burstRemaining = 0;
            _burstTimer = 0f;
            _isReloading = true;
            _reloadRemaining = duration;
            _reloadStartAmmo = CurrentAmmoInMag;
            _reloadStartMagSize = mag;
            ReloadStarted?.Invoke();
        }

        private void CompleteReload()
        {
            if (!_isReloading) return;
            _isReloading = false;
            _reloadRemaining = 0f;
            CurrentAmmoInMag = EffectiveMagazineSize;

            if (OwnedStacks(UpgradeEffect.TacticalReload) > 0) _tacticalReloadTimer = TacticalReloadDuration;

            if (OwnedStacks(UpgradeEffect.ReloadStorm) > 0 && _reloadStartMagSize > 0
                && _reloadStartAmmo <= _reloadStartMagSize * 0.5f && Time.time >= _reloadStormReadyTime)
            {
                _reloadStormReadyTime = Time.time + ReloadStormCooldown;
                TriggerReloadStorm();
            }

            _reloadStartAmmo = 0;
            _reloadStartMagSize = 0;
            ReloadFinished?.Invoke();
        }

        private void TriggerReloadStorm()
        {
            float damage = EffectiveDamage * ReloadStormDamageRatio;
            if (damage <= 0f) return;

            int count = Physics.OverlapSphereNonAlloc(transform.position, ReloadStormRadius, _overlaps,
                AreaDamage.EnemyLayerMask, QueryTriggerInteraction.Ignore);
            var targets = new HashSet<IDamageable>();
            for (int i = 0; i < count; i++)
            {
                Collider col = _overlaps[i];
                if (col == null) continue;
                IDamageable target = col.GetComponentInParent<IDamageable>();
                if (target == null || target.IsDead) continue;
                if (!targets.Add(target)) continue;

                Vector3 point = target is Component component ? component.transform.position : transform.position;
                DealDamage(target, damage, point, DamageSourceTag.Skill, false);
                if (target is EnemyHealth enemy)
                {
                    DamageText.Spawn(point + Vector3.up * 0.35f, damage, false);
                    if (enemy.IsDead) HandleKill(enemy);
                }
            }
            ImpactFlash.Spawn(transform.position + Vector3.up * 0.8f, 2.2f);
        }

        private void Fire()
        {
            if (!_testFiring && (_isReloading || IsFireLocked)) return;

            // 本次开火的数值快照：读一次，整次开火共用。
            _fireWeapon = Stats.Base;
            _fireRange = EffectiveRange;
            _fireSpread = _testSpreadOverride ?? EffectiveSpreadDegrees;
            _fireCritChance = _testCritChanceOverride ?? EffectiveCritChance;
            _fireCritMultiplier = EffectiveCritMultiplier;
            _fireDamage = EffectiveDamage;
            if (GameDirector.Instance != null && GameDirector.Instance.HasCoreRelic(CoreRelicCatalog.GlassCodexId)
                && Time.time - _lastShotTime >= GlassCodexIdleWindow)
            {
                _fireDamage *= 2f;
            }
            _lastShotTime = Time.time;
            _fireKnockback = EffectiveKnockbackImpulse;
            _fireHasSplash = Stats.HasSplash;
            _fireSplashRadius = Stats.SplashRadius;
            _fireSplashRatio = Stats.SplashRatio;
            _fireMaxHitTargets = Stats.MaxHitTargets;
            _firePierceRetention = Stats.PierceDamageRetention;
            _fireMeleeArcDegrees = Stats.MeleeArcDegrees;

            _fireLastRound = false;
            _fireDragon = false;
            _fireIgnoreFalloff = false;
            _hasLastRoundExplosionPoint = false;
            _lastRoundExplosionPoint = Vector3.zero;

            bool isMelee = _fireWeapon != null && _fireWeapon.IsMelee;
            bool hasMagazine = !isMelee && EffectiveMagazineSize > 0;
            _fireLastRound = OwnedStacks(UpgradeEffect.LastRound) > 0 && hasMagazine && CurrentAmmoInMag == 1;

            ApplyOverclockSnapshot(isMelee);
            if (_fireLastRound) _fireDamage *= LastRoundDamageMultiplier;

            if (!_testFiring && hasMagazine && CurrentAmmoInMag > 0) CurrentAmmoInMag--;

            Vector3 muzzle = transform.TransformPoint(muzzleOffset);
            Vector3 baseDir = (_testAimPoint ?? _aimPoint) - muzzle;
            if (baseDir.sqrMagnitude < 0.01f) baseDir = transform.forward;
            baseDir.Normalize();

            _direct.Clear();
            _perTargetCache.Clear();
            _splashCenters.Clear();
            _splashAmounts.Clear();
            _splash.Clear();
            _starRainCenters.Clear();
            _starRainAmounts.Clear();
            _starRain.Clear();
            _arcBounceTargets.Clear();

            ShotFired?.Invoke();

            // ShotFired 之后读取：灵动扳机扣本发额度（暴击率快照已在上面取好），快速拔枪取本枪必暴标记。
            _fireFirstPelletForcedCrit = false;
            if (_conditional != null)
            {
                _conditional.ConsumeDashTriggerShot();
                _fireFirstPelletForcedCrit = _conditional.TakeForcedCritThisShot();
            }

            if (isMelee)
            {
                if (HasOverclock(OverclockCatalog.MeleeBoomerangId)) FireBoomerang(muzzle, baseDir);
                else FireMelee();
            }
            else
            {
                int pellets = HasOverclock(OverclockCatalog.ShotgunSlugId) ? 1 : EffectivePelletCount;
                for (int i = 0; i < pellets; i++) TracePellet(i, muzzle, baseDir);
            }

            ApplySplash();
            ApplyStarRain();
            ApplyLastRoundExplosion();
            FlushDirectEvents();

            ImpactFlash.Spawn(muzzle + baseDir * 0.15f, 0.22f);
            if (visual != null)
            {
                if (isMelee) visual.PlayPunch();
                else visual.PlayShoot();
            }
            SfxPlayer.PlayShoot();
        }

        private void ApplyOverclockSnapshot(bool isMelee)
        {
            if (HasOverclock(OverclockCatalog.AkBurstId))
            {
                _fireDamage *= BurstDamageMultiplier;
            }
            if (HasOverclock(OverclockCatalog.SniperRailId))
            {
                _fireMaxHitTargets += 2;
                _firePierceRetention = 1f;
            }
            if (!isMelee && HasOverclock(OverclockCatalog.ShotgunSlugId))
            {
                _fireDamage *= EffectivePelletCount * SlugDamageRatio;
                _fireRange = SlugRange;
                if (_testSpreadOverride == null) _fireSpread = SlugSpread;
                _fireMaxHitTargets += SlugExtraPierce;
                _fireIgnoreFalloff = true;
            }
            if (!isMelee && HasOverclock(OverclockCatalog.ShotgunDragonId))
            {
                if (_testSpreadOverride == null) _fireSpread *= DragonSpreadMultiplier;
                _fireDragon = true;
            }
            if (!isMelee) return;

            if (HasOverclock(OverclockCatalog.MeleeBoomerangId))
            {
                _fireDamage *= BoomerangBlade.DamageRatio;
            }
            else if (HasOverclock(OverclockCatalog.MeleeWhirlwindId))
            {
                _fireDamage *= WhirlwindDamageMultiplier;
                _fireMeleeArcDegrees = WhirlwindArcDegrees;
                _fireRange *= WhirlwindRangeMultiplier;
            }
        }

        private void FireBoomerang(Vector3 muzzle, Vector3 baseDir)
        {
            Vector3 dir = baseDir;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f)
            {
                dir = transform.forward;
                dir.y = 0f;
            }
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
            dir.Normalize();

            float maxDistance = _fireRange * BoomerangBlade.RangeMultiplier;
            float critChance = _fireFirstPelletForcedCrit ? 1f : _fireCritChance;
            BoomerangBlade.Spawn(muzzle, dir, maxDistance, _fireDamage, critChance, _fireCritMultiplier, transform);
        }

        /// <summary>追踪一颗弹丸：固定偏角 → 独立散布 → 命中结算（伤害即时生效，事件先累加到开火结束再合并触发）。</summary>
        private void TracePellet(int index, Vector3 muzzle, Vector3 baseDir)
        {
            Vector3 dir = baseDir;
            if (index > 0)
            {
                Vector3 upAxis = aimCamera != null ? aimCamera.transform.up : Vector3.up;
                dir = Quaternion.AngleAxis(FixedOffsetDegrees(index), upAxis) * dir;
            }
            dir = ApplySpread(dir, _fireSpread);

            _pelletHits.Clear();

            int maxTargets = Mathf.Max(1, _fireMaxHitTargets);
            Vector3 end = muzzle + dir * _fireRange;
            int count = Physics.RaycastNonAlloc(muzzle, dir, _hits, _fireRange, hitMask, QueryTriggerInteraction.Ignore);
            if (count > 0)
            {
                System.Array.Sort(_hits, 0, count, DistanceComparer);

                int hitCount = 0;
                for (int i = 0; i < count; i++)
                {
                    RaycastHit hit = _hits[i];
                    if (_fireLastRound && !_hasLastRoundExplosionPoint)
                    {
                        _hasLastRoundExplosionPoint = true;
                        _lastRoundExplosionPoint = hit.point;
                    }

                    // 溅射中心：每个命中都记一条（打墙也记）；金额 = 该弹丸衰减后、暴击前的伤害 × 溅射比例。
                    if (_fireHasSplash)
                    {
                        _splashCenters.Add(hit.point);
                        _splashAmounts.Add(_fireDamage * FalloffRatio(hit.distance) * _fireSplashRatio);
                    }

                    // 命中路由只认接口：敌人、爆炸桶都走这一条；墙和地面没有 IDamageable，阻断这条射线。
                    IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
                    if (target == null)
                    {
                        ApplyDragonHit(null, hit.point);
                        end = hit.point;
                        ImpactFlash.Spawn(hit.point - dir * 0.05f, 0.12f);
                        break;
                    }

                    if (target.IsDead) continue;
                    if (!_pelletHits.Add(target)) continue; // 同一对象多个碰撞体：这一颗弹丸只算一次

                    hitCount++;
                    end = hit.point;

                    bool isEnemy = target is EnemyHealth;
                    float perTarget = isEnemy ? ResolvePerTargetMultiplier((EnemyHealth)target) : 1f;
                    float retention = Mathf.Pow(_firePierceRetention, hitCount - 1);
                    float dealt = _fireDamage * FalloffRatio(hit.distance) * perTarget * retention;

                    // 头部弱点 1.5×：仅远程弹丸直击敌人（含 Boss，飞行怪用独立球几何）；近战、溅射与训练假人均不乘。
                    if (isEnemy && _fireWeapon != null && !_fireWeapon.IsMelee)
                    {
                        CharacterController cc = ((EnemyHealth)target).GetComponent<CharacterController>();
                        if (cc != null)
                        {
                            EnemyController ec = cc.GetComponent<EnemyController>();
                            bool isFlying = ec != null && ec.Flying;
                            if (HeadWeakpoint.IsHeadshot(cc, muzzle, dir, hit.distance,
                                headCenterHeightRatio, headRadiusRatio, isFlying, flyingWeakpointRadiusRatio))
                            {
                                dealt *= headshotDamageMultiplier;
                            }
                        }
                    }

                    // 训练假人允许远程直击真实暴击，但不改 crit 语义之外的 perTarget/弱点/击杀处理。
                    bool canCrit = isEnemy || target is ITrainingDummy;
                    bool crit = canCrit && ((index == 0 && _fireFirstPelletForcedCrit) || Random.value < _fireCritChance);
                    if (crit) dealt *= _fireCritMultiplier;

                    if (isEnemy && dealt > 0f && _conditional != null && _conditional.HasEvolution(UpgradeEffect.EvolutionStarRain))
                    {
                        _starRainCenters.Add(hit.point);
                        _starRainAmounts.Add(dealt * StarRainRatio);
                    }

                    DealDamage(target, dealt, hit.point, DamageSourceTag.Weapon, crit);
                    ApplyDragonHit(target, hit.point);
                    AccumulateDirect(target, dealt, crit, hit.point, dir);
                    if (isEnemy && HasOverclock(OverclockCatalog.AkArcId))
                    {
                        TryArcBounce((EnemyHealth)target, dealt, hit.point);
                    }
                    ImpactFlash.Spawn(hit.point - dir * 0.05f, 0.12f);

                    // 击杀处理留在击杀发生的那一刻：回血 / 冲击波和 EnemyKilled。
                    if (isEnemy && target.IsDead) HandleKill((EnemyHealth)target);

                    if (hitCount >= maxTargets) break;
                }
            }
            Tracer.Spawn(muzzle, end);
        }

        private void ApplyDragonHit(IDamageable target, Vector3 hitPoint)
        {
            if (!_fireDragon) return;
            Vector3 groundPoint = hitPoint;
            if (target is EnemyHealth enemy)
            {
                groundPoint = enemy.transform.position;
                if (!enemy.IsDead)
                {
                    OverclockBurn.Apply(enemy, _fireDamage * DragonBurnRatio, DragonBurnDuration);
                }
            }
            OverclockFireZone.Spawn(groundPoint, _fireDamage * DragonZoneRatio, DragonZoneDuration, DragonZoneRadius);
        }

        private void TryArcBounce(EnemyHealth source, float hitDamage, Vector3 fromPoint)
        {
            if (source == null || hitDamage <= 0f) return;

            int count = Physics.OverlapSphereNonAlloc(fromPoint, ArcBounceRadius, _overlaps,
                AreaDamage.EnemyLayerMask, QueryTriggerInteraction.Ignore);
            EnemyHealth best = null;
            float bestSqr = ArcBounceRadius * ArcBounceRadius;
            for (int i = 0; i < count; i++)
            {
                Collider col = _overlaps[i];
                if (col == null) continue;
                EnemyHealth enemy = col.GetComponentInParent<EnemyHealth>();
                if (enemy == null || enemy.IsDead) continue;
                if (ReferenceEquals(enemy, source)) continue;
                if (_direct.ContainsKey(enemy) || _arcBounceTargets.Contains(enemy)) continue;
                float sqr = (enemy.transform.position - fromPoint).sqrMagnitude;
                if (sqr > bestSqr) continue;
                bestSqr = sqr;
                best = enemy;
            }
            if (best == null) return;

            _arcBounceTargets.Add(best);
            float bounceDamage = hitDamage * ArcBounceRatio;
            Vector3 point = best.transform.position;
            DealDamage(best, bounceDamage, point, DamageSourceTag.Weapon, false);
            DamageText.Spawn(point + Vector3.up * 0.35f, bounceDamage, false);
            SpawnBlueTrail(fromPoint, point);
            ImpactFlash.Spawn(point, 0.16f);
            if (best.IsDead) HandleKill(best);
        }

        private static void SpawnBlueTrail(Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < 0.05f) return;

            Vector3 forward = delta / length;
            Vector3 up = Mathf.Abs(forward.y) > 0.99f ? Vector3.forward : Vector3.up;
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "ArcBounceTrail";
            go.transform.position = from + delta * 0.5f;
            go.transform.rotation = Quaternion.LookRotation(forward, up);
            go.transform.localScale = new Vector3(0.05f, 0.05f, length);
            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = FxMaterials.Unlit(ArcBounceColor);
            Destroy(go, 0.12f);
        }

        /// <summary>额外弹丸的固定偏角（R1）：第 2 发 −3°、第 3 发 +3°，之后 ±3° 交替，不递增。</summary>
        private static float FixedOffsetDegrees(int index)
        {
            if (index <= 0) return 0f;
            return index % 2 == 1 ? -3f : 3f;
        }

        /// <summary>距离衰减比例：没有衰减或未超过起始距离时为 1，否则线性衰减到 FalloffMinRatio。</summary>
        private float FalloffRatio(float distance)
        {
            WeaponDefinition b = _fireWeapon;
            if (_fireIgnoreFalloff || b == null || !b.HasFalloff) return 1f;
            if (distance <= b.FalloffStartDistance) return 1f;

            // 起止相等时 HasFalloff 为 false，已经提前返回，不依赖 InverseLerp 在退化区间上的行为。
            float t = Mathf.InverseLerp(b.FalloffStartDistance, b.FalloffEndDistance, distance);
            return Mathf.Lerp(1f, b.FalloffMinRatio, t);
        }

        /// <summary>溅射结算：所有弹丸处理完后，每个目标最多结算 1 次（重叠取最高）；直击目标不吃溅射。</summary>
        private void ApplySplash()
        {
            if (!_fireHasSplash || _splashCenters.Count == 0) return;

            LayerMask mask = SplashMask();
            var found = new HashSet<IDamageable>();
            for (int i = 0; i < _splashCenters.Count; i++)
            {
                found.Clear();
                AreaDamage.Collect(_splashCenters[i], _fireSplashRadius, mask, found);

                float amount = _splashAmounts[i];
                foreach (IDamageable target in found)
                {
                    if (_direct.ContainsKey(target)) continue; // 直击目标只吃直击伤害
                    if (!_splash.TryGetValue(target, out float existing) || amount > existing) _splash[target] = amount;
                }
            }

            foreach (var pair in _splash)
            {
                IDamageable target = pair.Key;
                if (target == null || target.IsDead) continue; // 可能已被前面的爆炸连锁炸死

                Vector3 point = target is Component component ? component.transform.position : _splashCenters[0];
                DealDamage(target, pair.Value, point, DamageSourceTag.Splash, false);

                // 溅射不暴击、不触发 ShotHit、不走 PerTargetDamageMultiplier；爆燃冲击生效时附带爆炸击退与减速；
                // 但溅射击杀同样算武器击杀。
                if (target is EnemyHealth enemy)
                {
                    DamageText.Spawn(point + Vector3.up * 0.35f, pair.Value, false);
                    if (!enemy.IsDead && _conditional != null && _conditional.IsBlastSlowActive)
                    {
                        EnemyController motor = enemy.GetComponent<EnemyController>();
                        if (motor != null)
                        {
                            Vector3 push = enemy.transform.position - transform.position;
                            push.y = 0f;
                            if (push.sqrMagnitude < 0.0001f) push = enemy.transform.forward;
                            motor.ApplyKnockback(push.normalized * _fireKnockback);
                            motor.ApplySlow(ConditionalBuffs.BlastSlowPercent, ConditionalBuffs.BlastSlowDuration);
                        }
                    }
                    if (enemy.IsDead) HandleKill(enemy);
                }
            }

            // 超频「子母地毯」与专有「子母弹头」：有地毯时替代普通子母（只出 6 枚延迟落地小炸弹，不直射子母）。
            bool carpet = HasOverclock(OverclockCatalog.ExplosiveCarpetId) && _fireDamage > 0f;
            bool cluster = _conditional != null && _conditional.IsClusterBombActive && _fireDamage > 0f;
            if (carpet || cluster)
            {
                for (int i = 0; i < _splashCenters.Count; i++)
                {
                    Vector3 center = _splashCenters[i];
                    if (carpet)
                    {
                        OverclockBomblet.SpawnCarpet(center, _fireDamage);
                        continue;
                    }
                    Vector3 outward = center - transform.position;
                    outward.y = 0f;
                    if (outward.sqrMagnitude < 0.0001f) outward = transform.forward;
                    ClusterBomblet.SpawnBurst(center, outward.normalized, _fireDamage, _direct.Keys);
                }
            }

            _splashCenters.Clear();
            _splashAmounts.Clear();
            _splash.Clear();
        }

        /// <summary>霰裂星雨：直击弹丸命中点 1.2m 小溅射，25% 本次直击伤害；同一目标单次开火最多结算 1 次。</summary>
        private void ApplyStarRain()
        {
            if (_starRainCenters.Count == 0) return;
            LayerMask mask = SplashMask();
            var found = new HashSet<IDamageable>();
            for (int i = 0; i < _starRainCenters.Count; i++)
            {
                found.Clear();
                AreaDamage.Collect(_starRainCenters[i], StarRainRadius, mask, found);
                float amount = _starRainAmounts[i];
                foreach (IDamageable target in found)
                {
                    if (!_starRain.TryGetValue(target, out float existing) || amount > existing) _starRain[target] = amount;
                }
            }

            foreach (var pair in _starRain)
            {
                IDamageable target = pair.Key;
                if (target == null || target.IsDead) continue;
                Vector3 point = target is Component component ? component.transform.position : _starRainCenters[0];
                DealDamage(target, pair.Value, point, DamageSourceTag.Splash, false);
                if (target is EnemyHealth enemy)
                {
                    DamageText.Spawn(point + Vector3.up * 0.35f, pair.Value, false);
                    if (enemy.IsDead) HandleKill(enemy);
                }
            }

            _starRainCenters.Clear();
            _starRainAmounts.Clear();
            _starRain.Clear();
        }

        /// <summary>末弹重击：最后一发命中点额外 3 米范围爆炸，伤害为本次射击的 50%（不重复命中直击目标、不触发 ShotHit）。</summary>
        private void ApplyLastRoundExplosion()
        {
            if (!_fireLastRound || !_hasLastRoundExplosionPoint) return;
            float damage = _fireDamage * LastRoundExplosionRatio;
            if (damage <= 0f) return;

            Vector3 center = _lastRoundExplosionPoint;
            var targets = new HashSet<IDamageable>();
            AreaDamage.Collect(center, LastRoundExplosionRadius, AreaDamage.EnemyLayerMask, targets);
            foreach (IDamageable target in targets)
            {
                if (target == null || target.IsDead) continue;
                if (_direct.ContainsKey(target)) continue; // 直击目标不重复吃爆炸
                Vector3 point = target is Component component ? component.transform.position : center;
                DealDamage(target, damage, point, DamageSourceTag.Explosion, false);
                if (target is EnemyHealth enemy)
                {
                    DamageText.Spawn(point + Vector3.up * 0.35f, damage, false);
                    if (enemy.IsDead) HandleKill(enemy);
                }
            }
            ImpactFlash.Spawn(center, 1.2f);
            _hasLastRoundExplosionPoint = false;
        }

        /// <summary>溅射掩码（D5）：Enemy 层 + Default 层，不含 Player 层。</summary>
        private static LayerMask SplashMask()
        {
            int mask = 0;
            int enemy = LayerMask.NameToLayer("Enemy");
            if (enemy >= 0) mask |= 1 << enemy;
            int fallback = LayerMask.NameToLayer("Default");
            if (fallback >= 0) mask |= 1 << fallback;
            return mask;
        }

        /// <summary>
        /// 近战：多重射击的每一层多一次独立挥击。每次挥击按水平夹角筛选、按距离升序取前 MaxHitTargets 个，
        /// 每个目标受全额伤害（没有衰减和穿透衰减）；前一次挥击打死的敌人会从后续挥击里消失。
        /// </summary>
        private void FireMelee()
        {
            WeaponDefinition weapon = _fireWeapon;
            if (weapon == null) return;

            int swings = EffectivePelletCount;
            Vector3 origin = transform.position;
            Vector3 forward = transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();

            float halfArc = Mathf.Max(0f, _fireMeleeArcDegrees) * 0.5f;
            int maxTargets = Mathf.Max(1, _fireMaxHitTargets);

            for (int s = 0; s < swings; s++)
            {
                _meleeRecoverUsedThisSwing = false;
                int count = Physics.OverlapSphereNonAlloc(origin, _fireRange, _overlaps, hitMask, QueryTriggerInteraction.Ignore);
                _meleeCandidates.Clear();
                var seen = new HashSet<IDamageable>();

                for (int i = 0; i < count; i++)
                {
                    Collider col = _overlaps[i];
                    if (col == null) continue;

                    IDamageable target = col.GetComponentInParent<IDamageable>();
                    if (target == null || target.IsDead) continue;
                    if (!seen.Add(target)) continue; // 同一对象多个碰撞体只算一次

                    Vector3 to = RootOf(target, origin) - origin;
                    to.y = 0f;
                    float distance = to.magnitude;
                    Vector3 dir = distance > 0.001f ? to / distance : forward;
                    float angle = distance > 0.001f ? Vector3.Angle(forward, dir) : 0f;
                    if (angle > halfArc) continue;

                    _meleeCandidates.Add((target, distance, dir));
                }

                _meleeCandidates.Sort((a, b) => a.Distance.CompareTo(b.Distance));

                int hits = 0;
                for (int i = 0; i < _meleeCandidates.Count && hits < maxTargets; i++)
                {
                    IDamageable target = _meleeCandidates[i].Target;
                    if (target == null || target.IsDead) continue; // 上一次挥击可能已经打死它

                    bool isEnemy = target is EnemyHealth;
                    float perTarget = isEnemy ? ResolvePerTargetMultiplier((EnemyHealth)target) : 1f;
                    float dealt = _fireDamage * perTarget; // 近战没有距离衰减，也没有穿透衰减
                    bool crit = isEnemy && Random.value < _fireCritChance;
                    if (crit) dealt *= _fireCritMultiplier;

                    Vector3 point = RootOf(target, origin);
                    DealDamage(target, dealt, point, DamageSourceTag.Melee, crit);
                    AccumulateDirect(target, dealt, crit, point, _meleeCandidates[i].Dir);
                    ImpactFlash.Spawn(point + Vector3.up, 0.12f);

                    // 近战命中同样可以触发附加溅射（高爆弹头）。
                    if (_fireHasSplash)
                    {
                        _splashCenters.Add(point);
                        _splashAmounts.Add(_fireDamage * _fireSplashRatio);
                    }

                    if (isEnemy && target.IsDead) HandleKill((EnemyHealth)target);
                    hits++;
                }

                // 利刃宗师核心异能：每次近战挥击额外发出一道 12m 穿透剑气（不重复命中本次近战已命中的目标）。
                if (GameDirector.Instance != null && GameDirector.Instance.HasCoreRelic(CoreRelicCatalog.BladeMasterId))
                {
                    FireSwordQi(origin, forward);
                }
            }
        }

        /// <summary>利刃宗师剑气：12m 直线穿透，70% 近战单发伤害；已在本枪近战判定命中的目标不重复结算。</summary>
        private void FireSwordQi(Vector3 origin, Vector3 forward)
        {
            Vector3 start = origin + Vector3.up * 0.8f;
            int count = Physics.SphereCastNonAlloc(start, BladeMasterSwordQiRadius, forward, _hits,
                BladeMasterSwordQiRange, hitMask, QueryTriggerInteraction.Ignore);
            if (count <= 0) return;
            System.Array.Sort(_hits, 0, count, DistanceComparer);

            var seen = new HashSet<IDamageable>();
            float maxDistance = BladeMasterSwordQiRange;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];
                IDamageable target = hit.collider != null ? hit.collider.GetComponentInParent<IDamageable>() : null;
                if (target == null)
                {
                    maxDistance = Mathf.Min(maxDistance, hit.distance);
                    break;
                }
                if (!seen.Add(target) || target.IsDead) continue;
                if (_direct.ContainsKey(target)) continue; // 本次近战已经打过的目标不重复结算

                bool isEnemy = target is EnemyHealth;
                float perTarget = isEnemy ? ResolvePerTargetMultiplier((EnemyHealth)target) : 1f;
                float dealt = _fireDamage * BladeMasterSwordQiRatio * perTarget;
                Vector3 point = RootOf(target, start + forward * hit.distance);
                DealDamage(target, dealt, point, DamageSourceTag.Melee, false);
                AccumulateDirect(target, dealt, false, point, forward);
                if (isEnemy && target.IsDead) HandleKill((EnemyHealth)target);
            }

            Tracer.Spawn(start, start + forward * Mathf.Max(0.5f, maxDistance));
            ImpactFlash.Spawn(start + forward * Mathf.Min(maxDistance, 1f), 0.25f);
        }

        private static Vector3 RootOf(IDamageable target, Vector3 fallback)
        {
            return target is Component component ? component.transform.position : fallback;
        }

        /// <summary>本次开火对该目标的直击伤害倍率：同一个敌人只求值 1 次（D3）。</summary>
        private float ResolvePerTargetMultiplier(EnemyHealth enemy)
        {
            if (_perTargetCache.TryGetValue(enemy, out float cached)) return cached;
            float value = PerTargetDamageMultiplier != null ? PerTargetDamageMultiplier(enemy) : 1f;
            _perTargetCache[enemy] = value;
            return value;
        }

        private void AccumulateDirect(IDamageable target, float damage, bool crit, Vector3 point, Vector3 dir)
        {
            if (_direct.TryGetValue(target, out DirectAccumulator acc))
            {
                acc.Damage += damage;
                acc.Crit |= crit;
                acc.Point = point;
                acc.Dir = dir;
                _direct[target] = acc;
                return;
            }
            _direct[target] = new DirectAccumulator { Damage = damage, Crit = crit, Point = point, Dir = dir };
        }

        /// <summary>开火结束：对每个被直击的目标各触发一次 ShotHit、一次飘字、一次击退（D3）；嗜血按直击合计回血。</summary>
        private void FlushDirectEvents()
        {
            float totalDirectDamage = 0f;
            foreach (var pair in _direct)
            {
                IDamageable target = pair.Key;
                DirectAccumulator acc = pair.Value;
                totalDirectDamage += acc.Damage;
                ShotHit?.Invoke(target, acc.Damage, acc.Crit);

                if (target is EnemyHealth enemy)
                {
                    DamageText.Spawn(acc.Point + Vector3.up * 0.35f, acc.Damage, acc.Crit);
                    var controller = enemy.GetComponent<EnemyController>();
                    if (controller != null)
                    {
                        controller.ApplyKnockback(acc.Dir * _fireKnockback);
                        if (_conditional != null && _conditional.IsBlastSlowActive && !enemy.IsDead)
                        {
                            controller.ApplySlow(ConditionalBuffs.BlastSlowPercent, ConditionalBuffs.BlastSlowDuration);
                        }
                    }
                }
            }
            _direct.Clear();

            float lifeSteal = SuppressLifeSteal ? 0f : ConditionalLifeStealRatio;
            if (lifeSteal > 0f && totalDirectDamage > 0f && _health != null)
            {
                _health.Heal(totalDirectDamage * lifeSteal);
            }
        }

        /// <summary>武器击杀敌人：击杀回血 + 冲击波 + 触发 EnemyKilled（直击与溅射共用）。</summary>
        private void HandleKill(EnemyHealth victim)
        {
            if (!SuppressKillHeal && EffectiveLifeOnKill > 0f && _health != null) _health.Heal(EffectiveLifeOnKill);

            // 收刀回气：近战击杀立即回复，每次挥击最多触发一次。
            if (!SuppressKillHeal && _fireWeapon != null && _fireWeapon.IsMelee && _conditional != null
                && _conditional.MeleeRecoverHeal > 0f && !_meleeRecoverUsedThisSwing && _health != null)
            {
                _meleeRecoverUsedThisSwing = true;
                _health.Heal(_conditional.MeleeRecoverHeal);
            }

            // 冲击波：以死者为中心 4 m 内的其他敌人吃一部分武器伤害（血潮震荡扩大到 7m 并命中回血）。
            if (victim != null && _conditional != null && _conditional.ShockwaveBonus > 0f)
            {
                float waveDamage = _fireDamage * _conditional.ShockwaveBonus;
                if (waveDamage > 0f)
                {
                    bool bloodWave = _conditional.HasEvolution(UpgradeEffect.EvolutionBloodWave);
                    float radius = bloodWave ? 7f : ConditionalBuffs.ShockwaveRadius;
                    int hitCount = AreaDamage.Apply(victim.transform.position, radius, waveDamage,
                        DamageTarget.Enemies, victim);
                    if (bloodWave && hitCount > 0 && _health != null)
                    {
                        _health.Heal(Mathf.Min(12f, hitCount * 1.5f));
                    }
                }
            }

            EnemyKilled?.Invoke();
        }

        private struct DirectAccumulator
        {
            public float Damage;
            public bool Crit;
            public Vector3 Point;
            public Vector3 Dir;
        }

        /// <summary>按命中距离升序排列穿透链上的命中。</summary>
        private sealed class RaycastHitDistanceComparer : IComparer<RaycastHit>
        {
            public int Compare(RaycastHit a, RaycastHit b)
            {
                return a.distance.CompareTo(b.distance);
            }
        }

        private Vector3 GetAimPoint()
        {
            Ray aimRay = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            float shotRange = EffectiveRange;
            Vector3 fallback = aimRay.origin + aimRay.direction * shotRange;

            // 镜头在角色身后，镜头和角色之间的命中一律忽略。
            float skip = Vector3.Distance(aimCamera.transform.position, transform.position);
            RaycastHit[] hits = Physics.RaycastAll(aimRay, shotRange, hitMask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Vector3 point = fallback;
            foreach (var hit in hits)
            {
                if (hit.distance <= skip || hit.distance >= best) continue;
                best = hit.distance;
                point = hit.point;
            }
            return point;
        }

        private static Vector3 ApplySpread(Vector3 dir, float degrees)
        {
            if (degrees <= 0f) return dir;
            float angle = Random.Range(0f, degrees) * Mathf.Deg2Rad;
            float around = Random.Range(0f, Mathf.PI * 2f);
            Vector3 side = Vector3.Cross(dir, Vector3.up);
            if (side.sqrMagnitude < 0.001f) side = Vector3.right;
            side.Normalize();
            Vector3 up = Vector3.Cross(side, dir);
            return (dir + (side * Mathf.Cos(around) + up * Mathf.Sin(around)) * Mathf.Tan(angle)).normalized;
        }

        // —— C3 / C4 运行时辅助 ——

        private static int OwnedStacks(UpgradeEffect effect)
        {
            GameDirector game = GameDirector.Instance;
            return game != null ? game.GetOwnedEffectStacks(effect) : 0;
        }

        private static void DealDamage(IDamageable target, float amount, Vector3 point,
            DamageSourceTag source, bool crit)
        {
            if (target == null) return;
            if (target is EnemyHealth enemy)
            {
                enemy.TakeDamage(amount, point, source, crit);
            }
            else
            {
                target.TakeDamage(amount, point);
            }
        }

        private float TacticalReloadFireRateMultiplier
        {
            get
            {
                if (_tacticalReloadTimer <= 0f) return 1f;
                int stacks = OwnedStacks(UpgradeEffect.TacticalReload);
                return stacks > 0 ? 1f + TacticalReloadFireRatePerStack * stacks : 1f;
            }
        }

        private float OverclockFireRateMultiplier =>
            HasOverclock(OverclockCatalog.SniperRailId) ? RailFireRateMultiplier : 1f;

        private float ExternalDamageMultiplierValue => ExternalDamageMultiplier != null ? ExternalDamageMultiplier() : 1f;
        private float ExternalFireRateMultiplierValue => ExternalFireRateMultiplier != null ? ExternalFireRateMultiplier() : 1f;
        private float ExternalCritChanceAddValue => ExternalCritChanceAdd != null ? ExternalCritChanceAdd() : 0f;
        private float ExternalCritDamageAddValue => ExternalCritDamageAdd != null ? ExternalCritDamageAdd() : 0f;
        private float ExternalSpreadMultiplierValue => ExternalSpreadMultiplier != null ? ExternalSpreadMultiplier() : 1f;
        private float ExternalRangeMultiplierValue => ExternalRangeMultiplier != null ? ExternalRangeMultiplier() : 1f;
        private float ExternalKnockbackMultiplierValue => ExternalKnockbackMultiplier != null ? ExternalKnockbackMultiplier() : 1f;

        // —— 数值模型与迁移期辅助 ——

        /// <summary>条件倍率在读取时从 ConditionalBuffs 拉取（没绑定时按 1）。</summary>
        private float ConditionalDamageMultiplier => _conditional != null ? _conditional.DamageMultiplier : 1f;

        /// <summary>条件倍率在读取时从 ConditionalBuffs 拉取（没绑定时按 1）：含击杀狂热与灵动扳机与核心异能。</summary>
        private float ConditionalFireRateMultiplier => _conditional != null
            ? _conditional.FireRateMultiplier * _conditional.DashFireRateMultiplier * _conditional.CoreRelicFireRateMultiplier
            : 1f;

        private float ConditionalSteadyAimMultiplier => _conditional != null ? _conditional.SteadyAimDamageMultiplier : 1f;

        private float CoreRelicLoneWolfMultiplier => GameDirector.Instance != null
            ? GameDirector.Instance.GetLoneWolfDamageMultiplier(CurrentWeaponType)
            : 1f;

        /// <summary>过载核心：连续按住开火超过 1.5s 后每秒 +15% 射速，最高 +75%；松开超过 1s 清零。</summary>
        private float OverloadCoreFireRateMultiplier
        {
            get
            {
                if (GameDirector.Instance == null || !GameDirector.Instance.HasCoreRelic(CoreRelicCatalog.OverloadCoreId)) return 1f;
                if (_fireHoldTime <= OverloadCoreThreshold) return 1f;
                float bonus = Mathf.Min(OverloadCoreMaxBonus, OverloadCoreBonusPerSecond * (_fireHoldTime - OverloadCoreThreshold));
                return 1f + bonus;
            }
        }

        private void UpdateFireHoldTracking()
        {
            bool holding = GameInput.GameplayEnabled && GameInput.ReadFireHeld();
            if (holding)
            {
                if (Time.time - _lastFireHoldTime > OverloadCoreStopWindow) _fireHoldTime = 0f;
                _lastFireHoldTime = Time.time;
                _fireHoldTime += Time.deltaTime;
            }
            else if (Time.time - _lastFireHoldTime > OverloadCoreStopWindow)
            {
                _fireHoldTime = 0f;
            }
        }

        /// <summary>猎杀本能的暴击率加成（没绑定或没选过时按 0）。</summary>
        private float ConditionalHuntCritBonus => _conditional != null ? _conditional.HuntCritBonus : 0f;

        /// <summary>灵动扳机的按发暴击率加成（没绑定或窗口外按 0）。</summary>
        private float ConditionalDashCritBonus => _conditional != null ? _conditional.DashTriggerCritBonus : 0f;

        /// <summary>嗜血的吸血比例（没绑定或没选过时按 0）。</summary>
        private float ConditionalLifeStealRatio => _conditional != null ? _conditional.LifeStealRatio : 0f;

        /// <summary>数值模型；Awake 之前被读到时按预制体字段现搭一份，保证任何时候都不会空引用。</summary>
        private WeaponStatModel Stats
        {
            get
            {
                if (_stats == null) BuildStats();
                return _stats;
            }
        }

        /// <summary>用预制体上的序列化字段搭一张无名基础数值表兜底（Player.prefab 上是旧版 AK 数值；开局会按 WeaponCatalog 的 AK 行重新对齐）。</summary>
        private void BuildStats()
        {
            _stats = new WeaponStatModel();
            _stats.SetIntrinsic(critChance, multishot, lifeOnKill);
            _stats.SetIntrinsicCritMultiplier(critMultiplier);
            _stats.ApplyBase(new WeaponDefinition(FallbackWeaponName, FallbackWeaponTitle, damage, fireRate, range,
                spreadDegrees, knockbackImpulse, UpgradeRarity.Common));
        }

        private float BaseDamage => _stats != null && _stats.Base != null ? _stats.Base.Damage : damage;
        private float BaseFireRate => _stats != null && _stats.Base != null ? _stats.Base.FireRate : fireRate;
        private float BaseRange => _stats != null && _stats.Base != null ? _stats.Base.Range : range;
        private float BaseSpread => _stats != null && _stats.Base != null ? _stats.Base.SpreadDegrees : spreadDegrees;
        private float BaseKnockback => _stats != null && _stats.Base != null ? _stats.Base.KnockbackImpulse : knockbackImpulse;
    }
}
