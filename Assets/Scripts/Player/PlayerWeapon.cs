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
    /// 数值走 WeaponStatModel 的四层模型：基础值 × (1 + 通用) × (1 + 专有[当前类别]) × 条件倍率。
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

        /// <summary>当前瞄准点（屏幕中心射线打到的地方）。角色朝向也用它。</summary>
        public Vector3 AimPoint => _aimPoint;

        /// <summary>当前武器的类别（专有增益按它分槽）。</summary>
        public WeaponType CurrentWeaponType => Stats.CurrentType;

        // —— 迁移期保留的"基础值读写"包装：读当前基础值；写会改写当前基础数值表里的那一项。冲刺 0 收尾后删除 setter。——
        public float Damage { get => BaseDamage; set => OverrideBase(value, null, null, null, null); }
        public float FireRate { get => BaseFireRate; set => OverrideBase(null, value, null, null, null); }
        public float CritChance { get => critChance; set { critChance = Mathf.Clamp01(value); ApplyIntrinsic(); } }
        public int Multishot { get => multishot; set { multishot = Mathf.Max(1, value); ApplyIntrinsic(); } }
        public float LifeOnKill { get => lifeOnKill; set { lifeOnKill = value; ApplyIntrinsic(); } }
        public float Range { get => BaseRange; set => OverrideBase(null, null, Mathf.Max(0.5f, value), null, null); }
        public float SpreadDegrees { get => BaseSpread; set => OverrideBase(null, null, null, Mathf.Max(0f, value), null); }
        public float KnockbackImpulse { get => BaseKnockback; set => OverrideBase(null, null, null, null, Mathf.Max(0f, value)); }

        /// <summary>兼容旧代码的只读视图：条件型增益对伤害的倍率（1 = 无加成）。实际值来自 ConditionalBuffs。</summary>
        public float DamageBonusMultiplier => ConditionalDamageMultiplier;

        /// <summary>兼容旧代码的只读视图：条件型增益对射速的倍率（1 = 无加成）。实际值来自 ConditionalBuffs。</summary>
        public float FireRateBonusMultiplier => ConditionalFireRateMultiplier;

        /// <summary>实际打出去的单发伤害 = 模型伤害 × 条件倍率。</summary>
        public float EffectiveDamage => Stats.Damage * ConditionalDamageMultiplier;

        /// <summary>实际射击间隔用的射速 = 模型射速 × 条件倍率。</summary>
        public float EffectiveFireRate => Mathf.Max(0.1f, Stats.FireRate * ConditionalFireRateMultiplier);

        /// <summary>实际暴击率。</summary>
        public float EffectiveCritChance => Stats.CritChance;

        /// <summary>实际每次开火的弹丸数。</summary>
        public int EffectiveMultishot => Stats.Multishot;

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

        /// <summary>每次真的打中一个 IDamageable 时触发：参数是目标、本次伤害、是否暴击。打墙、打血包不触发。</summary>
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

        public bool HasExclusiveModifier(WeaponType type)
        {
            return Stats.HasExclusive(type);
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
            Vector3 muzzle = transform.TransformPoint(muzzleOffset);
            Vector3 baseDir = _aimPoint - muzzle;
            if (baseDir.sqrMagnitude < 0.01f) baseDir = transform.forward;
            baseDir.Normalize();

            int pellets = EffectiveMultishot;
            float spread = EffectiveSpreadDegrees;
            float shotRange = EffectiveRange;

            ShotFired?.Invoke();

            for (int i = 0; i < pellets; i++)
            {
                Vector3 dir = baseDir;
                if (pellets > 1)
                    dir = (dir + transform.right * ((i - (pellets - 1) * 0.5f) * 0.07f)).normalized;
                dir = ApplySpread(dir, spread);

                Vector3 end = muzzle + dir * shotRange;
                if (Physics.Raycast(muzzle, dir, out RaycastHit hit, shotRange, hitMask, QueryTriggerInteraction.Ignore))
                {
                    end = hit.point;

                    // 命中路由只认接口：敌人、爆炸桶都走这一条；墙和血包没有 IDamageable，不结算伤害。
                    IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
                    if (target != null && !target.IsDead)
                    {
                        bool isEnemy = target is EnemyHealth;
                        float perTarget = isEnemy && PerTargetDamageMultiplier != null
                            ? PerTargetDamageMultiplier((EnemyHealth)target)
                            : 1f;
                        bool crit = isEnemy && Random.value < EffectiveCritChance;
                        float shotDamage = EffectiveDamage * perTarget;
                        float dealt = crit ? shotDamage * critMultiplier : shotDamage;
                        target.TakeDamage(dealt, hit.point);
                        bool killed = target.IsDead;
                        ShotHit?.Invoke(target, dealt, crit);

                        if (isEnemy)
                        {
                            DamageText.Spawn(hit.point + Vector3.up * 0.35f, dealt, crit);

                            var enemyController = hit.collider.GetComponentInParent<EnemyController>();
                            if (enemyController != null) enemyController.ApplyKnockback(dir * EffectiveKnockbackImpulse);

                            if (killed)
                            {
                                if (EffectiveLifeOnKill > 0f && _health != null) _health.Heal(EffectiveLifeOnKill);
                                EnemyKilled?.Invoke();
                            }
                        }
                    }
                    ImpactFlash.Spawn(hit.point - dir * 0.05f, 0.12f);
                }
                Tracer.Spawn(muzzle, end);
            }

            ImpactFlash.Spawn(muzzle + baseDir * 0.15f, 0.22f);
            if (visual != null) visual.PlayShoot();
            SfxPlayer.PlayShoot();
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

        /// <summary>数值模型；Awake 之前被读到时按预制体字段现搭一份，保证任何时候都不会空引用。</summary>
        private WeaponStatModel Stats
        {
            get
            {
                if (_stats == null) BuildStats();
                return _stats;
            }
        }

        /// <summary>用预制体上的序列化字段搭一张无名基础数值表兜底（Player.prefab 的值和 WeaponCatalog 的 AK 行一致）。</summary>
        private void BuildStats()
        {
            _stats = new WeaponStatModel();
            _stats.SetIntrinsic(critChance, multishot, lifeOnKill);
            _stats.ApplyBase(new WeaponDefinition(FallbackWeaponName, FallbackWeaponTitle, damage, fireRate, range,
                spreadDegrees, knockbackImpulse, UpgradeRarity.Common));
        }

        private float BaseDamage => _stats != null && _stats.Base != null ? _stats.Base.Damage : damage;
        private float BaseFireRate => _stats != null && _stats.Base != null ? _stats.Base.FireRate : fireRate;
        private float BaseRange => _stats != null && _stats.Base != null ? _stats.Base.Range : range;
        private float BaseSpread => _stats != null && _stats.Base != null ? _stats.Base.SpreadDegrees : spreadDegrees;
        private float BaseKnockback => _stats != null && _stats.Base != null ? _stats.Base.KnockbackImpulse : knockbackImpulse;

        private void ApplyIntrinsic()
        {
            if (_stats != null) _stats.SetIntrinsic(critChance, multishot, lifeOnKill);
        }

        /// <summary>改写当前基础数值表里的一项或几项（保留武器名、类别和稀有度）。</summary>
        private void OverrideBase(float? damageValue, float? fireRateValue, float? rangeValue, float? spreadValue, float? knockbackValue)
        {
            if (_stats == null) return;
            WeaponDefinition b = _stats.Base;
            _stats.ApplyBase(new WeaponDefinition(
                b != null ? b.Name : FallbackWeaponName,
                b != null ? b.Title : FallbackWeaponTitle,
                damageValue ?? BaseDamage,
                fireRateValue ?? BaseFireRate,
                rangeValue ?? BaseRange,
                spreadValue ?? BaseSpread,
                knockbackValue ?? BaseKnockback,
                b != null ? b.Rarity : UpgradeRarity.Common,
                b != null ? b.WeaponType : WeaponType.Undefined));
        }
    }
}
