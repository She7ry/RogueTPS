using RogueTPS.Player;
using UnityEngine;

namespace RogueTPS.Upgrades
{
    /// <summary>
    /// 条件型增益的运行时：条件判定写在代码里，阈值和时长是字段。
    /// 由 GameDirector 在生成玩家时挂到玩家物体上（不依赖预制体），
    /// 加成写进 PlayerWeapon 的倍率里，不改 PlayerWeapon.Damage / FireRate 这两个基础数值。
    /// </summary>
    public sealed class ConditionalBuffs : MonoBehaviour
    {
        /// <summary>低血量阈值：生命比例低于或等于它算"低血量"。</summary>
        public const float DefaultLowHealthThreshold = 0.35f;
        /// <summary>击杀后射速加成的持续秒数。</summary>
        public const float DefaultKillFrenzyDuration = 3f;

        [SerializeField] private float lowHealthThreshold = DefaultLowHealthThreshold;
        [SerializeField] private float killFrenzyDuration = DefaultKillFrenzyDuration;

        private PlayerWeapon _weapon;
        private PlayerHealth _health;
        private float _frenzyTimer;

        /// <summary>已叠加的"低血量增伤"比例（0.4 = +40%）；同一条选多次会累加。</summary>
        public float LowHealthDamageBonus { get; private set; }

        /// <summary>已叠加的"击杀后射速"比例（0.35 = +35%）；同一条选多次会累加。</summary>
        public float KillFrenzyBonus { get; private set; }

        public float LowHealthThreshold => lowHealthThreshold;
        public float KillFrenzyDuration => killFrenzyDuration;

        /// <summary>当前这一帧低血量条件是否成立（没选过这条增益时恒为 false）。</summary>
        public bool IsLowHealthActive { get; private set; }

        /// <summary>击杀后的射速加成是否还在生效。</summary>
        public bool IsKillFrenzyActive => _frenzyTimer > 0f && KillFrenzyBonus > 0f;

        /// <summary>击杀加成还剩几秒。</summary>
        public float KillFrenzyTimeLeft => Mathf.Max(0f, _frenzyTimer);

        /// <summary>绑定玩家武器和生命；重复绑定会先退掉旧的击杀事件。</summary>
        public void Bind(PlayerWeapon weapon, PlayerHealth health)
        {
            if (_weapon != null) _weapon.EnemyKilled -= OnEnemyKilled;
            _weapon = weapon;
            _health = health;
            if (_weapon != null) _weapon.EnemyKilled += OnEnemyKilled;
            Apply();
        }

        private void OnDestroy()
        {
            if (_weapon != null) _weapon.EnemyKilled -= OnEnemyKilled;
        }

        public void AddLowHealthDamage(float bonus)
        {
            LowHealthDamageBonus += Mathf.Max(0f, bonus);
            Apply();
        }

        public void AddKillFrenzy(float bonus)
        {
            KillFrenzyBonus += Mathf.Max(0f, bonus);
            Apply();
        }

        /// <summary>玩家武器击杀敌人时由 PlayerWeapon 触发；每次击杀都把计时拉满。</summary>
        private void OnEnemyKilled()
        {
            if (KillFrenzyBonus <= 0f) return;
            _frenzyTimer = killFrenzyDuration;
            Apply();
        }

        private void Update()
        {
            if (_frenzyTimer > 0f) _frenzyTimer -= Time.deltaTime;
            Apply();
        }

        private void Apply()
        {
            if (_weapon == null) return;

            bool lowHealth = LowHealthDamageBonus > 0f
                && _health != null
                && !_health.IsDead
                && _health.MaxHealth > 0f
                && _health.Health / _health.MaxHealth <= lowHealthThreshold;
            IsLowHealthActive = lowHealth;

            _weapon.DamageBonusMultiplier = lowHealth ? 1f + LowHealthDamageBonus : 1f;
            _weapon.FireRateBonusMultiplier = IsKillFrenzyActive ? 1f + KillFrenzyBonus : 1f;
        }
    }
}
