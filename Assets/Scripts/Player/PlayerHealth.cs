using System;
using RogueTPS.Audio;
using RogueTPS.Characters;
using UnityEngine;

namespace RogueTPS.Player
{
    public sealed class PlayerHealth : MonoBehaviour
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

        public void TakeDamage(float amount)
        {
            if (IsDead || amount <= 0f) return;
            Health = Mathf.Max(0f, Health - amount);
            SfxPlayer.PlayHurt();
            if (_visual != null) _visual.PlayFlash();
            Damaged?.Invoke(amount);
            Changed?.Invoke(Health, maxHealth);
            if (Health <= 0f) Died?.Invoke();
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
    }
}
