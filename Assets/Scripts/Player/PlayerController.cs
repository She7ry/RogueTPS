using System;
using System.Collections.Generic;
using RogueTPS.Characters;
using RogueTPS.Game;
using RogueTPS.Inputs;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Player
{
    /// <summary>
    /// 第三人称移动：相对镜头方向移动，角色始终面向准星瞄准点。
    /// 冲刺（C1）：Shift 触发，2 次充能、每 3 秒回 1 层；0.18 秒内推进 7 m 且全程无敌，
    /// 空中可冲刺、结束不残留水平超速（竖直速度保持原样）。
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerController : MonoBehaviour
    {
        /// <summary>冲刺距离（米）。</summary>
        public const float DefaultDashDistance = 7f;
        /// <summary>冲刺持续时间（秒）：7 m / 0.18 s ≈ 38.9 m/s，全程无敌。</summary>
        public const float DefaultDashDuration = 0.18f;
        /// <summary>冲刺初始/最大充能数。</summary>
        public const int DefaultMaxDashCharges = 2;
        /// <summary>消耗 1 层后恢复到下一层的秒数。</summary>
        public const float DefaultDashRechargeTime = 3f;

        [SerializeField] private Transform cameraTransform;
        [SerializeField] private CharacterVisual visual;
        [SerializeField] private float moveSpeed = 6.5f;
        [SerializeField] private float jumpHeight = 1.5f;
        [SerializeField] private float gravity = -24f;
        [SerializeField] private float turnSpeed = 900f;
        [SerializeField] private float dashDistance = DefaultDashDistance;
        [SerializeField] private float dashDuration = DefaultDashDuration;
        [SerializeField] private int maxDashCharges = DefaultMaxDashCharges;
        [SerializeField] private float dashRechargeTime = DefaultDashRechargeTime;
        /// <summary>右键精瞄（ADS）期间非冲刺水平移速倍率（不改 moveSpeed 字段本身）。</summary>
        [SerializeField, Range(0.6f, 0.9f)] private float aimMoveSpeedMultiplier = 0.75f;

        private CharacterController _controller;
        private PlayerHealth _health;
        private PlayerWeapon _weapon;
        private ConditionalBuffs _conditional;
        private float _verticalVelocity;
        private float _airJumpsRemaining;
        private Vector3 _spawnPosition;

        private bool _dashing;
        private float _dashElapsed;
        private float _dashMoved;
        private Vector3 _dashDirection = Vector3.forward;
        private Vector3 _dashStartPosition;
        private readonly Dictionary<object, float> _externalSpeedMultipliers = new Dictionary<object, float>();
        private Vector3 _knockbackVelocity;
        private const float KnockbackDamping = 8f;

        /// <summary>外部移动速度倍率（Boss 减速区等）的乘积；不影响 MoveSpeed 字段本身。</summary>
        public float ExternalSpeedMultiplier
        {
            get
            {
                float product = 1f;
                foreach (var pair in _externalSpeedMultipliers) product *= pair.Value;
                return Mathf.Max(0f, product);
            }
        }

        /// <summary>注册外部移速倍率（如冰冻地面减速 30% 传 0.7）；同一来源覆盖。</summary>
        public void SetExternalSpeedMultiplier(object source, float multiplier)
        {
            if (source == null) return;
            _externalSpeedMultipliers[source] = Mathf.Max(0f, multiplier);
        }

        public void ClearExternalSpeedMultiplier(object source)
        {
            if (source != null) _externalSpeedMultipliers.Remove(source);
        }

        /// <summary>弹跳垫（E5）：直接赋予竖直初速度（17 m/s 约等于 6 m 跳跃高度），空中可继续控制水平移动。</summary>
        public void AddVerticalImpulse(float velocity)
        {
            if (velocity > 0f) _verticalVelocity = Mathf.Max(_verticalVelocity, velocity);
        }

        /// <summary>安全传送（藏宝室挑战房进出、黑屏过场用）：临时关闭 CharacterController 写坐标后重新启用并同步物理。</summary>
        public void TeleportTo(Vector3 position)
        {
            if (_controller == null) _controller = GetComponent<CharacterController>();
            bool wasEnabled = _controller != null && _controller.enabled;
            if (_controller != null) _controller.enabled = false;
            transform.position = position;
            Physics.SyncTransforms();
            if (_controller != null) _controller.enabled = wasEnabled;
            _verticalVelocity = 0f;
            _knockbackVelocity = Vector3.zero;
            _spawnPosition = position;
        }

        /// <summary>玩家受到击退的倍率（重装壁垒被动 0.5，由 GameDirector 每帧写入）。</summary>
        public float KnockbackTakenMultiplier { get; set; } = 1f;

        /// <summary>增加冲刺最大充能（灵巧闪避觉醒 +1），同时补回差额充能。</summary>
        public void AddMaxDashCharges(int bonus)
        {
            if (bonus <= 0) return;
            maxDashCharges += bonus;
            DashCharges = Mathf.Min(MaxDashCharges, DashCharges + bonus);
        }

        /// <summary>水平击退：给一个会指数衰减的初速度，总位移约为 distance（米）。</summary>
        public void ApplyKnockback(Vector3 direction, float distance)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f || distance <= 0f) return;
            _knockbackVelocity += direction.normalized * (distance * KnockbackDamping * Mathf.Max(0f, KnockbackTakenMultiplier));
        }

        /// <summary>冲刺充能恢复时间（含核心异能「疾风步」的 -35%）。</summary>
        private float EffectiveDashRechargeTime
        {
            get
            {
                GameDirector game = GameDirector.Instance;
                bool galeStep = game != null && game.HasCoreRelic(CoreRelicCatalog.GaleStepId);
                float mult = galeStep ? 0.65f : 1f;
                if (game != null)
                {
                    float modifier = game.GetDashRechargeMultiplier();
                    if (modifier > 0f) mult *= modifier;
                }
                return dashRechargeTime * mult;
            }
        }

        public float MoveSpeed
        {
            get => moveSpeed;
            set => moveSpeed = value;
        }

        /// <summary>ADS 非冲刺移速倍率（默认 0.75）；MoveSpeed 基础移速属性不受 ADS 乘改。</summary>
        public float AimMoveSpeedMultiplier => aimMoveSpeedMultiplier;

        /// <summary>是否正在冲刺（期间无敌）。</summary>
        public bool IsDashing => _dashing;

        /// <summary>是否处于无敌状态（冲刺全程；PlayerHealth 也直接读 IsDashing 兜底）。</summary>
        public bool IsInvulnerable => _dashing;

        /// <summary>当前可用冲刺充能数（0～MaxDashCharges）。</summary>
        public int DashCharges { get; private set; }

        /// <summary>冲刺最大充能数。</summary>
        public int MaxDashCharges => Mathf.Max(1, maxDashCharges);

        /// <summary>距离下一层充能恢复还剩几秒（满充能时为 0）。</summary>
        public float DashRechargeTimer { get; private set; }

        /// <summary>单次冲刺距离（米）。</summary>
        public float DashDistance => dashDistance;

        /// <summary>单次冲刺持续时间（秒）。</summary>
        public float DashDuration => dashDuration;

        /// <summary>本次冲刺起点（用于火油轨迹按距离取点）。</summary>
        public Vector3 DashStartPosition => _dashStartPosition;

        /// <summary>本次冲刺方向（水平单位向量）。</summary>
        public Vector3 DashDirection => _dashDirection;

        /// <summary>本次冲刺已经实际推进的水平距离（米）。</summary>
        public float DashDistanceMoved => _dashMoved;

        /// <summary>冲刺开始事件：参数为水平冲刺方向。</summary>
        public event Action<Vector3> DashStarted;

        /// <summary>冲刺结束事件：参数为结束时的世界位置。</summary>
        public event Action<Vector3> DashEnded;

        /// <summary>本次冲刺路径上距起点 distance 米的世界坐标（火油轨迹按 1 m 取样用）。</summary>
        public Vector3 DashPointAt(float distance)
        {
            float clamped = Mathf.Clamp(distance, 0f, dashDistance);
            return _dashStartPosition + _dashDirection * clamped;
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _health = GetComponent<PlayerHealth>();
            _weapon = GetComponent<PlayerWeapon>();
            if (visual == null) visual = GetComponent<CharacterVisual>();
            _spawnPosition = transform.position;

            // 老场景 / 预制体上新增的序列化字段可能为 0，兜底到设计默认值。
            if (dashDistance <= 0f) dashDistance = DefaultDashDistance;
            if (dashDuration <= 0f) dashDuration = DefaultDashDuration;
            if (dashRechargeTime <= 0f) dashRechargeTime = DefaultDashRechargeTime;
            if (maxDashCharges <= 0) maxDashCharges = DefaultMaxDashCharges;
            if (aimMoveSpeedMultiplier <= 0f) aimMoveSpeedMultiplier = 0.75f;
            DashCharges = MaxDashCharges;
            DashRechargeTimer = 0f;
        }

        public void SetCamera(Transform value)
        {
            cameraTransform = value;
        }

        /// <summary>跨图恢复冲刺充能：charges 在 0～MaxDashCharges，未满时用 rechargeTimer 继续计时。</summary>
        public void RestoreDashState(int charges, float rechargeTimer)
        {
            DashCharges = Mathf.Clamp(charges, 0, MaxDashCharges);
            DashRechargeTimer = DashCharges >= MaxDashCharges ? 0f : Mathf.Max(0f, rechargeTimer);
            if (DashCharges < MaxDashCharges && DashRechargeTimer <= 0f) DashRechargeTimer = EffectiveDashRechargeTime;
        }

        /// <summary>立即恢复 count 点冲刺充能（以战续行用）；满充能时清掉恢复计时。</summary>
        public void RestoreDashCharge(int count)
        {
            if (count <= 0) return;
            DashCharges = Mathf.Min(MaxDashCharges, DashCharges + count);
            if (DashCharges >= MaxDashCharges) DashRechargeTimer = 0f;
            else if (DashRechargeTimer <= 0f) DashRechargeTimer = EffectiveDashRechargeTime;
        }

        private void OnDisable()
        {
            // 切图 / 隐藏玩家时只收回无敌与冲刺标记，不触发冲刺结束卡效果，避免场景卸载时残留生成物。
            _dashing = false;
        }

        private void Update()
        {
            if (_health != null && _health.IsDead)
            {
                if (_dashing) EndDash();
                return;
            }
            if (cameraTransform == null) return;

            // 保护：万一掉出世界，放回出生点。
            if (transform.position.y < -20f)
            {
                if (_dashing) EndDash();
                _controller.enabled = false;
                transform.position = _spawnPosition;
                _controller.enabled = true;
                _verticalVelocity = 0f;
            }

            Vector2 move = GameInput.GameplayEnabled ? GameInput.ReadMove() : Vector2.zero;

            Vector3 forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
            Vector3 wish = forward * move.y + right * move.x;
            if (wish.sqrMagnitude > 1f) wish.Normalize();

            bool grounded = _controller.isGrounded;
            if (grounded && _verticalVelocity < 0f) _verticalVelocity = -2f;

            // 轻盈二段跳：着地时把空中额外跳跃次数补满；空中按跳可再跳一次（高度同普通跳）。
            if (_conditional == null) _conditional = GetComponent<ConditionalBuffs>();
            int extraJumps = _conditional != null ? _conditional.ExtraJumpCount : 0;
            if (grounded) _airJumpsRemaining = extraJumps;

            float jumpVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            if (GameInput.GameplayEnabled && GameInput.ReadJumpPressed())
            {
                if (grounded)
                {
                    _verticalVelocity = jumpVelocity;
                    _airJumpsRemaining = extraJumps;
                }
                else if (_airJumpsRemaining > 0f)
                {
                    _verticalVelocity = jumpVelocity;
                    _airJumpsRemaining -= 1f;
                }
            }

            // 充能计时用 Time.deltaTime：选卡 timeScale == 0 时自然暂停。
            TickDashRecharge(Time.deltaTime);

            // 无论是否正在冲刺都读一次按键：按键沿语义"读一次即清"，冲刺中按下的 Shift 不缓存到冲刺后。
            bool dashPressed = GameInput.GameplayEnabled && GameInput.ReadDashPressed();
            if (!_dashing && dashPressed && DashCharges > 0)
            {
                // 方向取当前 WASD 的世界方向；没有移动输入时取相机水平前方。
                Vector3 dashDir = wish.sqrMagnitude > 0.0001f ? wish.normalized : forward;
                dashDir.y = 0f;
                if (dashDir.sqrMagnitude < 0.0001f) dashDir = transform.forward;
                dashDir.y = 0f;
                if (dashDir.sqrMagnitude > 0.0001f) dashDir.Normalize();
                StartDash(dashDir);
            }

            // 场景加载后的第一帧时间步可能很大，限制一下避免一步跨过地面。
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float conditionalMoveMultiplier = _conditional != null ? _conditional.MoveSpeedMultiplier : 1f;
            float horizontalBaseSpeed = moveSpeed * ExternalSpeedMultiplier * conditionalMoveMultiplier;
            if (_dashing)
            {
                // 冲刺分支：水平按固定速度推进（撞墙即停），不累加常规 wish 速度，也不加重力（保留竖直速度）。
                TickDash(dt);
            }
            else
            {
                _verticalVelocity += gravity * dt;

                horizontalBaseSpeed = (_weapon != null && _weapon.IsAimActive)
                    ? moveSpeed * ExternalSpeedMultiplier * conditionalMoveMultiplier * aimMoveSpeedMultiplier
                    : moveSpeed * ExternalSpeedMultiplier * conditionalMoveMultiplier;
                Vector3 motion = wish * horizontalBaseSpeed + Vector3.up * _verticalVelocity + _knockbackVelocity;
                _controller.Move(motion * dt);
            }

            if (_knockbackVelocity.sqrMagnitude > 0.0001f)
            {
                _knockbackVelocity *= Mathf.Exp(-KnockbackDamping * dt);
                if (_knockbackVelocity.sqrMagnitude < 0.0004f) _knockbackVelocity = Vector3.zero;
            }

            // 面向准星瞄准点；瞄准点离自己太近时保持原朝向，避免抖动。
            Vector3 aim = _weapon != null ? _weapon.AimPoint - transform.position : forward;
            aim.y = 0f;
            if (aim.sqrMagnitude > 0.25f)
            {
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation,
                    Quaternion.LookRotation(aim.normalized),
                    turnSpeed * Time.deltaTime);
            }

            if (visual != null)
            {
                float locomotionSpeed = _dashing ? dashDistance / Mathf.Max(0.01f, dashDuration) : wish.magnitude * horizontalBaseSpeed;
                visual.TickLocomotion(grounded, locomotionSpeed, _verticalVelocity);
            }
        }

        private void TickDashRecharge(float dt)
        {
            if (DashCharges >= MaxDashCharges)
            {
                DashRechargeTimer = 0f;
                return;
            }
            if (dt <= 0f) return;

            DashRechargeTimer -= dt;
            if (DashRechargeTimer > 0f) return;

            DashCharges = Mathf.Min(MaxDashCharges, DashCharges + 1);
            DashRechargeTimer = DashCharges < MaxDashCharges ? EffectiveDashRechargeTime : 0f;
        }

        private void StartDash(Vector3 direction)
        {
            if (DashCharges <= 0) return;

            DashCharges--;
            if (DashRechargeTimer <= 0f) DashRechargeTimer = EffectiveDashRechargeTime;

            _dashing = true;
            _dashElapsed = 0f;
            _dashMoved = 0f;
            _dashDirection = direction;
            _dashStartPosition = transform.position;
            DashStarted?.Invoke(direction);
        }

        private void TickDash(float dt)
        {
            if (dt <= 0f) return; // timeScale == 0：冲刺也暂停

            if (_dashElapsed >= dashDuration - 0.0001f)
            {
                EndDash();
                return;
            }

            float dashSpeed = dashDistance / Mathf.Max(0.01f, dashDuration);
            float stepTime = Mathf.Min(dt, dashDuration - _dashElapsed);
            float remaining = Mathf.Max(0f, dashDistance - _dashMoved);
            float stepDistance = Mathf.Min(remaining, dashSpeed * stepTime);

            Vector3 before = transform.position;
            CollisionFlags flags = _controller.Move(_dashDirection * stepDistance + Vector3.up * _verticalVelocity * stepTime);
            float moved = Vector3.ProjectOnPlane(transform.position - before, Vector3.up).magnitude;
            _dashMoved += moved;
            _dashElapsed += stepTime;

            // 撞墙即停：侧面碰撞直接结束，不尝试滑行，避免位移超过设计或穿模。
            bool blocked = (flags & CollisionFlags.Sides) != 0;
            if (blocked || _dashMoved >= dashDistance - 0.001f || _dashElapsed >= dashDuration - 0.0001f) EndDash();
        }

        private void EndDash()
        {
            if (!_dashing) return;
            _dashing = false;
            _dashElapsed = 0f;
            DashEnded?.Invoke(transform.position);
        }
    }
}
