using RogueTPS.Characters;
using RogueTPS.Inputs;
using UnityEngine;

namespace RogueTPS.Player
{
    /// <summary>
    /// 第三人称移动：相对镜头方向移动，角色始终面向准星瞄准点。
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerController : MonoBehaviour
    {
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private CharacterVisual visual;
        [SerializeField] private float moveSpeed = 6.5f;
        [SerializeField] private float jumpHeight = 1.5f;
        [SerializeField] private float gravity = -24f;
        [SerializeField] private float turnSpeed = 900f;

        private CharacterController _controller;
        private PlayerHealth _health;
        private PlayerWeapon _weapon;
        private float _verticalVelocity;
        private Vector3 _spawnPosition;

        public float MoveSpeed
        {
            get => moveSpeed;
            set => moveSpeed = value;
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _health = GetComponent<PlayerHealth>();
            _weapon = GetComponent<PlayerWeapon>();
            if (visual == null) visual = GetComponent<CharacterVisual>();
            _spawnPosition = transform.position;
        }

        public void SetCamera(Transform value)
        {
            cameraTransform = value;
        }

        private void Update()
        {
            if (_health != null && _health.IsDead) return;
            if (cameraTransform == null) return;

            // 保护：万一掉出世界，放回出生点。
            if (transform.position.y < -20f)
            {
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
            if (grounded && GameInput.GameplayEnabled && GameInput.ReadJumpPressed())
                _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);

            // 场景加载后的第一帧时间步可能很大，限制一下避免一步跨过地面。
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            _verticalVelocity += gravity * dt;

            Vector3 motion = wish * moveSpeed + Vector3.up * _verticalVelocity;
            _controller.Move(motion * dt);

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

            if (visual != null) visual.TickLocomotion(grounded, wish.magnitude * moveSpeed, _verticalVelocity);
        }
    }
}
