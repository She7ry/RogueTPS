using System;
using System.Collections.Generic;
using RogueTPS.Audio;
using RogueTPS.Characters;
using RogueTPS.Combat;
using UnityEngine;

namespace RogueTPS.Enemies
{
    public sealed class EnemyHealth : MonoBehaviour, IDamageable
    {
        [SerializeField] private float maxHealth = 40f;
        [SerializeField] private CharacterVisual visual;

        private Collider _collider;
        private readonly List<Func<float, Vector3, float>> _damageModifiers = new List<Func<float, Vector3, float>>();

        /// <summary>全局敌人死亡/受击事件（解锁统计、结算追踪等中央订阅用）。</summary>
        public static event Action<EnemyHealth> AnyDied;
        public static event Action<EnemyHealth, float> AnyDamaged;

        public float Health { get; private set; }
        public float MaxHealth => maxHealth;
        public bool IsDead => Health <= 0f;

        /// <summary>通用外置护盾（F2 契约「能量屏障」、F5 无尽词条「能量护盾」用）：受击先扣护盾。</summary>
        public float Shield { get; private set; }

        /// <summary>最近一次受到伤害的来源标签与暴击标记（击杀归因读它）。</summary>
        public DamageSourceTag LastDamageSource { get; private set; } = DamageSourceTag.Unknown;
        public bool LastHitCrit { get; private set; }

        public event Action<EnemyHealth> Died;

        /// <summary>参数：受击的敌人、本次受到的伤害。已死亡或伤害不为正时不触发。</summary>
        public event Action<EnemyHealth, float> Damaged;

        private void Awake()
        {
            Health = maxHealth;
            _collider = GetComponent<Collider>();
            if (visual == null) visual = GetComponent<CharacterVisual>();
        }

        public void SetMaxHealth(float value)
        {
            maxHealth = value;
            Health = value;
        }

        /// <summary>
        /// 注册伤害前置修正（装甲词缀、护盾词缀、超导易伤、盾卫减伤等统一挂这里，按注册顺序依次结算）。
        /// 参数为原始伤害与命中点，返回修正后的伤害；不要在外部互相覆写伤害字段。
        /// </summary>
        public void AddDamageModifier(Func<float, Vector3, float> modifier)
        {
            if (modifier == null) return;
            if (!_damageModifiers.Contains(modifier)) _damageModifiers.Add(modifier);
        }

        public void RemoveDamageModifier(Func<float, Vector3, float> modifier)
        {
            if (modifier == null) return;
            _damageModifiers.Remove(modifier);
        }

        /// <summary>给敌人加一层通用外置护盾（可被反复叠加）。</summary>
        public void AddShield(float amount)
        {
            if (amount <= 0f) return;
            Shield = Mathf.Max(0f, Shield + amount);
        }

        /// <summary>扣血；返回实际扣掉的生命（不超过受击前的剩余生命）。已死亡或 amount &lt;= 0 时返回 0 且不触发任何事件。</summary>
        public float TakeDamage(float amount, Vector3 hitPoint)
        {
            return TakeDamage(amount, hitPoint, DamageSourceTag.Unknown, false);
        }

        /// <summary>带来源标签与暴击标记的受击入口：供解锁统计、击杀归因与暴击判定使用。</summary>
        public float TakeDamage(float amount, Vector3 hitPoint, DamageSourceTag source, bool crit = false)
        {
            if (IsDead || amount <= 0f) return 0f;

            LastDamageSource = source;
            LastHitCrit = crit;

            amount = ApplyDamageModifiers(amount, hitPoint);
            if (amount <= 0f) return 0f;

            if (Shield > 0f)
            {
                float absorbed = Mathf.Min(Shield, amount);
                Shield -= absorbed;
                amount -= absorbed;
                if (amount <= 0f) return 0f;
            }

            float before = Health;
            Health -= amount;
            float dealt = Mathf.Min(amount, before);
            AnyDamaged?.Invoke(this, dealt);
            Damaged?.Invoke(this, amount);

            SfxPlayer.PlayHit();
            if (visual != null) visual.PlayFlash();
            if (Health <= 0f)
            {
                Health = 0f;
                Die();
            }
            else if (visual != null)
            {
                visual.PlayHit();
            }
            return dealt;
        }

        /// <summary>按注册顺序结算伤害修正（装甲、屏障、超导易伤、盾卫等统一挂这里）。</summary>
        private float ApplyDamageModifiers(float amount, Vector3 hitPoint)
        {
            for (int i = 0; i < _damageModifiers.Count; i++)
            {
                amount = _damageModifiers[i](amount, hitPoint);
                if (amount <= 0f) return 0f;
            }
            return amount;
        }

        /// <summary>
        /// 静默持续伤害入口（灼烧等 DoT）：不播受击音效、不闪白，仍经过统一伤害修正链并触发 Damaged/统一 Die；
        /// 返回实际扣掉的生命，已死亡、被护盾/减伤完全吸收或 amount &lt;= 0 返回 0。
        /// </summary>
        public float ApplyDotDamage(float amount, DamageSourceTag source = DamageSourceTag.Dot)
        {
            if (IsDead || amount <= 0f) return 0f;

            LastDamageSource = source;
            LastHitCrit = false;

            amount = ApplyDamageModifiers(amount, transform.position);
            if (amount <= 0f) return 0f;

            if (Shield > 0f)
            {
                float absorbed = Mathf.Min(Shield, amount);
                Shield -= absorbed;
                amount -= absorbed;
                if (amount <= 0f) return 0f;
            }

            float before = Health;
            Health -= amount;
            float dealt = Mathf.Min(amount, before);
            AnyDamaged?.Invoke(this, dealt);
            Damaged?.Invoke(this, dealt);
            if (Health <= 0f)
            {
                Health = 0f;
                Die();
            }
            return dealt;
        }

        /// <summary>直接击杀（自爆等）：走和被打死一样的死亡流程。</summary>
        public void Kill()
        {
            if (IsDead) return;
            Health = 0f;
            Die();
        }

        private void Die()
        {
            SfxPlayer.PlayKill();
            if (_collider != null) _collider.enabled = false;
            if (visual != null) visual.PlayDeath();
            Died?.Invoke(this);
            AnyDied?.Invoke(this);
            Destroy(gameObject, 3f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            AnyDied = null;
            AnyDamaged = null;
        }
    }
}
