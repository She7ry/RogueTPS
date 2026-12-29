using System.Collections.Generic;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using UnityEngine;

namespace RogueTPS.Combat
{
    /// <summary>
    /// 超频「子母地毯」的小炸弹：在落点上方出现，延迟 0.35 秒落地后以 1.8 米范围造成母弹 45% 伤害。
    /// 自身不带碰撞体、伤害直接走 TakeDamage(DamageSourceTag.Splash)，不触发 ShotHit / 超频递归。
    /// </summary>
    public sealed class OverclockBomblet : MonoBehaviour
    {
        public const int CarpetBombCount = 6;
        public const float CarpetRadius = 6f;
        public const float LandingDelay = 0.35f;
        public const float BlastRadius = 1.8f;
        public const float DamageRatio = 0.45f;
        public const float SpawnHeight = 4f;
        public const float MaxLifetime = 3f;

        private static readonly Color BombletColor = new Color(1f, 0.58f, 0.18f, 1f);

        private Vector3 _startPoint;
        private Vector3 _landingPoint;
        private float _weaponDamage;
        private float _delay = LandingDelay;
        private float _elapsed;
        private float _age;
        private bool _detonated;

        /// <summary>是否已经落地起爆（测试观察用）。</summary>
        public bool HasDetonated => _detonated;

        /// <summary>目标落点（世界坐标）。</summary>
        public Vector3 LandingPoint => _landingPoint;

        /// <summary>
        /// 子母地毯入口：在 center 周围 6 米内随机取 6 个落点，各生成一枚空中下落的小炸弹。
        /// </summary>
        public static void SpawnCarpet(Vector3 center, float weaponDamage, int count = CarpetBombCount)
        {
            if (weaponDamage <= 0f || count <= 0) return;

            for (int i = 0; i < count; i++)
            {
                Vector2 circle = Random.insideUnitCircle * CarpetRadius;
                Vector3 landing = center + new Vector3(circle.x, 0f, circle.y);
                Vector3 start = center + Vector3.up * SpawnHeight
                    + new Vector3(circle.x * 0.25f, 0f, circle.y * 0.25f);
                Spawn(start, landing, weaponDamage, LandingDelay);
            }
        }

        /// <summary>在指定落点上方生成一枚默认下落的小炸弹。</summary>
        public static OverclockBomblet Spawn(Vector3 landingPoint, float weaponDamage, float delay = LandingDelay)
        {
            return Spawn(landingPoint + Vector3.up * SpawnHeight, landingPoint, weaponDamage, delay);
        }

        /// <summary>从 startPoint 抛物线落向 landingPoint，delay 秒后起爆。</summary>
        public static OverclockBomblet Spawn(Vector3 startPoint, Vector3 landingPoint,
            float weaponDamage, float delay = LandingDelay)
        {
            if (weaponDamage <= 0f) return null;

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "OverclockBomblet";
            go.transform.position = startPoint;
            go.transform.localScale = Vector3.one * 0.28f;

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = FxMaterials.Unlit(BombletColor);

            OverclockBomblet bomblet = go.AddComponent<OverclockBomblet>();
            bomblet._startPoint = startPoint;
            bomblet._landingPoint = landingPoint;
            bomblet._weaponDamage = weaponDamage;
            bomblet._delay = Mathf.Max(0.01f, delay);
            return bomblet;
        }

        private void Update()
        {
            if (_detonated) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            _age += dt;
            if (_age >= MaxLifetime)
            {
                Destroy(gameObject);
                return;
            }

            _elapsed += dt;
            float t = Mathf.Clamp01(_elapsed / _delay);
            Vector3 position = Vector3.Lerp(_startPoint, _landingPoint, t);
            position.y += Mathf.Sin(t * Mathf.PI) * 0.8f;
            transform.position = position;

            if (t >= 1f) Detonate();
        }

        private void Detonate()
        {
            if (_detonated) return;
            _detonated = true;

            float damage = _weaponDamage * DamageRatio;
            if (damage > 0f)
            {
                var targets = new HashSet<IDamageable>();
                AreaDamage.Collect(_landingPoint, BlastRadius, AreaDamage.EnemyLayerMask, targets);
                foreach (IDamageable target in targets)
                {
                    if (target == null || target.IsDead) continue;
                    Vector3 point = target is Component component ? component.transform.position : _landingPoint;
                    if (target is EnemyHealth enemy)
                    {
                        enemy.TakeDamage(damage, point, DamageSourceTag.Splash, false);
                    }
                    else
                    {
                        target.TakeDamage(damage, point);
                    }
                }
            }

            ImpactFlash.Spawn(_landingPoint, 0.9f);
            Destroy(gameObject);
        }
    }
}
