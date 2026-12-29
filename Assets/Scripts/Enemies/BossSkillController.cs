using System.Collections;
using System.Collections.Generic;
using RogueTPS.Characters;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Player;
using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>Boss 技能主题（按地图选默认技能组）。</summary>
    public enum BossSkillProfile
    {
        Auto = 0,
        Frost = 1,
        Sand = 2,
        Grove = 3
    }

    /// <summary>
    /// Boss 多技能轮盘与阶段狂暴：按地图主题选择技能组，冷却就绪后按权重随机施放。
    /// 技能全程接管 EnemyController（ExternalControl），结束时或 Boss 死亡时释放。
    /// </summary>
    public sealed class BossSkillController : MonoBehaviour
    {
        private enum SkillId
        {
            GroundSlamDash = 0,
            RingBarrage = 1,
            FanSpiral = 2,
            LeapSlam = 3,
            RockRain = 4
        }

        private const float NormalInterval = 5.0f;
        private const float EnragedInterval = 3.8f;
        private const float FirstCastDelay = 1.6f;
        private const float EnrageThreshold = 0.4f;
        private const float MuzzleHeight = 0.9f;

        private const float GroundSlamDashCooldown = 9.0f;
        private const float SandEnragedDashCooldown = 6.5f;
        private const float RingBarrageCooldown = 8.0f;
        private const float FanSpiralCooldown = 7.5f;
        private const float LeapSlamCooldown = 9.0f;
        private const float RockRainCooldown = 10.0f;

        private const float DashWarningDuration = 0.8f;
        private const float DashSpeed = 14.0f;
        private const float DashDistance = 12.0f;
        private const float DashWidth = 4.0f; // 预警条宽 = 2 × DashHitRadius，保证预警与判伤一致
        private const float DashHitRadius = 2.0f;
        private const float DashDamage = 25.0f;
        private const float DashKnockback = 4.0f;
        private const float DashStunDuration = 1.5f;
        private const float DashWallProbe = 0.8f;
        private const float DashMaxDuration = 1.5f;

        private const float RingWarningDuration = 0.7f;
        private const float RingVolleyDelay = 0.35f;
        private const float RingBulletSpeed = 11.0f;
        private const float RingBulletDamage = 12.0f;
        private const float RingBulletLifetime = 30.0f / 11.0f;

        private const float FanWarningDuration = 0.7f;
        private const int FanVolleys = 4;
        private const int FanBulletsPerVolley = 7;
        private const float FanHalfAngle = 60.0f;
        private const float FanVolleyInterval = 0.25f;
        private const float FanRoundRotation = 12.0f;
        private const float FanBulletSpeed = 13.0f;
        private const float FanBulletDamage = 10.0f;
        private const float FanBulletLifetime = 2.5f;

        private const float LeapWarningDuration = 0.6f;
        private const float LeapTelegraphDuration = 1.2f;
        private const float LeapRadius = 5.0f;
        private const float LeapFlightDuration = 0.6f;
        private const float LeapArcHeight = 3.0f;
        private const float LeapLandDamage = 25.0f;
        private const float LeapShockDelay = 0.35f;
        private const float LeapShockStartRadius = 4.0f;
        private const float LeapShockEndRadius = 14.0f;
        private const float LeapShockDuration = 0.55f;
        private const float LeapShockHalfThickness = 0.5f;
        private const float LeapPlayerRadius = 0.45f;
        private const float LeapJumpThreshold = 0.9f;
        private const float LeapShockDamage = 15.0f;
        private const float LeapStunDuration = 1.0f;

        private const float RockRainWarning = 1.3f;
        private const int RockRainCount = 5;
        private const float RockRainRadius = 3.0f;
        private const float RockRainDamage = 22.0f;
        private const float RockRainMinOffset = 3.0f;
        private const float RockRainMaxOffset = 12.0f;
        private const float RockRainZoneDuration = 3.0f;

        private static readonly SkillId[] AllSkills =
        {
            SkillId.GroundSlamDash,
            SkillId.RingBarrage,
            SkillId.FanSpiral,
            SkillId.LeapSlam,
            SkillId.RockRain
        };

        private static readonly SkillId[] FrostSkills =
        {
            SkillId.FanSpiral,
            SkillId.RingBarrage,
            SkillId.LeapSlam
        };

        private static readonly SkillId[] FrostEnragedSkills =
        {
            SkillId.FanSpiral,
            SkillId.RingBarrage,
            SkillId.LeapSlam,
            SkillId.RockRain
        };

        private static readonly SkillId[] SandSkills =
        {
            SkillId.GroundSlamDash,
            SkillId.RockRain,
            SkillId.LeapSlam
        };

        private static readonly SkillId[] GroveSkills =
        {
            SkillId.GroundSlamDash,
            SkillId.RingBarrage,
            SkillId.FanSpiral,
            SkillId.RockRain
        };

        private static readonly string[] SkillNames =
        {
            "GroundSlamDash",
            "RingBarrage",
            "FanSpiral",
            "LeapSlam",
            "RockRain"
        };

        private EnemyHealth _health;
        private EnemyController _motor;
        private EnemyTag _tag;
        private CharacterVisual _visual;
        private readonly Dictionary<SkillId, float> _cooldowns = new Dictionary<SkillId, float>();
        private float _skillTimer;
        private bool _dead;
        private bool _ownsExternalControl;
        private GameObject _tempVisual;
        private Material _tempMaterial;

        /// <summary>当前技能主题；Auto 会按地图解析成具体主题。</summary>
        public BossSkillProfile Profile { get; private set; }

        /// <summary>当前是否正在施放技能（含前摇、执行与收招硬直）。</summary>
        public bool IsCasting { get; private set; }

        /// <summary>生命降到 40% 以下后进入狂暴。</summary>
        public bool IsEnraged { get; private set; }

        /// <summary>当前技能名；未施放时为空串。</summary>
        public string CurrentSkillName { get; private set; } = string.Empty;

        /// <summary>技能间隔：普通 5 秒，狂暴 3.8 秒。</summary>
        public float SkillInterval => IsEnraged ? EnragedInterval : NormalInterval;

        /// <summary>已经开始的技能施放次数。</summary>
        public int CastsStarted { get; private set; }

        /// <summary>设置技能主题；Auto 按当前地图序号解析（0 冰霜、1 赤砂、2 幽影）。</summary>
        public void Configure(BossSkillProfile profile)
        {
            Profile = profile;
            ResolveProfileIfNeeded();
        }

        private void Awake()
        {
            _health = GetComponent<EnemyHealth>();
            _motor = GetComponent<EnemyController>();
            _tag = GetComponent<EnemyTag>();
            _visual = GetComponent<CharacterVisual>();
            Profile = BossSkillProfile.Auto;
            _skillTimer = FirstCastDelay;
            for (int i = 0; i < AllSkills.Length; i++) _cooldowns[AllSkills[i]] = 0f;
            if (_health != null) _health.Died += OnBossDied;
            if (_health == null || _motor == null) enabled = false;
        }

        private void Start()
        {
            ResolveProfileIfNeeded();
        }

        private void OnDestroy()
        {
            if (_health != null) _health.Died -= OnBossDied;
            StopAllCoroutines();
            GroundTelegraph.SetPaused(false);
            ReleaseExternalControl();
            DestroyTempVisual();
        }

        private void OnDisable()
        {
            GroundTelegraph.SetPaused(false);
            if (IsCasting || _ownsExternalControl) StopCast();
            else DestroyTempVisual();
        }

        private void Update()
        {
            if (_dead || _health == null || _motor == null) return;
            if (_health.IsDead)
            {
                OnBossDied(_health);
                return;
            }
            if (_tag != null && !_tag.IsBoss) return;

            ResolveProfileIfNeeded();
            UpdateEnrage();

            GameDirector game = GameDirector.Instance;
            bool canFight = game != null
                && game.CurrentPhase == GameDirector.Phase.Fighting
                && game.PlayerTransform != null
                && game.PlayerHealth != null
                && !game.PlayerHealth.IsDead;
            if (!canFight)
            {
                if (IsCasting) StopCast();
                return;
            }

            // Boss 被冻结时暂停地面预警计时（与 WaitCast 的技能暂停同步），解冻后继续。
            bool frozen = _motor.IsFrozen;
            GroundTelegraph.SetPaused(frozen);
            if (frozen) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            TickCooldowns(dt);
            if (IsCasting) return;

            _skillTimer -= dt;
            if (_skillTimer > 0f) return;

            if (!TryStartSkill())
            {
                float wait = GetShortestCooldown();
                _skillTimer = wait > 0.05f ? wait : 0.25f;
            }
        }

        private void ResolveProfileIfNeeded()
        {
            if (Profile != BossSkillProfile.Auto) return;
            GameDirector game = GameDirector.Instance;
            int index = game != null ? game.MapIndex : 0;
            int mapped = index % 3;
            if (mapped < 0) mapped = 0;
            if (mapped == 1) Profile = BossSkillProfile.Sand;
            else if (mapped == 2) Profile = BossSkillProfile.Grove;
            else Profile = BossSkillProfile.Frost;
        }

        private void UpdateEnrage()
        {
            if (IsEnraged || _health == null || _health.MaxHealth <= 0f) return;
            if (_health.Health / _health.MaxHealth > EnrageThreshold) return;
            IsEnraged = true;
            if (_visual != null) _visual.PlayFlash(0.35f);
        }

        private void OnBossDied(EnemyHealth enemy)
        {
            _dead = true;
            StopCast();
            enabled = false;
        }

        private void TickCooldowns(float dt)
        {
            for (int i = 0; i < AllSkills.Length; i++)
            {
                SkillId skill = AllSkills[i];
                float remaining = _cooldowns[skill];
                if (remaining > 0f) _cooldowns[skill] = Mathf.Max(0f, remaining - dt);
            }
        }

        private bool TryStartSkill()
        {
            SkillId[] skills = GetSkillsForProfile();
            SkillId[] ready = new SkillId[skills.Length];
            float totalWeight = 0f;
            int readyCount = 0;
            for (int i = 0; i < skills.Length; i++)
            {
                SkillId skill = skills[i];
                if (_cooldowns[skill] > 0f) continue;
                ready[readyCount] = skill;
                totalWeight += GetSkillWeight(skill);
                readyCount++;
            }

            if (readyCount == 0) return false;

            float roll = Random.value * totalWeight;
            SkillId chosen = ready[readyCount - 1];
            for (int i = 0; i < readyCount; i++)
            {
                roll -= GetSkillWeight(ready[i]);
                if (roll <= 0f)
                {
                    chosen = ready[i];
                    break;
                }
            }

            BeginCast(chosen);
            return true;
        }

        private SkillId[] GetSkillsForProfile()
        {
            switch (Profile)
            {
                case BossSkillProfile.Sand:
                    return SandSkills;
                case BossSkillProfile.Grove:
                    return GroveSkills;
                default:
                    return IsEnraged ? FrostEnragedSkills : FrostSkills;
            }
        }

        private float GetShortestCooldown()
        {
            SkillId[] skills = GetSkillsForProfile();
            float shortest = float.MaxValue;
            for (int i = 0; i < skills.Length; i++)
            {
                float remaining = _cooldowns[skills[i]];
                if (remaining < shortest) shortest = remaining;
            }
            return shortest == float.MaxValue ? 0f : Mathf.Max(0f, shortest);
        }

        private float GetSkillCooldown(SkillId skill)
        {
            switch (skill)
            {
                case SkillId.GroundSlamDash:
                    return Profile == BossSkillProfile.Sand && IsEnraged ? SandEnragedDashCooldown : GroundSlamDashCooldown;
                case SkillId.RingBarrage:
                    return RingBarrageCooldown;
                case SkillId.FanSpiral:
                    return FanSpiralCooldown;
                case SkillId.LeapSlam:
                    return LeapSlamCooldown;
                case SkillId.RockRain:
                    return RockRainCooldown;
                default:
                    return 8.0f;
            }
        }

        private float GetSkillWeight(SkillId skill)
        {
            switch (skill)
            {
                case SkillId.GroundSlamDash:
                    return 1.1f;
                case SkillId.LeapSlam:
                    return 1.1f;
                case SkillId.RockRain:
                    return 0.9f;
                default:
                    return 1.0f;
            }
        }

        private void BeginCast(SkillId skill)
        {
            IsCasting = true;
            CurrentSkillName = SkillNames[(int)skill];
            CastsStarted++;
            _cooldowns[skill] = GetSkillCooldown(skill);
            _motor.ExternalVelocity = Vector3.zero;
            _motor.ExternalControl = true;
            _ownsExternalControl = true;
            StartCoroutine(RunSkill(skill));
        }

        private void EndCast()
        {
            if (!IsCasting) return;
            IsCasting = false;
            CurrentSkillName = string.Empty;
            GroundTelegraph.SetPaused(false);
            ReleaseExternalControl();
            DestroyTempVisual();
            _skillTimer = SkillInterval;
        }

        private void StopCast()
        {
            StopAllCoroutines();
            bool wasCasting = IsCasting;
            IsCasting = false;
            CurrentSkillName = string.Empty;
            GroundTelegraph.SetPaused(false);
            ReleaseExternalControl();
            DestroyTempVisual();
            if (wasCasting) _skillTimer = SkillInterval;
        }

        private void ReleaseExternalControl()
        {
            if (!_ownsExternalControl) return;
            _ownsExternalControl = false;
            if (_motor != null)
            {
                _motor.ExternalVelocity = Vector3.zero;
                _motor.ExternalControl = false;
            }
        }

        private IEnumerator RunSkill(SkillId skill)
        {
            switch (skill)
            {
                case SkillId.GroundSlamDash:
                    yield return RunGroundSlamDash();
                    break;
                case SkillId.RingBarrage:
                    yield return RunRingBarrage();
                    break;
                case SkillId.FanSpiral:
                    yield return RunFanSpiral();
                    break;
                case SkillId.LeapSlam:
                    yield return RunLeapSlam();
                    break;
                case SkillId.RockRain:
                    yield return RunRockRain();
                    break;
            }
            if (_dead) yield break;
            EndCast();
        }

        /// <summary>技能计时等待：Boss 被冻结时暂停并清空外部速度。</summary>
        private IEnumerator WaitCast(float seconds)
        {
            float remaining = Mathf.Max(0f, seconds);
            while (remaining > 0f)
            {
                if (_motor.IsFrozen)
                {
                    _motor.ExternalVelocity = Vector3.zero;
                    yield return null;
                    continue;
                }
                float dt = Time.deltaTime;
                if (dt <= 0f)
                {
                    yield return null;
                    continue;
                }
                remaining -= dt;
                yield return null;
            }
        }

        private Color ProfileColor
        {
            get
            {
                switch (Profile)
                {
                    case BossSkillProfile.Frost:
                        return new Color(0.42f, 0.82f, 1f, 1f);
                    case BossSkillProfile.Sand:
                        return new Color(1f, 0.6f, 0.25f, 1f);
                    case BossSkillProfile.Grove:
                        return new Color(0.62f, 0.42f, 1f, 1f);
                    default:
                        return new Color(1f, 0.35f, 0.25f, 1f);
                }
            }
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static Vector3 ClosestPointOnSegment(Vector3 a, Vector3 b, Vector3 point)
        {
            Vector3 ab = b - a;
            ab.y = 0f;
            Vector3 ap = point - a;
            ap.y = 0f;
            float lengthSq = ab.sqrMagnitude;
            if (lengthSq < 0.000001f) return a;
            float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / lengthSq);
            return a + ab * t;
        }

        private static Vector3 FlatDirection(Vector3 from, Vector3 to, Vector3 fallback)
        {
            Vector3 delta = to - from;
            delta.y = 0f;
            if (delta.sqrMagnitude < 0.0001f)
            {
                delta = fallback;
                delta.y = 0f;
            }
            if (delta.sqrMagnitude < 0.0001f) return Vector3.forward;
            return delta.normalized;
        }

        private static float ResolveGround(Vector3 position, float fallbackY)
        {
            Vector3 origin = new Vector3(position.x, fallbackY + 3f, position.z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 12f, EnemyProjectile.WorldMask, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return fallbackY;
        }

        private static Transform GetPlayerTransform()
        {
            GameDirector game = GameDirector.Instance;
            return game != null ? game.PlayerTransform : null;
        }

        private static bool TryGetPlayer(out Transform player, out PlayerHealth health, out PlayerController controller)
        {
            GameDirector game = GameDirector.Instance;
            player = game != null ? game.PlayerTransform : null;
            health = game != null ? game.PlayerHealth : null;
            controller = game != null ? game.PlayerController : null;
            return player != null && health != null && !health.IsDead;
        }

        private IEnumerator RunGroundSlamDash()
        {
            Vector3 lockedDir = FlatDirection(transform.position, transform.position + transform.forward, transform.forward);
            Transform target = GetPlayerTransform();
            if (target != null) lockedDir = FlatDirection(transform.position, target.position, transform.forward);
            transform.rotation = Quaternion.LookRotation(lockedDir);

            GroundTelegraph.SpawnLine(transform.position, lockedDir, DashDistance, DashWidth, DashWarningDuration, ProfileColor);
            _motor.ExternalVelocity = Vector3.zero;
            yield return WaitCast(DashWarningDuration);

            bool hitPlayer = false;
            float traveled = 0f;
            float elapsed = 0f;
            Vector3 dashStart = transform.position;
            Vector3 previous = transform.position;
            while (traveled < DashDistance && elapsed < DashMaxDuration)
            {
                if (_motor.IsFrozen)
                {
                    _motor.ExternalVelocity = Vector3.zero;
                    yield return null;
                    continue;
                }
                float dt = Time.deltaTime;
                if (dt <= 0f)
                {
                    _motor.ExternalVelocity = Vector3.zero;
                    yield return null;
                    continue;
                }
                elapsed += dt;

                Vector3 rayOrigin = transform.position + Vector3.up * 0.8f;
                if (Physics.Raycast(rayOrigin, lockedDir, DashWallProbe, EnemyProjectile.WorldMask, QueryTriggerInteraction.Ignore)) break;

                _motor.ExternalVelocity = lockedDir * DashSpeed;
                yield return null;

                Vector3 current = transform.position;
                traveled += HorizontalDistance(current, previous);
                previous = current;

                if (!hitPlayer && TryGetPlayer(out Transform playerNow, out PlayerHealth health, out PlayerController controller))
                {
                    Vector3 closest = ClosestPointOnSegment(dashStart, transform.position, playerNow.position);
                    if (HorizontalDistance(closest, playerNow.position) <= DashHitRadius)
                    {
                        hitPlayer = true;
                        health.TakeDamage(DashDamage);
                        if (controller != null && !health.IsInvulnerable) controller.ApplyKnockback(lockedDir, DashKnockback);
                    }
                }
            }
            _motor.ExternalVelocity = Vector3.zero;

            CreateSpinRing(transform.position, 1.15f);
            float stunRemaining = DashStunDuration;
            while (stunRemaining > 0f)
            {
                if (_motor.IsFrozen)
                {
                    _motor.ExternalVelocity = Vector3.zero;
                    yield return null;
                    continue;
                }
                float dt = Time.deltaTime;
                if (dt > 0f)
                {
                    stunRemaining -= dt;
                    if (_tempVisual != null)
                    {
                        _tempVisual.transform.Rotate(0f, 360f * dt, 0f, Space.World);
                        Vector3 position = transform.position;
                        float groundY = ResolveGround(position, position.y);
                        _tempVisual.transform.position = new Vector3(position.x, groundY + 0.07f, position.z);
                    }
                }
                yield return null;
            }
            DestroyTempVisual();
        }

        private IEnumerator RunRingBarrage()
        {
            // 环形弹幕没有固定的地面判伤范围，前摇用 Boss 自身发光提示，避免地面圆圈误导安全区。
            if (_visual != null) _visual.PlayFlash(RingWarningDuration);
            yield return WaitCast(RingWarningDuration);

            int ringCount = IsEnraged ? 3 : 2;
            int perRing = IsEnraged ? 18 : 16;
            Color color = ProfileColor;
            for (int ring = 0; ring < ringCount; ring++)
            {
                if (ring > 0) yield return WaitCast(RingVolleyDelay);
                Vector3 origin = transform.position + Vector3.up * MuzzleHeight;
                float offset = ring % 2 == 1 ? Mathf.PI / perRing : 0f;
                for (int i = 0; i < perRing; i++)
                {
                    float angle = offset + i * (Mathf.PI * 2f / perRing);
                    Vector3 direction = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                    BossBullet.Spawn(origin, direction, RingBulletSpeed, RingBulletDamage, RingBulletLifetime, color);
                }
            }
        }

        private IEnumerator RunFanSpiral()
        {
            Transform target = GetPlayerTransform();
            Vector3 fallback = transform.forward;
            Vector3 lockedDir = target != null
                ? FlatDirection(transform.position, target.position, fallback)
                : FlatDirection(transform.position, transform.position + fallback, fallback);
            transform.rotation = Quaternion.LookRotation(lockedDir);

            // 扇形弹幕前摇同样用 Boss 自身发光提示，不画与判伤无关的地面圈。
            if (_visual != null) _visual.PlayFlash(FanWarningDuration);
            yield return WaitCast(FanWarningDuration);

            Color color = ProfileColor;
            float baseYaw = Mathf.Atan2(lockedDir.x, lockedDir.z) * Mathf.Rad2Deg;
            for (int round = 0; round < FanVolleys; round++)
            {
                if (round > 0) yield return WaitCast(FanVolleyInterval);
                Vector3 origin = transform.position + Vector3.up * MuzzleHeight;
                float roundOffset = round * FanRoundRotation;
                for (int i = 0; i < FanBulletsPerVolley; i++)
                {
                    float spread = -FanHalfAngle + i * (FanHalfAngle * 2f / (FanBulletsPerVolley - 1));
                    float yaw = baseYaw + spread + roundOffset;
                    Vector3 direction = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                    BossBullet.Spawn(origin, direction, FanBulletSpeed, FanBulletDamage, FanBulletLifetime, color);
                }
            }
        }

        private void CreateSpinRing(Vector3 position, float radius)
        {
            DestroyTempVisual();
            Color color = new Color(1f, 0.85f, 0.2f, 0.9f);
            Material material = CreateTransparentMaterial(color);
            var root = new GameObject("BossStunRing");
            float groundY = ResolveGround(position, position.y);
            root.transform.position = new Vector3(position.x, groundY + 0.07f, position.z);

            for (int i = 0; i < 4; i++)
            {
                float angle = i * 90f;
                float radians = angle * Mathf.Deg2Rad;
                GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bar.name = "StunBar";
                bar.transform.SetParent(root.transform, false);
                bar.transform.localPosition = new Vector3(Mathf.Sin(radians) * radius, 0f, Mathf.Cos(radians) * radius);
                bar.transform.localRotation = Quaternion.Euler(0f, angle, 0f);
                bar.transform.localScale = new Vector3(0.16f, 0.03f, 0.7f);
                RemoveCollider(bar);
                MeshRenderer renderer = bar.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            _tempVisual = root;
            _tempMaterial = material;
        }

        private void DestroyTempVisual()
        {
            if (_tempVisual != null) Destroy(_tempVisual);
            _tempVisual = null;
            if (_tempMaterial != null) Destroy(_tempMaterial);
            _tempMaterial = null;
        }

        private static void RemoveCollider(GameObject go)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider == null) return;
            collider.enabled = false;
            Destroy(collider);
        }

        private IEnumerator RunLeapSlam()
        {
            Vector3 startPosition = transform.position;
            float startGroundY = ResolveGround(startPosition, startPosition.y);
            Transform target = GetPlayerTransform();
            Vector3 anchor = target != null ? target.position : startPosition + transform.forward * LeapRadius;
            float landingGroundY = ResolveGround(anchor, startGroundY);
            Vector3 landing = new Vector3(anchor.x, landingGroundY, anchor.z);

            GroundTelegraph.SpawnCircle(landing, LeapRadius, LeapTelegraphDuration, ProfileColor);
            Vector3 faceDir = FlatDirection(startPosition, landing, transform.forward);
            transform.rotation = Quaternion.LookRotation(faceDir);
            _motor.ExternalVelocity = Vector3.zero;
            yield return WaitCast(LeapWarningDuration);

            float flightElapsed = 0f;
            while (flightElapsed < LeapFlightDuration)
            {
                if (_motor.IsFrozen)
                {
                    _motor.ExternalVelocity = Vector3.zero;
                    yield return null;
                    continue;
                }
                float dt = Time.deltaTime;
                if (dt <= 0f)
                {
                    _motor.ExternalVelocity = Vector3.zero;
                    yield return null;
                    continue;
                }
                flightElapsed += dt;
                float t = Mathf.Clamp01(flightElapsed / LeapFlightDuration);
                Vector3 targetPosition = Vector3.Lerp(startPosition, landing, t)
                    + Vector3.up * (4f * LeapArcHeight * t * (1f - t));
                Vector3 current = transform.position;
                _motor.ExternalVelocity = (targetPosition - current) / dt;
                yield return null;
            }
            _motor.ExternalVelocity = Vector3.zero;
            _motor.SnapTo(landing);

            GameDirector game = GameDirector.Instance;
            Transform player = game != null ? game.PlayerTransform : null;
            PlayerHealth health = game != null ? game.PlayerHealth : null;
            if (player != null && health != null && !health.IsDead
                && HorizontalDistance(landing, player.position) <= LeapRadius)
            {
                health.TakeDamage(LeapLandDamage);
            }
            ImpactFlash.Spawn(landing + Vector3.up * 0.3f, 1.2f);

            yield return WaitCast(LeapShockDelay);

            CreateGroundDisc(landing, LeapShockStartRadius, ProfileColor, 0.28f);
            bool shockHit = false;
            float shockElapsed = 0f;
            while (shockElapsed < LeapShockDuration)
            {
                if (_motor.IsFrozen)
                {
                    _motor.ExternalVelocity = Vector3.zero;
                    yield return null;
                    continue;
                }
                float dt = Time.deltaTime;
                if (dt <= 0f)
                {
                    _motor.ExternalVelocity = Vector3.zero;
                    yield return null;
                    continue;
                }
                shockElapsed += dt;
                float t = Mathf.Clamp01(shockElapsed / LeapShockDuration);
                float radius = Mathf.Lerp(LeapShockStartRadius, LeapShockEndRadius, t);
                if (_tempVisual != null)
                {
                    _tempVisual.transform.localScale = new Vector3(radius * 2f, 0.02f, radius * 2f);
                }

                if (!shockHit && player != null && health != null && !health.IsDead)
                {
                    float halfBand = LeapShockHalfThickness + LeapPlayerRadius;
                    float distance = HorizontalDistance(landing, player.position);
                    if (distance >= radius - halfBand && distance <= radius + halfBand)
                    {
                        float playerGroundY = ResolveGround(player.position, landingGroundY);
                        if (player.position.y - playerGroundY <= LeapJumpThreshold)
                        {
                            shockHit = true;
                            health.TakeDamage(LeapShockDamage);
                            ImpactFlash.Spawn(player.position + Vector3.up * 0.8f, 0.6f);
                        }
                    }
                }
                yield return null;
            }
            DestroyTempVisual();

            float remainingStun = LeapStunDuration - (LeapShockDelay + LeapShockDuration);
            if (remainingStun > 0f) yield return WaitCast(remainingStun);
        }

        private IEnumerator RunRockRain()
        {
            Transform player = GetPlayerTransform();
            Vector3 anchor = player != null ? player.position : transform.position + transform.forward * 6f;
            float anchorGroundY = ResolveGround(anchor, transform.position.y);
            Vector3[] centers = new Vector3[RockRainCount];
            centers[0] = new Vector3(anchor.x, anchorGroundY, anchor.z);
            for (int i = 1; i < RockRainCount; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float distance = Random.Range(RockRainMinOffset, RockRainMaxOffset);
                float x = anchor.x + Mathf.Sin(angle) * distance;
                float z = anchor.z + Mathf.Cos(angle) * distance;
                float groundY = ResolveGround(new Vector3(x, anchorGroundY, z), anchorGroundY);
                centers[i] = new Vector3(x, groundY, z);
            }

            Color color = ProfileColor;
            for (int i = 0; i < centers.Length; i++)
            {
                GroundTelegraph.SpawnCircle(centers[i], RockRainRadius, RockRainWarning, color);
            }
            if (_visual != null) _visual.PlayFlash(0.22f);
            yield return WaitCast(RockRainWarning);

            GameDirector game = GameDirector.Instance;
            Transform target = game != null ? game.PlayerTransform : null;
            PlayerHealth health = game != null ? game.PlayerHealth : null;
            bool playerAlive = target != null && health != null && !health.IsDead;
            bool playerHit = false;
            for (int i = 0; i < centers.Length; i++)
            {
                Vector3 center = centers[i];
                ImpactFlash.Spawn(new Vector3(center.x, center.y + 0.25f, center.z), 0.9f);
                if (playerAlive && !playerHit && HorizontalDistance(center, target.position) <= RockRainRadius)
                {
                    playerHit = true;
                }
            }
            if (playerHit) health.TakeDamage(RockRainDamage);

            if (Profile == BossSkillProfile.Frost)
            {
                for (int i = 0; i < centers.Length; i++)
                {
                    BossGroundZone.SpawnFrost(centers[i], RockRainRadius, RockRainZoneDuration);
                }
            }
            else if (Profile == BossSkillProfile.Sand)
            {
                for (int i = 0; i < centers.Length; i++)
                {
                    BossGroundZone.SpawnBurn(centers[i], RockRainRadius, RockRainZoneDuration);
                }
            }
        }

        private void CreateGroundDisc(Vector3 center, float radius, Color color, float alpha)
        {
            DestroyTempVisual();
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "BossShockWave";
            RemoveCollider(go);

            float groundY = ResolveGround(center, center.y);
            go.transform.position = new Vector3(center.x, groundY + 0.06f, center.z);
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = new Vector3(radius * 2f, 0.02f, radius * 2f);

            Material material = CreateTransparentMaterial(new Color(color.r, color.g, color.b, alpha));
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _tempVisual = go;
            _tempMaterial = material;
        }

        private static Material CreateTransparentMaterial(Color color)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            var material = new Material(shader);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Surface"))
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            material.renderQueue = 3100;
            return material;
        }
    }
}
