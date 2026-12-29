using System;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Player;
using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// 冲锋破城兵：接近到中距离后锁定方向蓄力，沿直线高速冲锋撞飞玩家或撞墙硬直。
    /// 全局冲锋令牌保证 3 秒内最多一只进入前摇，避免多只同时无解冲锋。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChargerBrain : EnemyBrainBase
    {
        public const float WindupDuration = 0.8f;
        public const float ChargeSpeed = 14f;
        public const float ChargeMaxDistance = 13f;
        public const float PlayerDamage = 24f;
        public const float KnockbackDistance = 6f;
        public const float HitStun = 1f;
        public const float WallStun = 1.8f;
        public const float MinRange = 8f;
        public const float MaxRange = 16f;

        private const float ChargeTokenInterval = 3f;
        private const float PlayerHitRadius = 1.3f;
        private const float WallProbeDistance = 1.4f;
        private const float WallProbeHeight = 0.9f;
        private const float SightEyeHeight = 1f;
        private const float TargetChestHeight = 1f;
        private const float StunDamageMultiplier = 1.25f;
        private const float TelegraphWidth = 2f;
        private const float TelegraphLength = ChargeMaxDistance;
        private const float TelegraphY = 0.05f;
        private const float TelegraphThickness = 0.04f;
        private const int TelegraphRenderQueue = 3100;
        private const string TelegraphObjectName = "ChargeTelegraph";
        private const string StunRingObjectName = "ChargeStunRing";
        private const float StunRingSpinSpeed = 720f;

        private static readonly Color TelegraphColor = new Color(1f, 0.16f, 0.1f, 0.38f);
        private static readonly Color StunRingColor = new Color(1f, 0.82f, 0.15f, 1f);

        private static float _lastGlobalWindupTime = float.NegativeInfinity;

        private enum ChargeState
        {
            Approach,
            Windup,
            Charging,
            Stunned
        }

        private readonly RaycastHit[] _hitBuffer = new RaycastHit[24];
        private ChargeState _state = ChargeState.Approach;
        private float _windupRemaining;
        private float _stunRemaining;
        private float _damage = PlayerDamage;
        private Vector3 _chargeDirection = Vector3.forward;
        private Vector3 _chargeStartPosition;
        private GameObject _telegraphObject;
        private Material _telegraphMaterial;
        private GameObject _stunRingObject;
        private Func<float, Vector3, float> _stunModifier;
        private bool _stunModifierActive;
        private bool _subscribedDied;

        /// <summary>是否处于 0.8 秒前摇。</summary>
        public bool IsWindup => _state == ChargeState.Windup;

        /// <summary>是否处于高速冲锋阶段。</summary>
        public bool IsCharging => _state == ChargeState.Charging;

        /// <summary>是否处于撞人或撞墙后的硬直。</summary>
        public bool IsStunned => _state == ChargeState.Stunned;

        /// <summary>硬直剩余秒数；未硬直时为 0。</summary>
        public float StunRemaining => IsStunned ? Mathf.Max(0f, _stunRemaining) : 0f;

        /// <summary>本次（或最近一次）冲锋锁定的水平方向。</summary>
        public Vector3 ChargeDirection => _chargeDirection;

        /// <summary>累计进入前摇的次数。</summary>
        public int ChargesStarted { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _lastGlobalWindupTime = float.NegativeInfinity;
        }

        protected override void OnAwake()
        {
            if (Health != null)
            {
                Health.Died += OnDied;
                _subscribedDied = true;
            }
        }

        private void OnDestroy()
        {
            if (_subscribedDied && Health != null) Health.Died -= OnDied;
            _subscribedDied = false;
            RemoveStunModifier();
            CleanupTelegraph();
            DestroyStunRing();
        }

        private void Update()
        {
            if (_stunRingObject != null)
            {
                _stunRingObject.transform.Rotate(0f, StunRingSpinSpeed * Time.deltaTime, 0f, Space.Self);
            }
        }

        /// <summary>按地图倍率缩放冲锋伤害（刷怪时调用一次）。</summary>
        public override void ScaleDamage(float scale)
        {
            _damage *= Mathf.Max(0f, scale);
        }

        public override Vector3 Think(float dt, Transform target, out Vector3 faceDirection)
        {
            faceDirection = transform.forward;
            if (Health != null && Health.IsDead) return Vector3.zero;
            if (Motor != null && Motor.IsFrozen) return Vector3.zero;

            Transform player = ResolvePlayerTransform(target);
            if (player == null) return Vector3.zero;

            switch (_state)
            {
                case ChargeState.Windup:
                    return TickWindup(dt, player, out faceDirection);
                case ChargeState.Charging:
                    return TickCharge(player, out faceDirection);
                case ChargeState.Stunned:
                    return TickStun(dt, out faceDirection);
                default:
                    return TickApproach(player, out faceDirection);
            }
        }

        private Vector3 TickApproach(Transform player, out Vector3 faceDirection)
        {
            GetFlatTarget(player, out float distance, out Vector3 direction);
            faceDirection = direction;
            if (Motor == null) return Vector3.zero;

            if (distance < MinRange)
            {
                return Motor.GetChaseVelocity(-direction);
            }

            if (distance > MaxRange)
            {
                return Motor.GetPathVelocity(direction);
            }

            Vector3 eye = transform.position + Vector3.up * SightEyeHeight;
            Vector3 chest = player.position + Vector3.up * TargetChestHeight;
            if (HasClearLineOfSight(eye, chest, player) && CanClaimChargeToken())
            {
                BeginWindup(direction);
                faceDirection = _chargeDirection;
            }

            return Motor.GetChaseVelocity(Vector3.zero);
        }

        private static bool CanClaimChargeToken()
        {
            return Time.time - _lastGlobalWindupTime >= ChargeTokenInterval;
        }

        private void BeginWindup(Vector3 direction)
        {
            _chargeDirection = NormalizeFlat(direction, transform.forward);
            _windupRemaining = WindupDuration;
            _state = ChargeState.Windup;
            ChargesStarted++;
            _lastGlobalWindupTime = Time.time;
            SpawnTelegraph();
        }

        private Vector3 TickWindup(float dt, Transform player, out Vector3 faceDirection)
        {
            faceDirection = _chargeDirection;
            _windupRemaining -= Mathf.Max(0f, dt);
            if (_windupRemaining > 0f) return Vector3.zero;

            _windupRemaining = 0f;
            CleanupTelegraph();
            BeginCharge();

            Vector3 chargeFace;
            Vector3 wish = TickCharge(player, out chargeFace);
            faceDirection = chargeFace;
            return wish;
        }

        private void BeginCharge()
        {
            _state = ChargeState.Charging;
            _chargeStartPosition = transform.position;
        }

        private Vector3 TickCharge(Transform player, out Vector3 faceDirection)
        {
            faceDirection = _chargeDirection;

            if (TryHitPlayer(player))
            {
                EnterStun(HitStun);
                return Vector3.zero;
            }

            Vector3 moved = transform.position - _chargeStartPosition;
            moved.y = 0f;
            if (moved.magnitude >= ChargeMaxDistance - 0.001f)
            {
                EnterStun(WallStun);
                return Vector3.zero;
            }

            if (HasWallAhead(_chargeDirection))
            {
                EnterStun(WallStun);
                return Vector3.zero;
            }

            return _chargeDirection * ChargeSpeed;
        }

        private bool TryHitPlayer(Transform player)
        {
            Vector3 toPlayer = player.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.magnitude > PlayerHitRadius) return false;

            PlayerHealth health = player.GetComponentInParent<PlayerHealth>();
            GameDirector game = GameDirector.Instance;
            if (health == null && game != null) health = game.PlayerHealth;
            if (health == null || health.IsDead || health.IsInvulnerable) return false;

            health.TakeDamage(_damage, player.position + Vector3.up);

            PlayerController controller = health.GetComponent<PlayerController>();
            if (controller == null && game != null) controller = game.PlayerController;
            if (controller == null) controller = player.GetComponentInParent<PlayerController>();
            if (controller != null) controller.ApplyKnockback(_chargeDirection, KnockbackDistance);
            return true;
        }

        private void EnterStun(float duration)
        {
            _state = ChargeState.Stunned;
            _stunRemaining = Mathf.Max(0f, duration);
            CleanupTelegraph();
            AddStunModifier();
            CreateStunRing();
        }

        private Vector3 TickStun(float dt, out Vector3 faceDirection)
        {
            faceDirection = transform.forward;
            _stunRemaining -= Mathf.Max(0f, dt);
            if (_stunRemaining > 0f) return Vector3.zero;

            _stunRemaining = 0f;
            ExitStun();
            return Vector3.zero;
        }

        private void ExitStun()
        {
            RemoveStunModifier();
            DestroyStunRing();
            _state = ChargeState.Approach;
        }

        private float ModifyStunDamage(float amount, Vector3 hitPoint)
        {
            return IsStunned ? amount * StunDamageMultiplier : amount;
        }

        private void AddStunModifier()
        {
            if (_stunModifierActive || Health == null) return;
            if (_stunModifier == null) _stunModifier = ModifyStunDamage;
            Health.AddDamageModifier(_stunModifier);
            _stunModifierActive = true;
        }

        private void RemoveStunModifier()
        {
            if (!_stunModifierActive || Health == null)
            {
                _stunModifierActive = false;
                return;
            }
            Health.RemoveDamageModifier(_stunModifier);
            _stunModifierActive = false;
        }

        private Transform ResolvePlayerTransform(Transform target)
        {
            if (target != null)
            {
                PlayerHealth targetHealth = target.GetComponentInParent<PlayerHealth>();
                if (targetHealth != null) return targetHealth.transform;
            }

            GameDirector game = GameDirector.Instance;
            if (game != null && game.PlayerTransform != null) return game.PlayerTransform;
            return target;
        }

        private bool HasClearLineOfSight(Vector3 from, Vector3 to, Transform target)
        {
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (distance < 0.05f) return true;

            int count = Physics.RaycastNonAlloc(from, delta / distance, _hitBuffer, distance,
                EnemyProjectile.WorldMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider collider = _hitBuffer[i].collider;
                if (collider == null) continue;
                if (collider.transform.IsChildOf(transform)) continue;
                if (target != null && collider.transform.IsChildOf(target)) continue;
                return false;
            }
            return true;
        }

        private bool HasWallAhead(Vector3 direction)
        {
            Vector3 origin = transform.position + Vector3.up * WallProbeHeight;
            int count = Physics.RaycastNonAlloc(origin, direction, _hitBuffer, WallProbeDistance,
                EnemyProjectile.WorldMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider collider = _hitBuffer[i].collider;
                if (collider == null) continue;
                if (collider.transform.IsChildOf(transform)) continue;
                if (collider.GetComponentInParent<EnemyHealth>() != null) continue;
                if (collider.GetComponentInParent<PlayerHealth>() != null) continue;
                return true;
            }
            return false;
        }

        private void SpawnTelegraph()
        {
            CleanupTelegraph();

            GameObject telegraph = GameObject.CreatePrimitive(PrimitiveType.Cube);
            telegraph.name = TelegraphObjectName;
            RemoveCollider(telegraph);

            _telegraphMaterial = CreateTelegraphMaterial(TelegraphColor);
            MeshRenderer renderer = telegraph.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = _telegraphMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            Vector3 start = transform.position;
            Vector3 center = new Vector3(start.x, TelegraphY, start.z) + _chargeDirection * (TelegraphLength * 0.5f);
            Transform telegraphTransform = telegraph.transform;
            telegraphTransform.position = center;
            telegraphTransform.rotation = Quaternion.LookRotation(_chargeDirection, Vector3.up);
            telegraphTransform.localScale = new Vector3(TelegraphWidth, TelegraphThickness, TelegraphLength);
            _telegraphObject = telegraph;
        }

        private void CleanupTelegraph()
        {
            if (_telegraphObject != null)
            {
                _telegraphObject.SetActive(false);
                Destroy(_telegraphObject);
                _telegraphObject = null;
            }

            if (_telegraphMaterial != null)
            {
                Destroy(_telegraphMaterial);
                _telegraphMaterial = null;
            }
        }

        private static Material CreateTelegraphMaterial(Color color)
        {
            Material material = new Material(FxMaterials.Unlit(color));
            if (material.HasProperty("_Surface"))
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            material.renderQueue = TelegraphRenderQueue;
            return material;
        }

        private void CreateStunRing()
        {
            if (_stunRingObject != null) return;

            GameObject root = new GameObject(StunRingObjectName);
            root.layer = gameObject.layer;
            root.transform.SetParent(transform, false);

            float scaleY = Mathf.Max(0.001f, Mathf.Abs(transform.lossyScale.y));
            float worldHeight = 2.2f;
            Collider body = GetComponent<Collider>();
            if (body != null)
            {
                float top = body.bounds.max.y - transform.position.y;
                worldHeight = Mathf.Max(1.4f, top + 0.35f);
            }
            root.transform.localPosition = new Vector3(0f, worldHeight / scaleY, 0f);
            root.transform.localRotation = Quaternion.identity;

            const int barCount = 8;
            Material material = FxMaterials.Unlit(StunRingColor);
            for (int i = 0; i < barCount; i++)
            {
                Quaternion angle = Quaternion.Euler(0f, 360f * i / barCount, 0f);
                GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bar.name = "Bar";
                bar.layer = gameObject.layer;
                RemoveCollider(bar);

                Transform barTransform = bar.transform;
                barTransform.SetParent(root.transform, false);
                barTransform.localPosition = angle * new Vector3(0f, 0f, 0.48f);
                barTransform.localRotation = angle;
                barTransform.localScale = new Vector3(0.16f, 0.05f, 0.42f);

                MeshRenderer renderer = bar.GetComponent<MeshRenderer>();
                if (renderer != null)
                {
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
            }

            _stunRingObject = root;
        }

        private void DestroyStunRing()
        {
            if (_stunRingObject == null) return;
            _stunRingObject.SetActive(false);
            Destroy(_stunRingObject);
            _stunRingObject = null;
        }

        private void OnDied(EnemyHealth enemy)
        {
            _state = ChargeState.Approach;
            _windupRemaining = 0f;
            _stunRemaining = 0f;
            CleanupTelegraph();
            RemoveStunModifier();
            DestroyStunRing();
        }

        private static Vector3 NormalizeFlat(Vector3 direction, Vector3 fallback)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
            {
                direction = fallback;
                direction.y = 0f;
            }
            if (direction.sqrMagnitude < 0.0001f) return Vector3.forward;
            return direction.normalized;
        }

        private static void RemoveCollider(GameObject go)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider == null) return;
            collider.enabled = false;
            Destroy(collider);
        }
    }
}
