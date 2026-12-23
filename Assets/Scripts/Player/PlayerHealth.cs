using System;
using RogueTPS.Audio;
using RogueTPS.Characters;
using RogueTPS.Combat;
using UnityEngine;

namespace RogueTPS.Player
{
    public sealed class PlayerHealth : MonoBehaviour, IDamageable
    {
        [SerializeField] private float maxHealth = 100f;

        private CharacterVisual _visual;

        public float Health { get; private set; }
        public float MaxHealth => maxHealth;
        public bool IsDead => Health <= 0f;

        /// <summary>参数：当前生命、最大生命。</summary>
        public event Action<float, float> Changed;

        /// <summary>参数：本次受到的伤害。只在真的扣血时触发，回血不触发。</summary>
        public event Action<float> Damaged;

        public event Action Died;

        private void Awake()
        {
            Health = maxHealth;
            _visual = GetComponent<CharacterVisual>();
        }

        /// <summary>扣血；返回实际扣掉的生命。已死亡或 amount &lt;= 0 时返回 0 且不触发任何事件。</summary>
        public float TakeDamage(float amount, Vector3 hitPoint)
        {
            if (IsDead || amount <= 0f) return 0f;

            float before = Health;
            Health = Mathf.Max(0f, Health - amount);
            SfxPlayer.PlayHurt();
            if (_visual != null) _visual.PlayFlash();
            Damaged?.Invoke(amount);
            Changed?.Invoke(Health, maxHealth);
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

        /// <summary>换图恢复用：直接设定生命上限和当前生命，不触发死亡事件。</summary>
        public void Restore(float max, float current)
        {
            maxHealth = Mathf.Max(1f, max);
            Health = Mathf.Clamp(current, 0f, maxHealth);
            Changed?.Invoke(Health, maxHealth);
        }
    }
}
