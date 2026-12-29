using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Player;
using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// 激光狙击兵：与玩家保持远距离，冷却后先拉红线追踪，再锁定方向，最后发射瞬时激光。
    /// 锁定阶段不再追踪玩家，玩家横向移动即可离开弹道；移动仍由 EnemyController 执行。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SniperUnitBrain : EnemyBrainBase
    {
        private const float DefaultAimDuration = 1.4f;
        private const float DefaultLockPhaseDuration = 0.4f;
        private const float DefaultCooldownDuration = 2.5f;
        private const float TrackPhaseDuration = DefaultAimDuration - DefaultLockPhaseDuration;
        private const float KeepMinDistance = 22f;
        private const float KeepMaxDistance = 45f;
        private const float VisualOriginHeight = 1.4f;
        private const float FireOriginHeight = 1.3f;
        private const float TargetChestHeight = 1.2f;
        private const float FineLineWidth = 0.03f;
        private const float LockedLineWidth = 0.08f;
        private const float FlashLineWidth = 0.14f;
        private const float FlashDuration = 0.1f;
        private const float MaxLaserDistance = 80f;
        private const float DefaultDamage = 28f;
        private const string LineObjectName = "AimLine";

        private static readonly Color FineLineColor = new Color(1f, 0.18f, 0.12f, 1f);
        private static readonly Color LockedLineColor = new Color(1f, 0.82f, 0.72f, 1f);
        private static readonly Color FlashLineColor = new Color(1f, 0.96f, 0.9f, 1f);

        private readonly RaycastHit[] _sightHits = new RaycastHit[16];
        private GameObject _lineObject;
        private LineRenderer _line;
        private bool _subscribedDied;
        private bool _aiming;
        private bool _lockedPhase;
        private float _cooldown = DefaultCooldownDuration;
        private float _aimProgress;
        private float _lockedLineLength;
        private float _flashTimer;
        private float _damage = DefaultDamage;
        private Vector3 _aimDirection = Vector3.forward;
        private Vector3 _aimTargetPoint;
        private Vector3 _lockedTargetPoint;

        /// <summary>当前瞄准进度：0 → 1.4 秒；非瞄准阶段为 0。</summary>
        public float AimProgress => _aimProgress;

        /// <summary>是否处于最后 0.4 秒的锁定阶段。</summary>
        public bool IsLockedPhase => _lockedPhase;

        /// <summary>当前瞄准/锁定方向（世界空间单位向量）。</summary>
        public Vector3 AimDirection => _aimDirection;

        /// <summary>当前正在瞄准的目标点（胸口高度）。</summary>
        public Vector3 AimTargetPoint => _aimTargetPoint;

        /// <summary>累计发射的激光次数。</summary>
        public int ShotsFired { get; private set; }

        /// <summary>一次瞄准总时长（含锁定阶段）。</summary>
        public float AimDuration => DefaultAimDuration;

        /// <summary>锁定阶段时长。</summary>
        public float LockPhaseDuration => DefaultLockPhaseDuration;

        /// <summary>两次瞄准之间的冷却时长。</summary>
        public float CooldownDuration => DefaultCooldownDuration;

        /// <summary>锁定阶段剩余秒数；不在锁定时为 0。</summary>
        public float LockRemaining => _lockedPhase ? Mathf.Max(0f, DefaultAimDuration - _aimProgress) : 0f;

        protected override void OnAwake()
        {
            _cooldown = DefaultCooldownDuration;
            _aimProgress = 0f;
            _aiming = false;
            _lockedPhase = false;
            _aimDirection = transform.forward;
            _aimTargetPoint = transform.position + transform.forward * KeepMinDistance + Vector3.up * TargetChestHeight;
            BuildLine();
            if (Health != null)
            {
                Health.Died += OnDied;
                _subscribedDied = true;
            }
        }

        private void OnDisable()
        {
            SetLineVisible(false);
        }

        private void OnDestroy()
        {
            if (_subscribedDied && Health != null) Health.Died -= OnDied;
            _subscribedDied = false;
            if (_lineObject != null)
            {
                Destroy(_lineObject);
                _lineObject = null;
                _line = null;
            }
        }

        private void Update()
        {
            if (_flashTimer > 0f)
            {
                _flashTimer -= Time.deltaTime;
                if (_flashTimer <= 0f)
                {
                    _flashTimer = 0f;
                    SetLineVisible(false);
                }
            }

            // 冻结期间 EnemyController 不会调用 Think；这里主动收线，避免红线停在场上。
            GameDirector game = GameDirector.Instance;
            bool playerDead = game != null && game.PlayerHealth != null && game.PlayerHealth.IsDead;
            if ((Motor != null && Motor.IsFrozen) || playerDead)
            {
                SetLineVisible(false);
            }
            else if (_flashTimer > 0f)
            {
                SetLineVisible(true);
            }
        }

        /// <summary>按地图倍率缩放激光伤害（刷怪时调用一次）。</summary>
        public override void ScaleDamage(float scale)
        {
            _damage *= Mathf.Max(0f, scale);
        }

        public override Vector3 Think(float dt, Transform target, out Vector3 faceDirection)
        {
            faceDirection = transform.forward;

            if (target == null || (Health != null && Health.IsDead))
            {
                if (_flashTimer <= 0f) SetLineVisible(false);
                return Vector3.zero;
            }

            if (Motor != null && Motor.IsFrozen)
            {
                SetLineVisible(false);
                faceDirection = HorizontalOrFallback(_aimDirection);
                return Vector3.zero;
            }

            GetFlatTarget(target, out float distance, out Vector3 direction);
            Vector3 wish = ComputeMovement(distance, direction, target);
            faceDirection = direction;

            TickAttack(Mathf.Max(0f, dt), target, ref faceDirection);
            return wish;
        }

        private Vector3 ComputeMovement(float distance, Vector3 direction, Transform target)
        {
            if (Motor == null) return Vector3.zero;

            if (distance < KeepMinDistance)
            {
                return Motor.GetChaseVelocity(-direction);
            }

            if (distance > KeepMaxDistance)
            {
                return Motor.GetPathVelocity(direction);
            }

            if (!HasLineOfSight(GetVisualOrigin(), GetChestPoint(target), target))
            {
                // 距离合适但视线被挡：沿路绕到能重新看到玩家的位置，而不是原地等冷却。
                return Motor.GetPathVelocity(direction);
            }

            // 22～45 米内站定，只保留和同伴的间距速度。
            return Motor.GetChaseVelocity(Vector3.zero);
        }

        private void TickAttack(float dt, Transform target, ref Vector3 faceDirection)
        {
            if (dt <= 0f) return;

            float remaining = dt;
            if (!_aiming)
            {
                if (_cooldown > 0f)
                {
                    _cooldown -= remaining;
                    if (_cooldown > 0f)
                    {
                        if (_flashTimer <= 0f) SetLineVisible(false);
                        return;
                    }

                    remaining = Mathf.Max(0f, -_cooldown);
                    _cooldown = 0f;
                }

                BeginAim();
                if (remaining <= 0f)
                {
                    UpdateTrackingAim(target);
                    faceDirection = HorizontalOrFallback(_aimDirection);
                    ShowTrackingLine(target);
                    return;
                }
            }

            float nextProgress = Mathf.Min(DefaultAimDuration, _aimProgress + remaining);
            if (!_lockedPhase && nextProgress >= TrackPhaseDuration)
            {
                // 跨入锁定阶段的瞬间固定目标点与方向，之后玩家移动不再影响弹道。
                UpdateTrackingAim(target);
                EnterLockPhase();
            }

            _aimProgress = nextProgress;
            if (_lockedPhase)
            {
                faceDirection = HorizontalOrFallback(_aimDirection);
                if (_aimProgress >= DefaultAimDuration - 0.0001f)
                {
                    FireLaser();
                    return;
                }
                ShowLockedLine();
            }
            else
            {
                UpdateTrackingAim(target);
                faceDirection = HorizontalOrFallback(_aimDirection);
                ShowTrackingLine(target);
            }
        }

        private void BeginAim()
        {
            _aiming = true;
            _lockedPhase = false;
            _aimProgress = 0f;
        }

        private void UpdateTrackingAim(Transform target)
        {
            if (target == null) return;

            Vector3 fireOrigin = GetFireOrigin();
            Vector3 chest = GetChestPoint(target);
            Vector3 toTarget = chest - fireOrigin;
            if (toTarget.sqrMagnitude < 0.0001f) return;

            _aimTargetPoint = chest;
            _aimDirection = toTarget.normalized;
        }

        private void EnterLockPhase()
        {
            _lockedPhase = true;
            _lockedTargetPoint = _aimTargetPoint;
            _lockedLineLength = Mathf.Max(0.5f, Vector3.Distance(GetVisualOrigin(), _lockedTargetPoint));
            if (_line != null)
            {
                _line.startWidth = LockedLineWidth;
                _line.endWidth = LockedLineWidth;
                _line.sharedMaterial = FxMaterials.Unlit(LockedLineColor);
            }
        }

        private void FireLaser()
        {
            Vector3 origin = GetFireOrigin();
            Vector3 direction = _aimDirection.sqrMagnitude > 0.0001f ? _aimDirection.normalized : transform.forward;

            int mask = ~0;
            int enemyLayer = LayerMask.NameToLayer("Enemy");
            if (enemyLayer >= 0) mask &= ~(1 << enemyLayer);

            RaycastHit[] hits = Physics.RaycastAll(origin, direction, MaxLaserDistance, mask, QueryTriggerInteraction.Ignore);
            RaycastHit nearest = default(RaycastHit);
            bool hasHit = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider collider = hits[i].collider;
                if (collider == null) continue;
                if (collider.transform.IsChildOf(transform)) continue;
                if (collider.GetComponentInParent<EnemyHealth>() != null) continue;
                if (!hasHit || hits[i].distance < nearest.distance)
                {
                    nearest = hits[i];
                    hasHit = true;
                }
            }

            Vector3 endPoint = hasHit ? nearest.point : origin + direction * MaxLaserDistance;
            if (hasHit)
            {
                PlayerHealth playerHealth = nearest.collider.GetComponentInParent<PlayerHealth>();
                if (playerHealth != null) playerHealth.TakeDamage(_damage, nearest.point);
            }

            ShowFlashLine(origin, endPoint);
            ShotsFired++;
            _aiming = false;
            _lockedPhase = false;
            _aimProgress = 0f;
            _cooldown = DefaultCooldownDuration;
        }

        private void BuildLine()
        {
            if (_lineObject != null) return;

            _lineObject = new GameObject(LineObjectName);
            _lineObject.transform.SetParent(transform, false);
            _line = _lineObject.AddComponent<LineRenderer>();
            _line.useWorldSpace = true;
            _line.positionCount = 2;
            _line.alignment = LineAlignment.View;
            _line.textureMode = LineTextureMode.Stretch;
            _line.startWidth = FineLineWidth;
            _line.endWidth = FineLineWidth;
            _line.startColor = Color.white;
            _line.endColor = Color.white;
            _line.sharedMaterial = FxMaterials.Unlit(FineLineColor);
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _lineObject.SetActive(false);
        }

        private void ShowTrackingLine(Transform target)
        {
            if (_line == null || target == null) return;
            Vector3 from = GetVisualOrigin();
            Vector3 to = GetChestPoint(target);
            _line.startWidth = FineLineWidth;
            _line.endWidth = FineLineWidth;
            _line.sharedMaterial = FxMaterials.Unlit(FineLineColor);
            _line.SetPosition(0, from);
            _line.SetPosition(1, to);
            SetLineVisible(true);
        }

        private void ShowLockedLine()
        {
            if (_line == null) return;
            Vector3 from = GetVisualOrigin();
            Vector3 to = from + _aimDirection * _lockedLineLength;
            _line.startWidth = LockedLineWidth;
            _line.endWidth = LockedLineWidth;
            _line.sharedMaterial = FxMaterials.Unlit(LockedLineColor);
            _line.SetPosition(0, from);
            _line.SetPosition(1, to);
            SetLineVisible(true);
        }

        private void ShowFlashLine(Vector3 from, Vector3 to)
        {
            if (_line == null) return;
            _flashTimer = FlashDuration;
            _line.startWidth = FlashLineWidth;
            _line.endWidth = FlashLineWidth;
            _line.sharedMaterial = FxMaterials.Unlit(FlashLineColor);
            _line.SetPosition(0, from);
            _line.SetPosition(1, to);
            SetLineVisible(true);
        }

        private void SetLineVisible(bool visible)
        {
            if (_lineObject == null) return;
            if (_lineObject.activeSelf != visible) _lineObject.SetActive(visible);
        }

        private bool HasLineOfSight(Vector3 from, Vector3 to, Transform target)
        {
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (distance < 0.05f) return true;

            int count = Physics.RaycastNonAlloc(from, delta / distance, _sightHits, distance,
                EnemyProjectile.WorldMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider collider = _sightHits[i].collider;
                if (collider == null) continue;
                if (collider.transform.IsChildOf(transform)) continue;
                if (target != null && collider.transform.IsChildOf(target)) continue;
                return false;
            }
            return true;
        }

        private Vector3 GetVisualOrigin()
        {
            return transform.position + Vector3.up * VisualOriginHeight;
        }

        private Vector3 GetFireOrigin()
        {
            return transform.position + Vector3.up * FireOriginHeight;
        }

        private static Vector3 GetChestPoint(Transform target)
        {
            return target.position + Vector3.up * TargetChestHeight;
        }

        private static Vector3 HorizontalOrFallback(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return Vector3.forward;
            return direction.normalized;
        }

        private void OnDied(EnemyHealth enemy)
        {
            _aiming = false;
            _lockedPhase = false;
            _aimProgress = 0f;
            _flashTimer = 0f;
            SetLineVisible(false);
        }
    }
}
