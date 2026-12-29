using RogueTPS.Inputs;
using RogueTPS.Player;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Cameras
{
    /// <summary>
    /// 越肩第三人称跟随相机：准星固定在屏幕中心，鼠标控制镜头水平/俯仰。
    /// 带球形检测避免穿墙。鼠标锁不住时（比如在编辑器里），鼠标停在画面左右边缘会继续转镜头。
    /// </summary>
    public sealed class TpsCameraRig : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 pivotOffset = new Vector3(0f, 1.9f, 0f);
        [SerializeField] private float distance = 5.2f;
        [SerializeField] private float shoulderOffset = 0.7f;
        [SerializeField] private float mouseSensitivity = 2.5f;
        [SerializeField] private float minPitch = -35f;
        [SerializeField] private float maxPitch = 60f;
        [SerializeField] private float edgeTurnSpeed = 120f;
        [SerializeField] private float edgeZone = 0.04f;
        [SerializeField] private float collisionRadius = 0.25f;
        [SerializeField] private LayerMask collisionMask = ~0;
        [SerializeField] private float shakeDuration = 0.3f;
        [SerializeField] private float shakeFrequency = 28f;
        /// <summary>右键精瞄（ADS）目标 FOV 相对基础 FOV 的倍率。</summary>
        [SerializeField, Range(0.6f, 0.85f)] private float aimFovMultiplier = 0.7f;
        /// <summary>非硬复位情况下 ADS 视野线性过渡时长（秒，使用不受 timeScale 影响的增量）。</summary>
        [SerializeField, Range(0.1f, 0.25f)] private float aimTransitionSeconds = 0.18f;

        private float _yaw;
        private float _pitch = 8f;
        private float _currentDistance = 5.2f;
        private float _shakeTimeLeft;
        private float _shakeAmplitude;
        private Vector3 _shakeOffset;
        private Camera _camera;
        private float _baseFov = 60f;
        private bool _fovCached;
        private float _adsBlend;
        private PlayerWeapon _targetWeapon;
        private PlayerHealth _targetHealth;

        /// <summary>当前震屏偏移（相机本地空间：x 右、y 上、z 前）。没在震时恒为 0。</summary>
        public Vector3 ShakeOffset => _shakeOffset;

        /// <summary>震屏剩余时间（秒）。</summary>
        public float ShakeTimeLeft => _shakeTimeLeft;

        private void Awake()
        {
            _currentDistance = distance;

            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0 && collisionMask.value == -1) collisionMask = collisionMask.value & ~(1 << playerLayer);

            if (aimFovMultiplier <= 0f) aimFovMultiplier = 0.7f;
            if (aimTransitionSeconds <= 0f) aimTransitionSeconds = 0.18f;
            EnsureFovCached();
        }

        /// <summary>加一次震屏：amplitude 是起始偏移幅度（米），在 shakeDuration 内线性衰减到 0。</summary>
        public void AddShake(float amplitude)
        {
            if (amplitude <= 0f) return;
            _shakeAmplitude = Mathf.Max(_shakeAmplitude, amplitude);
            _shakeTimeLeft = shakeDuration;
        }

        /// <summary>
        /// 抖动偏移的衰减。放在最前面：就算没有跟随目标，震屏也会按时消掉。
        /// 用不受时间缩放影响的增量——选增益时时间停住，震屏不会卡住不消。
        /// </summary>
        private void UpdateShake()
        {
            if (_shakeTimeLeft <= 0f)
            {
                _shakeOffset = Vector3.zero;
                _shakeAmplitude = 0f;
                return;
            }

            _shakeTimeLeft -= Time.unscaledDeltaTime;
            if (_shakeTimeLeft <= 0f)
            {
                _shakeTimeLeft = 0f;
                _shakeAmplitude = 0f;
                _shakeOffset = Vector3.zero;
                return;
            }

            float remaining = _shakeTimeLeft / Mathf.Max(0.0001f, shakeDuration);
            float time = Time.unscaledTime * shakeFrequency;
            _shakeOffset = new Vector3(Mathf.Sin(time), Mathf.Cos(time * 1.31f), 0f) * (_shakeAmplitude * remaining);
        }

        public void SetTarget(Transform value)
        {
            target = value;
            _yaw = 0f;
            _pitch = 8f;
            _targetWeapon = value != null ? value.GetComponent<PlayerWeapon>() : null;
            _targetHealth = value != null ? value.GetComponent<PlayerHealth>() : null;
        }

        private void LateUpdate()
        {
            UpdateShake();
            TickAimFov();
            if (target == null) return;

            if (GameInput.GameplayEnabled)
            {
                Vector2 look = GameInput.ReadLook();
                _yaw += look.x * mouseSensitivity;
                _pitch = Mathf.Clamp(_pitch - look.y * mouseSensitivity, minPitch, maxPitch);

                if (Cursor.lockState != CursorLockMode.Locked) EdgeTurn();
            }

            Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 pivot = target.position + pivotOffset;
            Vector3 desired = pivot + rotation * new Vector3(shoulderOffset, 0f, -distance);
            Vector3 dir = desired - pivot;
            float length = dir.magnitude;
            if (length < 0.001f) return;
            Vector3 dirNormalized = dir / length;

            float allowed = length;
            if (Physics.SphereCast(pivot, collisionRadius, dirNormalized, out RaycastHit hit, length, collisionMask, QueryTriggerInteraction.Ignore))
                allowed = Mathf.Max(0.5f, hit.distance - 0.05f);

            // 被挡住时立刻拉近，放开后平滑回到原距离。
            _currentDistance = allowed < _currentDistance
                ? allowed
                : Mathf.Lerp(_currentDistance, allowed, 1f - Mathf.Exp(-12f * Time.deltaTime));

            transform.SetPositionAndRotation(pivot + dirNormalized * _currentDistance + rotation * _shakeOffset, rotation);
        }

        /// <summary>基础视野 FOV（Awake 懒缓存场景初始值，绝不把已缩放的 ADS FOV 当基准）。</summary>
        public float BaseFov
        {
            get { EnsureFovCached(); return _baseFov; }
        }

        /// <summary>相机当前实时 FOV。</summary>
        public float CurrentFov
        {
            get { EnsureFovCached(); return _camera != null ? _camera.fieldOfView : 0f; }
        }

        public float AdsBlend => _adsBlend;
        public float AimFovMultiplier => aimFovMultiplier;

        private void OnDisable()
        {
            _adsBlend = 0f;
            EnsureFovCached();
            if (_camera != null) _camera.fieldOfView = _baseFov;
        }

        private void EnsureFovCached()
        {
            if (!_fovCached)
            {
                _camera = GetComponent<Camera>();
                if (_camera != null) _baseFov = _camera.fieldOfView;
                _fovCached = true;
            }
            else if (_camera == null)
            {
                _camera = GetComponent<Camera>();
            }
        }

        /// <summary>
        /// 自驱动 ADS 视野：在 target==null 提前 return 之前执行，保证丢目标/禁输入/暂停/近战立即复位 FOV。
        /// 只调 FOV 不改跟随距离与肩宽偏移，屏幕中心准星射线方向保持不变。
        /// </summary>
        private void TickAimFov()
        {
            EnsureFovCached();
            if (_camera == null) return;

            if (_targetWeapon != null && (target == null || _targetWeapon.transform != target)) _targetWeapon = null;
            if (_targetHealth != null && (target == null || _targetHealth.transform != target)) _targetHealth = null;
            if (target != null)
            {
                if (_targetWeapon == null) _targetWeapon = target.GetComponent<PlayerWeapon>();
                if (_targetHealth == null) _targetHealth = target.GetComponent<PlayerHealth>();
            }

            bool active = _targetWeapon != null && _targetWeapon.IsAimActive;
            bool hardReset = !GameInput.GameplayEnabled || Time.timeScale <= 0f || target == null
                || (_targetHealth != null && _targetHealth.IsDead)
                || (_targetWeapon != null && _targetWeapon.CurrentWeaponType == WeaponType.Melee);

            if (!active && hardReset)
            {
                _adsBlend = 0f;
            }
            else
            {
                _adsBlend = Mathf.MoveTowards(_adsBlend, active ? 1f : 0f,
                    Time.unscaledDeltaTime / Mathf.Max(0.01f, aimTransitionSeconds));
            }

            if (_adsBlend <= 0f) _camera.fieldOfView = _baseFov;
            else if (_adsBlend >= 1f) _camera.fieldOfView = _baseFov * aimFovMultiplier;
            else _camera.fieldOfView = Mathf.Lerp(_baseFov, _baseFov * aimFovMultiplier, _adsBlend);
        }

        /// <summary>鼠标没被锁定时的补救：鼠标停在画面左/右边缘，镜头继续往那边转。</summary>
        private void EdgeTurn()
        {
            if (edgeTurnSpeed <= 0f) return;

            Vector2 mouse = GameInput.ReadMousePosition();
            if (mouse.y < 0f || mouse.y > Screen.height) return;

            float edge = Screen.width * edgeZone;
            if (mouse.x <= edge) _yaw -= edgeTurnSpeed * Time.deltaTime;
            else if (mouse.x >= Screen.width - edge) _yaw += edgeTurnSpeed * Time.deltaTime;
        }
    }
}
