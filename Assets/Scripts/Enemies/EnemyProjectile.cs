using System.Collections.Generic;
using RogueTPS.Combat;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Player;
using RogueTPS.Progression;
using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// 敌人的弹丸：一颗发光小球，直线飞行，碰到玩家造成伤害，碰到场景或寿命结束就消失。
    /// 和 Tracer / ImpactFlash 一样用对象池：场景加载后一次性预建，之后只做取出 / 归还。
    /// 不带碰撞体：玩家用几何判定，场景用射线判定，所以不会打到自己人。
    /// </summary>
    public sealed class EnemyProjectile : MonoBehaviour
    {
        private const float Size = 0.24f;
        private const int PrewarmCount = 12;
        private const int MaxCount = 48;

        /// <summary>玩家判定半径（玩家胶囊半径 + 弹丸半径）。</summary>
        private const float HitRadius = 0.55f;

        /// <summary>玩家判定半高（以玩家脚底往上 1 米为中点）。</summary>
        private const float HitHalfHeight = 1.1f;

        private static readonly Color ProjectileColor = new Color(1f, 0.35f, 0.25f);
        private static readonly Stack<EnemyProjectile> Idle = new Stack<EnemyProjectile>();
        private static Transform _root;
        private static int? _worldMask;

        /// <summary>池里一共存在的实例数（空闲 + 正在飞行）。</summary>
        public static int TotalCount { get; private set; }

        /// <summary>当前正在飞行的弹丸数。</summary>
        public static int ActiveCount { get; private set; }

        /// <summary>场景（地面、围墙、掩体）的碰撞层：排除玩家和敌人自己人。</summary>
        public static int WorldMask
        {
            get
            {
                if (_worldMask == null)
                {
                    int mask = ~0;
                    int playerLayer = LayerMask.NameToLayer("Player");
                    if (playerLayer >= 0) mask &= ~(1 << playerLayer);
                    int enemyLayer = LayerMask.NameToLayer("Enemy");
                    if (enemyLayer >= 0) mask &= ~(1 << enemyLayer);
                    _worldMask = mask;
                }
                return _worldMask.Value;
            }
        }

        private Vector3 _velocity;
        private float _damage;
        private float _life;
        private bool _active;
        private bool _targetDecoy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Idle.Clear();
            _root = null;
            _worldMask = null;
            TotalCount = 0;
            ActiveCount = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void PrewarmOnLoad()
        {
            Prewarm();
        }

        /// <summary>一次性把池里的实例建好。</summary>
        public static void Prewarm()
        {
            EnsureRoot();
            while (TotalCount < PrewarmCount)
            {
                Idle.Push(CreateInstance());
            }
        }

        /// <summary>在 position 朝 direction 发射一颗弹丸。池子用完时直接跳过，不影响玩法。</summary>
        public static void Spawn(Vector3 position, Vector3 direction, float speed, float damage, float lifetime)
        {
            Spawn(position, direction, speed, damage, lifetime, false);
        }

        /// <summary>同上；targetDecoy = true 时只判定是否命中诱饵分身（远程怪被诱饵转火时用）。</summary>
        public static void Spawn(Vector3 position, Vector3 direction, float speed, float damage, float lifetime, bool targetDecoy)
        {
            if (direction.sqrMagnitude < 0.0001f) return;

            EnemyProjectile projectile = Rent();
            if (projectile == null) return;

            projectile._velocity = direction.normalized * Mathf.Max(0.1f, speed) * Mathf.Max(0.1f, RunModifiers.EnemyProjectileSpeedMultiplier);
            projectile._damage = Mathf.Max(0f, damage);
            projectile._life = Mathf.Max(0.05f, lifetime);
            projectile._active = true;
            projectile._targetDecoy = targetDecoy;
            ActiveCount++;

            Transform t = projectile.transform;
            t.position = position;
            t.rotation = Quaternion.identity;
            t.localScale = Vector3.one * Size * Mathf.Max(0.2f, RunModifiers.EnemyProjectileScaleMultiplier);
            projectile.gameObject.SetActive(true);
        }

        private static EnemyProjectile Rent()
        {
            EnsureRoot();
            while (Idle.Count > 0)
            {
                EnemyProjectile candidate = Idle.Pop();
                if (candidate != null) return candidate; // 被外部销毁的实例直接丢掉
            }
            return ActiveCount >= MaxCount ? null : CreateInstance();
        }

        private static EnemyProjectile CreateInstance()
        {
            EnsureRoot();

            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "EnemyProjectile";
            go.transform.SetParent(_root, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = FxMaterials.Unlit(ProjectileColor);
            Destroy(go.GetComponent<Collider>());
            var projectile = go.AddComponent<EnemyProjectile>();

            // 同帧就关掉：碰撞体来不及进入物理世界，同一帧后面的射线不会打到它。
            go.SetActive(false);
            TotalCount++;
            return projectile;
        }

        private static void EnsureRoot()
        {
            if (_root != null) return;

            var root = new GameObject("EnemyProjectilePool");
            if (Application.isPlaying) DontDestroyOnLoad(root);
            _root = root.transform;
        }

        private void Update()
        {
            if (!_active) return;

            // 场景加载后的第一帧时间步可能很大，限制一下避免一步飞穿掩体。
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            _life -= dt;
            if (_life <= 0f)
            {
                Release();
                return;
            }

            Vector3 from = transform.position;
            Vector3 step = _velocity * dt;
            float distance = step.magnitude;
            if (distance < 0.0001f) return;
            Vector3 direction = step / distance;

            // 重装壁垒「能量屏障」：线段穿过盾墙即被拦截。
            if (EnergyBarrier.TryInterceptSegment(from, from + step, out _, out Vector3 barrierPoint))
            {
                ImpactFlash.Spawn(barrierPoint, 0.4f);
                Release();
                return;
            }

            float wallDistance = Physics.Raycast(from, direction, out RaycastHit hit, distance, WorldMask, QueryTriggerInteraction.Ignore)
                ? hit.distance
                : float.MaxValue;

            GameDirector game = GameDirector.Instance;
            if (_targetDecoy)
            {
                DecoyTarget decoy = DecoyTarget.Current;
                if (decoy != null && decoy.IsActive && TryHitTarget(decoy.transform.position, from, direction, distance, wallDistance, out Vector3 decoyPoint))
                {
                    ImpactFlash.Spawn(decoyPoint, 0.35f);
                    decoy.TakeDamage(_damage);
                    Release();
                    return;
                }
            }
            PlayerHealth playerHealth = game != null ? game.PlayerHealth : null;
            Transform player = game != null ? game.PlayerTransform : null;
            if (!_targetDecoy && playerHealth != null && player != null && !playerHealth.IsDead)
            {
                // 玩家当成一根竖直的圆柱：看这一帧走过的线段上，离玩家中点最近的那个点是否落进柱子里。
                Vector3 center = player.position + Vector3.up;
                float along = Mathf.Clamp(Vector3.Dot(center - from, direction), 0f, distance);
                Vector3 point = from + direction * along;
                Vector3 offset = point - center;
                float horizontal = Mathf.Sqrt(offset.x * offset.x + offset.z * offset.z);

                // 掩体在前面挡住时不算命中。
                if (horizontal <= HitRadius && Mathf.Abs(offset.y) <= HitHalfHeight && along <= wallDistance)
                {
                    ImpactFlash.Spawn(point, 0.35f);
                    playerHealth.TakeDamage(_damage);
                    Release();
                    return;
                }
            }

            if (wallDistance < float.MaxValue)
            {
                ImpactFlash.Spawn(hit.point, 0.25f);
                Release();
                return;
            }

            transform.position = from + step;
        }

        /// <summary>弹丸这一帧走过的线段是否打进以 target 为原点的竖直圆柱（半径 / 半高与玩家判定一致）。</summary>
        private static bool TryHitTarget(Vector3 target, Vector3 from, Vector3 direction, float distance, float wallDistance, out Vector3 point)
        {
            Vector3 center = target + Vector3.up;
            float along = Mathf.Clamp(Vector3.Dot(center - from, direction), 0f, distance);
            point = from + direction * along;
            Vector3 offset = point - center;
            float horizontal = Mathf.Sqrt(offset.x * offset.x + offset.z * offset.z);
            return horizontal <= HitRadius && Mathf.Abs(offset.y) <= HitHalfHeight && along <= wallDistance;
        }

        private void Release()
        {
            if (!_active) return;
            _active = false;
            ActiveCount--;
            gameObject.SetActive(false);
            Idle.Push(this);
        }

        private void OnDestroy()
        {
            if (_active)
            {
                _active = false;
                ActiveCount--;
            }
            TotalCount--;
        }
    }
}
