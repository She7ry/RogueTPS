using System.Collections.Generic;
using RogueTPS.Characters;
using RogueTPS.Game;
using RogueTPS.Maps;
using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// 敌人：直线追击玩家，被掩体挡住时向空的一侧绕开，贴近后近战攻击。
    /// 挂了 EnemyBrainBase（远程 / 自爆）时只负责重力、击退和移动，方向与攻击由外部 AI 决定。
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class EnemyController : MonoBehaviour
    {
        private const float Gravity = -24f;
        /// <summary>迷宫寻路重算间隔（秒）；实际间隔再加 0~0.12 秒抖动，避免同批敌人同帧一起算。</summary>
        private const float MazeRepathInterval = 0.35f;
        private const float MazeRepathJitter = 0.12f;

        private static readonly List<EnemyController> All = new List<EnemyController>();

        [SerializeField] private CharacterVisual visual;
        [SerializeField] private float moveSpeed = 3.4f;
        [SerializeField] private float turnSpeed = 540f;
        [SerializeField] private float attackRange = 1.8f;
        [SerializeField] private float attackDamage = 8f;
        [SerializeField] private float attackInterval = 1.4f;
        [SerializeField] private float attackHitDelay = 0.35f;
        [SerializeField] private float separationRadius = 1.4f;
        [SerializeField] private float probeDistance = 1.6f;
        [SerializeField] private LayerMask obstacleMask = ~0;
        [SerializeField] private float knockbackDamping = 8f;
        [SerializeField] private float maxKnockbackSpeed = 6f;
        [SerializeField] private float knockbackScale = 1f;

        [Header("飞行（砂眼）：关闭重力并把根节点维持在生成高度，身体由 Visual 子节点抬高 hoverHeight")]
        [SerializeField] private bool flying;
        [SerializeField] private float hoverHeight = 1.2f;

        private CharacterController _controller;
        private EnemyHealth _health;
        private float _verticalVelocity;
        private float _hoverBaseY;
        private float _attackCooldown;
        private float _avoidTimer;
        private float _avoidSide = 1f;
        private Vector3 _knockbackVelocity;
        private EnemyBrainBase _brain;
        private float _mazeRepathTimer;
        private Vector3 _mazeWaypoint;
        private bool _hasMazeWaypoint;

        public float MoveSpeed
        {
            get => moveSpeed;
            set => moveSpeed = value;
        }

        /// <summary>近战伤害（刷怪时按配表倍率设置）。</summary>
        public float AttackDamage
        {
            get => attackDamage;
            set => attackDamage = value;
        }

        /// <summary>击退倍率：1 = 和原来一样，越小越推不动（重装 / Boss 用）。</summary>
        public float KnockbackScale
        {
            get => knockbackScale;
            set => knockbackScale = Mathf.Max(0f, value);
        }

        /// <summary>是否飞行（砂眼）：不加重力，根节点保持在生成高度。</summary>
        public bool Flying => flying;

        /// <summary>身体离根节点的悬浮高度（米）。</summary>
        public float HoverHeight => hoverHeight;

        /// <summary>是否已交给外部 AI（远程 / 自爆）接管。</summary>
        public bool HasBrain => _brain != null;

        /// <summary>把方向与攻击交给外部 AI；传 null 恢复自带近战。</summary>
        public void SetBrain(EnemyBrainBase brain)
        {
            _brain = brain;
        }

        /// <summary>朝指定方向走的水平速度：被掩体挡住时绕开，并和同伴保持间距。外部 AI 也用这个。</summary>
        public Vector3 GetChaseVelocity(Vector3 direction)
        {
            if (direction.sqrMagnitude < 0.0001f) return Separation() * moveSpeed * 0.6f;
            return Steer(direction) * moveSpeed + Separation() * moveSpeed * 0.6f;
        }

        /// <summary>
        /// 沿迷宫路径靠近目标的水平速度：先把方向重定向到下一路径点，再做避障和同伴间距；没有迷宫时等同于 GetChaseVelocity。
        /// 近战追击和远程 / 自爆的「靠近」分支用它；「后撤」仍用 GetChaseVelocity(-direction)，不绕路。
        /// </summary>
        public Vector3 GetPathVelocity(Vector3 direction)
        {
            if (MazeGrid.Current == null) return GetChaseVelocity(direction);

            GameDirector game = GameDirector.Instance;
            Transform target = game != null ? game.PlayerTransform : null;
            Vector3 targetPosition = target != null ? target.position : transform.position + direction * 4f;
            Vector3 pathDirection = GetPathDirection(direction, targetPosition);
            return Steer(pathDirection) * moveSpeed + Separation() * moveSpeed * 0.6f;
        }

        /// <summary>
        /// 迷宫里的追击方向：朝下一路径点走，约每 0.35 秒重算一次并带随机抖动（同格或直线走通时 NextWaypoint 直接返回目标）。
        /// 没有迷宫时原样返回 fallback。
        /// </summary>
        private Vector3 GetPathDirection(Vector3 fallback, Vector3 targetPosition)
        {
            MazeGrid grid = MazeGrid.Current;
            if (grid == null) return fallback;

            if (!_hasMazeWaypoint || _mazeRepathTimer <= 0f)
            {
                _mazeWaypoint = grid.NextWaypoint(transform.position, targetPosition);
                _hasMazeWaypoint = true;
                _mazeRepathTimer = MazeRepathInterval + Random.Range(0f, MazeRepathJitter);
            }

            Vector3 toWaypoint = _mazeWaypoint - transform.position;
            toWaypoint.y = 0f;
            return toWaypoint.sqrMagnitude > 0.01f ? toWaypoint.normalized : fallback;
        }

        /// <summary>
        /// 活动范围（设了就把每帧移动后的水平位置钳回盒内）：Boss 波在玩家进房前被关在 Boss 房里，
        /// 玩家进门后由 BossRoomGate 置空，Boss 开始自由追击。
        /// </summary>
        public Bounds? LeashBounds { get; set; }

        /// <summary>当前击退速度（米/秒）。</summary>
        public Vector3 KnockbackVelocity => _knockbackVelocity;

        /// <summary>受击击退：叠加一个冲量速度（只取水平分量），之后在 Update 里衰减。</summary>
        public void ApplyKnockback(Vector3 impulse)
        {
            impulse.y = 0f;
            _knockbackVelocity += impulse * knockbackScale;
            if (_knockbackVelocity.magnitude > maxKnockbackSpeed)
                _knockbackVelocity = _knockbackVelocity.normalized * maxKnockbackSpeed;
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _health = GetComponent<EnemyHealth>();
            if (visual == null) visual = GetComponent<CharacterVisual>();

            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0 && obstacleMask.value == -1) obstacleMask = obstacleMask.value & ~(1 << playerLayer);

            _hoverBaseY = transform.position.y;
            if (flying)
            {
                // 悬浮高度由 Visual 子节点承担：这里只保证它落在 hoverHeight 上。
                Transform body = transform.Find("Visual");
                if (body != null)
                {
                    Vector3 local = body.localPosition;
                    local.y = hoverHeight;
                    body.localPosition = local;
                }
            }
        }

        private void OnEnable()
        {
            All.Add(this);
        }

        private void OnDisable()
        {
            All.Remove(this);
        }

        private void Update()
        {
            if (_health != null && _health.IsDead) return;

            GameDirector game = GameDirector.Instance;
            Transform target = game != null ? game.PlayerTransform : null;
            bool canAct = game != null
                && game.CurrentPhase == GameDirector.Phase.Fighting
                && target != null
                && game.PlayerHealth != null
                && !game.PlayerHealth.IsDead;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (_mazeRepathTimer > 0f) _mazeRepathTimer -= dt;

            bool grounded;
            if (flying)
            {
                // 飞行：不加重力，根节点维持在生成高度（身体靠 Visual 子节点悬空）。
                grounded = true;
                _verticalVelocity = 0f;
            }
            else
            {
                grounded = _controller.isGrounded;
                if (grounded && _verticalVelocity < 0f) _verticalVelocity = -2f;
                _verticalVelocity += Gravity * dt;
            }

            Vector3 toTarget = target != null ? target.position - transform.position : Vector3.zero;
            toTarget.y = 0f;
            float distance = toTarget.magnitude;
            Vector3 wish = Vector3.zero;

            if (canAct)
            {
                Vector3 direction = distance > 0.01f ? toTarget / distance : transform.forward;
                if (_brain != null && _brain.isActiveAndEnabled)
                {
                    wish = _brain.Think(dt, target, out Vector3 faceDirection);
                    RotateTowards(faceDirection);
                }
                else if (distance > attackRange)
                {
                    Vector3 chaseDirection = GetPathDirection(direction, target.position);
                    wish = Steer(chaseDirection) * moveSpeed + Separation() * moveSpeed * 0.6f;
                    RotateTowards(wish.sqrMagnitude > 0.01f ? wish : chaseDirection);
                }
                else
                {
                    RotateTowards(direction);
                    _attackCooldown -= Time.deltaTime;
                    if (_attackCooldown <= 0f)
                    {
                        _attackCooldown = attackInterval;
                        if (visual != null) visual.PlayPunch();
                        Invoke(nameof(DealDamage), attackHitDelay);
                    }
                }
            }

            // 击退冲量：指数衰减，叠在寻路速度上一起移动。
            if (_knockbackVelocity.sqrMagnitude > 0.0001f)
            {
                _knockbackVelocity *= Mathf.Exp(-knockbackDamping * dt);
                if (_knockbackVelocity.sqrMagnitude < 0.0004f) _knockbackVelocity = Vector3.zero;
            }

            // 外部 AI 可能在这一帧把自己引爆 / 杀死（Die 会禁用 CharacterController），这时不能再 Move。
            if (_health != null && _health.IsDead) return;

            _controller.Move((wish + Vector3.up * _verticalVelocity + _knockbackVelocity) * dt);
            if (flying)
            {
                Vector3 position = transform.position;
                position.y = _hoverBaseY;
                transform.position = position;
            }
            if (LeashBounds.HasValue) ClampToLeash(LeashBounds.Value);
            if (visual != null) visual.TickLocomotion(grounded, wish.magnitude, _verticalVelocity);
        }

        /// <summary>把水平位置钳进活动范围（留出角色控制器半径，身体不穿出房间）。</summary>
        private void ClampToLeash(Bounds leash)
        {
            float radius = _controller != null ? _controller.radius : 0f;
            float minX = leash.min.x + radius;
            float maxX = leash.max.x - radius;
            float minZ = leash.min.z + radius;
            float maxZ = leash.max.z - radius;
            if (minX > maxX)
            {
                minX = leash.center.x;
                maxX = leash.center.x;
            }
            if (minZ > maxZ)
            {
                minZ = leash.center.z;
                maxZ = leash.center.z;
            }

            Vector3 position = transform.position;
            float x = Mathf.Clamp(position.x, minX, maxX);
            float z = Mathf.Clamp(position.z, minZ, maxZ);
            if (Mathf.Abs(x - position.x) < 0.0001f && Mathf.Abs(z - position.z) < 0.0001f) return;
            transform.position = new Vector3(x, position.y, z);
        }

        private void DealDamage()
        {
            if (_health != null && _health.IsDead) return;
            GameDirector game = GameDirector.Instance;
            if (game == null || game.PlayerTransform == null || game.PlayerHealth == null) return;

            Vector3 to = game.PlayerTransform.position - transform.position;
            to.y = 0f;
            if (to.magnitude <= attackRange + 0.4f) game.PlayerHealth.TakeDamage(attackDamage);
        }

        private Vector3 Steer(Vector3 desired)
        {
            _avoidTimer -= Time.deltaTime;
            Vector3 origin = transform.position + Vector3.up * 0.6f;
            if (!Physics.Raycast(origin, desired, probeDistance, obstacleMask, QueryTriggerInteraction.Ignore))
                return desired;

            if (_avoidTimer <= 0f)
            {
                // 被挡住：看左右哪边更空，就往哪边绕，并保持一小段时间避免来回抖。
                float left = FreeDistance(origin, Quaternion.Euler(0f, -50f, 0f) * desired);
                float right = FreeDistance(origin, Quaternion.Euler(0f, 50f, 0f) * desired);
                _avoidSide = right >= left ? 1f : -1f;
                _avoidTimer = 0.7f;
            }
            return Quaternion.Euler(0f, 60f * _avoidSide, 0f) * desired;
        }

        private float FreeDistance(Vector3 origin, Vector3 direction)
        {
            float max = probeDistance * 2f;
            return Physics.Raycast(origin, direction, out RaycastHit hit, max, obstacleMask, QueryTriggerInteraction.Ignore)
                ? hit.distance
                : max;
        }

        private Vector3 Separation()
        {
            Vector3 push = Vector3.zero;
            foreach (var other in All)
            {
                if (other == this) continue;
                Vector3 away = transform.position - other.transform.position;
                away.y = 0f;
                float d = away.magnitude;
                if (d < separationRadius && d > 0.001f) push += away / d * (1f - d / separationRadius);
            }
            return push;
        }

        private void RotateTowards(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return;
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation,
                Quaternion.LookRotation(direction),
                turnSpeed * Time.deltaTime);
        }
    }
}
