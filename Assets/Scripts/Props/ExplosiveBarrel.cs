using System.Collections.Generic;
using RogueTPS.Audio;
using RogueTPS.Combat;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// 爆炸桶：累计受到 damageToExplode 伤害后爆炸，对 explosionRadius 内的敌人各扣一次 explosionDamage，然后销毁自己。
    /// 受击入口是 TakeDamage(float)：武器线命中非敌人时需要调用它（见交付说明的接口需求）。
    /// </summary>
    public sealed class ExplosiveBarrel : MonoBehaviour, IDamageable
    {
        [SerializeField] private float damageToExplode = 30f;
        [SerializeField] private float explosionRadius = 5f;
        [SerializeField] private float explosionDamage = 60f;
        [SerializeField] private LayerMask enemyMask = ~0;

        private readonly List<EnemyHealth> _hitBuffer = new List<EnemyHealth>();
        private Collider _collider;
        private bool _exploded;

        /// <summary>是否已经爆炸。</summary>
        public bool IsExploded => _exploded;

        /// <summary>IDamageable：爆炸桶的"死亡"就是已经爆炸。</summary>
        public bool IsDead => _exploded;

        /// <summary>已经累计受到的伤害。</summary>
        public float DamageTaken { get; private set; }

        private void Awake()
        {
            _collider = GetComponent<Collider>();
        }

        /// <summary>受击入口：武器线和范围伤害都走这里。返回本次计入的伤害；已经爆炸或伤害不为正时返回 0。</summary>
        public float TakeDamage(float amount, Vector3 hitPoint)
        {
            if (_exploded || amount <= 0f) return 0f;
            DamageTaken += amount;
            SfxPlayer.PlayHit();
            if (DamageTaken >= damageToExplode) Explode();
            return amount;
        }

        /// <summary>不带命中点的受击入口（迁移期保留）：转调 TakeDamage(float, Vector3)。</summary>
        public void TakeDamage(float amount)
        {
            TakeDamage(amount, transform.position);
        }

        /// <summary>立刻爆炸。已经爆炸过时什么也不做。</summary>
        public void Explode()
        {
            if (_exploded) return;
            _exploded = true;
            PropStats.BarrelExplosions++;

            Vector3 center = _collider != null ? _collider.bounds.center : transform.position;
            if (_collider != null) _collider.enabled = false;

            PropStats.EnemiesDamagedByExplosions += DamageEnemies(center);
            ImpactFlash.Spawn(center, explosionRadius * 0.4f);
            Destroy(gameObject);
        }

        private int DamageEnemies(Vector3 center)
        {
            Collider[] hits = Physics.OverlapSphere(center, Mathf.Max(0f, explosionRadius), enemyMask, QueryTriggerInteraction.Ignore);
            _hitBuffer.Clear();
            int count = 0;
            foreach (Collider hit in hits)
            {
                if (hit == null) continue;

                // 一个敌人可能有多个碰撞体：同一个敌人同一次爆炸只扣一次。
                EnemyHealth enemy = hit.GetComponentInParent<EnemyHealth>();
                if (enemy == null || enemy.IsDead || _hitBuffer.Contains(enemy)) continue;
                _hitBuffer.Add(enemy);
                enemy.TakeDamage(explosionDamage, enemy.transform.position);
                count++;
            }
            return count;
        }
    }
}
