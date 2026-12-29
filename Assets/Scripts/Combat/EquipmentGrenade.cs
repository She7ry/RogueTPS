using System.Collections.Generic;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using UnityEngine;

namespace RogueTPS.Combat
{
    /// <summary>
    /// 集束手雷：向准星落点直线飞行，碰到障碍或到达落点后爆炸（4.5 米 300% 伤害），
    /// 再向水平面 5 个方向射出子弹各造成 80% 伤害（同一次爆炸每颗子弹只结算一次、同目标只中一次）。
    /// 派生伤害直接走 EnemyHealth.TakeDamage，不触发 PlayerWeapon 的 ShotHit / EnemyKilled。
    /// </summary>
    public sealed class EquipmentGrenade : MonoBehaviour
    {
        public const float ExplosionRadius = 4.5f;
        public const float ExplosionDamageRatio = 3f;
        public const int ShardCount = 5;
        public const float ShardDamageRatio = 0.8f;
        public const float Speed = 24f;
        public const float ShardSpeed = 22f;
        public const float MaxFlightDistance = 30f;
        public const float ShardMaxDistance = 12f;
        public const float ShardRadius = 0.16f;

        private static readonly Color GrenadeColor = new Color(1f, 0.55f, 0.18f, 1f);

        private sealed class Shard
        {
            public GameObject Visual;
            public Vector3 Position;
            public Vector3 Direction;
            public float Traveled;
            public bool Active;
        }

        private float _weaponDamage;
        private int _shardCount = ShardCount;
        private Vector3 _target;
        private Vector3 _direction;
        private float _traveled;
        private bool _exploded;
        private float _shardAge;
        private readonly List<Shard> _shards = new List<Shard>();
        private readonly HashSet<IDamageable> _shardHits = new HashSet<IDamageable>();

        /// <summary>向 target 投掷一颗手雷。weaponDamage 是已乘装备输出倍率的武器单发伤害基数。</summary>
        public static EquipmentGrenade Throw(Vector3 origin, Vector3 target, float weaponDamage, int extraBomblets = 0)
        {
            if (weaponDamage <= 0f) return null;

            Vector3 delta = target - origin;
            if (delta.sqrMagnitude < 0.01f) delta = Vector3.forward;
            float distance = Mathf.Min(delta.magnitude, MaxFlightDistance);

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "EquipmentGrenade";
            go.transform.position = origin;
            go.transform.localScale = Vector3.one * 0.22f;
            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = FxMaterials.Unlit(GrenadeColor);

            EquipmentGrenade grenade = go.AddComponent<EquipmentGrenade>();
            grenade._weaponDamage = weaponDamage;
            grenade._shardCount = Mathf.Max(1, ShardCount + Mathf.Max(0, extraBomblets));
            grenade._direction = delta.normalized;
            grenade._target = origin + grenade._direction * distance;
            return grenade;
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return; // timeScale == 0：暂停

            if (_exploded)
            {
                TickShards(dt);
                return;
            }

            float step = Speed * dt;
            float remaining = Vector3.Distance(transform.position, _target);
            if (step >= remaining)
            {
                Explode(_target);
                return;
            }

            int mask = ~0;
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) mask &= ~(1 << playerLayer);

            Vector3 from = transform.position;
            if (Physics.Raycast(from, _direction, out RaycastHit hit, step + 0.05f, mask, QueryTriggerInteraction.Ignore))
            {
                Explode(hit.point);
                return;
            }

            transform.position = from + _direction * step;
            _traveled += step;
            if (_traveled >= MaxFlightDistance) Explode(transform.position);
        }

        private void Explode(Vector3 point)
        {
            if (_exploded) return;
            _exploded = true;

            ImpactFlash.Spawn(point, 2.4f);
            EquipmentFx.SpawnRing(point, ExplosionRadius, GrenadeColor, 0.25f);

            AreaDamage.Apply(point, ExplosionRadius, _weaponDamage * ExplosionDamageRatio, DamageTarget.Enemies,
                source: DamageSourceTag.Explosion);

            Vector3 forward = _direction;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();
            for (int i = 0; i < _shardCount; i++)
            {
                float angle = 360f * i / _shardCount;
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * forward;
                GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                visual.name = "GrenadeShard";
                visual.transform.position = point;
                visual.transform.localScale = Vector3.one * ShardRadius * 2f;
                Collider collider = visual.GetComponent<Collider>();
                if (collider != null)
                {
                    collider.enabled = false;
                    Destroy(collider);
                }
                MeshRenderer renderer = visual.GetComponent<MeshRenderer>();
                if (renderer != null) renderer.sharedMaterial = FxMaterials.Unlit(GrenadeColor);
                _shards.Add(new Shard
                {
                    Visual = visual,
                    Position = point,
                    Direction = dir,
                    Active = true,
                });
            }

            // 手雷本体只负责飞行，爆炸后本体隐藏（子弹持续约半秒）。
            MeshRenderer selfRenderer = GetComponent<MeshRenderer>();
            if (selfRenderer != null) selfRenderer.enabled = false;
        }

        private void TickShards(float dt)
        {
            if (_shards.Count == 0)
            {
                Destroy(gameObject);
                return;
            }

            _shardAge += dt;
            float step = ShardSpeed * dt;
            int mask = ~0;
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) mask &= ~(1 << playerLayer);

            bool anyActive = false;
            for (int i = 0; i < _shards.Count; i++)
            {
                Shard shard = _shards[i];
                if (!shard.Active) continue;

                float remaining = ShardMaxDistance - shard.Traveled;
                float move = Mathf.Min(step, remaining);
                if (move > 0f && Physics.Raycast(shard.Position, shard.Direction, out RaycastHit hit, move, mask, QueryTriggerInteraction.Ignore))
                {
                    IDamageable target = hit.collider != null ? hit.collider.GetComponentInParent<IDamageable>() : null;
                    if (target != null && !target.IsDead && _shardHits.Add(target))
                    {
                        if (target is EnemyHealth shardEnemy)
                        {
                            shardEnemy.TakeDamage(_weaponDamage * ShardDamageRatio, hit.point, DamageSourceTag.Explosion, false);
                        }
                        else
                        {
                            target.TakeDamage(_weaponDamage * ShardDamageRatio, hit.point);
                        }
                    }
                    ImpactFlash.Spawn(hit.point, 0.45f);
                    DeactivateShard(shard);
                    continue;
                }

                shard.Position += shard.Direction * move;
                shard.Traveled += move;
                if (shard.Visual != null) shard.Visual.transform.position = shard.Position;
                if (shard.Traveled >= ShardMaxDistance - 0.001f)
                {
                    DeactivateShard(shard);
                    continue;
                }
                anyActive = true;
            }

            // 子弹都消失或超时（防极端情况卡住）后销毁手雷对象。
            if (!anyActive || _shardAge > 2f) Destroy(gameObject);
        }

        private void DeactivateShard(Shard shard)
        {
            shard.Active = false;
            if (shard.Visual != null)
            {
                Destroy(shard.Visual);
                shard.Visual = null;
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _shards.Count; i++)
            {
                if (_shards[i].Visual != null) Destroy(_shards[i].Visual);
            }
            _shards.Clear();
        }
    }
}
