using System;
using RogueTPS.Audio;
using RogueTPS.Characters;
using UnityEngine;

namespace RogueTPS.Enemies
{
    public sealed class EnemyHealth : MonoBehaviour
    {
        [SerializeField] private float maxHealth = 40f;
        [SerializeField] private CharacterVisual visual;

        private Collider _collider;

        public float Health { get; private set; }
        public float MaxHealth => maxHealth;
        public bool IsDead => Health <= 0f;

        public event Action<EnemyHealth> Died;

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

        public void TakeDamage(float amount, Vector3 hitPoint)
        {
            if (IsDead || amount <= 0f) return;
            Health -= amount;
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
