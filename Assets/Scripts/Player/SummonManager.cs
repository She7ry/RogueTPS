using System.Collections.Generic;
using RogueTPS.Combat;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Upgrades;
using RogueTPS.Waves;
using UnityEngine;

namespace RogueTPS.Player
{
    /// <summary>
    /// B6 召唤与炮台流派：环绕玩家的浮游无人机（随「浮游无人机」层数实时增减）与每波战斗开始自动部署的机炮塔。
    /// 两者都以玩家武器当前的 EffectiveDamage 计算伤害，受「械灵强化」增伤/攻速加成，
    /// 召唤物击杀可触发「械灵共鸣」回血并缩减主动装备冷却。
    /// </summary>
    public sealed class SummonManager : MonoBehaviour
    {
        /// <summary>浮游无人机数量上限。</summary>
        public const int MaxDrones = 3;
        /// <summary>自动机炮塔数量上限。</summary>
        public const int MaxTurrets = 2;

        /// <summary>无人机环绕玩家的水平半径（米）。</summary>
        public const float DroneOrbitRadius = 1.8f;
        /// <summary>无人机相对玩家的悬停高度（米）。</summary>
        public const float DroneHoverHeight = 2.0f;
        /// <summary>无人机基础发射间隔（秒）。</summary>
        public const float DroneFireInterval = 0.7f;
        /// <summary>无人机索敌射程（米）。</summary>
        public const float DroneRange = 20f;
        /// <summary>无人机单发伤害占武器伤害的比例。</summary>
        public const float DroneDamageRatio = 0.7f;
        /// <summary>无人机暴击率相对玩家暴击率的比例。</summary>
        public const float DroneCritChanceRatio = 0.5f;
        /// <summary>无人机环绕角速度（度/秒）。</summary>
        public const float OrbitDegreesPerSecond = 90f;
        /// <summary>无人机自转速度（度/秒）。</summary>
        public const float DroneSpinDegreesPerSecond = 180f;

        /// <summary>机炮塔基础发射间隔（秒）。</summary>
        public const float TurretFireInterval = 0.3f;
        /// <summary>机炮塔索敌射程（米）。</summary>
        public const float TurretRange = 22f;
        /// <summary>机炮塔单发伤害占武器伤害的比例。</summary>
        public const float TurretDamageRatio = 0.5f;
        /// <summary>机炮塔持续存在时间（秒）。</summary>
        public const float TurretLifetime = 20f;
        /// <summary>机炮塔随机部署距离下限（米）。</summary>
        public const float TurretMinDeployDistance = 4f;
        /// <summary>机炮塔随机部署距离上限（米）。</summary>
        public const float TurretMaxDeployDistance = 8f;

        /// <summary>「械灵强化」每层召唤物伤害加成比例。</summary>
        public const float EmpowerDamagePerStack = 0.3f;
        /// <summary>「械灵强化」每层召唤物攻击速度加成比例。</summary>
        public const float EmpowerAttackSpeedPerStack = 0.15f;

        /// <summary>「械灵共鸣」击杀触发概率。</summary>
        public const float ResonanceChance = 0.5f;
        /// <summary>「械灵共鸣」按「以战养战」每层提供的回复量。</summary>
        public const float ResonanceLifeOnKillHealPerStack = 4f;
        /// <summary>没有「以战养战」层数时「械灵共鸣」的保底回复量。</summary>
        public const float ResonanceFallbackHeal = 1f;
        /// <summary>「械灵共鸣」触发时缩减的主动装备冷却（秒）。</summary>
        public const float ResonanceCooldownReduction = 0.5f;

        /// <summary>敌人目标缓存刷新间隔（秒）。</summary>
        public const float TargetRefreshInterval = 0.25f;

        private const float AimHeight = 0.8f;
        private const float DamageTextOffset = 0.35f;
        private const float TurretMinSeparation = 1.5f;
        private const float DroneDefaultDamage = 20f;
        private const float TurretDefaultDamage = 20f;

        private static readonly Color DroneCyanColor = new Color(0.35f, 0.9f, 1f, 1f);
        private static readonly Color DroneGoldColor = new Color(1f, 0.82f, 0.3f, 1f);
        private static readonly Color TurretFrameColor = new Color(0.55f, 0.5f, 0.4f, 1f);
        private static readonly Color TurretAccentColor = new Color(1f, 0.72f, 0.25f, 1f);

        private GameDirector _game;
        private PlayerWeapon _weapon;
        private PlayerHealth _health;
        private Transform _player;
        private Transform _container;

        private readonly List<DroneState> _drones = new List<DroneState>();
        private readonly List<TurretState> _turrets = new List<TurretState>();
        private readonly List<EnemyHealth> _enemyCache = new List<EnemyHealth>();
        private readonly RaycastHit[] _wallHits = new RaycastHit[32];

        private float _orbitAngle;
        private float _targetRefreshTimer;
        private int _lastDeployWave = -1;
        private bool _wasFighting;

        /// <summary>当前场景的召唤管理器实例（测试观察用）。</summary>
        public static SummonManager Instance { get; private set; }

        /// <summary>当前场上存活的无人机数量。</summary>
        public int DroneCount => _drones.Count;

        /// <summary>当前场上存活的机炮塔数量。</summary>
        public int TurretCount => _turrets.Count;

        /// <summary>无人机累计开火次数。</summary>
        public int DroneShotsFired { get; private set; }

        /// <summary>机炮塔累计开火次数。</summary>
        public int TurretShotsFired { get; private set; }

        /// <summary>召唤物击杀敌人的累计数量。</summary>
        public int SummonKills { get; private set; }

        /// <summary>所有召唤物与主动装备的伤害倍率：1 + 0.3 × 「械灵强化」层数。</summary>
        public static float GetEquipmentDamageMultiplier(GameDirector game)
        {
            int stacks = GetEmpowerStacks(game);
            return 1f + EmpowerDamagePerStack * stacks;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_container != null) Destroy(_container.gameObject);
            _drones.Clear();
            _turrets.Clear();
            _enemyCache.Clear();
        }

        /// <summary>绑定本局的 GameDirector 与玩家武器；会按当前层数立即重建无人机。</summary>
        public void Bind(GameDirector game, PlayerWeapon weapon)
        {
            _game = game != null ? game : GameDirector.Instance;
            _weapon = weapon != null ? weapon : (_game != null ? _game.PlayerWeapon : null);
            if (_weapon == null) _weapon = GetComponent<PlayerWeapon>();
            _health = _game != null && _game.PlayerHealth != null ? _game.PlayerHealth : GetComponent<PlayerHealth>();
            _player = _game != null && _game.PlayerTransform != null ? _game.PlayerTransform : transform;

            EnsureContainer();
            _orbitAngle = 0f;
            _targetRefreshTimer = 0f;
            _lastDeployWave = -1;
            _wasFighting = false;
            _enemyCache.Clear();

            int stacks = _game != null ? _game.GetOwnedEffectStacks(UpgradeEffect.SummonDrone) : 0;
            SyncDrones(stacks);
            PlaceDrones();
            RefreshEnemyCache();
        }

        private void Update()
        {
            if (_game == null) _game = GameDirector.Instance;
            if (_game == null) return;

            ResolveReferences();
            EnsureContainer();
            SyncDrones(_game.GetOwnedEffectStacks(UpgradeEffect.SummonDrone));
            PlaceDrones();

            // 离开战斗阶段（含回营地 / 选卡 / 切图前）立即清掉场上的炮塔，避免残留。
            if (_game.CurrentPhase != GameDirector.Phase.Fighting)
            {
                if (_turrets.Count > 0) ClearTurrets();
                _wasFighting = false;
                _lastDeployWave = -1;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f) return; // timeScale == 0 时所有计时与攻击自然暂停

            bool playerDead = _health != null && _health.IsDead;

            _targetRefreshTimer -= dt;
            if (_targetRefreshTimer <= 0f)
            {
                _targetRefreshTimer = TargetRefreshInterval;
                RefreshEnemyCache();
            }

            UpdateDrones(dt, playerDead);
            UpdateTurrets(dt, playerDead);
        }

        private void ResolveReferences()
        {
            if (_game.PlayerTransform != null) _player = _game.PlayerTransform;
            else if (_player == null) _player = transform;

            if (_weapon == null) _weapon = _game.PlayerWeapon != null ? _game.PlayerWeapon : GetComponent<PlayerWeapon>();
            if (_health == null) _health = _game.PlayerHealth != null ? _game.PlayerHealth : GetComponent<PlayerHealth>();
        }

        private void EnsureContainer()
        {
            if (_container != null) return;
            GameObject go = new GameObject("SummonContainer");
            go.transform.SetParent(transform, false);
            _container = go.transform;
        }

        private static int GetEmpowerStacks(GameDirector game)
        {
            if (game == null) return 0;
            return Mathf.Max(0, game.GetOwnedEffectStacks(UpgradeEffect.SummonEmpower));
        }

        private static float GetAttackSpeedMultiplier(GameDirector game)
        {
            return 1f + EmpowerAttackSpeedPerStack * GetEmpowerStacks(game);
        }

        /// <summary>按目标层数增减无人机：多退少补，最多 MaxDrones 架。</summary>
        private void SyncDrones(int stacks)
        {
            for (int i = _drones.Count - 1; i >= 0; i--)
            {
                if (_drones[i].Root == null) _drones.RemoveAt(i);
            }

            int target = Mathf.Clamp(stacks, 0, MaxDrones);
            while (_drones.Count > target)
            {
                int last = _drones.Count - 1;
                DroneState drone = _drones[last];
                _drones.RemoveAt(last);
                if (drone.Root != null) Destroy(drone.Root.gameObject);
            }
            while (_drones.Count < target)
            {
                DroneState drone = CreateDrone();
                if (drone == null) break;
                _drones.Add(drone);
            }
        }

        /// <summary>按当前环绕角把每架无人机摆到等分相位上（水平 1.8 m、高度 2.0 m）。</summary>
        private void PlaceDrones()
        {
            int count = _drones.Count;
            if (count == 0 || _player == null) return;

            Vector3 center = _player.position;
            for (int i = 0; i < count; i++)
            {
                Transform root = _drones[i].Root;
                if (root == null) continue;

                // 按序号等分相位，保证多架无人机均匀环绕、不重叠。
                float angle = _orbitAngle + Mathf.PI * 2f * i / count;
                Vector3 offset = new Vector3(
                    Mathf.Cos(angle) * DroneOrbitRadius,
                    DroneHoverHeight,
                    Mathf.Sin(angle) * DroneOrbitRadius);
                root.position = center + offset;
            }
        }

        private void UpdateDrones(float dt, bool playerDead)
        {
            int count = _drones.Count;
            if (count == 0 || _player == null) return;

            _orbitAngle = Mathf.Repeat(_orbitAngle + OrbitDegreesPerSecond * Mathf.Deg2Rad * dt, Mathf.PI * 2f);
            PlaceDrones();
            float interval = DroneFireInterval / GetAttackSpeedMultiplier(_game);

            for (int i = 0; i < count; i++)
            {
                DroneState drone = _drones[i];
                Transform root = drone.Root;
                if (root == null) continue;

                root.Rotate(Vector3.up, DroneSpinDegreesPerSecond * dt, Space.World);

                if (playerDead) continue;

                drone.FireTimer -= dt;
                if (drone.FireTimer > 0f) continue;

                EnemyHealth target = FindNearestEnemy(root.position, DroneRange);
                if (target == null)
                {
                    drone.FireTimer = 0f; // 无目标时保持待发，目标出现即可开火
                    continue;
                }

                drone.FireTimer = interval;
                FireDrone(drone, target);
            }
        }

        /// <summary>无人机开火：70% 武器单发 × 械灵强化倍率，暴击率按玩家暴击率 50% 折算、暴击倍率沿用玩家。</summary>
        private void FireDrone(DroneState drone, EnemyHealth target)
        {
            Transform root = drone.Root;
            if (root == null || target == null || target.IsDead) return;

            Vector3 from = root.position;
            Vector3 aimPoint = target.transform.position + Vector3.up * AimHeight;
            DroneShotsFired++;

            Vector3 endPoint = aimPoint;
            if (IsBlockedByWall(from, aimPoint, out RaycastHit wallHit))
            {
                endPoint = wallHit.point;
                Tracer.Spawn(from, endPoint);
                ImpactFlash.Spawn(endPoint, 0.1f);
                return;
            }

            Tracer.Spawn(from, endPoint);

            float weaponDamage = _weapon != null ? _weapon.EffectiveDamage : DroneDefaultDamage;
            float damage = weaponDamage * DroneDamageRatio * GetEquipmentDamageMultiplier(_game);
            float critChance = _weapon != null ? Mathf.Clamp01(_weapon.EffectiveCritChance * DroneCritChanceRatio) : 0f;
            bool crit = Random.value < critChance;
            if (crit && _weapon != null) damage *= _weapon.EffectiveCritMultiplier;

            bool wasDead = target.IsDead;
            float dealt = target.TakeDamage(damage, aimPoint, DamageSourceTag.Summon, crit);
            ImpactFlash.Spawn(aimPoint, 0.14f);
            if (dealt > 0f) DamageText.Spawn(aimPoint + Vector3.up * DamageTextOffset, dealt, crit);
            if (!wasDead && target.IsDead) HandleSummonKill();
        }

        private void UpdateTurrets(float dt, bool playerDead)
        {
            if (_game.CurrentPhase != GameDirector.Phase.Fighting) return;

            if (!_wasFighting || _game.Wave != _lastDeployWave)
            {
                _wasFighting = true;
                _lastDeployWave = _game.Wave;
                _targetRefreshTimer = 0f;
                if (!playerDead) DeployTurretsForWave();
            }

            float interval = TurretFireInterval / GetAttackSpeedMultiplier(_game);
            for (int i = _turrets.Count - 1; i >= 0; i--)
            {
                TurretState turret = _turrets[i];
                if (turret.Root == null)
                {
                    _turrets.RemoveAt(i);
                    continue;
                }

                turret.LifeRemaining -= dt;
                if (turret.LifeRemaining <= 0f)
                {
                    Destroy(turret.Root.gameObject);
                    _turrets.RemoveAt(i);
                    continue;
                }

                if (playerDead) continue;

                turret.FireTimer -= dt;
                if (turret.FireTimer > 0f) continue;

                Vector3 origin = turret.Root.position + Vector3.up * AimHeight;
                EnemyHealth target = FindNearestEnemy(origin, TurretRange);
                if (target == null)
                {
                    turret.FireTimer = 0f;
                    continue;
                }

                turret.FireTimer = interval;
                FireTurret(turret, target);
            }
        }

        private void DeployTurretsForWave()
        {
            ClearTurrets();
            if (_game == null) return;

            int stacks = Mathf.Clamp(_game.GetOwnedEffectStacks(UpgradeEffect.SummonTurret), 0, MaxTurrets);
            for (int i = 0; i < stacks; i++)
            {
                Vector3 position = FindTurretDeployPosition();
                TurretState turret = CreateTurret(position);
                if (turret != null) _turrets.Add(turret);
            }
        }

        private void ClearTurrets()
        {
            for (int i = 0; i < _turrets.Count; i++)
            {
                Transform root = _turrets[i].Root;
                if (root != null) Destroy(root.gameObject);
            }
            _turrets.Clear();
        }

        private Vector3 FindTurretDeployPosition()
        {
            Vector3 origin = _player != null ? _player.position : transform.position;
            for (int attempt = 0; attempt < 24; attempt++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float distance = Random.Range(TurretMinDeployDistance, TurretMaxDeployDistance);
                Vector3 candidate = origin + new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);
                if (!TrySnapTurretToGround(candidate, origin.y, out Vector3 grounded)) continue;
                if (IsTooCloseToTurret(grounded)) continue;
                return grounded;
            }

            if (TrySnapTurretToGround(origin, origin.y, out Vector3 fallback)) return fallback;
            return origin;
        }

        private bool IsTooCloseToTurret(Vector3 point)
        {
            for (int i = 0; i < _turrets.Count; i++)
            {
                Transform root = _turrets[i].Root;
                if (root == null) continue;
                Vector3 diff = root.position - point;
                diff.y = 0f;
                if (diff.sqrMagnitude < TurretMinSeparation * TurretMinSeparation) return true;
            }
            return false;
        }

        private static bool TrySnapTurretToGround(Vector3 candidate, float referenceY, out Vector3 grounded)
        {
            grounded = candidate;
            int mask = GroundMask();

            Vector3 rayOrigin = new Vector3(candidate.x, referenceY + 3f, candidate.z);
            if (!Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 10f, mask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }
            if (hit.normal.y < 0.5f) return false;

            // 检查部署点上半身空间，避免卡进墙或大型掩体。
            if (Physics.CheckCapsule(hit.point + Vector3.up * 0.5f, hit.point + Vector3.up * 1.4f, 0.35f, mask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            grounded = hit.point;
            return true;
        }

        private static int GroundMask()
        {
            int mask = Physics.DefaultRaycastLayers;
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) mask &= ~(1 << playerLayer);
            int enemyLayer = LayerMask.NameToLayer("Enemy");
            if (enemyLayer >= 0) mask &= ~(1 << enemyLayer);
            return mask;
        }

        /// <summary>机炮塔开火：50% 武器单发 × 械灵强化倍率，固定不暴击；被墙阻挡时只播放命中墙的曳光。</summary>
        private void FireTurret(TurretState turret, EnemyHealth target)
        {
            Transform root = turret.Root;
            if (root == null || target == null || target.IsDead) return;

            Vector3 targetPosition = target.transform.position;
            Vector3 aimPoint = targetPosition + Vector3.up * AimHeight;

            Vector3 toTarget = targetPosition - root.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.0001f)
            {
                root.rotation = Quaternion.LookRotation(toTarget.normalized);
            }

            Vector3 muzzle = root.position + Vector3.up * AimHeight + root.forward * 0.45f;
            TurretShotsFired++;

            Vector3 endPoint = aimPoint;
            if (IsBlockedByWall(muzzle, aimPoint, out RaycastHit wallHit))
            {
                endPoint = wallHit.point;
                Tracer.Spawn(muzzle, endPoint);
                ImpactFlash.Spawn(endPoint, 0.12f);
                return;
            }

            Tracer.Spawn(muzzle, endPoint);

            float weaponDamage = _weapon != null ? _weapon.EffectiveDamage : TurretDefaultDamage;
            float damage = weaponDamage * TurretDamageRatio * GetEquipmentDamageMultiplier(_game);

            bool wasDead = target.IsDead;
            float dealt = target.TakeDamage(damage, aimPoint, DamageSourceTag.Summon, false);
            ImpactFlash.Spawn(aimPoint, 0.12f);
            if (dealt > 0f) DamageText.Spawn(aimPoint + Vector3.up * DamageTextOffset, dealt, false);
            if (!wasDead && target.IsDead) HandleSummonKill();
        }

        /// <summary>召唤物伤害导致击杀时的结算：计数，并按「械灵共鸣」概率回血与缩减装备冷却。</summary>
        private void HandleSummonKill()
        {
            SummonKills++;
            if (_game == null) return;
            if (_game.GetOwnedEffectStacks(UpgradeEffect.SummonResonance) <= 0) return;
            if (Random.value >= ResonanceChance) return;

            int lifeOnKillStacks = _game.GetOwnedEffectStacks(UpgradeEffect.LifeOnKill);
            float heal = lifeOnKillStacks > 0
                ? lifeOnKillStacks * ResonanceLifeOnKillHealPerStack
                : ResonanceFallbackHeal;
            PlayerHealth health = _health != null ? _health : _game.PlayerHealth;
            if (health != null) health.Heal(heal);
            if (_game.Equipment != null) _game.Equipment.ReduceCooldown(ResonanceCooldownReduction);
        }

        /// <summary>每 0.25 秒刷新一次敌人目标缓存，直接读 WaveSpawner 的存活列表。</summary>
        private void RefreshEnemyCache()
        {
            _enemyCache.Clear();
            if (_game == null) return;

            WaveSpawner spawner = _game.Spawner;
            if (spawner != null)
            {
                int count = spawner.Alive;
                for (int i = 0; i < count; i++)
                {
                    EnemyHealth enemy = spawner.GetAlive(i);
                    if (enemy == null || enemy.IsDead) continue;
                    _enemyCache.Add(enemy);
                }
                return;
            }

            EnemyHealth[] all = FindObjectsOfType<EnemyHealth>();
            for (int i = 0; i < all.Length; i++)
            {
                EnemyHealth enemy = all[i];
                if (enemy == null || enemy.IsDead) continue;
                _enemyCache.Add(enemy);
            }
        }

        private EnemyHealth FindNearestEnemy(Vector3 origin, float range)
        {
            EnemyHealth best = null;
            float bestSqr = range * range;
            for (int i = 0; i < _enemyCache.Count; i++)
            {
                EnemyHealth enemy = _enemyCache[i];
                if (enemy == null || enemy.IsDead) continue;
                float sqr = (enemy.transform.position - origin).sqrMagnitude;
                if (sqr > bestSqr) continue;
                bestSqr = sqr;
                best = enemy;
            }
            return best;
        }

        /// <summary>射线墙阻挡检测：忽略玩家与其他敌人的碰撞体，命中场景实体即视为被墙挡住。</summary>
        private bool IsBlockedByWall(Vector3 from, Vector3 to, out RaycastHit blocker)
        {
            blocker = default(RaycastHit);
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (distance <= 0.01f) return false;

            Vector3 direction = delta / distance;
            int count = Physics.RaycastNonAlloc(from, direction, _wallHits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count <= 0) return false;

            int bestIndex = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _wallHits[i];
                Collider collider = hit.collider;
                if (collider == null) continue;
                if (collider.GetComponentInParent<EnemyHealth>() != null) continue;
                if (collider.GetComponentInParent<PlayerHealth>() != null) continue;
                if (_player != null && collider.transform.IsChildOf(_player)) continue;
                if (hit.distance >= bestDistance) continue;
                bestDistance = hit.distance;
                bestIndex = i;
            }

            if (bestIndex < 0) return false;
            blocker = _wallHits[bestIndex];
            return true;
        }

        private DroneState CreateDrone()
        {
            if (_container == null) EnsureContainer();
            if (_container == null) return null;

            GameObject root = new GameObject("SummonDrone");
            root.transform.SetParent(_container, false);
            root.transform.position = _player != null ? _player.position : transform.position;

            CreateVisualPrimitive(PrimitiveType.Sphere, root.transform, "Core",
                Vector3.zero, new Vector3(0.3f, 0.3f, 0.3f), Quaternion.identity, DroneCyanColor);
            CreateVisualPrimitive(PrimitiveType.Cube, root.transform, "BandX",
                Vector3.zero, new Vector3(0.42f, 0.06f, 0.18f), Quaternion.identity, DroneGoldColor);
            CreateVisualPrimitive(PrimitiveType.Cube, root.transform, "BandZ",
                Vector3.zero, new Vector3(0.18f, 0.06f, 0.42f), Quaternion.identity, DroneGoldColor);

            return new DroneState(root.transform);
        }

        private TurretState CreateTurret(Vector3 position)
        {
            if (_container == null) EnsureContainer();
            if (_container == null) return null;

            GameObject root = new GameObject("SummonTurret");
            root.transform.SetParent(_container, false);
            root.transform.position = position;
            root.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            for (int i = 0; i < 3; i++)
            {
                float angle = Mathf.PI * 2f * i / 3f;
                Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 legPosition = direction * 0.28f + Vector3.up * 0.38f;
                Quaternion legRotation = Quaternion.AngleAxis(24f, Vector3.Cross(Vector3.up, direction));
                CreateVisualPrimitive(PrimitiveType.Cube, root.transform, "Leg",
                    legPosition, new Vector3(0.07f, 0.78f, 0.07f), legRotation, TurretFrameColor);
            }

            CreateVisualPrimitive(PrimitiveType.Cylinder, root.transform, "Base",
                new Vector3(0f, 0.68f, 0f), new Vector3(0.38f, 0.12f, 0.38f), Quaternion.identity, TurretAccentColor);
            CreateVisualPrimitive(PrimitiveType.Cube, root.transform, "Barrel",
                new Vector3(0f, 0.82f, 0.38f), new Vector3(0.14f, 0.14f, 0.72f), Quaternion.identity, TurretFrameColor);
            CreateVisualPrimitive(PrimitiveType.Sphere, root.transform, "Core",
                new Vector3(0f, 0.92f, 0.05f), new Vector3(0.18f, 0.18f, 0.18f), Quaternion.identity, TurretAccentColor);

            return new TurretState(root.transform, TurretLifetime);
        }

        private static GameObject CreateVisualPrimitive(PrimitiveType type, Transform parent, string name,
            Vector3 localPosition, Vector3 localScale, Quaternion localRotation, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Transform t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = localPosition;
            t.localRotation = localRotation;
            t.localScale = localScale;

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = FxMaterials.Unlit(color);
            return go;
        }

        private sealed class DroneState
        {
            public readonly Transform Root;
            public float FireTimer;

            public DroneState(Transform root)
            {
                Root = root;
                FireTimer = 0f;
            }
        }

        private sealed class TurretState
        {
            public readonly Transform Root;
            public float FireTimer;
            public float LifeRemaining;

            public TurretState(Transform root, float lifetime)
            {
                Root = root;
                FireTimer = 0f;
                LifeRemaining = lifetime;
            }
        }
    }
}
