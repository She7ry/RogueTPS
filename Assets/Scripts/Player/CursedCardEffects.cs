using System.Collections.Generic;
using RogueTPS.Combat;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Inputs;
using RogueTPS.Props;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Player
{
    /// <summary>
    /// F3 月相 / 诅咒卡运行时：由 GameDirector 挂到玩家物体并 Bind，按持有层数实时提供各项倍率，
    /// 同时负责狂血沸涌的周期流血、反震直觉的受击冲击波与贪婪核心的额外掉落。
    /// 一次性效果（改上限、回血）由 GameDirector 应用，本组件不重复处理。
    /// </summary>
    public sealed class CursedCardEffects : MonoBehaviour
    {
        /// <summary>贪婪核心额外掉落的晶币面值。</summary>
        private const int ExtraCoinValue = 2;
        /// <summary>贪婪核心额外血包的回复量。</summary>
        private const float ExtraHealthPickupHeal = 10f;
        /// <summary>额外掉落去重记录的清理周期（秒）。</summary>
        private const float DropHistoryWindow = 5f;
        /// <summary>额外掉落血包概率（其余概率掉落晶币）。</summary>
        private const float HealthDropChance = 0.5f;

        private GameDirector _game;
        private PlayerWeapon _weapon;
        private PlayerHealth _health;
        private bool _bound;

        private float _retaliateCooldownLeft;
        private float _bloodBoilAccumulated;
        private readonly HashSet<EnemyHealth> _retaliateTargets = new HashSet<EnemyHealth>();
        private readonly HashSet<EnemyHealth> _handledDropEnemies = new HashSet<EnemyHealth>();
        private float _dropHistoryTimer;

        /// <summary>反震直觉剩余冷却（秒，0 = 就绪）。</summary>
        public float RetaliateCooldownLeft => Mathf.Max(0f, _retaliateCooldownLeft);

        /// <summary>贪婪核心已触发的额外掉落次数（测试与调试观察用）。</summary>
        public int ExtraDropsTriggered { get; private set; }

        /// <summary>狂血沸涌下次扣血前的累计时间（秒）。</summary>
        public float BloodBoilDrainAccumulated => _bloodBoilAccumulated;

        /// <summary>当前持有的不同月相 / 诅咒卡数量（最多 10）。</summary>
        public int ActiveCursedCount
        {
            get
            {
                if (!_bound || _game == null) return 0;
                int count = 0;
                IReadOnlyList<UpgradeDefinition> cards = CursedCardCatalog.Cards;
                for (int i = 0; i < cards.Count; i++)
                {
                    if (_game.GetOwnedEffectStacks(cards[i].Effect) > 0) count++;
                }
                return count;
            }
        }

        /// <summary>伤害倍率：塑形玻璃、狂血沸涌、孤注一掷（按当前生命比例）、过载扳机，连乘且最低 0.05。</summary>
        public float DamageMultiplier
        {
            get
            {
                float multiplier = 1f;

                int glass = GetStacks(UpgradeEffect.CursedGlass);
                if (glass > 0)
                {
                    multiplier *= 1f + CursedCardCatalog.ShapeGlassDamageBonus * Mathf.Min(glass, 1);
                }

                int boil = GetStacks(UpgradeEffect.CursedBloodBoil);
                if (boil > 0)
                {
                    multiplier *= 1f + CursedCardCatalog.BloodBoilDamageAdd;
                }

                int allIn = GetStacks(UpgradeEffect.CursedAllIn);
                if (allIn > 0)
                {
                    bool highHealth = _health != null && _health.MaxHealth > 0f
                        && _health.Health / _health.MaxHealth > CursedCardCatalog.AllInHealthThreshold;
                    multiplier *= 1f + (highHealth
                        ? CursedCardCatalog.AllInHighHealthDamageAdd
                        : CursedCardCatalog.AllInLowHealthDamageAdd);
                }

                int overdrive = GetStacks(UpgradeEffect.CursedOverdrive);
                if (overdrive > 0)
                {
                    multiplier *= 1f + CursedCardCatalog.OverdriveDamageAdd * Mathf.Min(overdrive, 1);
                }

                return Mathf.Max(0.05f, multiplier);
            }
        }

        /// <summary>射速倍率：沉重准星按层降低、过载扳机提升，连乘且最低 0.1。</summary>
        public float FireRateMultiplier
        {
            get
            {
                float multiplier = 1f;

                int heavy = GetStacks(UpgradeEffect.CursedHeavySight);
                if (heavy > 0)
                {
                    multiplier *= Mathf.Max(0.2f, Mathf.Pow(1f + CursedCardCatalog.HeavySightFireRateAdd, heavy));
                }

                int overdrive = GetStacks(UpgradeEffect.CursedOverdrive);
                if (overdrive > 0)
                {
                    multiplier *= 1f + CursedCardCatalog.OverdriveFireRateAdd * Mathf.Min(overdrive, 1);
                }

                return Mathf.Max(0.1f, multiplier);
            }
        }

        /// <summary>暴击率加成（鲜血渴望）。</summary>
        public float CritChanceAdd
        {
            get
            {
                int stacks = GetStacks(UpgradeEffect.CursedBloodThirst);
                return stacks > 0 ? CursedCardCatalog.BloodThirstCritChanceAdd : 0f;
            }
        }

        /// <summary>暴击伤害加成（鲜血渴望）。</summary>
        public float CritDamageAdd
        {
            get
            {
                int stacks = GetStacks(UpgradeEffect.CursedBloodThirst);
                return stacks > 0 ? CursedCardCatalog.BloodThirstCritDamageAdd : 0f;
            }
        }

        /// <summary>散布倍率：沉重准星每层线性降低（下限 0）、过载扳机提升，连乘。</summary>
        public float SpreadMultiplier
        {
            get
            {
                float multiplier = 1f;

                int heavy = GetStacks(UpgradeEffect.CursedHeavySight);
                if (heavy > 0)
                {
                    multiplier *= Mathf.Max(0f, 1f + CursedCardCatalog.HeavySightSpreadAdd * heavy);
                }

                int overdrive = GetStacks(UpgradeEffect.CursedOverdrive);
                if (overdrive > 0)
                {
                    multiplier *= 1f + CursedCardCatalog.OverdriveSpreadAdd * Mathf.Min(overdrive, 1);
                }

                return Mathf.Max(0f, multiplier);
            }
        }

        /// <summary>射程倍率（沉重准星）。</summary>
        public float RangeMultiplier
        {
            get
            {
                int heavy = GetStacks(UpgradeEffect.CursedHeavySight);
                if (heavy <= 0) return 1f;
                return 1f + CursedCardCatalog.HeavySightRangeAdd * heavy;
            }
        }

        /// <summary>击退倍率（过载扳机）。</summary>
        public float KnockbackMultiplier
        {
            get
            {
                int overdrive = GetStacks(UpgradeEffect.CursedOverdrive);
                if (overdrive <= 0) return 1f;
                return 1f + CursedCardCatalog.OverdriveKnockbackAdd * Mathf.Min(overdrive, 1);
            }
        }

        /// <summary>受到伤害倍率（轻灵肩甲按层叠乘）。</summary>
        public float DamageTakenMultiplier
        {
            get
            {
                int light = GetStacks(UpgradeEffect.CursedLightShoulder);
                if (light <= 0) return 1f;
                return Mathf.Max(0f, Mathf.Pow(1f + CursedCardCatalog.LightShoulderDamageTakenAdd, light));
            }
        }

        /// <summary>护盾回复速度倍率（贪婪核心按层叠乘，最低 0.1）。</summary>
        public float ShieldRegenMultiplier
        {
            get
            {
                int greed = GetStacks(UpgradeEffect.CursedGreedCore);
                if (greed <= 0) return 1f;
                return Mathf.Max(0.1f, Mathf.Pow(1f + CursedCardCatalog.GreedCoreShieldRegenAdd, greed));
            }
        }

        /// <summary>移动速度倍率：石流肩甲按层降低、轻灵肩甲按层提升、狂血沸涌提升，连乘且最低 0.2。</summary>
        public float MoveSpeedMultiplier
        {
            get
            {
                float multiplier = 1f;

                int stone = GetStacks(UpgradeEffect.CursedStoneShoulder);
                if (stone > 0)
                {
                    multiplier *= Mathf.Pow(1f + CursedCardCatalog.StoneShoulderMoveSpeedAdd, stone);
                }

                int light = GetStacks(UpgradeEffect.CursedLightShoulder);
                if (light > 0)
                {
                    multiplier *= Mathf.Pow(1f + CursedCardCatalog.LightShoulderMoveSpeedAdd, light);
                }

                int boil = GetStacks(UpgradeEffect.CursedBloodBoil);
                if (boil > 0)
                {
                    multiplier *= 1f + CursedCardCatalog.BloodBoilMoveSpeedAdd;
                }

                return Mathf.Max(0.2f, multiplier);
            }
        }

        /// <summary>是否禁用「以战养战」与吸血（鲜血渴望）。</summary>
        public bool DisablesLifeSteal
        {
            get { return GetStacks(UpgradeEffect.CursedBloodThirst) > 0; }
        }

        /// <summary>是否禁用击杀回血（鲜血渴望，与 DisablesLifeSteal 同值）。</summary>
        public bool DisablesKillHeal
        {
            get { return GetStacks(UpgradeEffect.CursedBloodThirst) > 0; }
        }

        /// <summary>绑定玩家相关引用并订阅事件；重复调用会先解绑旧订阅。</summary>
        public void Bind(GameDirector game, PlayerWeapon weapon, PlayerHealth health, PlayerController controller)
        {
            Unbind();

            _game = game;
            _weapon = weapon;
            _health = health;
            _bound = game != null;

            if (!_bound) return;

            if (_health != null) _health.Damaged += OnHealthDamaged;
            EnemyHealth.AnyDied -= OnAnyEnemyDied;
            EnemyHealth.AnyDied += OnAnyEnemyDied;

            _retaliateCooldownLeft = 0f;
            _bloodBoilAccumulated = 0f;
        }

        private void OnDestroy()
        {
            Unbind();
        }

        private void Update()
        {
            if (!_bound) return;

            if (_retaliateCooldownLeft > 0f)
            {
                _retaliateCooldownLeft = Mathf.Max(0f, _retaliateCooldownLeft - Time.deltaTime);
            }

            if (_health != null)
            {
                TickBloodBoil();
            }

            CleanupDropHistory();
        }

        /// <summary>贪婪核心：敌人死亡时按层数概率额外掉落晶币或血包；同一敌人只判定一次。</summary>
        public void OnEnemyKilled(EnemyHealth enemy)
        {
            if (!_bound || _game == null || enemy == null) return;

            int stacks = GetStacks(UpgradeEffect.CursedGreedCore);
            if (stacks <= 0) return;
            if (!_handledDropEnemies.Add(enemy)) return;

            float chance = Mathf.Min(1f, CursedCardCatalog.GreedCoreExtraDropChance * stacks);
            if (UnityEngine.Random.value >= chance) return;

            ExtraDropsTriggered++;
            Vector3 position = enemy.transform.position + Vector3.up * 0.4f;

            if (UnityEngine.Random.value < HealthDropChance)
            {
                HealthPickup.SpawnBonus(position, ExtraHealthPickupHeal);
            }
            else
            {
                CoinPickup.Spawn(position, ExtraCoinValue);
            }
        }

        private void OnAnyEnemyDied(EnemyHealth enemy)
        {
            OnEnemyKilled(enemy);
        }

        private void OnHealthDamaged(float damage)
        {
            if (!_bound || _game == null) return;
            if (_retaliateCooldownLeft > 0f) return;
            if (GetStacks(UpgradeEffect.CursedRetaliate) <= 0) return;

            _retaliateCooldownLeft = CursedCardCatalog.RetaliateCooldown;
            float damageAmount = _weapon != null
                ? _weapon.EffectiveDamage * CursedCardCatalog.RetaliateDamageRatio
                : 0f;

            if (damageAmount > 0f)
            {
                _retaliateTargets.Clear();
                Collider[] hits = Physics.OverlapSphere(
                    transform.position,
                    CursedCardCatalog.RetaliateRadius,
                    AreaDamage.EnemyLayerMask,
                    QueryTriggerInteraction.Ignore);

                for (int i = 0; i < hits.Length; i++)
                {
                    Collider hit = hits[i];
                    if (hit == null) continue;

                    EnemyHealth enemy = hit.GetComponentInParent<EnemyHealth>();
                    if (enemy == null || enemy.IsDead) continue;
                    if (!_retaliateTargets.Add(enemy)) continue;

                    enemy.TakeDamage(damageAmount, enemy.transform.position, DamageSourceTag.Skill);
                }
            }

            ImpactFlash.Spawn(transform.position + Vector3.up * 0.8f, CursedCardCatalog.RetaliateRadius * 0.5f);
        }

        private void TickBloodBoil()
        {
            int stacks = GetStacks(UpgradeEffect.CursedBloodBoil);
            if (stacks <= 0)
            {
                _bloodBoilAccumulated = 0f;
                return;
            }

            if (_health.IsDead) return;
            if (!GameInput.GameplayEnabled || Time.timeScale <= 0f) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            _bloodBoilAccumulated += dt;
            while (_bloodBoilAccumulated >= 1f)
            {
                _bloodBoilAccumulated -= 1f;
                if (_health.IsDead) break;

                float maxHealth = _health.MaxHealth;
                float minHealth = maxHealth * CursedCardCatalog.BloodBoilMinHealthRatio;
                if (_health.Health <= minHealth) continue;

                _health.LoseHealthDirect(
                    maxHealth * CursedCardCatalog.BloodBoilDrainPerSecond,
                    minHealth + 0.01f);
            }
        }

        private void CleanupDropHistory()
        {
            if (_handledDropEnemies.Count == 0)
            {
                _dropHistoryTimer = 0f;
                return;
            }

            _dropHistoryTimer += Time.unscaledDeltaTime;
            if (_dropHistoryTimer < DropHistoryWindow) return;

            _dropHistoryTimer = 0f;
            _handledDropEnemies.Clear();
        }

        private int GetStacks(UpgradeEffect effect)
        {
            if (!_bound || _game == null) return 0;
            return _game.GetOwnedEffectStacks(effect);
        }

        private void Unbind()
        {
            if (_health != null) _health.Damaged -= OnHealthDamaged;
            EnemyHealth.AnyDied -= OnAnyEnemyDied;
            _game = null;
            _weapon = null;
            _health = null;
            _bound = false;
        }
    }
}
