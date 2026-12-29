using RogueTPS.Enemies;
using UnityEngine;

namespace RogueTPS.Combat
{
    /// <summary>
    /// 龙息弹轻量灼烧：不依赖 ElementalStatus 的私有实现，持续 duration 秒、每秒造成固定比例伤害。
    /// 每次施加刷新持续时间并取更高的每秒伤害；走 EnemyHealth.ApplyDotDamage，不触发 ShotHit / 元素附加。
    /// </summary>
    public sealed class OverclockBurn : MonoBehaviour
    {
        public const float DefaultDuration = 3f;
        public const float TickInterval = 0.25f;

        private EnemyHealth _health;
        private float _damagePerSecond;
        private float _duration = DefaultDuration;
        private float _age;
        private int _ticksDone;
        private float _appliedDamage;
        private bool _initialized;

        /// <summary>当前每秒灼烧伤害（测试观察用）。</summary>
        public float DamagePerSecond => _damagePerSecond;

        /// <summary>剩余灼烧秒数。</summary>
        public float TimeLeft => Mathf.Max(0f, _duration - _age);

        /// <summary>为敌人施加或刷新龙息灼烧；返回身上的灼烧组件。</summary>
        public static OverclockBurn Apply(EnemyHealth target, float damagePerSecond, float duration = DefaultDuration)
        {
            if (target == null || target.IsDead || damagePerSecond <= 0f || duration <= 0f) return null;

            OverclockBurn burn = target.GetComponent<OverclockBurn>();
            if (burn == null) burn = target.gameObject.AddComponent<OverclockBurn>();
            burn._health = target;
            burn._damagePerSecond = burn._initialized
                ? Mathf.Max(burn._damagePerSecond, damagePerSecond)
                : damagePerSecond;
            burn._duration = duration;
            burn._age = 0f;
            burn._ticksDone = 0;
            burn._appliedDamage = 0f;
            burn._initialized = true;
            return burn;
        }

        private void Update()
        {
            if (!_initialized) return;
            if (_health == null || _health.IsDead)
            {
                Destroy(this);
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;

            _age += dt;
            int totalTicks = Mathf.Max(1, Mathf.RoundToInt(_duration / TickInterval));
            int targetTicks = Mathf.Min(totalTicks, Mathf.FloorToInt(_age / TickInterval + 0.0001f));
            float totalDamage = _damagePerSecond * _duration;

            while (_ticksDone < targetTicks)
            {
                _ticksDone++;
                float tickDamage = Mathf.Min(_damagePerSecond * TickInterval, totalDamage - _appliedDamage);
                if (tickDamage > 0f && _health != null && !_health.IsDead)
                {
                    _appliedDamage += tickDamage;
                    _health.ApplyDotDamage(tickDamage, DamageSourceTag.Skill);
                }
                if (_health == null || _health.IsDead) break;
            }

            if (_age >= _duration)
            {
                float remaining = totalDamage - _appliedDamage;
                if (remaining > 0f && _health != null && !_health.IsDead)
                {
                    _health.ApplyDotDamage(remaining, DamageSourceTag.Skill);
                }
                Destroy(this);
            }
        }
    }
}
