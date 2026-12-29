using System;
using System.Collections.Generic;
using RogueTPS.Audio;
using RogueTPS.Characters;
using RogueTPS.Combat;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Player
{
    public sealed class PlayerHealth : MonoBehaviour, IDamageable
    {
        /// <summary>护盾在脱战多少秒后开始回复。</summary>
        public const float DefaultShieldRegenDelay = 4f;
        /// <summary>护盾每秒回复量。</summary>
        public const float DefaultShieldRegenPerSecond = 10f;
        /// <summary>护甲减伤上限。</summary>
        public const float MaxArmor = 0.8f;
        /// <summary>荆棘反伤搜索半径（米）。</summary>
        public const float ThornsRadius = 2.5f;
        /// <summary>反震力场（进化）：护盾 > 0 时的荆棘半径与伤害倍率。</summary>
        public const float ReflectionFieldRadius = 6f;
        public const float ReflectionFieldDamageRatio = 2.5f;
        /// <summary>爆裂护盾（进化）：破盾冰爆半径、伤害倍率、减速与冷却。</summary>
        public const float ShieldBurstRadius = 6f;
        public const float ShieldBurstDamageRatio = 2.5f;
        public const float ShieldBurstSlowPercent = 0.4f;
        public const float ShieldBurstSlowDuration = 2f;
        public const float ShieldBurstCooldown = 5f;
        /// <summary>爆裂护盾（进化）自带的保底护盾上限，避免没有护盾卡时整条进化无法生效。</summary>
        public const float ShieldBurstBaseShield = 40f;

        [SerializeField] private float maxHealth = 100f;

        private CharacterVisual _visual;
        private PlayerController _controller;
        private PlayerWeapon _weapon;
        private float _maxShield;
        private float _shield;
        private float _shieldRegenPerSecond = DefaultShieldRegenPerSecond;
        private float _shieldRegenDelay = DefaultShieldRegenDelay;
        private float _armor;
        private float _thornsDamage;
        private float _sinceDamage;
        private float _shieldBurstCooldown;

        /// <summary>爆裂护盾当前剩余冷却（测试观察用）。</summary>
        public float ShieldBurstCooldownLeft => Mathf.Max(0f, _shieldBurstCooldown);

        public float Health { get; private set; }
        public float MaxHealth => maxHealth;
        public float Shield => _shield;
        public float MaxShield => _maxShield;
        public float ShieldRegenPerSecond => _shieldRegenPerSecond;
        public float ShieldRegenDelay => _shieldRegenDelay;
        /// <summary>护甲减伤比例（0～0.8）：受到的伤害乘以 1 - Armor。</summary>
        public float Armor => _armor;
        public float ThornsDamage => _thornsDamage;
        public bool IsDead => Health <= 0f;

        /// <summary>显式无敌开关（外部系统用）；与冲刺状态的 IsDashing 一起在受击入口短路。</summary>
        public bool Invulnerable { get; set; }

        /// <summary>护盾回复速度倍率（诅咒「贪婪核心」等由 GameDirector 每帧写入，1 = 正常）。</summary>
        public float ShieldRegenMultiplier { get; set; } = 1f;

        /// <summary>受到爆炸类伤害的倍率（爆破狂人被动 0.65）；由爆炸来源脚本读取。</summary>
        public float ExplosionDamageTakenMultiplier { get; set; } = 1f;

        /// <summary>当前是否无敌：显式开关或正在冲刺（0.18 s 全程免伤）。</summary>
        public bool IsInvulnerable => Invulnerable || (_controller != null && _controller.IsDashing);

        /// <summary>参数：当前生命、最大生命。</summary>
        public event Action<float, float> Changed;

        /// <summary>参数：本次实际扣到生命上的伤害（护甲结算、护盾吸收之后的剩余值，护盾全额吸收时为 0）。每次受击都触发，回血不触发。</summary>
        public event Action<float> Damaged;

        /// <summary>参数：当前护盾、最大护盾。</summary>
        public event Action<float, float> ShieldChanged;

        public event Action Died;

        private void Awake()
        {
            Health = maxHealth;
            _visual = GetComponent<CharacterVisual>();
            _controller = GetComponent<PlayerController>();
            _weapon = GetComponent<PlayerWeapon>();
            _sinceDamage = _shieldRegenDelay;
        }

        private void Update()
        {
            if (_shieldBurstCooldown > 0f) _shieldBurstCooldown = Mathf.Max(0f, _shieldBurstCooldown - Time.deltaTime);
            if (IsDead || _maxShield <= 0f || _shield >= _maxShield) return;

            _sinceDamage += Time.deltaTime;
            if (_sinceDamage < _shieldRegenDelay) return;

            _shield = Mathf.Min(_maxShield, _shield + _shieldRegenPerSecond * ShieldRegenMultiplier * Time.deltaTime);
            ShieldChanged?.Invoke(_shield, _maxShield);
        }

        private static bool HasEvolution(UpgradeEffect effect)
        {
            GameDirector game = GameDirector.Instance;
            return game != null && game.GetOwnedEffectStacks(effect) > 0;
        }

        /// <summary>
        /// 扣血；返回实际扣掉的生命。先按护甲减伤，再扣护盾，护盾归零后剩余伤害才扣生命；
        /// 受到伤害时对附近最近的敌人触发荆棘。已死亡或 amount &lt;= 0 时返回 0 且不触发任何事件。
        /// </summary>
        public float TakeDamage(float amount, Vector3 hitPoint)
        {
            // 冲刺无敌 / 显式无敌在入口短路：护甲、护盾、扣血、受击事件与荆棘全部不触发。
            if (IsDead || amount <= 0f || IsInvulnerable) return 0f;

            // 契约 / 规则包 / 诅咒卡的受伤倍率（如脆弱之躯、玻璃天平、轻灵肩甲）。
            GameDirector incomingGame = GameDirector.Instance;
            if (incomingGame != null) amount *= Mathf.Max(0f, incomingGame.GetIncomingDamageMultiplier());

            float damageTaken = amount * (1f - Mathf.Clamp(_armor, 0f, MaxArmor));
            _sinceDamage = 0f;

            if (_shield > 0f)
            {
                float absorbed = Mathf.Min(_shield, damageTaken);
                _shield -= absorbed;
                damageTaken -= absorbed;
                if (absorbed > 0f && GameDirector.Instance != null) GameDirector.Instance.NotifyShieldAbsorbed(absorbed);
                ShieldChanged?.Invoke(_shield, _maxShield);
                if (_shield <= 0f) TryShieldBurst();
            }

            float before = Health;
            if (damageTaken > 0f) Health = Mathf.Max(0f, Health - damageTaken);
            SfxPlayer.PlayHurt();
            if (_visual != null) _visual.PlayFlash();
            Damaged?.Invoke(damageTaken);
            Changed?.Invoke(Health, maxHealth);
            ReflectThorns();
            if (Health <= 0f) Died?.Invoke();
            return before - Health;
        }

        /// <summary>不带命中点的受击入口（近战、弹丸等）：转调 TakeDamage(float, Vector3)。</summary>
        public void TakeDamage(float amount)
        {
            TakeDamage(amount, transform.position);
        }

        public void Heal(float amount)
        {
            if (IsDead || amount <= 0f) return;

            float before = Health;
            Health = Mathf.Min(maxHealth, Health + amount);
            float overflow = amount - (Health - before);
            if (overflow > 0f && _maxShield > 0f && HasEvolution(UpgradeEffect.EvolutionShieldBurst))
            {
                float beforeShield = _shield;
                // 不把 ShieldPulse 等超额护盾截断回最大护盾值：只在当前护盾低于上限时吸收溢出治疗。
                float cap = Mathf.Max(_maxShield, _shield);
                _shield = Mathf.Min(cap, _shield + overflow);
                if (!Mathf.Approximately(_shield, beforeShield)) ShieldChanged?.Invoke(_shield, _maxShield);
            }
            Changed?.Invoke(Health, maxHealth);
        }

        /// <summary>
        /// 直接扣除生命（诅咒箱惩罚、狂血沸涌流血等绕过护甲/护盾/受击事件的真实扣血），不低于 minHealth。
        /// 不触发 Damaged / 反伤，只刷新界面；最低保留可作为“不直接致死”的保底线。
        /// </summary>
        public void LoseHealthDirect(float amount, float minHealth = 1f)
        {
            if (IsDead || amount <= 0f) return;
            float floor = Mathf.Max(0f, minHealth);
            float target = Mathf.Max(floor, Health - amount);
            if (target >= Health) return;
            Health = target;
            Changed?.Invoke(Health, maxHealth);
        }

        /// <summary>
        /// 按比例缩放生命上限（塑形玻璃 -50%、重装壁垒/角色原型等）：scaleCurrent 为 true 时当前生命按同比例压缩，最低保留 1。
        /// </summary>
        public void MultiplyMaxHealth(float factor, bool scaleCurrent)
        {
            if (factor <= 0f) return;
            float oldMax = maxHealth;
            maxHealth = Mathf.Max(1f, oldMax * factor);
            if (scaleCurrent && oldMax > 0f)
            {
                Health = Mathf.Max(1f, Mathf.Min(maxHealth, Health * (maxHealth / oldMax)));
            }
            else
            {
                Health = Mathf.Min(Health, maxHealth);
            }
            Changed?.Invoke(Health, maxHealth);
        }

        /// <summary>按比例缩放护盾上限与当前护盾（玻璃天平「护盾同缩」）。</summary>
        public void MultiplyMaxShield(float factor)
        {
            if (factor <= 0f) return;
            _maxShield = Mathf.Max(0f, _maxShield * factor);
            _shield = Mathf.Min(_shield, _maxShield);
            ShieldChanged?.Invoke(_shield, _maxShield);
        }

        /// <summary>
        /// 回复现有护盾（行脚商护盾补给等）：不增加护盾上限；若当前没有护盾上限且 extraMaxIfNone &gt; 0，
        /// 先补出同样多的护盾上限再回满，保证无护盾卡玩家也有收益。
        /// </summary>
        public void RestoreShieldPoints(float amount, float extraMaxIfNone = 0f)
        {
            if (amount <= 0f) return;
            if (_maxShield <= 0f && extraMaxIfNone > 0f) _maxShield = extraMaxIfNone;
            if (_maxShield <= 0f) return;
            float cap = _maxShield;
            if (_shield >= cap) return;
            _shield = Mathf.Min(cap, _shield + amount);
            ShieldChanged?.Invoke(_shield, _maxShield);
        }

        public void AddMaxHealth(float amount, bool healFull)
        {
            maxHealth += amount;
            if (healFull) Health = maxHealth;
            else if (amount >= 0f) Health = Mathf.Min(maxHealth, Health + amount);
            else Health = Mathf.Max(1f, Mathf.Min(maxHealth, Health + amount));
            Changed?.Invoke(Health, maxHealth);
        }

        /// <summary>护盾卡：护盾上限 +amount，同时当前护盾也补同样多（不超过上限）。</summary>
        public void AddShield(float amount)
        {
            if (amount <= 0f) return;
            _maxShield += amount;
            _shield = Mathf.Min(_maxShield, _shield + amount);
            ShieldChanged?.Invoke(_shield, _maxShield);
        }

        /// <summary>
        /// 临时护盾（能量护盾脉冲）：直接加当前护盾、不改最大护盾上限；
        /// 可超出上限，但总量不超过 max(2 倍最大护盾, 本次护盾量)，保证没有护盾卡时也能生效。
        /// </summary>
        public void AddOvershield(float amount)
        {
            if (amount <= 0f || IsDead) return;
            float cap = Mathf.Max(_maxShield * 2f, amount);
            _shield = Mathf.Min(cap, _shield + amount);
            ShieldChanged?.Invoke(_shield, _maxShield);
        }

        /// <summary>护盾每秒回复量加成（再生天赋）。</summary>
        public void AddShieldRegenPerSecond(float amount)
        {
            _shieldRegenPerSecond = Mathf.Max(0f, _shieldRegenPerSecond + amount);
        }

        /// <summary>护盾回复延迟修正（秒，可为负：不朽意志传 -1）。</summary>
        public void AddShieldRegenDelay(float delta)
        {
            _shieldRegenDelay = Mathf.Max(0f, _shieldRegenDelay + delta);
        }

        /// <summary>护甲加成（比例，累计上限 0.8）。</summary>
        public void AddArmor(float amount)
        {
            _armor = Mathf.Clamp(_armor + amount, 0f, MaxArmor);
        }

        /// <summary>荆棘反伤伤害加成。</summary>
        public void AddThorns(float amount)
        {
            _thornsDamage = Mathf.Max(0f, _thornsDamage + amount);
        }

        /// <summary>换图恢复用：直接设定生命上限和当前生命，不触发死亡事件。</summary>
        public void Restore(float max, float current)
        {
            maxHealth = Mathf.Max(1f, max);
            Health = Mathf.Clamp(current, 0f, maxHealth);
            Changed?.Invoke(Health, maxHealth);
        }

        /// <summary>换图恢复用：直接设定护盾 / 回复 / 护甲 / 荆棘（护盾回复默认值兜底）。</summary>
        public void RestoreDefense(float maxShield, float shield, float regenPerSecond, float regenDelay, float armor, float thorns)
        {
            _maxShield = Mathf.Max(0f, maxShield);
            _shield = Mathf.Clamp(shield, 0f, _maxShield);
            _shieldRegenPerSecond = regenPerSecond > 0f ? regenPerSecond : DefaultShieldRegenPerSecond;
            _shieldRegenDelay = regenDelay > 0f ? regenDelay : DefaultShieldRegenDelay;
            _armor = Mathf.Clamp(armor, 0f, MaxArmor);
            _thornsDamage = Mathf.Max(0f, thorns);
            _sinceDamage = _shieldRegenDelay;
            ShieldChanged?.Invoke(_shield, _maxShield);
        }

        /// <summary>荆棘：受伤时对 2.5 m 内最近的存活敌人造成 ThornsDamage 点伤害；反震力场激活且有护盾时改为 6 m 全体 250% 武器伤害。</summary>
        private void ReflectThorns()
        {
            if (HasEvolution(UpgradeEffect.EvolutionReflectionField) && _shield > 0f && _weapon != null)
            {
                float damage = _weapon.EffectiveDamage * ReflectionFieldDamageRatio;
                if (damage > 0f) AreaDamage.Apply(transform.position, ReflectionFieldRadius, damage, AreaDamage.EnemyLayerMask);
                return;
            }

            if (_thornsDamage <= 0f) return;

            Collider[] hits = Physics.OverlapSphere(transform.position, ThornsRadius, ~0, QueryTriggerInteraction.Ignore);
            EnemyHealth nearest = null;
            float best = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider hit = hits[i];
                if (hit == null) continue;

                EnemyHealth enemy = hit.GetComponentInParent<EnemyHealth>();
                if (enemy == null || enemy.IsDead) continue;

                float distance = Vector3.Distance(transform.position, enemy.transform.position);
                if (distance > ThornsRadius || distance >= best) continue;
                best = distance;
                nearest = enemy;
            }

            if (nearest != null) nearest.TakeDamage(_thornsDamage, nearest.transform.position);
        }

        /// <summary>爆裂护盾：护盾被打破瞬间释放 6 m 冰爆（250% 武器伤害）并减速周围敌人 2 秒，5 秒冷却。</summary>
        private void TryShieldBurst()
        {
            if (_shieldBurstCooldown > 0f) return;
            if (!HasEvolution(UpgradeEffect.EvolutionShieldBurst)) return;

            _shieldBurstCooldown = ShieldBurstCooldown;
            float damage = (_weapon != null ? _weapon.EffectiveDamage : 20f) * ShieldBurstDamageRatio;
            if (damage <= 0f) return;

            var targets = new HashSet<IDamageable>();
            AreaDamage.Collect(transform.position, ShieldBurstRadius, AreaDamage.EnemyLayerMask, targets, horizontalOnly: true);
            foreach (IDamageable target in targets)
            {
                if (target == null || target.IsDead) continue;

                Vector3 point = target is Component component ? component.transform.position : transform.position;
                target.TakeDamage(damage, point);
                var enemy = target as EnemyHealth;
                if (enemy == null || enemy.IsDead) continue;
                EnemyController motor = enemy.GetComponent<EnemyController>();
                if (motor != null) motor.ApplySlow(ShieldBurstSlowPercent, ShieldBurstSlowDuration);
            }
            ImpactFlash.Spawn(transform.position + Vector3.up * 0.8f, ShieldBurstRadius * 0.6f);
        }
    }
}
