using System.Collections.Generic;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using UnityEngine;

namespace RogueTPS.Combat
{
    /// <summary>
    /// 超频「回旋飞刃」的飞行物：向前飞到最大距离或命中 3 个敌人后，飞回玩家当前位置并销毁。
    /// 去程与回程对同一敌人各最多命中 1 次；每次命中直接走 EnemyHealth.TakeDamage，
    /// 不回调 PlayerWeapon.ShotHit / EnemyKilled，避免超频递归。
    /// </summary>
    public sealed class BoomerangBlade : MonoBehaviour
    {
        public const float HitRadius = 0.55f;
        public const float Speed = 24f;
        public const float CatchRadius = 0.6f;
        public const float MaxLifetime = 6f;
        public const int MaxOutboundHits = 3;
        public const float DamageRatio = 0.75f;
        public const float RangeMultiplier = 2.2f;
        private const float ReturnHeightOffset = 0.9f;

        private static readonly Color BladeColor = new Color(0.42f, 0.88f, 1f, 1f);

        private readonly HashSet<IDamageable> _outboundHits = new HashSet<IDamageable>();
        private readonly HashSet<IDamageable> _inboundHits = new HashSet<IDamageable>();

        private Transform _owner;
        private Vector3 _origin;
        private Vector3 _forward;
        private float _maxDistance;
        private float _traveled;
        private float _damage;
        private float _critChance;
        private float _critMultiplier;
        private float _age;
        private bool _returning;
        private bool _destroyed;

        /// <summary>是否已经进入回程。</summary>
        public bool IsReturning => _returning;

        /// <summary>去程已命中的不同目标数。</summary>
        public int OutboundHitCount => _outboundHits.Count;

        /// <summary>回程已命中的不同目标数。</summary>
        public int InboundHitCount => _inboundHits.Count;

        /// <summary>单次命中基础伤害（未计暴击）。</summary>
        public float Damage => _damage;

        /// <summary>最远飞行距离（米）。</summary>
        public float MaxDistance => _maxDistance;

        /// <summary>持有者（用于回程追踪玩家的当前位置）。</summary>
        public Transform Owner => _owner;

        /// <summary>掷出一柄回旋飞刃。</summary>
        public static BoomerangBlade Spawn(Vector3 origin, Vector3 forward, float maxDistance, float damage,
            float critChance = 0f, float critMultiplier = 2f, Transform owner = null)
        {
            if (damage <= 0f || maxDistance <= 0f) return null;

            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "BoomerangBlade";
            go.transform.position = origin;
            go.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            go.transform.localScale = new Vector3(0.55f, 0.08f, 0.95f);

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = FxMaterials.Unlit(BladeColor);

            BoomerangBlade blade = go.AddComponent<BoomerangBlade>();
            blade._owner = owner;
            blade._origin = origin;
            blade._forward = forward;
            blade._maxDistance = maxDistance;
            blade._damage = damage;
            blade._critChance = Mathf.Clamp01(critChance);
            blade._critMultiplier = Mathf.Max(1f, critMultiplier);
            return blade;
        }

        private void Update()
        {
            if (_destroyed) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;

            _age += dt;
            if (_age >= MaxLifetime)
            {
                DestroyBlade();
                return;
            }

            transform.Rotate(Vector3.up, 720f * dt, Space.World);

            if (!_returning)
            {
                float remaining = _maxDistance - _traveled;
                float step = Mathf.Min(Speed * dt, Mathf.Max(0f, remaining));
                Vector3 from = transform.position;
                Vector3 to = _origin + _forward * (_traveled + step);
                ScanHits(from, to, _outboundHits, _forward, step);
                _traveled += step;
                transform.position = to;
                if (_traveled >= _maxDistance - 0.001f || _outboundHits.Count >= MaxOutboundHits)
                {
                    _returning = true;
                }
                return;
            }

            if (_owner == null)
            {
                DestroyBlade();
                return;
            }

            Vector3 target = _owner.position + Vector3.up * ReturnHeightOffset;
            Vector3 toOwner = target - transform.position;
            float distance = toOwner.magnitude;
            if (distance <= CatchRadius)
            {
                DestroyBlade();
                return;
            }

            Vector3 direction = toOwner / distance;
            float returnStep = Mathf.Min(Speed * dt, distance);
            Vector3 start = transform.position;
            Vector3 end = start + direction * returnStep;
            ScanHits(start, end, _inboundHits, direction, returnStep);
            transform.position = end;

            if (Vector3.Distance(end, target) <= CatchRadius)
            {
                DestroyBlade();
                return;
            }
            if (_owner == null)
            {
                DestroyBlade();
            }
        }

        private void ScanHits(Vector3 from, Vector3 to, HashSet<IDamageable> hitSet,
            Vector3 direction, float distance)
        {
            int mask = ~0;
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) mask &= ~(1 << playerLayer);

            if (distance > 0.0001f)
            {
                RaycastHit[] hits = Physics.SphereCastAll(from, HitRadius, direction, distance, mask,
                    QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits.Length; i++)
                {
                    Collider hitCollider = hits[i].collider;
                    if (!IsValidCollider(hitCollider)) continue;
                    IDamageable target = hitCollider.GetComponentInParent<IDamageable>();
                    if (target == null || target.IsDead) continue;
                    if (!hitSet.Add(target)) continue;
                    Vector3 point = hits[i].point.sqrMagnitude > 0.0001f
                        ? hits[i].point
                        : target is Component component ? component.transform.position : to;
                    ApplyHit(target, point);
                }
            }

            Collider[] overlaps = Physics.OverlapSphere(to, HitRadius, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < overlaps.Length; i++)
            {
                Collider overlap = overlaps[i];
                if (!IsValidCollider(overlap)) continue;
                IDamageable target = overlap.GetComponentInParent<IDamageable>();
                if (target == null || target.IsDead) continue;
                if (!hitSet.Add(target)) continue;
                Vector3 point = target is Component component ? component.transform.position : to;
                ApplyHit(target, point);
            }
        }

        private bool IsValidCollider(Collider hitCollider)
        {
            if (hitCollider == null) return false;
            if (_owner == null) return true;
            Transform t = hitCollider.transform;
            return t != _owner && !t.IsChildOf(_owner);
        }

        private void ApplyHit(IDamageable target, Vector3 point)
        {
            bool crit = _critChance > 0f && Random.value < _critChance;
            float dealt = crit ? _damage * _critMultiplier : _damage;
            if (target is EnemyHealth enemy)
            {
                enemy.TakeDamage(dealt, point, DamageSourceTag.Weapon, crit);
                DamageText.Spawn(point + Vector3.up * 0.35f, dealt, crit);
            }
            else
            {
                target.TakeDamage(dealt, point);
            }
            ImpactFlash.Spawn(point, 0.16f);
        }

        private void DestroyBlade()
        {
            if (_destroyed) return;
            _destroyed = true;
            Destroy(gameObject);
        }
    }
}
