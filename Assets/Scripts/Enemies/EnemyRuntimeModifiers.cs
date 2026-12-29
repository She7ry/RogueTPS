using RogueTPS.Characters;
using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// 残血狂暴（F2 规则包「残血狂暴」）：非 Boss 敌人生命首次低于阈值比例时，
    /// 移速、伤害提升并体型涨红。只触发一次。
    /// </summary>
    public sealed class EnemyBerserkModifier : MonoBehaviour
    {
        /// <summary>狂暴触发时统一染的暗红色。</summary>
        private static readonly Color BerserkTint = new Color(1f, 0.35f, 0.28f, 1f);

        private EnemyHealth _health;
        private EnemyController _controller;
        private EnemyTag _tag;
        private bool _triggered;
        private float _threshold = 0.35f;
        private float _speedBonus = 0.4f;
        private float _damageBonus = 0.25f;
        private float _baseAttackDamage;

        public bool IsBerserk => _triggered;

        public void Configure(float threshold, float speedBonus, float damageBonus)
        {
            _threshold = Mathf.Clamp01(threshold);
            _speedBonus = Mathf.Max(0f, speedBonus);
            _damageBonus = Mathf.Max(0f, damageBonus);
            EnsureRefs();
            _baseAttackDamage = _controller != null ? _controller.AttackDamage : 0f;
            if (_health != null) _health.Damaged += OnDamaged;
        }

        private void Awake()
        {
            EnsureRefs();
        }

        private void EnsureRefs()
        {
            if (_health == null) _health = GetComponent<EnemyHealth>();
            if (_controller == null) _controller = GetComponent<EnemyController>();
            if (_tag == null) _tag = GetComponent<EnemyTag>();
        }

        private void OnDestroy()
        {
            if (_health != null) _health.Damaged -= OnDamaged;
        }

        private void OnDamaged(EnemyHealth enemy, float amount)
        {
            if (_triggered || _health == null || _health.IsDead) return;
            if (_tag != null && _tag.IsBoss) return;
            if (_health.MaxHealth <= 0f) return;
            if (_health.Health / _health.MaxHealth > _threshold) return;
            Trigger();
        }

        /// <summary>测试/外部可直接触发。</summary>
        public void Trigger()
        {
            if (_triggered) return;
            _triggered = true;
            EnsureRefs();
            if (_controller != null)
            {
                _controller.SetSpeedMultiplier(this, 1f + _speedBonus);
                _controller.AttackDamage = _baseAttackDamage > 0f
                    ? _baseAttackDamage * (1f + _damageBonus)
                    : _controller.AttackDamage * (1f + _damageBonus);
            }
            EnemyBrainBase brain = GetComponent<EnemyBrainBase>();
            if (brain != null) brain.ScaleDamage(1f + _damageBonus);
            transform.localScale *= 1.12f;
            CharacterVisual visual = GetComponent<CharacterVisual>();
            if (visual != null) visual.SetTint(BerserkTint);
        }
    }

    /// <summary>
    /// 狂暴时刻（F2 契约）：Boss 战持续超过指定秒数后，攻速与移速每秒递增，直到上限。
    /// </summary>
    public sealed class EnemyRageGrowth : MonoBehaviour
    {
        private EnemyController _controller;
        private EnemyHealth _health;
        private EnemyTag _tag;
        private float _delay = 40f;
        private float _growthPerSecond = 0.03f;
        private float _maxBonus = 0.6f;
        private float _elapsed;
        private float _bonus;

        public float CurrentBonus => _bonus;

        public void Configure(float delaySeconds, float growthPerSecond, float maxBonus)
        {
            _delay = Mathf.Max(0f, delaySeconds);
            _growthPerSecond = Mathf.Max(0f, growthPerSecond);
            _maxBonus = Mathf.Max(0f, maxBonus);
            _controller = GetComponent<EnemyController>();
            _health = GetComponent<EnemyHealth>();
            _tag = GetComponent<EnemyTag>();
        }

        private void Update()
        {
            if (_controller == null) _controller = GetComponent<EnemyController>();
            if (_tag == null) _tag = GetComponent<EnemyTag>();
            if (_tag == null || !_tag.IsBoss) return;
            if (_health != null && _health.IsDead) return;
            if (_growthPerSecond <= 0f || _bonus >= _maxBonus) return;

            // 选卡 timeScale = 0 时自动暂停计时。
            _elapsed += Time.deltaTime;
            if (_elapsed < _delay) return;

            _bonus = Mathf.Min(_maxBonus, _bonus + _growthPerSecond * Time.deltaTime);
            float multiplier = 1f + _bonus;
            _controller.SetSpeedMultiplier(this, multiplier);
            _controller.SetAttackRateMultiplier(this, multiplier);
        }
    }

    /// <summary>
    /// 自爆狂热（F5 无尽词条）：小怪死亡时按概率原地小爆炸，对玩家和其他敌人造成少量范围伤害。
    /// 带重入深度保护，避免爆炸连锁无限递归。
    /// </summary>
    public sealed class EnemyVolatileOnDeath : MonoBehaviour
    {
        private static int _depth;
        private EnemyHealth _health;
        private bool _configured;

        public void Configure()
        {
            _configured = true;
            _health = GetComponent<EnemyHealth>();
            if (_health != null) _health.Died += OnDied;
        }

        private void OnDestroy()
        {
            if (_health != null) _health.Died -= OnDied;
        }

        private void OnDied(EnemyHealth enemy)
        {
            if (!_configured || _depth >= 1) return;
            if (Random.value > RogueTPS.Waves.EndlessRules.VolatileChance) return;
            Vector3 center = transform.position + Vector3.up * 0.4f;
            _depth++;
            try
            {
                var found = new System.Collections.Generic.HashSet<RogueTPS.Combat.IDamageable>();
                RogueTPS.Combat.AreaDamage.Collect(center, RogueTPS.Waves.EndlessRules.VolatileRadius,
                    ~0, found, horizontalOnly: true);
                foreach (RogueTPS.Combat.IDamageable target in found)
                {
                    if (target == null || target.IsDead || ReferenceEquals(target, enemy)) continue;
                    if (target is EnemyHealth other)
                    {
                        other.TakeDamage(RogueTPS.Waves.EndlessRules.VolatileEnemyDamage, other.transform.position,
                            RogueTPS.Combat.DamageSourceTag.Environment);
                    }
                    else if (target is RogueTPS.Player.PlayerHealth player)
                    {
                        player.TakeDamage(RogueTPS.Waves.EndlessRules.VolatilePlayerDamage * Mathf.Max(0f, player.ExplosionDamageTakenMultiplier), center);
                    }
                }
                RogueTPS.Fx.ImpactFlash.Spawn(center, RogueTPS.Waves.EndlessRules.VolatileRadius * 0.5f);
            }
            finally
            {
                _depth--;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _depth = 0;
        }
    }
}
