using System.Collections.Generic;
using RogueTPS.Audio;
using RogueTPS.Characters;
using RogueTPS.Combat;
using RogueTPS.Enemies;
using RogueTPS.Fx;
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
        private readonly RaycastHit[] _hits = new RaycastHit[64];
        private readonly Collider[] _overlaps = new Collider[64];
        private readonly List<(IDamageable Target, float Distance, Vector3 Dir)> _meleeCandidates = new List<(IDamageable, float, Vector3)>();
        private static readonly IComparer<RaycastHit> DistanceComparer = new RaycastHitDistanceComparer();

        /// <summary>穿透链上每多穿一个目标，伤害乘以这个系数（冲刺 2 的贯穿弹卡到来时再迁入数值模型）。</summary>
        private const float PierceDamageRetention = 0.75f;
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

        /// <summary>实际打出去的单发伤害 = 模型伤害 × 条件倍率。</summary>
        public float EffectiveDamage => Stats.Damage * ConditionalDamageMultiplier;

        /// <summary>实际射击间隔用的射速 = 模型射速 × 条件倍率。</summary>
        public float EffectiveFireRate => Mathf.Max(0.1f, Stats.FireRate * ConditionalFireRateMultiplier);

        /// <summary>实际暴击率 = 模型暴击率 + 猎杀本能的层数加成。</summary>
        public float EffectiveCritChance => Mathf.Clamp01(Stats.CritChance + ConditionalHuntCritBonus);

        /// <summary>实际暴击倍率（基础 2 倍 × 暴击伤害加成）。</summary>
        public float EffectiveCritMultiplier => Stats.CritDamageMultiplier;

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
                int count = b.PelletCount + Stats.MultishotStacks * Stats.PelletPerMultishot;
                if (b.PelletCap > 0) count = Mathf.Min(count, b.PelletCap);
                return Mathf.Max(1, count);
            }
        }

        /// <summary>实际击杀回血。</summary>
        public float EffectiveLifeOnKill => Stats.LifeOnKill;

        /// <summary>实际射程。</summary>
        public float EffectiveRange => Stats.Range;

        /// <summary>实际散布（度）。</summary>
        public float EffectiveSpreadDegrees => Stats.SpreadDegrees;

        /// <summary>实际命中击退冲量。</summary>
        public float EffectiveKnockbackImpulse => Stats.KnockbackImpulse;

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

        /// <summary>换武器：整体替换 5 项基础值，并切换到它所属类别的专有槽。notifySwap 为 false 时不触发 WeaponSwapped。</summary>
        public void ApplyBase(WeaponDefinition weapon, bool notifySwap = true)
        {
            Stats.ApplyBase(weapon);
            if (notifySwap) WeaponSwapped?.Invoke();
        }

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
            if (visual == null) visual = GetComponent<CharacterVisual>();

            BuildStats();

            // 子弹和准星射线都不能打到玩家自己。
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0 && hitMask.value == -1) hitMask = hitMask.value & ~(1 << playerLayer);
        }

        public void SetAimCamera(Camera value)
        {
            aimCamera = value;
        }

        private void Update()
        {
            _aimPoint = aimCamera != null
                ? GetAimPoint()
                : transform.position + transform.forward * EffectiveRange;

            if (_health != null && _health.IsDead) return;
            _cooldown -= Time.deltaTime;
            if (_cooldown > 0f || aimCamera == null) return;
            if (!GameInput.GameplayEnabled || !GameInput.ReadFireHeld()) return;

            // 鼠标在游戏画面之外（比如点到编辑器面板上）时不开火。
            Vector2 mouse = GameInput.ReadMousePosition();
            if (mouse.x < 0f || mouse.y < 0f || mouse.x > Screen.width || mouse.y > Screen.height) return;

            _cooldown = 1f / EffectiveFireRate;
            Fire();
        }

        private void Fire()
        {
            // 本次开火的数值快照：读一次，整次开火共用。
            _fireWeapon = Stats.Base;
            _fireRange = EffectiveRange;
            _fireSpread = EffectiveSpreadDegrees;
            _fireCritChance = EffectiveCritChance;
            _fireCritMultiplier = EffectiveCritMultiplier;
            _fireDamage = EffectiveDamage;
            _fireKnockback = EffectiveKnockbackImpulse;
            _fireHasSplash = Stats.HasSplash;
            _fireSplashRadius = Stats.SplashRadius;
            _fireSplashRatio = Stats.SplashRatio;

            Vector3 muzzle = transform.TransformPoint(muzzleOffset);
            Vector3 baseDir = _aimPoint - muzzle;
            if (baseDir.sqrMagnitude < 0.01f) baseDir = transform.forward;
            baseDir.Normalize();

            _direct.Clear();
            _perTargetCache.Clear();
            _splashCenters.Clear();
            _splashAmounts.Clear();
            _splash.Clear();

            ShotFired?.Invoke();

            if (_fireWeapon != null && _fireWeapon.IsMelee)
            {
                FireMelee();
            }
            else
            {
                int pellets = EffectivePelletCount;
                for (int i = 0; i < pellets; i++) TracePellet(i, muzzle, baseDir);
            }

            ApplySplash();
            FlushDirectEvents();

            ImpactFlash.Spawn(muzzle + baseDir * 0.15f, 0.22f);
            if (visual != null)
            {
                if (_fireWeapon != null && _fireWeapon.IsMelee) visual.PlayPunch();
                else visual.PlayShoot();
            }
            SfxPlayer.PlayShoot();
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

            int maxTargets = _fireWeapon != null ? Mathf.Max(1, _fireWeapon.MaxHitTargets) : 1;
            Vector3 end = muzzle + dir * _fireRange;
            int count = Physics.RaycastNonAlloc(muzzle, dir, _hits, _fireRange, hitMask, QueryTriggerInteraction.Ignore);
            if (count > 0)
            {
                System.Array.Sort(_hits, 0, count, DistanceComparer);

                int hitCount = 0;
                for (int i = 0; i < count; i++)
                {
                    RaycastHit hit = _hits[i];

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
                    float retention = Mathf.Pow(PierceDamageRetention, hitCount - 1);
                    float dealt = _fireDamage * FalloffRatio(hit.distance) * perTarget * retention;
                    bool crit = isEnemy && Random.value < _fireCritChance;
                    if (crit) dealt *= _fireCritMultiplier;

                    target.TakeDamage(dealt, hit.point);
                    AccumulateDirect(target, dealt, crit, hit.point, dir);
                    ImpactFlash.Spawn(hit.point - dir * 0.05f, 0.12f);

                    // 击杀处理留在击杀发生的那一刻：回血 / 冲击波和 EnemyKilled。
                    if (isEnemy && target.IsDead) HandleKill((EnemyHealth)target);

                    if (hitCount >= maxTargets) break;
                }
            }
            Tracer.Spawn(muzzle, end);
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
            if (b == null || !b.HasFalloff) return 1f;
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
                target.TakeDamage(pair.Value, point);

                // 溅射不暴击、不击退、不触发 ShotHit、不走 PerTargetDamageMultiplier；但溅射击杀同样算武器击杀。
                if (target is EnemyHealth enemy)
                {
                    DamageText.Spawn(point + Vector3.up * 0.35f, pair.Value, false);
                    if (enemy.IsDead) HandleKill(enemy);
                }
            }

            _splashCenters.Clear();
            _splashAmounts.Clear();
            _splash.Clear();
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

            float halfArc = Mathf.Max(0f, weapon.MeleeArcDegrees) * 0.5f;
            int maxTargets = Mathf.Max(1, weapon.MaxHitTargets);

            for (int s = 0; s < swings; s++)
            {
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
                    target.TakeDamage(dealt, point);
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
            }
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
                    if (controller != null) controller.ApplyKnockback(acc.Dir * _fireKnockback);
                }
            }
            _direct.Clear();

            float lifeSteal = ConditionalLifeStealRatio;
            if (lifeSteal > 0f && totalDirectDamage > 0f && _health != null)
            {
                _health.Heal(totalDirectDamage * lifeSteal);
            }
        }

        /// <summary>武器击杀敌人：击杀回血 + 冲击波 + 触发 EnemyKilled（直击与溅射共用）。</summary>
        private void HandleKill(EnemyHealth victim)
        {
            if (EffectiveLifeOnKill > 0f && _health != null) _health.Heal(EffectiveLifeOnKill);

            // 冲击波：以死者为中心 4 m 内的其他敌人吃一部分武器伤害（用本次开火的伤害快照）。
            if (victim != null && _conditional != null && _conditional.ShockwaveBonus > 0f)
            {
                float waveDamage = _fireDamage * _conditional.ShockwaveBonus;
                if (waveDamage > 0f)
                {
                    AreaDamage.Apply(victim.transform.position, ConditionalBuffs.ShockwaveRadius, waveDamage,
                        DamageTarget.Enemies, victim);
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

        // —— 数值模型与迁移期辅助 ——

        /// <summary>条件倍率在读取时从 ConditionalBuffs 拉取（没绑定时按 1）。</summary>
        private float ConditionalDamageMultiplier => _conditional != null ? _conditional.DamageMultiplier : 1f;

        /// <summary>条件倍率在读取时从 ConditionalBuffs 拉取（没绑定时按 1）。</summary>
        private float ConditionalFireRateMultiplier => _conditional != null ? _conditional.FireRateMultiplier : 1f;

        /// <summary>猎杀本能的暴击率加成（没绑定或没选过时按 0）。</summary>
        private float ConditionalHuntCritBonus => _conditional != null ? _conditional.HuntCritBonus : 0f;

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
