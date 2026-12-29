using System;
using System.Collections.Generic;
using RogueTPS.Combat;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Player;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// 敌人身上的元素异常与双元素反应（B1）：火（灼烧）、冰（寒霜 / 冻结）、雷（连锁闪电），
    /// 以及超载（火 + 雷）、碎冰（火 + 冰）、超导（雷 + 冰）。
    /// 组件由 <see cref="OnWeaponHit"/> 按需懒挂；每次开火每个直击目标只驱动一次。
    /// DoT、连锁闪电与反应伤害都直接走 TakeDamage / ApplyDotDamage，不再回调 OnWeaponHit。
    /// </summary>
    public sealed class ElementalStatus : MonoBehaviour
    {
        // —— 灼烧（火）——
        private const int MaxBurnStacks = 3;
        private const float BurnDuration = 3f;
        /// <summary>每层每秒造成的武器单发伤害比例（3 层 = 120%/秒）。</summary>
        private const float BurnDamageRatio = 0.4f;
        private const float BurnTickInterval = 0.5f;

        // —— 寒霜（冰）——
        private const int MaxFrostStacks = 3;
        private const float FrostDuration = 3f;
        private const float FrostSlowPerStack = 0.12f;
        private const float FreezeDuration = 1.2f;
        /// <summary>Boss 与带 EnemyAffix 的精英的冻结时长倍率（1.2 s → 0.42 s）。</summary>
        private const float FreezeResistMultiplier = 0.35f;
        /// <summary>冻结结束后的冻结免疫时长，防止永冻。</summary>
        private const float FreezeImmunityDuration = 0.5f;

        // —— 雷霆（雷）——
        private const float ThunderProcChance = 0.25f;
        private const int ChainBaseTargets = 2;
        private const int ChainUpgradeTargetBonus = 2;
        private const float ChainBaseRadius = 6f;
        private const float ChainUpgradeRadiusBonus = 3f;
        private const float ChainDamageRatio = 0.6f;

        // —— 元素增幅 / 配套强化 ——
        private const float AmplifyPerStack = 0.35f;
        private const float ReactorCoreDamageMultiplier = 1.4f;
        private const float ReactorCoreRadiusMultiplier = 1.3f;

        // —— 双元素反应 ——
        private const float ReactionCooldown = 0.2f;
        private const float OverloadRadius = 4f;
        private const float OverloadDamageRatio = 2f;
        private const float OverloadFlashSize = 2.4f;
        private const float ShatterDamageRatio = 1.8f;
        private const float ShatterFlashSize = 1.8f;
        private const float SuperconductDuration = 4f;
        private const float SuperconductDamageTakenMultiplier = 1.25f;
        private const float SuperconductParalyzeDuration = 1.5f;
        private const float SuperconductParalyzeMultiplier = 0.7f;
        private const float SuperconductArcRadius = 6f;
        private const int SuperconductArcTargets = 2;
        private const float SuperconductArcDamageRatio = 0.5f;

        /// <summary>表现层高度偏移（电弧、闪光；敌人根节点在脚底）。</summary>
        private const float EffectHeight = 0.8f;

        /// <summary>寒霜减速与超导麻痹各用独立来源键，清除其中一种不会误清另一种。</summary>
        private static readonly object FrostSlowSource = new object();
        private static readonly object ParalyzeSource = new object();

        /// <summary>下一次允许触发反应的全局时间（0.2 s 内置冷却，防同帧多段瞬爆）。</summary>
        private static float _reactionReadyTime;

        // —— F2 规则包「元素风暴」：按地图/波次由 GameDirector 写入的本图元素法则 ——
        private static float _fireMultiplier = 1f;
        private static float _frostMultiplier = 1f;
        private static float _thunderMultiplier = 1f;
        private static bool _fireDisabled;
        private static bool _frostDisabled;
        private static bool _thunderDisabled;

        /// <summary>设置本图元素法则（强化倍率 / 完全失效开关）。</summary>
        public static void SetElementRules(float fireMultiplier, float frostMultiplier, float thunderMultiplier,
            bool fireDisabled, bool frostDisabled, bool thunderDisabled)
        {
            _fireMultiplier = Mathf.Max(0f, fireMultiplier);
            _frostMultiplier = Mathf.Max(0f, frostMultiplier);
            _thunderMultiplier = Mathf.Max(0f, thunderMultiplier);
            _fireDisabled = fireDisabled;
            _frostDisabled = frostDisabled;
            _thunderDisabled = thunderDisabled;
        }

        private EnemyHealth _health;
        private EnemyController _controller;
        private EnemyTag _tag;
        private Func<float, Vector3, float> _damageModifier;

        private int _burnStacks;
        private float _burnTimeLeft;
        private float _burnTickTimer;
        private float _burnSnapshotDamage;

        private int _frostStacks;
        private float _frostTimeLeft;

        private float _freezeTimeLeft;
        private float _freezeImmunityTimeLeft;

        private float _superconductTimeLeft;
        private float _paralyzeTimeLeft;

        /// <summary>当前灼烧层数（0~3）。</summary>
        public int BurnStacks => _burnStacks;

        /// <summary>灼烧剩余秒数。</summary>
        public float BurnTimeLeft => Mathf.Max(0f, _burnTimeLeft);

        /// <summary>当前寒霜层数（0~2；命中叠到第 3 层时立即触发冻结并清空）。</summary>
        public int FrostStacks => _frostStacks;

        /// <summary>寒霜剩余秒数。</summary>
        public float FrostTimeLeft => Mathf.Max(0f, _frostTimeLeft);

        /// <summary>是否处于冻结：自身冻结计时或 EnemyController 的冻结状态。</summary>
        public bool IsFrozen => _freezeTimeLeft > 0f || (_controller != null && _controller.IsFrozen);

        /// <summary>冻结剩余秒数（取自身冻结计时与 EnemyController 冻结计时的较大值）。</summary>
        public float FreezeTimeLeft => Mathf.Max(_freezeTimeLeft, _controller != null ? _controller.FreezeTimeLeft : 0f);

        /// <summary>超导减甲剩余秒数（期间目标受到的伤害 +25%）。</summary>
        public float SuperconductTimeLeft => Mathf.Max(0f, _superconductTimeLeft);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _reactionReadyTime = 0f;
            _fireMultiplier = 1f;
            _frostMultiplier = 1f;
            _thunderMultiplier = 1f;
            _fireDisabled = false;
            _frostDisabled = false;
            _thunderDisabled = false;
        }

        /// <summary>
        /// 武器直击命中回调：由主流程在 ShotHit 中对每个目标调用一次（霰弹多弹丸按整枪只判定一次）。
        /// 按 火 → 冰 → 雷 的顺序结算玩家已持有的元素卡；组件不存在时懒挂。
        /// </summary>
        public static void OnWeaponHit(EnemyHealth target, PlayerWeapon weapon)
        {
            if (target == null || weapon == null) return;

            GameDirector game = GameDirector.Instance;
            if (game == null) return;

            bool hasFire = !_fireDisabled && game.GetOwnedEffectStacks(UpgradeEffect.FireBullet) > 0;
            bool hasFrost = !_frostDisabled && game.GetOwnedEffectStacks(UpgradeEffect.FrostBullet) > 0;
            bool hasThunder = !_thunderDisabled && game.GetOwnedEffectStacks(UpgradeEffect.ThunderBullet) > 0;
            if (!hasFire && !hasFrost && !hasThunder) return;

            float weaponDamage = weapon.EffectiveDamage;
            if (weaponDamage <= 0f) return;

            ElementalStatus status = target.GetComponent<ElementalStatus>();
            if (status == null) status = target.gameObject.AddComponent<ElementalStatus>();
            status.ProcessWeaponHit(weaponDamage, hasFire, hasFrost, hasThunder);
        }

        private void Awake()
        {
            EnsureReferences();
            if (_health != null)
            {
                _damageModifier = ModifyDamageForSuperconduct;
                _health.AddDamageModifier(_damageModifier);
            }
        }

        private void OnDestroy()
        {
            if (_health != null && _damageModifier != null) _health.RemoveDamageModifier(_damageModifier);
            _damageModifier = null;

            EnemyController controller = _controller != null ? _controller : GetComponent<EnemyController>();
            if (controller != null)
            {
                controller.ClearSpeedModifier(FrostSlowSource);
                controller.ClearSpeedModifier(ParalyzeSource);
                controller.ClearAttackRateModifier(ParalyzeSource);
            }
        }

        private void Update()
        {
            if (_health != null && _health.IsDead) return;

            float dt = Time.deltaTime;
            UpdateBurn(dt);
            UpdateFrost(dt);
            UpdateFreeze(dt);
            UpdateSuperconduct(dt);
        }

        private void EnsureReferences()
        {
            if (_health == null) _health = GetComponent<EnemyHealth>();
            if (_controller == null) _controller = GetComponent<EnemyController>();
            if (_tag == null) _tag = GetComponent<EnemyTag>();
        }

        /// <summary>一次直击的完整元素结算：火 → 冰 → 雷，后施加的元素若命中已有状态则触发反应。</summary>
        private void ProcessWeaponHit(float weaponDamage, bool hasFire, bool hasFrost, bool hasThunder)
        {
            EnsureReferences();

            // 反应判定看"命中前"已有的元素状态，避免同一发多元素卡在同一枪内自我消耗。
            bool hadBurn = _burnStacks > 0;
            bool hadFrost = _frostStacks > 0;
            if (hasFire) ApplyBurn(weaponDamage, hadFrost);
            if (hasFrost) ApplyFrost(weaponDamage, hadBurn);
            if (hasThunder) TriggerThunder(weaponDamage, hadBurn, hadFrost);
        }

        /// <summary>施加 / 刷新灼烧：叠 1 层（最多 3 层）并刷新 3 秒，记录本次武器伤害快照；命中前已有寒霜时触发碎冰。</summary>
        private void ApplyBurn(float weaponDamage, bool hadFrost)
        {
            if (_burnStacks < MaxBurnStacks) _burnStacks++;
            _burnTimeLeft = BurnDuration;
            _burnSnapshotDamage = weaponDamage;

            if (hadFrost && _frostStacks > 0 && TryStartReaction()) TriggerShatter(weaponDamage);
        }

        /// <summary>施加 / 刷新寒霜：叠 1 层并刷新 3 秒与减速；命中前已有灼烧时触发碎冰，叠满 3 层触发冻结并清空寒霜。</summary>
        private void ApplyFrost(float weaponDamage, bool hadBurn)
        {
            if (_frostStacks < MaxFrostStacks) _frostStacks++;
            _frostTimeLeft = FrostDuration;
            RefreshFrostSlow();

            // 火 + 冰 = 碎冰：优先于冻结结算，碎冰会清空寒霜层。
            if (hadBurn && _burnStacks > 0 && TryStartReaction())
            {
                TriggerShatter(weaponDamage);
                return;
            }

            if (_frostStacks >= MaxFrostStacks)
            {
                ClearFrost();
                if (CanFreeze()) ApplyFreezeFromFrost();
            }
        }

        /// <summary>雷：命中前目标带灼烧 / 寒霜时优先触发对应反应并消耗雷；否则掷 25% 判定连锁闪电。</summary>
        private void TriggerThunder(float weaponDamage, bool hadBurn, bool hadFrost)
        {
            if (hadBurn && _burnStacks > 0 && TryStartReaction())
            {
                TriggerOverload(weaponDamage);
                return;
            }

            if (hadFrost && _frostStacks > 0 && TryStartReaction())
            {
                TriggerSuperconduct(weaponDamage);
                return;
            }

            if (UnityEngine.Random.value < ThunderProcChance) TriggerChainLightning(weaponDamage);
        }

        private void UpdateBurn(float dt)
        {
            if (_burnStacks <= 0) return;

            _burnTimeLeft -= dt;
            _burnTickTimer += dt;
            while (_burnTickTimer >= BurnTickInterval)
            {
                _burnTickTimer -= BurnTickInterval;
                ApplyBurnTick(BurnTickInterval);
                if (_health == null || _health.IsDead) return;
            }

            if (_burnTimeLeft <= 0f)
            {
                // 收尾时把不足 0.5 秒的余量也结算掉，保证 3 秒总伤害等于 每秒 × 时长。
                if (_burnTickTimer > 0.0001f) ApplyBurnTick(_burnTickTimer);
                ClearBurn();
            }
        }

        /// <summary>一次灼烧跳伤：静默入口，不暴击、不再触发元素附加。</summary>
        private void ApplyBurnTick(float seconds)
        {
            if (_health == null || _health.IsDead || _burnStacks <= 0 || seconds <= 0f) return;

            float damagePerSecond = _burnSnapshotDamage * BurnDamageRatio * _burnStacks * AmplifyMultiplier() * _fireMultiplier;
            float damage = damagePerSecond * seconds;
            if (damage > 0f) _health.ApplyDotDamage(damage);
        }

        private void UpdateFrost(float dt)
        {
            if (_frostStacks <= 0) return;

            _frostTimeLeft -= dt;
            if (_frostTimeLeft <= 0f) ClearFrost();
        }

        private void UpdateFreeze(float dt)
        {
            if (_freezeTimeLeft > 0f)
            {
                _freezeTimeLeft -= dt;
                if (_freezeTimeLeft <= 0f)
                {
                    _freezeTimeLeft = 0f;
                    _freezeImmunityTimeLeft = FreezeImmunityDuration;
                }
                return;
            }

            if (_freezeImmunityTimeLeft > 0f)
            {
                _freezeImmunityTimeLeft -= dt;
                if (_freezeImmunityTimeLeft < 0f) _freezeImmunityTimeLeft = 0f;
            }
        }

        private void UpdateSuperconduct(float dt)
        {
            if (_superconductTimeLeft > 0f)
            {
                _superconductTimeLeft -= dt;
                if (_superconductTimeLeft < 0f) _superconductTimeLeft = 0f;
            }

            if (_paralyzeTimeLeft > 0f)
            {
                _paralyzeTimeLeft -= dt;
                if (_paralyzeTimeLeft <= 0f)
                {
                    _paralyzeTimeLeft = 0f;
                    if (_controller != null)
                    {
                        _controller.ClearSpeedModifier(ParalyzeSource);
                        _controller.ClearAttackRateModifier(ParalyzeSource);
                    }
                }
            }
        }

        private void RefreshFrostSlow()
        {
            if (_controller == null) return;

            if (_frostStacks <= 0)
            {
                _controller.ClearSpeedModifier(FrostSlowSource);
                return;
            }
            _controller.SetSpeedMultiplier(FrostSlowSource, 1f - _frostStacks * FrostSlowPerStack);
        }

        private void ClearFrost()
        {
            _frostStacks = 0;
            _frostTimeLeft = 0f;
            if (_controller != null) _controller.ClearSpeedModifier(FrostSlowSource);
        }

        private void ClearBurn()
        {
            _burnStacks = 0;
            _burnTimeLeft = 0f;
            _burnTickTimer = 0f;
            _burnSnapshotDamage = 0f;
        }

        private bool CanFreeze()
        {
            if (_freezeTimeLeft > 0f || _freezeImmunityTimeLeft > 0f) return false;
            if (_health != null && _health.IsDead) return false;
            return true;
        }

        /// <summary>冻结 1.2 秒；Boss 与带 EnemyAffix 的精英冻结时长 ×0.35（0.42 秒）。</summary>
        private void ApplyFreezeFromFrost()
        {
            float duration = FreezeDuration;
            if (IsFreezeResistant()) duration *= FreezeResistMultiplier;
            _freezeTimeLeft = duration;
            if (_controller != null) _controller.ApplyFreeze(duration);
        }

        private bool IsFreezeResistant()
        {
            EnemyTag tag = _tag != null ? _tag : GetComponent<EnemyTag>();
            if (tag != null)
            {
                _tag = tag;
                if (tag.IsBoss) return true;
            }
            return GetComponent<EnemyAffix>() != null;
        }

        /// <summary>火 + 雷 = 超载：4 m（反应炉心 +30%）爆炸对范围内所有敌人（含原目标）造成 200% 武器伤害，清空灼烧并消耗雷触发。</summary>
        private void TriggerOverload(float weaponDamage)
        {
            Vector3 center = transform.position;
            float radius = OverloadRadius * ReactionRadiusMultiplier();
            float damage = weaponDamage * OverloadDamageRatio * ReactionDamageMultiplier()
                * (_fireMultiplier + _thunderMultiplier) * 0.5f;

            ClearBurn();
            AreaDamage.Apply(center, radius, damage, AreaDamage.EnemyLayerMask, null);
            ImpactFlash.Spawn(center + Vector3.up * EffectHeight, OverloadFlashSize);
            DamageText.Spawn(center + Vector3.up * 0.35f, damage, false);
        }

        /// <summary>火 + 冰 = 碎冰：结算剩余灼烧伤害并额外爆发 180% 武器伤害（对原目标），清空灼烧与寒霜层。</summary>
        private void TriggerShatter(float weaponDamage)
        {
            float burnPerSecond = _burnSnapshotDamage * BurnDamageRatio * _burnStacks * AmplifyMultiplier() * _fireMultiplier;
            float remainingBurn = Mathf.Max(0f, _burnTimeLeft) * burnPerSecond;
            float burstDamage = weaponDamage * ShatterDamageRatio * ReactionDamageMultiplier()
                * (_fireMultiplier + _frostMultiplier) * 0.5f;
            float totalDamage = remainingBurn + burstDamage;

            ClearBurn();
            ClearFrost();

            Vector3 point = transform.position;
            if (_health != null && totalDamage > 0f) _health.TakeDamage(totalDamage, point);
            ImpactFlash.Spawn(point + Vector3.up * EffectHeight, ShatterFlashSize);
        }

        /// <summary>
        /// 雷 + 冰 = 超导：目标受击伤害 +25% 持续 4 秒，移速与攻击间隔 −30% 持续 1.5 秒；
        /// 清空寒霜，并向周围 6 m 内 2 个敌人各放一道 50% 武器伤害的电弧。
        /// </summary>
        private void TriggerSuperconduct(float weaponDamage)
        {
            Vector3 center = transform.position;
            ClearFrost();

            _superconductTimeLeft = SuperconductDuration;
            _paralyzeTimeLeft = SuperconductParalyzeDuration;
            if (_controller != null)
            {
                _controller.SetSpeedMultiplier(ParalyzeSource, SuperconductParalyzeMultiplier);
                _controller.SetAttackRateMultiplier(ParalyzeSource, SuperconductParalyzeMultiplier);
            }

            float arcDamage = weaponDamage * SuperconductArcDamageRatio * ReactionDamageMultiplier()
                * (_thunderMultiplier + _frostMultiplier) * 0.5f;
            float arcRadius = SuperconductArcRadius * ReactionRadiusMultiplier();
            var visited = new HashSet<EnemyHealth>();
            if (_health != null) visited.Add(_health);

            for (int i = 0; i < SuperconductArcTargets; i++)
            {
                EnemyHealth next = FindNearestEnemy(center, arcRadius, visited);
                if (next == null) break;
                visited.Add(next);

                Vector3 targetPosition = next.transform.position;
                Tracer.Spawn(center + Vector3.up * EffectHeight, targetPosition + Vector3.up * EffectHeight);
                next.TakeDamage(arcDamage, targetPosition);
            }
        }

        /// <summary>
        /// 连锁闪电：从目标起逐跳寻找半径内最近的未命中敌人，每跳造成 60% 武器伤害（受元素增幅）。
        /// 连锁引雷使跳跃数 +2、半径 +3 m；首目标与已跳过的敌人不会再次被链到。
        /// </summary>
        private void TriggerChainLightning(float weaponDamage)
        {
            bool upgraded = HasChainLightningUpgrade();
            int maxTargets = ChainBaseTargets + (upgraded ? ChainUpgradeTargetBonus : 0);
            float radius = ChainBaseRadius + (upgraded ? ChainUpgradeRadiusBonus : 0f);
            float damage = weaponDamage * ChainDamageRatio * AmplifyMultiplier() * _thunderMultiplier;

            var visited = new HashSet<EnemyHealth>();
            if (_health != null) visited.Add(_health);

            Vector3 from = transform.position;
            for (int i = 0; i < maxTargets; i++)
            {
                EnemyHealth next = FindNearestEnemy(from, radius, visited);
                if (next == null) break;
                visited.Add(next);

                Vector3 to = next.transform.position;
                Tracer.Spawn(from + Vector3.up * EffectHeight, to + Vector3.up * EffectHeight);
                next.TakeDamage(damage, to);
                from = to;
            }
        }

        /// <summary>超导减甲：生效期间目标受到的伤害 ×1.25，追加在 EnemyHealth 的修正列表中与其他修正叠加。</summary>
        private float ModifyDamageForSuperconduct(float amount, Vector3 hitPoint)
        {
            return _superconductTimeLeft > 0f ? amount * SuperconductDamageTakenMultiplier : amount;
        }

        /// <summary>在中心与半径内找最近的、未访问且存活的敌人；没有则返回 null。</summary>
        private static EnemyHealth FindNearestEnemy(Vector3 center, float radius, HashSet<EnemyHealth> visited)
        {
            Collider[] hits = Physics.OverlapSphere(center, radius, AreaDamage.EnemyLayerMask, QueryTriggerInteraction.Ignore);
            EnemyHealth best = null;
            float bestSqr = radius * radius;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider hit = hits[i];
                if (hit == null) continue;

                EnemyHealth enemy = hit.GetComponentInParent<EnemyHealth>();
                if (enemy == null || enemy.IsDead) continue;
                if (visited != null && visited.Contains(enemy)) continue;

                float sqr = (enemy.transform.position - center).sqrMagnitude;
                if (sqr > bestSqr) continue;
                bestSqr = sqr;
                best = enemy;
            }
            return best;
        }

        private static bool TryStartReaction()
        {
            if (Time.time < _reactionReadyTime) return false;
            _reactionReadyTime = Time.time + ReactionCooldown;
            return true;
        }

        private static bool HasReactorCore()
        {
            GameDirector game = GameDirector.Instance;
            return game != null && game.GetOwnedEffectStacks(UpgradeEffect.ReactorCore) > 0;
        }

        private static bool HasChainLightningUpgrade()
        {
            GameDirector game = GameDirector.Instance;
            return game != null && game.GetOwnedEffectStacks(UpgradeEffect.ChainLightningUpgrade) > 0;
        }

        private static float AmplifyMultiplier()
        {
            GameDirector game = GameDirector.Instance;
            int stacks = game != null ? game.GetOwnedEffectStacks(UpgradeEffect.ElementalAmplify) : 0;
            return 1f + AmplifyPerStack * stacks;
        }

        private static float ReactionDamageMultiplier()
        {
            return AmplifyMultiplier() * (HasReactorCore() ? ReactorCoreDamageMultiplier : 1f);
        }

        private static float ReactionRadiusMultiplier()
        {
            return HasReactorCore() ? ReactorCoreRadiusMultiplier : 1f;
        }
    }
}
