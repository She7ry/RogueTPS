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

        public override Vector3 Think(float dt, Transform target, out Vector3 faceDirection)
        {
            GetFlatTarget(target, out float distance, out Vector3 direction);
            faceDirection = direction;

            if (_exploded) return Vector3.zero;

            if (_armed)
            {
                _fuseTimer -= dt;
                _flashTimer -= dt;
                if (_flashTimer <= 0f)
                {
                    _flashTimer = Mathf.Max(0.02f, fuseFlashInterval);
                    if (Visual != null) Visual.PlayFlash();
                }
                if (_fuseTimer <= 0f) Explode(target);
                return Vector3.zero; // 引信期间站定，给玩家留逃跑窗口
            }

            if (distance <= triggerDistance)
            {
                _armed = true;
                _fuseTimer = Mathf.Max(0f, fuseTime);
                _flashTimer = 0f;
                return Vector3.zero;
            }

            return Motor != null ? Motor.GetChaseVelocity(direction) : Vector3.zero;
        }

        private void Explode(Transform target)
        {
            _exploded = true;

            // 表现：复用 P0 的对象池闪光，一颗标记爆心，一颗贴地标出伤害范围。
            ImpactFlash.Spawn(transform.position + Vector3.up * 1f, explosionFlashSize);
            ImpactFlash.Spawn(transform.position + Vector3.up * 0.3f, explosionRadius);

            GameDirector game = GameDirector.Instance;
            if (game != null && game.PlayerHealth != null && target != null && !game.PlayerHealth.IsDead)
            {
                Vector3 to = target.position - transform.position;
                to.y = 0f;
                if (to.magnitude <= explosionRadius) game.PlayerHealth.TakeDamage(explosionDamage);
            }

            // 走和被打死一样的死亡流程（Died 事件、3 秒后销毁）。
            if (Health != null) Health.Kill();
        }
    }
}
