using RogueTPS.Combat;
using RogueTPS.Maps;
using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// 远程敌人：和玩家保持距离（太近后撤、太远靠近），视线没被掩体挡住时按间隔发射弹丸。
    /// 移动、击退仍由 EnemyController 执行，这里只给出方向和开火时机。
    /// 预制体上可以预先挂好这个组件并调参数；没有的话 WaveSpawner 生成时会补上（用这里的默认值）。
    /// </summary>
    public sealed class RangedEnemyBrain : EnemyBrainBase
    {
        [Header("保持距离")]
        [SerializeField] private float keepDistanceMin = 7f;
        [SerializeField] private float keepDistanceMax = 11f;

        [Header("开火")]
        [SerializeField] private float fireRange = 16f;
        [SerializeField] private float fireInterval = 1.6f;
        [SerializeField] private float projectileSpeed = 14f;
        [SerializeField] private float projectileDamage = 6f;
        [SerializeField] private float projectileLifetime = 3f;

        [Tooltip("提前量：0 = 瞄当前位置，1 = 按玩家当前速度预判。")]
        [SerializeField, Range(0f, 1f)] private float aimLead = 1f;

        [Header("枪口")]
        [SerializeField] private float muzzleHeight = 1.4f;
        [SerializeField] private float muzzleForward = 0.6f;
        [SerializeField] private float aimHeight = 1.1f;

        private float _cooldown;
        private Vector3 _lastTargetPosition;
        private Vector3 _targetVelocity;
        private bool _hasLastTarget;

        /// <summary>这个敌人一共开过几枪。</summary>
        public int ShotsFired { get; private set; }

        /// <summary>按地图倍率缩放弹丸伤害（刷怪时调用一次）。</summary>
        public override void ScaleDamage(float scale)
        {
            projectileDamage *= Mathf.Max(0f, scale);
        }

        protected override void OnAwake()
        {
            // 首枪延迟随机，避免几只远程同时开火。
            _cooldown = Random.Range(0.25f, 1f) * Mathf.Max(0.1f, fireInterval);
        }

        public override Vector3 Think(float dt, Transform target, out Vector3 faceDirection)
        {
            GetFlatTarget(target, out float distance, out Vector3 direction);
            faceDirection = direction;
            UpdateTargetVelocity(target, dt);

            Vector3 wish;
            if (Motor == null)
            {
                wish = Vector3.zero;
            }
            else if (distance < keepDistanceMin)
            {
                wish = Motor.GetChaseVelocity(-direction); // 太近：后撤
            }
            else if (distance > keepDistanceMax)
            {
                wish = Motor.GetPathVelocity(direction); // 太远：沿路靠近
            }
            else if (target != null && MazeGrid.Current != null
                && !HasLineOfSight(GetEyePosition(), target.position + Vector3.up * aimHeight))
            {
                // 迷宫：距离合适但隔着墙，沿路绕到看得见玩家的位置，避免永远停在墙后。
                wish = Motor.GetPathVelocity(direction);
            }
            else
            {
                wish = Motor.GetChaseVelocity(Vector3.zero); // 距离合适：站定，只保留和同伴的间距
            }

            _cooldown -= dt;
            if (_cooldown <= 0f && distance <= fireRange)
            {
                Vector3 eye = GetEyePosition();
                Vector3 muzzle = eye + direction * (muzzleForward * Mathf.Max(1f, transform.lossyScale.x));
                Vector3 aimPoint = GetAimPoint(target, muzzle);
                if (HasLineOfSight(eye, aimPoint))
                {
                    bool targetDecoy = DecoyTarget.Current != null && target == DecoyTarget.Current.transform;
                    EnemyProjectile.Spawn(muzzle, aimPoint - muzzle, projectileSpeed, projectileDamage, projectileLifetime, targetDecoy);
                    if (Visual != null) Visual.PlayShoot();
                    ShotsFired++;
                    _cooldown = Mathf.Max(0.1f, fireInterval) / (Motor != null ? Motor.AttackRateMultiplier : 1f);
                }
            }

            return wish;
        }

        /// <summary>胸口位置（在自己的胶囊体里，不会插进掩体），视线判定从这里出发。</summary>
        private Vector3 GetEyePosition()
        {
            return transform.position + Vector3.up * (muzzleHeight * transform.lossyScale.y);
        }

        private Vector3 GetAimPoint(Transform target, Vector3 muzzle)
        {
            Vector3 chest = target.position + Vector3.up * aimHeight;
            float flightTime = Vector3.Distance(muzzle, chest) / Mathf.Max(0.1f, projectileSpeed);
            return chest + _targetVelocity * (flightTime * aimLead);
        }

        /// <summary>用位置变化估算玩家速度（PlayerController 没有公开速度）。瞬移不算速度。</summary>
        private void UpdateTargetVelocity(Transform target, float dt)
        {
            Vector3 position = target.position;
            if (_hasLastTarget && dt > 0.0001f)
            {
                Vector3 velocity = (position - _lastTargetPosition) / dt;
                velocity.y = 0f;
                if (velocity.sqrMagnitude > 400f) velocity = Vector3.zero;
                _targetVelocity = Vector3.Lerp(_targetVelocity, velocity, 0.5f);
            }
            _lastTargetPosition = position;
            _hasLastTarget = true;
        }

        private static bool HasLineOfSight(Vector3 from, Vector3 aimPoint)
        {
            Vector3 to = aimPoint - from;
            float distance = to.magnitude;
            if (distance < 0.1f) return true;

            // 玩家和敌人都不在这个层里，所以打到东西就是被掩体挡住了。
            return !Physics.Raycast(from, to / distance, distance, EnemyProjectile.WorldMask, QueryTriggerInteraction.Ignore);
        }
    }
}
