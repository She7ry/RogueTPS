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
    /// Boss 弹幕的球形小弹：对象池复用，直线飞行，不追踪、不带碰撞体。
    /// 场景用射线判定，玩家用水平半径 + 竖直范围判定；冲刺无敌帧由 PlayerHealth 处理。
    /// </summary>
    public sealed class BossBullet : MonoBehaviour
    {
        private const int MaxCount = 120;
        private const float HitRadius = 0.55f;
        private const float HitMinHeight = 0.15f;
        private const float HitMaxHeight = 1.9f;

        private static readonly Stack<BossBullet> Idle = new Stack<BossBullet>();
        private static Transform _root;
        private static int? _worldMask;
        private static int _poolVersion;

        /// <summary>当前正在飞行的弹丸数。</summary>
        public static int ActiveCount { get; private set; }

        private MeshRenderer _renderer;
        private Vector3 _velocity;
        private float _damage;
        private float _life;
        private bool _active;
        private int _version;

        private static int WorldMask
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ResetPool();
        }

        /// <summary>清空对象池并丢弃旧实例（测试或重新开局时可调用）。</summary>
        public static void ResetPool()
        {
            Idle.Clear();
            _poolVersion++;
            if (_root != null)
            {
                if (Application.isPlaying) Destroy(_root.gameObject);
                else DestroyImmediate(_root.gameObject);
            }
            _root = null;
            _worldMask = null;
            ActiveCount = 0;
        }

        /// <summary>发射一颗 Boss 弹丸；方向为零或池子达到上限时跳过。</summary>
        public static BossBullet Spawn(Vector3 position, Vector3 direction, float speed, float damage, float lifetime, Color color, float size = 0.45f)
        {
            if (direction.sqrMagnitude < 0.0001f) return null;

            BossBullet bullet = Rent();
            if (bullet == null) return null;

            bullet._velocity = direction.normalized * Mathf.Max(0.1f, speed) * Mathf.Max(0.1f, RunModifiers.EnemyProjectileSpeedMultiplier);
            bullet._damage = Mathf.Max(0f, damage);
            bullet._life = Mathf.Max(0.05f, lifetime);
            bullet._version = _poolVersion;
            bullet._active = true;
            ActiveCount++;

            if (bullet._renderer == null) bullet._renderer = bullet.GetComponent<MeshRenderer>();
            if (bullet._renderer != null) bullet._renderer.sharedMaterial = FxMaterials.Unlit(color);

            Transform t = bullet.transform;
            t.position = position;
            t.rotation = Quaternion.identity;
            t.localScale = Vector3.one * Mathf.Max(0.05f, size) * Mathf.Max(0.2f, RunModifiers.EnemyProjectileScaleMultiplier);
            bullet.gameObject.SetActive(true);
            return bullet;
        }

        private void Awake()
        {
            _renderer = GetComponent<MeshRenderer>();
        }

        private void Update()
        {
            if (!_active) return;

            if (_version != _poolVersion)
            {
                _active = false;
                gameObject.SetActive(false);
                return;
            }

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

            if (EnergyBarrier.TryInterceptSegment(from, from + step, out _, out Vector3 barrierPoint))
            {
                ImpactFlash.Spawn(barrierPoint, 0.45f);
                Release();
                return;
            }

            RaycastHit hit;
            float wallDistance = Physics.Raycast(from, direction, out hit, distance, WorldMask, QueryTriggerInteraction.Ignore)
                ? hit.distance
                : float.MaxValue;

            GameDirector game = GameDirector.Instance;
            Transform player = game != null ? game.PlayerTransform : null;
            PlayerHealth playerHealth = game != null ? game.PlayerHealth : null;
            if (player != null && playerHealth != null && !playerHealth.IsDead)
            {
                Vector3 point;
                if (TryHitPlayer(from, step, player.position, wallDistance, out point))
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

        /// <summary>这一帧走过的线段是否命中玩家圆柱（脚底往上 0.15～1.9 米，水平半径 0.55 米）。</summary>
        private static bool TryHitPlayer(Vector3 from, Vector3 step, Vector3 playerRoot, float wallDistance, out Vector3 point)
        {
            point = from;
            Vector3 flatStep = new Vector3(step.x, 0f, step.z);
            float flatLengthSq = flatStep.sqrMagnitude;
            float t = 0f;
            if (flatLengthSq > 0.000001f)
            {
                Vector3 toPlayer = new Vector3(playerRoot.x - from.x, 0f, playerRoot.z - from.z);
                t = Mathf.Clamp01(Vector3.Dot(toPlayer, flatStep) / flatLengthSq);
            }
            point = from + step * t;

            float dx = point.x - playerRoot.x;
            float dz = point.z - playerRoot.z;
            if (dx * dx + dz * dz > HitRadius * HitRadius) return false;
            if (point.y < playerRoot.y + HitMinHeight || point.y > playerRoot.y + HitMaxHeight) return false;

            float traveled = Vector3.Distance(from, point);
            return traveled <= wallDistance;
        }

        private void Release()
        {
            if (!_active) return;
            _active = false;
            if (_version == _poolVersion && ActiveCount > 0) ActiveCount--;
            gameObject.SetActive(false);
            if (_version == _poolVersion) Idle.Push(this);
        }

        private void OnDestroy()
        {
            if (_active && _version == _poolVersion && ActiveCount > 0) ActiveCount--;
            _active = false;
        }

        private static BossBullet Rent()
        {
            EnsureRoot();
            while (Idle.Count > 0)
            {
                BossBullet candidate = Idle.Pop();
                if (candidate != null && candidate._version == _poolVersion) return candidate;
            }
            return ActiveCount >= MaxCount ? null : CreateInstance();
        }

        private static BossBullet CreateInstance()
        {
            EnsureRoot();

            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "BossBullet";
            go.transform.SetParent(_root, false);

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            BossBullet bullet = go.AddComponent<BossBullet>();
            bullet._version = _poolVersion;
            go.SetActive(false);
            return bullet;
        }

        private static void EnsureRoot()
        {
            if (_root != null) return;

            var root = new GameObject("BossBulletPool");
            if (Application.isPlaying) DontDestroyOnLoad(root);
            _root = root.transform;
        }
    }
}
