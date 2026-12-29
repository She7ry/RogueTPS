using System.Collections.Generic;
using RogueTPS.Combat;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Inputs;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Player
{
    /// <summary>
    /// 主动装备槽（B5）：按 F 释放当前装备，管理冷却与充能层数、星级冷却缩减、
    /// 配套被动（超频电容 / 备用电池 / 自动释放协议）以及 6 种装备效果的分派。
    /// 跨图持久化由 GameDirector 通过 RunState 读写 ExportTimers / RestoreState。
    /// </summary>
    public sealed class PlayerEquipment : MonoBehaviour
    {
        /// <summary>星级的每星冷却缩减：1 星 0%，2 星 -15%，3 星 -30%。</summary>
        public const float StarCooldownReductionStep = 0.15f;
        /// <summary>超频电容每层冷却缩减（乘法叠乘）。</summary>
        public const float CapacitorReductionPerStack = 0.2f;
        /// <summary>所有冷却缩减合计上限 50%。</summary>
        public const float MaxCooldownReduction = 0.5f;
        /// <summary>备用电池额外提供的最大充能层数。</summary>
        public const int BatteryBonusCharges = 1;
        /// <summary>自动释放协议的伤害与护盾惩罚。</summary>
        public const float AutoReleasePenalty = 0.2f;

        public const float RailgunRange = 45f;
        public const float RailgunDamageRatio = 6f;
        public const float RailgunBeamDuration = 0.25f;
        public const float RailgunBeamWidth = 0.24f;

        public const float FrostNovaRadius = 8f;
        public const float FrostNovaDamageRatio = 1.5f;
        public const float FrostNovaFreezeDuration = 2f;
        public const float FrostNovaBossSlowPercent = 0.4f;
        public const float FrostNovaBossSlowDuration = 2f;

        public const float DecoyDistance = 5f;
        public const float DecoyHealthRatio = 0.5f;
        public const float DecoyLifetime = 6f;

        public const float ShieldPulseAmount = 45f;
        public const float ShieldPulseRadius = 5f;
        public const float ShieldPulseKnockback = 3f;

        private const int MaxSlots = 1 + BatteryBonusCharges;

        private GameDirector _game;
        private PlayerWeapon _weapon;
        private PlayerHealth _health;
        private EquipmentDefinition _equipment;
        private int _stars = 1;
        private readonly float[] _slotTimers = new float[MaxSlots];

        /// <summary>成功释放一次主动装备后触发（F1 解锁计数：「累计释放主动装备 100 次」）。</summary>
        public event System.Action Used;

        /// <summary>当前持有的主动装备；未初始化时为 null。</summary>
        public EquipmentDefinition Equipment => _equipment;

        /// <summary>当前装备星级（1～3）。</summary>
        public int Stars => _stars;

        /// <summary>最大充能层数（1 + 备用电池层数）。</summary>
        public int MaxCharges => Mathf.Clamp(1 + (_game != null ? _game.GetOwnedEffectStacks(UpgradeEffect.EquipmentMaxCharge) : 0), 1, MaxSlots);

        /// <summary>当前可立即释放的充能层数。</summary>
        public int ReadyCharges
        {
            get
            {
                int max = MaxCharges;
                int ready = 0;
                for (int i = 0; i < max; i++)
                {
                    if (_slotTimers[i] <= 0f) ready++;
                }
                return ready;
            }
        }

        /// <summary>单层基础冷却（含星级与超频电容缩减后的有效冷却）。</summary>
        public float EffectiveCooldown
        {
            get
            {
                if (_equipment == null) return 0f;
                float starMultiplier = 1f - StarCooldownReductionStep * Mathf.Clamp(_stars - 1, 0, EquipmentCatalog.MaxStars - 1);
                int capacitorStacks = _game != null ? _game.GetOwnedEffectStacks(UpgradeEffect.EquipmentCooldown) : 0;
                float capacitorMultiplier = Mathf.Pow(1f - CapacitorReductionPerStack, Mathf.Max(0, capacitorStacks));
                float relicMultiplier = _game != null && _game.HasCoreRelic(CoreRelicCatalog.GlassCodexId) ? 0.7f : 1f;
                ArchetypeRuntime archetype = GetComponent<ArchetypeRuntime>();
                float archetypeMultiplier = archetype != null ? archetype.GetEquipmentCooldownMultiplier() : 1f;
                float total = starMultiplier * capacitorMultiplier * relicMultiplier * archetypeMultiplier;
                return _equipment.Cooldown * Mathf.Max(1f - MaxCooldownReduction, total);
            }
        }

        /// <summary>主槽剩余冷却（跨图存档字段用；单充能时就是完整剩余冷却）。</summary>
        public float PrimaryCooldownRemaining => _slotTimers[0];

        /// <summary>距离下一层充能就绪的剩余秒数（有任意一层就绪时返回 0）。</summary>
        public float NextCooldownRemaining
        {
            get
            {
                int max = MaxCharges;
                float best = float.MaxValue;
                for (int i = 0; i < max; i++)
                {
                    if (_slotTimers[i] <= 0f) return 0f;
                    if (_slotTimers[i] < best) best = _slotTimers[i];
                }
                return max > 0 ? best : 0f;
            }
        }

        /// <summary>冷却填充遮罩比例（1 = 就绪，0 = 刚开始冷却）。</summary>
        public float CooldownFillFraction
        {
            get
            {
                float remaining = NextCooldownRemaining;
                if (remaining <= 0f) return 1f;
                float cooldown = EffectiveCooldown;
                return cooldown > 0.001f ? Mathf.Clamp01(1f - remaining / cooldown) : 0f;
            }
        }

        /// <summary>是否持有「自动释放协议」。</summary>
        public bool IsAutoReleaseActive => _game != null && _game.GetOwnedEffectStacks(UpgradeEffect.EquipmentAutoRelease) > 0;

        /// <summary>装备伤害与护盾量的输出倍率（自动释放协议 -20%；械灵强化每层 +30% 对主动装备也生效）。</summary>
        public float OutputMultiplier
        {
            get
            {
                float value = IsAutoReleaseActive ? 1f - AutoReleasePenalty : 1f;
                value *= SummonManager.GetEquipmentDamageMultiplier(_game);
                return value;
            }
        }

        public void Bind(GameDirector game, PlayerWeapon weapon, PlayerHealth health)
        {
            _game = game;
            _weapon = weapon;
            _health = health;
        }

        /// <summary>设定当前装备。resetCooldown = true 表示替换装备后回到就绪状态。</summary>
        public void SetEquipment(EquipmentDefinition definition, int stars, bool resetCooldown)
        {
            _equipment = definition;
            _stars = Mathf.Clamp(stars, 1, EquipmentCatalog.MaxStars);
            if (resetCooldown)
            {
                for (int i = 0; i < MaxSlots; i++) _slotTimers[i] = 0f;
            }
            else
            {
                ClampTimersToCooldown();
            }
        }

        /// <summary>升星：更新星级并把正在走的冷却压到新冷却以内。</summary>
        public void SetStars(int stars)
        {
            _stars = Mathf.Clamp(stars, 1, EquipmentCatalog.MaxStars);
            ClampTimersToCooldown();
        }

        /// <summary>跨图恢复：装备、星级、各充能层剩余冷却。</summary>
        public void RestoreState(EquipmentDefinition definition, int stars, float primaryCooldown, float[] slotTimers)
        {
            _equipment = definition;
            _stars = Mathf.Clamp(stars, 1, EquipmentCatalog.MaxStars);
            for (int i = 0; i < MaxSlots; i++) _slotTimers[i] = 0f;
            if (slotTimers != null && slotTimers.Length > 0)
            {
                int count = Mathf.Min(slotTimers.Length, MaxSlots);
                for (int i = 0; i < count; i++) _slotTimers[i] = Mathf.Max(0f, slotTimers[i]);
            }
            else
            {
                _slotTimers[0] = Mathf.Max(0f, primaryCooldown);
            }
            ClampTimersToCooldown();
        }

        /// <summary>导出各充能层剩余冷却（换图存档用）。</summary>
        public float[] ExportTimers()
        {
            float[] copy = new float[MaxSlots];
            for (int i = 0; i < MaxSlots; i++) copy[i] = _slotTimers[i];
            return copy;
        }

        /// <summary>立即缩短所有正在走的充能层冷却（精英击杀奖励等）。</summary>
        public void ReduceCooldown(float seconds)
        {
            if (seconds <= 0f) return;
            int max = MaxCharges;
            for (int i = 0; i < max && i < MaxSlots; i++)
            {
                if (_slotTimers[i] > 0f) _slotTimers[i] = Mathf.Max(0f, _slotTimers[i] - seconds);
            }
        }

        private void ClampTimersToCooldown()
        {
            float cooldown = EffectiveCooldown;
            for (int i = 0; i < MaxSlots; i++)
            {
                if (_slotTimers[i] > cooldown) _slotTimers[i] = cooldown;
            }
        }

        private void Update()
        {
            if (_equipment == null) return;

            float dt = Time.deltaTime; // timeScale == 0（选卡）时自然暂停
            if (dt > 0f) TickTimers(dt);

            if (_health != null && _health.IsDead) return;

            // 按键沿读取即清：无论当前能不能释放都消费掉，避免选卡/过场时按下留到下一帧触发。
            bool pressed = GameInput.ReadEquipmentPressed();
            bool canAct = GameInput.GameplayEnabled
                && _game != null
                && (_game.CurrentPhase == GameDirector.Phase.Fighting
                    || _game.CurrentPhase == GameDirector.Phase.Breather
                    || _game.IsInChallengeRoom)
                && (_health == null || !_health.IsDead);
            if (!canAct) return;

            // 重装壁垒「能量屏障」：展开期间再次按 F 提前关闭并释放冲击波（不消耗额外充能）。
            if (pressed && _equipment.Kind == EquipmentKind.EnergyBarrier && EnergyBarrier.IsActiveFor(transform))
            {
                if (EnergyBarrier.RequestCloseEarly(transform, _weapon)) return;
            }

            if (pressed || (IsAutoReleaseActive && ReadyCharges > 0))
            {
                TryUse();
            }
        }

        private void TickTimers(float dt)
        {
            int max = MaxCharges;
            for (int i = 0; i < MaxSlots; i++)
            {
                if (i >= max)
                {
                    // 没有备用电池时第二槽不参与冷却。
                    _slotTimers[i] = 0f;
                    continue;
                }
                if (_slotTimers[i] <= 0f) continue;
                _slotTimers[i] = Mathf.Max(0f, _slotTimers[i] - dt);
            }
        }

        /// <summary>尝试释放一次：有就绪充能则执行装备并让该层进入冷却，返回是否成功。</summary>
        public bool TryUse()
        {
            if (_equipment == null) return false;
            if (_health != null && _health.IsDead) return false;
            if (_game != null && _game.CurrentPhase != GameDirector.Phase.Fighting
                && _game.CurrentPhase != GameDirector.Phase.Breather
                && !_game.IsInChallengeRoom) return false;

            int slot = FindReadySlot();
            if (slot < 0) return false;

            float cooldown = EffectiveCooldown;
            _slotTimers[slot] = cooldown > 0f ? cooldown : 0.01f;
            ExecuteEquipment();
            Used?.Invoke();
            return true;
        }

        private int FindReadySlot()
        {
            int max = MaxCharges;
            for (int i = 0; i < max; i++)
            {
                if (_slotTimers[i] <= 0f) return i;
            }
            return -1;
        }

        private void ExecuteEquipment()
        {
            if (_equipment == null) return;
            float baseDamage = (_weapon != null ? _weapon.EffectiveDamage : 20f) * OutputMultiplier;
            Vector3 origin = _weapon != null ? _weapon.MuzzlePosition : transform.position + Vector3.up * 1.2f;
            Vector3 aim = _weapon != null ? _weapon.AimPoint : transform.position + transform.forward * 20f;

            switch (_equipment.Kind)
            {
                case EquipmentKind.ClusterGrenade:
                {
                    ArchetypeRuntime grenadeRuntime = GetComponent<ArchetypeRuntime>();
                    int extraBomblets = grenadeRuntime != null ? grenadeRuntime.GetGrenadeExtraBomblets() : 0;
                    EquipmentGrenade.Throw(origin, aim, baseDamage, extraBomblets);
                    break;
                }
                case EquipmentKind.Railgun:
                    FireRailgun(origin, aim, baseDamage);
                    break;
                case EquipmentKind.FrostNova:
                    CastFrostNova(baseDamage);
                    break;
                case EquipmentKind.Decoy:
                    DeployDecoy();
                    break;
                case EquipmentKind.Sentry:
                    DeploySentry();
                    break;
                case EquipmentKind.ShieldPulse:
                    CastShieldPulse();
                    break;
                case EquipmentKind.EnergyBarrier:
                    ArchetypeRuntime runtime = GetComponent<ArchetypeRuntime>();
                    float durationBonus = runtime != null ? runtime.GetBarrierDurationBonus() : 0f;
                    bool reflect = runtime != null && runtime.HasBarrierReflect();
                    EnergyBarrier.Deploy(transform, _weapon, _health, durationBonus, reflect);
                    break;
            }
        }

        /// <summary>电磁轨道炮：沿准星方向 45 m 穿透光束，路径上所有敌人 600% 伤害。</summary>
        private void FireRailgun(Vector3 origin, Vector3 aim, float baseDamage)
        {
            Vector3 dir = aim - origin;
            if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
            dir.Normalize();

            int mask = ~0;
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) mask &= ~(1 << playerLayer);

            RaycastHit[] hits = Physics.RaycastAll(origin, dir, RailgunRange, mask, QueryTriggerInteraction.Ignore);
            // 由近到远排序：先到墙就停，前面的敌人按路径顺序吃伤害。
            for (int i = 1; i < hits.Length; i++)
            {
                RaycastHit key = hits[i];
                int j = i - 1;
                while (j >= 0 && hits[j].distance > key.distance)
                {
                    hits[j + 1] = hits[j];
                    j--;
                }
                hits[j + 1] = key;
            }

            Vector3 endPoint = origin + dir * RailgunRange;
            var damaged = new HashSet<EnemyHealth>();
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null || hit.collider.isTrigger) continue;

                EnemyHealth enemy = hit.collider.GetComponentInParent<EnemyHealth>();
                if (enemy != null)
                {
                    if (enemy.IsDead || !damaged.Add(enemy)) continue;
                    enemy.TakeDamage(baseDamage * RailgunDamageRatio, hit.point);
                    continue;
                }

                // 非敌人障碍（墙、掩体）：光束到此为止。
                endPoint = hit.point;
                break;
            }

            EquipmentFx.SpawnBeam(origin, endPoint, RailgunBeamWidth, EquipmentFx.RailgunColor, RailgunBeamDuration);
            ImpactFlash.Spawn(endPoint, 0.9f);
        }

        /// <summary>寒冰新星：8 m 冰环 150% 伤害，非 Boss 冻结 2 秒，Boss 减速 40% 2 秒。</summary>
        private void CastFrostNova(float baseDamage)
        {
            Vector3 center = transform.position;
            var targets = new HashSet<IDamageable>();
            AreaDamage.Collect(center, FrostNovaRadius, AreaDamage.EnemyLayerMask, targets);

            float damage = baseDamage * FrostNovaDamageRatio;
            foreach (IDamageable target in targets)
            {
                if (target == null || target.IsDead) continue;
                Vector3 point = target is Component component ? component.transform.position : center;
                target.TakeDamage(damage, point);

                EnemyHealth enemy = target as EnemyHealth;
                if (enemy == null || enemy.IsDead) continue;
                EnemyController controller = enemy.GetComponent<EnemyController>();
                if (controller == null) continue;

                EnemyTag tag = enemy.GetComponent<EnemyTag>();
                if (tag != null && tag.IsBoss)
                {
                    controller.ApplySlow(FrostNovaBossSlowPercent, FrostNovaBossSlowDuration);
                }
                else
                {
                    controller.ApplyFreeze(FrostNovaFreezeDuration);
                }
            }

            EquipmentFx.SpawnRing(center, FrostNovaRadius, EquipmentFx.FrostColor, 0.3f);
            ImpactFlash.Spawn(center + Vector3.up * 1f, 2.0f);
        }

        /// <summary>诱饵投影：在玩家前方 5 m 的可走地面放置分身。</summary>
        private void DeployDecoy()
        {
            Vector3 forward = Vector3.zero;
            if (_weapon != null)
            {
                forward = _weapon.AimPoint - transform.position;
                forward.y = 0f;
            }
            if (forward.sqrMagnitude < 0.04f) forward = transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();

            Vector3 position = FindDeployPosition(transform.position, forward, DecoyDistance);
            float maxHealth = (_health != null ? _health.MaxHealth : 100f) * DecoyHealthRatio;
            DecoyTarget.Spawn(position, maxHealth, DecoyLifetime);
        }

        /// <summary>哨戒炮台：在玩家身旁的可站立地面部署。</summary>
        private void DeploySentry()
        {
            Vector3 right = transform.right;
            right.y = 0f;
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
            right.Normalize();

            Vector3 position = FindDeployPositionNear(transform.position, right, 1.6f);
            SentryTurret.Spawn(position, _weapon, OutputMultiplier, SentryTurret.DefaultLifetime);
        }

        /// <summary>能量护盾脉冲：获得护盾并击退 5 m 内敌人。</summary>
        private void CastShieldPulse()
        {
            float amount = ShieldPulseAmount * OutputMultiplier;
            if (_health != null) _health.AddOvershield(amount);

            Vector3 center = transform.position;
            var targets = new HashSet<IDamageable>();
            AreaDamage.Collect(center, ShieldPulseRadius, AreaDamage.EnemyLayerMask, targets);
            foreach (IDamageable target in targets)
            {
                EnemyHealth enemy = target as EnemyHealth;
                if (enemy == null || enemy.IsDead) continue;
                EnemyController controller = enemy.GetComponent<EnemyController>();
                if (controller == null) continue;
                Vector3 away = enemy.transform.position - center;
                away.y = 0f;
                if (away.sqrMagnitude < 0.0001f) away = transform.forward;
                controller.ApplyKnockbackDistance(away, ShieldPulseKnockback);
            }

            EquipmentFx.SpawnRing(center, ShieldPulseRadius, EquipmentFx.ShieldColor, 0.3f);
        }

        /// <summary>沿 forward 从最大距离往回找第一个可站立点；都不可站时退回玩家脚下。</summary>
        private Vector3 FindDeployPosition(Vector3 origin, Vector3 forward, float maxDistance)
        {
            Vector3 pos = origin;
            for (float d = maxDistance; d >= 0.5f; d -= 0.5f)
            {
                Vector3 candidate = origin + forward * d;
                if (TrySnapToGround(candidate, out pos)) return pos;
            }
            return origin;
        }

        /// <summary>在玩家身旁（右 / 左 / 后 / 前）找第一个可站立点。</summary>
        private Vector3 FindDeployPositionNear(Vector3 origin, Vector3 right, float distance)
        {
            Vector3[] offsets =
            {
                right * distance,
                -right * distance,
                -right * distance * 0.5f,
                right * distance * 0.5f,
                Vector3.forward * distance,
                Vector3.back * distance,
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                if (TrySnapToGround(origin + offsets[i], out Vector3 pos)) return pos;
            }
            return origin;
        }

        private bool TrySnapToGround(Vector3 candidate, out Vector3 grounded)
        {
            grounded = candidate;
            int mask = ~0;
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) mask &= ~(1 << playerLayer);
            int enemyLayer = LayerMask.NameToLayer("Enemy");
            if (enemyLayer >= 0) mask &= ~(1 << enemyLayer);

            if (!Physics.Raycast(candidate + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 6f, mask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }
            if (Physics.CheckCapsule(hit.point + Vector3.up * 0.5f, hit.point + Vector3.up * 1.4f, 0.35f, mask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }
            grounded = hit.point;
            return true;
        }
    }
}
