using System.Collections.Generic;
using RogueTPS.Fx;
using UnityEngine;

namespace RogueTPS.Combat
{
    /// <summary>
    /// 子母弹头的子弹：从母爆炸点向外飞出一小段，命中敌人 / 障碍或到射程后引爆。
    /// 深度上限 1（母爆炸 → 子子弹），子子弹不再分裂；同一次母爆炸的所有子弹共享去重集合，
    /// 保证单个目标一次母爆炸最多结算 1 次子母伤害（直击目标本身已被排除）。
    /// </summary>
    public sealed class ClusterBomblet : MonoBehaviour
    {
        /// <summary>最大递归深度：母爆炸（0）产生的子弹（1）不能再产生子弹。</summary>
        public const int MaxDepth = 1;
        public const int DefaultChildCount = 3;
        public const float DirectDamageRatio = 0.35f;
        public const float SplashRadius = 1.5f;
        /// <summary>小溅射比例：相对该颗子弹的 35% 直击伤害再取 30%。</summary>
        public const float SplashRatio = 0.30f;
        public const float Speed = 22f;
        public const float MaxDistance = 10f;
        public const float IdleLifetime = 0.8f;

        private static readonly Color BombletColor = new Color(1f, 0.72f, 0.2f, 1f);

        /// <summary>一次母爆炸共享的伤害与去重账本。</summary>
        private sealed class ExplosionContext
        {
            public readonly float WeaponDamage;
            public readonly HashSet<IDamageable> HitTargets = new HashSet<IDamageable>();

            public ExplosionContext(float weaponDamage)
            {
                WeaponDamage = weaponDamage;
            }
        }

        private ExplosionContext _context;
        private Vector3 _direction;
        private int _depth;
        private float _traveled;
        private float _age;
        private bool _detonated;

        /// <summary>本次子弹的递归深度（1 = 子子弹，不再分裂）。</summary>
        public int Depth => _depth;

        /// <summary>是否已经引爆（测试观察用）。</summary>
        public bool HasDetonated => _detonated;

        /// <summary>
        /// 在母爆炸点释放一簇子母弹：count 颗沿水平面扇形散开。
        /// depth 必须小于 MaxDepth，depth + 1 的子子弹不能再调用本方法。
        /// </summary>
        public static void SpawnBurst(Vector3 center, Vector3 forward, float weaponDamage,
            IEnumerable<IDamageable> excluded = null, int count = DefaultChildCount, int depth = 0, float spreadDegrees = 40f)
        {
            if (weaponDamage <= 0f || count <= 0) return;
            if (depth >= MaxDepth) return; // 深度上限：子子弹不再分裂

            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();

            var context = new ExplosionContext(weaponDamage);
            if (excluded != null)
            {
                foreach (IDamageable target in excluded)
                {
                    if (target != null) context.HitTargets.Add(target);
                }
            }

            for (int i = 0; i < count; i++)
            {
                float t = count <= 1 ? 0.5f : i / (float)(count - 1);
                float angle = Mathf.Lerp(-spreadDegrees, spreadDegrees, t);
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * forward;
                Vector3 spawn = center + dir * 0.35f;
                CreateInstance(spawn, dir, context, depth + 1);
            }
        }

        private static void CreateInstance(Vector3 position, Vector3 direction, ExplosionContext context, int depth)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "ClusterBomblet";
            go.transform.position = position;
            go.transform.localScale = Vector3.one * 0.22f;
            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = FxMaterials.Unlit(BombletColor);

            ClusterBomblet bomblet = go.AddComponent<ClusterBomblet>();
            bomblet._context = context;
            bomblet._direction = direction.normalized;
            bomblet._depth = depth;
        }

        private void Update()
        {
            if (_detonated || _context == null) return;

            // timeScale == 0（选卡）时暂停，和其余玩法时间一致。
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;

            _age += dt;
            if (_age >= IdleLifetime)
            {
                Detonate(transform.position, null);
                return;
            }

            float step = Speed * dt;
            float remaining = MaxDistance - _traveled;
            if (step >= remaining) step = Mathf.Max(0f, remaining);

            int mask = ~0;
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) mask &= ~(1 << playerLayer);

            Vector3 from = transform.position;
            if (step > 0f && Physics.Raycast(from, _direction, out RaycastHit hit, step, mask, QueryTriggerInteraction.Ignore))
            {
                IDamageable target = hit.collider != null ? hit.collider.GetComponentInParent<IDamageable>() : null;
                Detonate(hit.point, target);
                return;
            }

            transform.position = from + _direction * step;
            _traveled += step;
            if (_traveled >= MaxDistance - 0.001f) Detonate(transform.position, null);
        }

        /// <summary>引爆这一颗子弹：直击目标 35% 武器伤害 + 1.5 m 小溅射（30% 子弹直击），同一母爆炸去重。</summary>
        private void Detonate(Vector3 point, IDamageable directTarget)
        {
            if (_detonated || _context == null) return;
            _detonated = true;

            if (_depth > MaxDepth)
            {
                Destroy(gameObject);
                return;
            }

            float directDamage = _context.WeaponDamage * DirectDamageRatio;
            if (directTarget != null && !directTarget.IsDead && _context.HitTargets.Add(directTarget))
            {
                directTarget.TakeDamage(directDamage, point);
            }

            if (directDamage > 0f)
            {
                var splashTargets = new HashSet<IDamageable>();
                AreaDamage.Collect(point, SplashRadius, AreaDamage.EnemyLayerMask, splashTargets);
                float splashDamage = directDamage * SplashRatio;
                foreach (IDamageable target in splashTargets)
                {
                    if (target == null || target.IsDead) continue;
                    if (!_context.HitTargets.Add(target)) continue; // 同一次母爆炸每个目标最多 1 次子母伤害
                    target.TakeDamage(splashDamage, point);
                }
            }

            ImpactFlash.Spawn(point, 0.7f);
            Destroy(gameObject);
        }
    }
}
