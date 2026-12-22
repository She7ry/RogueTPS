using RogueTPS.Audio;
using RogueTPS.Characters;
using RogueTPS.Combat;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using RogueTPS.Inputs;
using UnityEngine;

namespace RogueTPS.Player
{
    /// <summary>
    /// 即时命中射击：准星固定在屏幕中心，瞄准点是屏幕中心那条射线打到的地方，子弹从枪口飞向瞄准点。
    /// </summary>
    public sealed class PlayerWeapon : MonoBehaviour
    {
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
        private float _cooldown;
        private Vector3 _aimPoint;

        /// <summary>当前瞄准点（屏幕中心射线打到的地方）。角色朝向也用它。</summary>
        public Vector3 AimPoint => _aimPoint;

        public float Damage { get => damage; set => damage = value; }
        public float FireRate { get => fireRate; set => fireRate = value; }
        public float CritChance { get => critChance; set => critChance = Mathf.Clamp01(value); }
        public int Multishot { get => multishot; set => multishot = Mathf.Max(1, value); }
        public float LifeOnKill { get => lifeOnKill; set => lifeOnKill = value; }

        // —— 武器卡会改写的三项：换枪时按 WeaponCatalog 的数值表整项覆盖 ——
        public float Range { get => range; set => range = Mathf.Max(0.5f, value); }
        public float SpreadDegrees { get => spreadDegrees; set => spreadDegrees = Mathf.Max(0f, value); }
        public float KnockbackImpulse { get => knockbackImpulse; set => knockbackImpulse = Mathf.Max(0f, value); }

        /// <summary>条件型增益叠在基础伤害上的倍率（1 = 无加成）。只由 ConditionalBuffs 写，基础伤害 Damage 不变。</summary>
        public float DamageBonusMultiplier { get; set; } = 1f;

        /// <summary>条件型增益叠在基础射速上的倍率（1 = 无加成）。只由 ConditionalBuffs 写，基础射速 FireRate 不变。</summary>
        public float FireRateBonusMultiplier { get; set; } = 1f;

        /// <summary>实际打出去的单发伤害 = Damage × 条件倍率。</summary>
        public float EffectiveDamage => damage * Mathf.Max(0f, DamageBonusMultiplier);

        /// <summary>实际射击间隔用的射速 = FireRate × 条件倍率。</summary>
        public float EffectiveFireRate => Mathf.Max(0.1f, fireRate * Mathf.Max(0f, FireRateBonusMultiplier));

        /// <summary>玩家武器打死敌人时触发（其它来源的击杀不触发）。</summary>
        public event System.Action EnemyKilled;

        /// <summary>每次扣扳机触发一次（多弹丸时也只触发一次）。冲刺 2 的机制卡可以订阅它。</summary>
        public event System.Action ShotFired;

        /// <summary>每次真的打中一个 IDamageable 时触发：参数是目标、本次伤害、是否暴击。打墙、打血包不触发。</summary>
        public event System.Action<IDamageable, float, bool> ShotHit;

        /// <summary>
        /// 按目标给伤害倍率的钩子（冲刺 2 的「持续压制」用）：返回 1 = 不改。
        /// 为 null 或目标不是敌人时按 1 处理。
        /// </summary>
        public System.Func<EnemyHealth, float> PerTargetDamageMultiplier;

        private void Awake()
        {
            _health = GetComponent<PlayerHealth>();
            if (visual == null) visual = GetComponent<CharacterVisual>();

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
                : transform.position + transform.forward * range;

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

            ShotFired?.Invoke();

            for (int i = 0; i < multishot; i++)
            {
                Vector3 dir = baseDir;
                if (multishot > 1)
                    dir = (dir + transform.right * ((i - (multishot - 1) * 0.5f) * 0.07f)).normalized;
                dir = ApplySpread(dir, spreadDegrees);

                Vector3 end = muzzle + dir * range;
                if (Physics.Raycast(muzzle, dir, out RaycastHit hit, range, hitMask, QueryTriggerInteraction.Ignore))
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
                        bool crit = isEnemy && Random.value < critChance;
                        float shotDamage = EffectiveDamage * perTarget;
                        float dealt = crit ? shotDamage * critMultiplier : shotDamage;
                        target.TakeDamage(dealt, hit.point);
                        bool killed = target.IsDead;
                        ShotHit?.Invoke(target, dealt, crit);

                        if (isEnemy)
                        {
                            DamageText.Spawn(hit.point + Vector3.up * 0.35f, dealt, crit);

                            var enemyController = hit.collider.GetComponentInParent<EnemyController>();
                            if (enemyController != null) enemyController.ApplyKnockback(dir * knockbackImpulse);

                            if (killed)
                            {
                                if (lifeOnKill > 0f && _health != null) _health.Heal(lifeOnKill);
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
            Vector3 fallback = aimRay.origin + aimRay.direction * range;

            // 镜头在角色身后，镜头和角色之间的命中一律忽略。
            float skip = Vector3.Distance(aimCamera.transform.position, transform.position);
            RaycastHit[] hits = Physics.RaycastAll(aimRay, range, hitMask, QueryTriggerInteraction.Ignore);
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
    }
}
