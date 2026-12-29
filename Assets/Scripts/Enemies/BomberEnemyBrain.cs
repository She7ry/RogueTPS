using RogueTPS.Combat;
using RogueTPS.Fx;
using RogueTPS.Game;
using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// 自爆敌人：追到触发距离后原地引信（身体白闪），计时结束引爆，对范围内玩家造成伤害后自己死亡。
    /// 引信期间被打死不会爆炸。移动、击退仍由 EnemyController 执行。
    /// 预制体上可以预先挂好这个组件并调参数；没有的话 WaveSpawner 生成时会补上（用这里的默认值）。
    /// </summary>
    public sealed class BomberEnemyBrain : EnemyBrainBase
    {
        [Header("引信")]
        [SerializeField] private float triggerDistance = 2.2f;
        [SerializeField] private float fuseTime = 0.6f;
        [SerializeField] private float fuseFlashInterval = 0.15f;

        [Header("爆炸")]
        [SerializeField] private float explosionRadius = 4.5f;
        [SerializeField] private float explosionDamage = 25f;
        [SerializeField] private float explosionFlashSize = 2.6f;

        private bool _armed;
        private bool _exploded;
        private float _fuseTimer;
        private float _flashTimer;

        /// <summary>引信是否已点燃。</summary>
        public bool IsArmed => _armed;

        /// <summary>是否已经引爆。</summary>
        public bool HasExploded => _exploded;

        /// <summary>爆炸半径（F2 连锁恐慌等契约修正后写入）。</summary>
        public float ExplosionRadius
        {
            get => explosionRadius;
            set => explosionRadius = Mathf.Max(0.5f, value);
        }

        /// <summary>引信时长（F2 连锁恐慌等契约修正后写入）。</summary>
        public float FuseTime
        {
            get => fuseTime;
            set => fuseTime = Mathf.Max(0.05f, value);
        }

        /// <summary>按地图倍率缩放爆炸伤害（刷怪时调用一次）。</summary>
        public override void ScaleDamage(float scale)
        {
            explosionDamage *= Mathf.Max(0f, scale);
        }

        public override Vector3 Think(float dt, Transform target, out Vector3 faceDirection)
        {
            GetFlatTarget(target, out float distance, out Vector3 direction);
            faceDirection = direction;

            if (_exploded) return Vector3.zero;

            if (_armed)
            {
                float attackRate = Motor != null ? Motor.AttackRateMultiplier : 1f;
                _fuseTimer -= dt * Mathf.Max(0.05f, attackRate);
                _flashTimer -= dt;
                if (_flashTimer <= 0f)
                {
                    _flashTimer = Mathf.Max(0.02f, fuseFlashInterval);
                    if (Visual != null) Visual.PlayFlash();
                }
                if (_fuseTimer <= 0f) Explode();
                return Vector3.zero; // 引信期间站定，给玩家留逃跑窗口
            }

            if (distance <= triggerDistance)
            {
                _armed = true;
                _fuseTimer = Mathf.Max(0f, fuseTime);
                _flashTimer = 0f;
                return Vector3.zero;
            }

            return Motor != null ? Motor.GetPathVelocity(direction) : Vector3.zero;
        }

        private void Explode()
        {
            _exploded = true;

            // 表现：复用 P0 的对象池闪光，一颗标记爆心，一颗贴地标出伤害范围。
            ImpactFlash.Spawn(transform.position + Vector3.up * 1f, explosionFlashSize);
            ImpactFlash.Spawn(transform.position + Vector3.up * 0.3f, explosionRadius);

            // 只伤玩家、不伤其它敌人；按水平距离判定（和原来一样），玩家已死时不会命中。
            GameDirector explosionGame = GameDirector.Instance;
            if (explosionGame != null && explosionGame.PlayerTransform != null && explosionGame.PlayerHealth != null
                && !explosionGame.PlayerHealth.IsDead)
            {
                Vector3 delta = explosionGame.PlayerTransform.position - transform.position;
                delta.y = 0f;
                if (delta.sqrMagnitude <= explosionRadius * explosionRadius)
                {
                    explosionGame.PlayerHealth.TakeDamage(
                        explosionDamage * Mathf.Max(0f, explosionGame.PlayerHealth.ExplosionDamageTakenMultiplier),
                        explosionGame.PlayerTransform.position);
                }
            }

            // 被诱饵吸引过来引爆时，也把范围伤害结算到分身上。
            DecoyTarget decoy = DecoyTarget.Current;
            if (decoy != null && decoy.IsActive)
            {
                Vector3 toDecoy = decoy.transform.position - transform.position;
                toDecoy.y = 0f;
                if (toDecoy.magnitude <= explosionRadius) decoy.TakeDamage(explosionDamage);
            }

            // 走和被打死一样的死亡流程（Died 事件、3 秒后销毁）。
            if (Health != null) Health.Kill();
        }
    }
}
