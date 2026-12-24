using RogueTPS.Enemies;
using RogueTPS.Player;
using UnityEngine;

namespace RogueTPS.Upgrades
{
    /// <summary>
    /// 条件型 / 事件型增益的运行时：条件判定和计数器写在代码里，阈值和时长是字段。
    /// 由 GameDirector 在生成玩家时挂到玩家物体上（不依赖预制体）。
    /// 条件倍率只在这里算，PlayerWeapon 读有效值时拉取（依赖反转），不再往武器上写字段。
    /// </summary>
    public sealed class ConditionalBuffs : MonoBehaviour
    {
        /// <summary>低血量阈值：生命比例低于或等于它算"低血量"。</summary>
        public const float DefaultLowHealthThreshold = 0.35f;
        /// <summary>击杀后射速加成的持续秒数。</summary>
        public const float DefaultKillFrenzyDuration = 3f;
        /// <summary>猎杀本能：击杀后暴击率加成的持续秒数。</summary>
        public const float HuntDuration = 3f;
        /// <summary>猎杀本能：暴击率最多叠几层。</summary>
        public const int HuntMaxStacks = 3;
        /// <summary>压制：同一目标最多叠几层。</summary>
        public const int SuppressionMaxStacks = 5;
        /// <summary>冲击波半径（米）。</summary>
        public const float ShockwaveRadius = 4f;
        /// <summary>存档数组长度（ExportState / ImportState 的字段顺序）。</summary>
        public const int StateLength = 6;

        [SerializeField] private float lowHealthThreshold = DefaultLowHealthThreshold;
        [SerializeField] private float killFrenzyDuration = DefaultKillFrenzyDuration;

        private PlayerWeapon _weapon;
        private PlayerHealth _health;
        private float _frenzyTimer;

        private int _huntStacks;
        private float _huntTimer;

        private EnemyHealth _suppressionTarget;
        private int _suppressionStacks;

        /// <summary>已叠加的"低血量增伤"比例（0.4 = +40%）；同一条选多次会累加。</summary>
        public float LowHealthDamageBonus { get; private set; }

        /// <summary>已叠加的"击杀后射速"比例（0.35 = +35%）；同一条选多次会累加。</summary>
        public float KillFrenzyBonus { get; private set; }

        /// <summary>猎杀本能每层的暴击率加成（0.15 = +15%）。</summary>
        public float HuntBonus { get; private set; }

        /// <summary>已叠加的"击杀冲击波"比例（0.3 = 武器伤害 30%）。</summary>
        public float ShockwaveBonus { get; private set; }

        /// <summary>已叠加的"吸血"比例（0.06 = 造成伤害的 6%）。</summary>
        public float LifeStealRatio { get; private set; }

        /// <summary>已叠加的"压制"每层增伤比例（0.08 = +8%）。</summary>
        public float SuppressionBonus { get; private set; }

        /// <summary>猎杀本能当前层数（0～3）。</summary>
        public int HuntStacks => _huntStacks;

        /// <summary>猎杀本能剩余秒数。</summary>
        public float HuntTimer => Mathf.Max(0f, _huntTimer);

        /// <summary>猎杀本能当前提供的暴击率加成（层数 × 每层加成）。</summary>
        public float HuntCritBonus => _huntStacks * HuntBonus;

        /// <summary>压制当前层数（0～5）。</summary>
        public int SuppressionStacks => _suppressionStacks;

        public float LowHealthThreshold => lowHealthThreshold;
        public float KillFrenzyDuration => killFrenzyDuration;

        /// <summary>当前这一帧低血量条件是否成立（没选过这条增益时恒为 false）。</summary>
        public bool IsLowHealthActive { get; private set; }

        /// <summary>击杀后的射速加成是否还在生效。</summary>
        public bool IsKillFrenzyActive => _frenzyTimer > 0f && KillFrenzyBonus > 0f;

        /// <summary>击杀加成还剩几秒。</summary>
        public float KillFrenzyTimeLeft => Mathf.Max(0f, _frenzyTimer);

        /// <summary>低血量增伤的条件倍率（1 = 无加成）；PlayerWeapon 读有效伤害时乘它。</summary>
        public float DamageMultiplier => IsLowHealthActive ? 1f + LowHealthDamageBonus : 1f;

        /// <summary>击杀狂热的条件倍率（1 = 无加成）；PlayerWeapon 读有效射速时乘它。</summary>
        public float FireRateMultiplier => IsKillFrenzyActive ? 1f + KillFrenzyBonus : 1f;

        /// <summary>绑定玩家武器和生命；重复绑定会先退掉旧的击杀事件。</summary>
        public void Bind(PlayerWeapon weapon, PlayerHealth health)
        {
            if (_weapon != null)
            {
                _weapon.EnemyKilled -= OnEnemyKilled;
                _weapon.WeaponSwapped -= OnWeaponSwapped;
            }
            _weapon = weapon;
            _health = health;
            if (_weapon != null)
            {
                _weapon.EnemyKilled += OnEnemyKilled;
                _weapon.WeaponSwapped += OnWeaponSwapped;
            }
            Apply();
        }

        private void OnDestroy()
        {
            if (_weapon != null)
            {
                _weapon.EnemyKilled -= OnEnemyKilled;
                _weapon.WeaponSwapped -= OnWeaponSwapped;
            }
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

        public void AddHuntInstinct(float bonus)
        {
            HuntBonus += Mathf.Max(0f, bonus);
            Apply();
        }

        public void AddShockwave(float bonus)
        {
            ShockwaveBonus += Mathf.Max(0f, bonus);
        }

        public void AddLifeSteal(float ratio)
        {
            LifeStealRatio += Mathf.Max(0f, ratio);
        }

        public void AddSuppression(float bonus)
        {
            SuppressionBonus += Mathf.Max(0f, bonus);
        }

        /// <summary>
        /// 压制的单目标伤害倍率（PlayerWeapon.PerTargetDamageMultiplier 的钩子）：连续命中同一敌人时
        /// 逐次 +SuppressionBonus，最多 5 层；换目标重置。目标非敌人时按 1 处理。
        /// </summary>
        public float GetSuppressionMultiplier(EnemyHealth target)
        {
            if (SuppressionBonus <= 0f || target == null) return 1f;

            if (!ReferenceEquals(target, _suppressionTarget))
            {
                _suppressionTarget = target;
                _suppressionStacks = 0;
            }

            // 第一次命中按 0 层结算，之后每次命中多 1 层，封顶 5 层；本方法在开火结算前调用一次/目标/开火。
            float multiplier = 1f + SuppressionBonus * _suppressionStacks;
            if (_suppressionStacks < SuppressionMaxStacks) _suppressionStacks++;
            return multiplier;
        }

        /// <summary>换图恢复用：直接设定两个旧版加成值（从卡叠出来的派生值）。</summary>
        public void SetBonuses(float lowHealthDamage, float killFrenzy)
        {
            LowHealthDamageBonus = Mathf.Max(0f, lowHealthDamage);
            KillFrenzyBonus = Mathf.Max(0f, killFrenzy);
            Apply();
        }

        /// <summary>
        /// 导出可跨图保存的加成（RunState.ConditionalState）。
        /// 顺序：LowHealthDamageBonus, KillFrenzyBonus, HuntBonus, ShockwaveBonus, LifeStealRatio, SuppressionBonus。
        /// 瞬态（猎杀层数/计时、狂热计时、压制计数）不保存，换图清零。
        /// </summary>
        public void ExportState(out float[] state)
        {
            state = new float[StateLength];
            state[0] = LowHealthDamageBonus;
            state[1] = KillFrenzyBonus;
            state[2] = HuntBonus;
            state[3] = ShockwaveBonus;
            state[4] = LifeStealRatio;
            state[5] = SuppressionBonus;
        }

        /// <summary>导入 ExportState 导出的加成并清零瞬态状态。</summary>
        public void ImportState(float[] state)
        {
            if (state == null || state.Length < StateLength)
            {
                SetBonuses(state != null && state.Length > 0 ? state[0] : 0f, state != null && state.Length > 1 ? state[1] : 0f);
                ResetTransient();
                return;
            }

            LowHealthDamageBonus = Mathf.Max(0f, state[0]);
            KillFrenzyBonus = Mathf.Max(0f, state[1]);
            HuntBonus = Mathf.Max(0f, state[2]);
            ShockwaveBonus = Mathf.Max(0f, state[3]);
            LifeStealRatio = Mathf.Max(0f, state[4]);
            SuppressionBonus = Mathf.Max(0f, state[5]);
            ResetTransient();
        }

        /// <summary>清掉瞬态状态：击杀狂热计时、猎杀层数与计时、压制计数（换图 / 换枪时用）。</summary>
        public void ResetTransient()
        {
            _frenzyTimer = 0f;
            _huntStacks = 0;
            _huntTimer = 0f;
            _suppressionStacks = 0;
            _suppressionTarget = null;
            Apply();
        }

        /// <summary>玩家武器击杀敌人时由 PlayerWeapon 触发：刷新狂热计时、猎杀叠层。</summary>
        private void OnEnemyKilled()
        {
            bool changed = false;
            if (KillFrenzyBonus > 0f)
            {
                _frenzyTimer = killFrenzyDuration;
                changed = true;
            }
            if (HuntBonus > 0f)
            {
                _huntStacks = Mathf.Min(HuntMaxStacks, _huntStacks + 1);
                _huntTimer = HuntDuration;
                changed = true;
            }
            if (changed) Apply();
        }

        /// <summary>换枪：瞬态状态清零（S2：击杀狂热计时 / 猎杀 / 压制）。</summary>
        private void OnWeaponSwapped()
        {
            ResetTransient();
        }

        private void Update()
        {
            if (_frenzyTimer > 0f) _frenzyTimer -= Time.deltaTime;
            if (_huntTimer > 0f)
            {
                _huntTimer -= Time.deltaTime;
                if (_huntTimer <= 0f)
                {
                    _huntTimer = 0f;
                    _huntStacks = 0;
                }
            }
            Apply();
        }

        /// <summary>只更新条件是否成立；倍率由 DamageMultiplier / FireRateMultiplier 在读取时算，不写武器。</summary>
        private void Apply()
        {
            IsLowHealthActive = LowHealthDamageBonus > 0f
                && _health != null
                && !_health.IsDead
                && _health.MaxHealth > 0f
                && _health.Health / _health.MaxHealth <= lowHealthThreshold;
        }
    }
}
