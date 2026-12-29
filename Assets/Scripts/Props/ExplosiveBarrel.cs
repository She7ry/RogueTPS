using RogueTPS.Audio;
using RogueTPS.Combat;
using RogueTPS.Fx;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// 爆炸桶：累计受到 damageToExplode 伤害后爆炸，对 explosionRadius 内的敌人各扣一次 explosionDamage，然后销毁自己。
    /// 受击入口是 IDamageable.TakeDamage(float, Vector3)：武器命中路由和范围伤害都走它。
    /// </summary>
    public sealed class ExplosiveBarrel : MonoBehaviour, IDamageable
    {
        [SerializeField] private float damageToExplode = 30f;
        [SerializeField] private float explosionRadius = 5f;
        [SerializeField] private float explosionDamage = 60f;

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

        /// <summary>立刻爆炸。已经爆炸过时什么也不做。</summary>
        public void Explode()
        {
            if (_exploded) return;
            _exploded = true;
            PropStats.BarrelExplosions++;

            Vector3 center = _collider != null ? _collider.bounds.center : transform.position;
            if (_collider != null) _collider.enabled = false;

            PropStats.EnemiesDamagedByExplosions += AreaDamage.Apply(center, explosionRadius, explosionDamage, DamageTarget.Enemies,
                source: DamageSourceTag.Explosion);
            ImpactFlash.Spawn(center, explosionRadius * 0.4f);
            Destroy(gameObject);
        }
    }
}
