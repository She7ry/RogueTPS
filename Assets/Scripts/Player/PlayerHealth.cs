using System;
using RogueTPS.Audio;
using RogueTPS.Characters;
using RogueTPS.Combat;
using RogueTPS.Enemies;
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

        [SerializeField] private float maxHealth = 100f;

        private CharacterVisual _visual;
        private float _maxShield;
        private float _shield;
        private float _shieldRegenPerSecond = DefaultShieldRegenPerSecond;
        private float _shieldRegenDelay = DefaultShieldRegenDelay;
        private float _armor;
        private float _thornsDamage;
        private float _sinceDamage;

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
            _sinceDamage = _shieldRegenDelay;
        }

        private void Update()
        {
            if (IsDead || _maxShield <= 0f || _shield >= _maxShield) return;

            _sinceDamage += Time.deltaTime;
            if (_sinceDamage < _shieldRegenDelay) return;

            _shield = Mathf.Min(_maxShield, _shield + _shieldRegenPerSecond * Time.deltaTime);
            ShieldChanged?.Invoke(_shield, _maxShield);
        }

        /// <summary>
        /// 扣血；返回实际扣掉的生命。先按护甲减伤，再扣护盾，护盾归零后剩余伤害才扣生命；
        /// 受到伤害时对附近最近的敌人触发荆棘。已死亡或 amount &lt;= 0 时返回 0 且不触发任何事件。
        /// </summary>
        public float TakeDamage(float amount, Vector3 hitPoint)
        {
            if (IsDead || amount <= 0f) return 0f;

            float damageTaken = amount * (1f - Mathf.Clamp(_armor, 0f, MaxArmor));
            _sinceDamage = 0f;

            if (_shield > 0f)
            {
                float absorbed = Mathf.Min(_shield, damageTaken);
                _shield -= absorbed;
                damageTaken -= absorbed;
                ShieldChanged?.Invoke(_shield, _maxShield);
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
            Health = Mathf.Min(maxHealth, Health + amount);
            Changed?.Invoke(Health, maxHealth);
        }

        public void AddMaxHealth(float amount, bool healFull)
        {
            maxHealth += amount;
            Health = healFull ? maxHealth : Mathf.Min(maxHealth, Health + amount);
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

        /// <summary>荆棘：受伤时对 2.5 m 内最近的存活敌人造成 ThornsDamage 点伤害。</summary>
        private void ReflectThorns()
        {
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
    }
}
