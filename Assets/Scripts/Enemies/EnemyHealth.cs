using System;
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

        public float Health { get; private set; }
        public float MaxHealth => maxHealth;
        public bool IsDead => Health <= 0f;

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

        /// <summary>扣血；返回实际扣掉的生命（不超过受击前的剩余生命）。已死亡或 amount &lt;= 0 时返回 0 且不触发任何事件。</summary>
        public float TakeDamage(float amount, Vector3 hitPoint)
        {
            if (IsDead || amount <= 0f) return 0f;

            float before = Health;
            Health -= amount;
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
            return Mathf.Min(amount, before);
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
            Destroy(gameObject, 3f);
        }
    }
}
