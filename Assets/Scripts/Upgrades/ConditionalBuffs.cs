using System.Collections.Generic;
using RogueTPS.Combat;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using RogueTPS.Game;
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

        // —— 冲刺 5A 专有 / 冲刺卡常量（与规划数值锚点一致）——
        /// <summary>步枪聚焦：同一目标最多叠几层。</summary>
        public const int FocusMaxStacks = 5;
        /// <summary>步枪聚焦：多久没命中同一敌人就清零（秒）。</summary>
        public const float FocusResetSeconds = 1.5f;
        /// <summary>快速拔枪：击杀后的必暴窗口（秒）。</summary>
        public const float RapidDrawWindow = 2f;
        /// <summary>爆燃冲击：被爆炸命中后的减速比例与时长。</summary>
        public const float BlastSlowPercent = 0.2f;
        public const float BlastSlowDuration = 3f;
        /// <summary>残影冲击：冲击波半径与击退距离（米）。</summary>
        public const float DashShockwaveRadius = 4f;
        public const float DashShockwaveKnockback = 4f;
        /// <summary>火油轨迹：每隔多少米留一团火、火团持续秒数。</summary>
        public const float DashFireTrailSpacing = 1f;
        public const float DashFireTrailDuration = 3f;
        /// <summary>灵动扳机：冲刺后的增益窗口、强化发数、暴击率加成。</summary>
        public const float DashTriggerWindow = 2f;
        public const int DashTriggerShots = 3;
        public const float DashTriggerCritPerShot = 0.4f;
        /// <summary>以战续行：冲刺结束后可触发回复充能的窗口（秒）。</summary>
        public const float DashRenewalWindow = 1f;

        // —— 冲刺 5B：B1 专有补遗 / B3 进化 / B4 核心异能常量 ——
        public const int MetalStormMaxStacks = 12;
        public const float MetalStormFireRatePerStack = 0.04f;
        public const int PistolTempoMaxStacks = 4;
        public const float PistolTempoWindow = 1.5f;
        public const float CloseDeterrentRange = 10f;
        public const float CloseDeterrentSlowPercent = 0.25f;
        public const float CloseDeterrentDuration = 1.5f;
        public const float SteadyAimStillTime = 0.6f;
        public const int WeaknessBreakFragments = 3;
        public const float WeaknessBreakRadius = 3.5f;
        public const float WeaknessBreakDamageRatio = 0.6f;
        public const float BerserkerBloodHealPerSecond = 0.02f;
        public const float StormEyeDuration = 6f;
        public const float StormEyeExtraPerKill = 0.5f;
        public const float StormEyeMoveBonus = 0.15f;
        public const float GaleStepWindow = 1.5f;
        public const float GaleStepFireRateBonus = 0.25f;

        /// <summary>存档数组长度（ExportState / ImportState 的字段顺序）。</summary>
        public const int StateLength = 19;

        [SerializeField] private float lowHealthThreshold = DefaultLowHealthThreshold;
        [SerializeField] private float killFrenzyDuration = DefaultKillFrenzyDuration;

        private PlayerWeapon _weapon;
        private PlayerHealth _health;
        private PlayerController _controller;
        private float _frenzyTimer;

        private int _huntStacks;
        private float _huntTimer;

        private EnemyHealth _suppressionTarget;
        private int _suppressionStacks;

        // 步枪聚焦的瞬态：当前目标、层数、超时。
        private EnemyHealth _focusTarget;
        private int _focusStacks;
        private float _focusTimer;

        // 快速拔枪的瞬态：标记是否已挂起、剩余窗口、本枪是否喂给第一颗弹丸。
        private bool _rapidDrawArmed;
        private float _rapidDrawTimer;
        private bool _forcedCritThisShot;

        // 灵动扳机 / 以战续行的瞬态窗口。
        private float _dashTriggerTimer;
        private int _dashTriggerShots;
        private float _dashRenewalTimer;
        private bool _dashRenewalUsed;

        // 火油轨迹：冲刺中的采样状态（每跨 1 m 留一团）。
        private bool _trailActive;
        private float _nextTrailDistance;

        // 进化 / 核心异能运行时状态。
        private readonly HashSet<UpgradeEffect> _evolutions = new HashSet<UpgradeEffect>();
        private float _galeStepTimer;
        private float _stillTimer;
        private Vector3 _lastStillPosition;
        private bool _hasLastStillPosition;

        // 手枪「致命连点」的瞬态。
        private EnemyHealth _tempoTarget;
        private int _tempoStacks;
        private float _tempoTimer;

        // 屏息定点是否生效（每帧刷新）。
        private bool _isSteadyAimActive;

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

        /// <summary>步枪聚焦每层对该敌增伤比例（0.06 = +6%/层）。</summary>
        public float FocusBonus { get; private set; }

        /// <summary>快速拔枪标记值（&gt; 0 表示已获得该卡）。</summary>
        public float RapidDrawBonus { get; private set; }

        /// <summary>子母弹头标记值（&gt; 0 表示已获得该卡）。</summary>
        public float ClusterBombBonus { get; private set; }

        /// <summary>爆燃冲击标记值（&gt; 0 表示已获得该卡）。</summary>
        public float BlastSlowBonus { get; private set; }

        /// <summary>残影冲击已叠加的武器伤害比例（1.5 = 150%/层）。</summary>
        public float DashShockwaveRatio { get; private set; }

        /// <summary>火油轨迹每秒伤害比例（0.5 = 50% 武器伤害/秒）。</summary>
        public float DashFireTrailRatio { get; private set; }

        /// <summary>灵动扳机已叠加的射速加成（0.3 = +30%/层）。</summary>
        public float DashTriggerBonus { get; private set; }

        /// <summary>以战续行标记值（&gt; 0 表示已获得该卡）。</summary>
        public float DashRenewalBonus { get; private set; }

        /// <summary>轻盈二段跳已叠加的额外跳跃次数。</summary>
        public float DoubleJumpBonus { get; private set; }

        /// <summary>手枪「致命连点」每层射速加成。</summary>
        public float PistolTempoBonus { get; private set; }

        /// <summary>霰弹「近身威慑」减速标记值。</summary>
        public float CloseDeterrentBonus { get; private set; }

        /// <summary>近战「收刀回气」每次挥击击杀回复量。</summary>
        public float MeleeRecoverHeal { get; private set; }

        /// <summary>狙击「屏息定点」静止增伤比例。</summary>
        public float SteadyAimBonus { get; private set; }

        /// <summary>手枪「致命连点」当前层数（0～4）。</summary>
        public int PistolTempoStacks => _tempoStacks;

        /// <summary>狙击「屏息定点」当前是否生效（静止 0.6 秒、持有狙击）。</summary>
        public bool IsSteadyAimActive => _isSteadyAimActive;

        /// <summary>屏息定点生效时的伤害倍率（否则 1）。</summary>
        public float SteadyAimDamageMultiplier => _isSteadyAimActive ? 1f + SteadyAimBonus : 1f;

        /// <summary>屏息定点生效时是否强制零散布。</summary>
        public bool SteadyAimZeroSpread => _isSteadyAimActive;

        /// <summary>是否已启用某个双卡进化。</summary>
        public bool HasEvolution(UpgradeEffect effect)
        {
            return _evolutions.Contains(effect);
        }

        /// <summary>启用一个双卡进化（ApplyUpgrade 或跨图恢复时调用）。</summary>
        public void EnableEvolution(UpgradeEffect effect)
        {
            if (IsEvolutionEffect(effect)) _evolutions.Add(effect);
        }

        /// <summary>清空已启用进化（跨图恢复重建前调用）。</summary>
        public void ResetEvolutions()
        {
            _evolutions.Clear();
        }

        private static bool IsEvolutionEffect(UpgradeEffect effect)
        {
            return effect == UpgradeEffect.EvolutionStarRain
                || effect == UpgradeEffect.EvolutionWeaknessBreak
                || effect == UpgradeEffect.EvolutionBloodWave
                || effect == UpgradeEffect.EvolutionMetalStorm
                || effect == UpgradeEffect.EvolutionReflectionField
                || effect == UpgradeEffect.EvolutionBerserkerBlood
                || effect == UpgradeEffect.EvolutionStormEye
                || effect == UpgradeEffect.EvolutionShieldBurst;
        }

        private static bool HasCoreRelic(string id)
        {
            GameDirector game = GameDirector.Instance;
            return game != null && game.HasCoreRelic(id);
        }

        /// <summary>猎杀本能当前层数（0～3）。</summary>
        public int HuntStacks => _huntStacks;

        /// <summary>猎杀本能剩余秒数。</summary>
        public float HuntTimer => Mathf.Max(0f, _huntTimer);

        /// <summary>猎杀本能当前提供的暴击率加成（层数 × 每层加成）。</summary>
        public float HuntCritBonus => _huntStacks * HuntBonus;

        /// <summary>压制当前层数（0～5）。</summary>
        public int SuppressionStacks => _suppressionStacks;

        /// <summary>步枪聚焦当前层数（0～5）。</summary>
        public int FocusStacks => _focusStacks;

        /// <summary>步枪聚焦剩余超时（秒）。</summary>
        public float FocusTimeLeft => Mathf.Max(0f, _focusTimer);

        /// <summary>快速拔枪是否已挂起必暴标记。</summary>
        public bool RapidDrawArmed => _rapidDrawArmed;

        /// <summary>快速拔枪标记剩余秒数。</summary>
        public float RapidDrawTimeLeft => Mathf.Max(0f, _rapidDrawTimer);

        /// <summary>灵动扳机剩余秒数。</summary>
        public float DashTriggerTimeLeft => Mathf.Max(0f, _dashTriggerTimer);

        /// <summary>灵动扳机剩余必暴发数。</summary>
        public int DashTriggerShotsLeft => _dashTriggerShots;

        /// <summary>以战续行剩余可触发秒数。</summary>
        public float DashRenewalTimeLeft => Mathf.Max(0f, _dashRenewalTimer);

        public float LowHealthThreshold =>
            lowHealthThreshold + (HasEvolution(UpgradeEffect.EvolutionBerserkerBlood) ? 0.15f : 0f);
        public float KillFrenzyDuration =>
            HasEvolution(UpgradeEffect.EvolutionStormEye) ? StormEyeDuration : killFrenzyDuration;

        /// <summary>击杀狂热期间的移动速度倍率（风暴之眼 +15%）。</summary>
        public float MoveSpeedMultiplier =>
            IsKillFrenzyActive && HasEvolution(UpgradeEffect.EvolutionStormEye) ? 1f + StormEyeMoveBonus : 1f;

        /// <summary>疾风步冲刺后的射击窗口是否生效。</summary>
        public bool GaleStepActive => _galeStepTimer > 0f && HasCoreRelic(CoreRelicCatalog.GaleStepId);

        /// <summary>疾风步冲刺后的射速倍率（1.25 或 1）。</summary>
        public float CoreRelicFireRateMultiplier => GaleStepActive ? 1f + GaleStepFireRateBonus : 1f;

        /// <summary>疾风步冲刺后射击是否无额外散布。</summary>
        public bool CoreRelicZeroSpread => GaleStepActive;

        /// <summary>当前这一帧低血量条件是否成立（没选过这条增益时恒为 false）。</summary>
        public bool IsLowHealthActive { get; private set; }

        /// <summary>击杀后的射速加成是否还在生效。</summary>
        public bool IsKillFrenzyActive => _frenzyTimer > 0f && KillFrenzyBonus > 0f;

        /// <summary>击杀加成还剩几秒。</summary>
        public float KillFrenzyTimeLeft => Mathf.Max(0f, _frenzyTimer);

        /// <summary>步枪聚焦在持有步枪且已获得该卡时生效（换枪休眠）。</summary>
        public bool IsFocusActive => FocusBonus > 0f && _weapon != null && _weapon.CurrentWeaponType == WeaponType.Rifle;

        /// <summary>快速拔枪在持有手枪且已获得该卡时生效（换枪休眠）。</summary>
        public bool IsRapidDrawActive => RapidDrawBonus > 0f && _weapon != null && _weapon.CurrentWeaponType == WeaponType.Pistol;

        /// <summary>子母弹头在持有爆炸类且已获得该卡时生效（换枪休眠）。</summary>
        public bool IsClusterBombActive => ClusterBombBonus > 0f && _weapon != null && _weapon.CurrentWeaponType == WeaponType.Explosive;

        /// <summary>爆燃冲击在持有爆炸类且已获得该卡时生效（换枪休眠）。</summary>
        public bool IsBlastSlowActive => BlastSlowBonus > 0f && _weapon != null && _weapon.CurrentWeaponType == WeaponType.Explosive;

        /// <summary>低血量增伤的条件倍率（1 = 无加成）；PlayerWeapon 读有效伤害时乘它。</summary>
        public float DamageMultiplier => IsLowHealthActive ? 1f + LowHealthDamageBonus : 1f;

        /// <summary>击杀狂热 / 金属风暴 / 致命连点的条件射速倍率（1 = 无加成）。</summary>
        public float FireRateMultiplier
        {
            get
            {
                float multiplier = IsKillFrenzyActive ? 1f + KillFrenzyBonus : 1f;
                if (HasEvolution(UpgradeEffect.EvolutionMetalStorm) && SuppressionBonus > 0f && _suppressionStacks > 0)
                {
                    multiplier *= 1f + MetalStormFireRatePerStack * _suppressionStacks;
                }
                if (PistolTempoBonus > 0f && _tempoStacks > 0 && IsPistolTempoActive)
                {
                    multiplier *= 1f + PistolTempoBonus * _tempoStacks;
                }
                return multiplier;
            }
        }

        /// <summary>致命连点当前是否在生效（持有手枪且已获得该卡）。</summary>
        public bool IsPistolTempoActive => PistolTempoBonus > 0f && _weapon != null && _weapon.CurrentWeaponType == WeaponType.Pistol;

        /// <summary>灵动扳机的射速倍率（1 = 无加成；冲刺结束后 2 秒窗口内生效）。</summary>
        public float DashFireRateMultiplier => _dashTriggerTimer > 0f && DashTriggerBonus > 0f ? 1f + DashTriggerBonus : 1f;

        /// <summary>灵动扳机当前这一发的暴击率加成（0.4 = +40%；前 3 发）。</summary>
        public float DashTriggerCritBonus => _dashTriggerTimer > 0f && _dashTriggerShots > 0 && DashTriggerBonus > 0f
            ? DashTriggerCritPerShot
            : 0f;

        /// <summary>轻盈二段跳提供的额外空中跳跃次数。</summary>
        public int ExtraJumpCount => Mathf.Max(0, Mathf.RoundToInt(DoubleJumpBonus));

        /// <summary>绑定玩家武器、生命与移动（冲刺事件做配套卡的触发点）；重复绑定会先退掉旧的事件。</summary>
        public void Bind(PlayerWeapon weapon, PlayerHealth health, PlayerController controller = null)
        {
            if (_weapon != null)
            {
                _weapon.EnemyKilled -= OnEnemyKilled;
                _weapon.WeaponSwapped -= OnWeaponSwapped;
                _weapon.ShotFired -= OnShotFired;
                _weapon.ShotHit -= OnShotHit;
            }
            if (_controller != null)
            {
                _controller.DashStarted -= OnDashStarted;
                _controller.DashEnded -= OnDashEnded;
            }
            _weapon = weapon;
            _health = health;
            _controller = controller;
            if (_weapon != null)
            {
                _weapon.EnemyKilled += OnEnemyKilled;
                _weapon.WeaponSwapped += OnWeaponSwapped;
                _weapon.ShotFired += OnShotFired;
                _weapon.ShotHit += OnShotHit;
            }
            if (_controller != null)
            {
                _controller.DashStarted += OnDashStarted;
                _controller.DashEnded += OnDashEnded;
            }
            Apply();
        }

        private void OnDestroy()
        {
            if (_weapon != null)
            {
                _weapon.EnemyKilled -= OnEnemyKilled;
                _weapon.WeaponSwapped -= OnWeaponSwapped;
                _weapon.ShotFired -= OnShotFired;
                _weapon.ShotHit -= OnShotHit;
            }
            if (_controller != null)
            {
                _controller.DashStarted -= OnDashStarted;
                _controller.DashEnded -= OnDashEnded;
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

        public void AddFocus(float perStackBonus)
        {
            FocusBonus += Mathf.Max(0f, perStackBonus);
        }

        public void AddRapidDraw(float value)
        {
            RapidDrawBonus += Mathf.Max(0f, value);
        }

        public void AddClusterBomb(float value)
        {
            ClusterBombBonus += Mathf.Max(0f, value);
        }

        public void AddBlastSlow(float value)
        {
            BlastSlowBonus += Mathf.Max(0f, value);
        }

        public void AddDashShockwave(float ratio)
        {
            DashShockwaveRatio += Mathf.Max(0f, ratio);
        }

        public void AddDashFireTrail(float ratio)
        {
            DashFireTrailRatio += Mathf.Max(0f, ratio);
        }

        public void AddDashTrigger(float fireRateBonus)
        {
            DashTriggerBonus += Mathf.Max(0f, fireRateBonus);
        }

        public void AddDashRenewal(float value)
        {
            DashRenewalBonus += Mathf.Max(0f, value);
        }

        public void AddDoubleJump(float count)
        {
            DoubleJumpBonus += Mathf.Max(0f, count);
        }

        public void AddPistolTempo(float perStackBonus)
        {
            PistolTempoBonus += Mathf.Max(0f, perStackBonus);
        }

        public void AddCloseDeterrent(float value)
        {
            CloseDeterrentBonus += Mathf.Max(0f, value);
        }

        public void AddMeleeRecover(float heal)
        {
            MeleeRecoverHeal += Mathf.Max(0f, heal);
        }

        public void AddSteadyAim(float bonus)
        {
            SteadyAimBonus += Mathf.Max(0f, bonus);
        }

        /// <summary>
        /// 压制的单目标伤害倍率（PlayerWeapon.PerTargetDamageMultiplier 聚合器的一部分）：连续命中同一敌人时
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

            // 第一次命中按 0 层结算，之后每次命中多 1 层，封顶 5 层（金属风暴 12 层）；本方法在开火结算前调用一次/目标/开火。
            int maxStacks = HasEvolution(UpgradeEffect.EvolutionMetalStorm) ? MetalStormMaxStacks : SuppressionMaxStacks;
            float multiplier = 1f + SuppressionBonus * _suppressionStacks;
            if (_suppressionStacks < maxStacks) _suppressionStacks++;
            return multiplier;
        }

        /// <summary>
        /// 步枪聚焦的单目标伤害倍率（与压制一起由 GameDirector 的 PerTargetDamageMultiplier 聚合器相乘）：
        /// 只对当前锁定的同一敌人生效，层数在 ShotHit 里叠加，第一次命中按 0 层结算。
        /// </summary>
        public float GetFocusMultiplier(EnemyHealth target)
        {
            if (!IsFocusActive || target == null) return 1f;
            if (!ReferenceEquals(target, _focusTarget) || _focusTimer <= 0f) return 1f;
            return 1f + FocusBonus * _focusStacks;
        }

        /// <summary>取走本枪的必暴标记（由 PlayerWeapon 在 ShotFired 之后调用）：读一次即清。</summary>
        public bool TakeForcedCritThisShot()
        {
            if (!_forcedCritThisShot) return false;
            _forcedCritThisShot = false;
            return true;
        }

        /// <summary>消耗灵动扳机的一发必暴额度（PlayerWeapon 每次开火调用一次）。</summary>
        public void ConsumeDashTriggerShot()
        {
            if (_dashTriggerTimer <= 0f || DashTriggerBonus <= 0f || _dashTriggerShots <= 0) return;
            _dashTriggerShots--;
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
        /// 顺序：LowHealthDamageBonus, KillFrenzyBonus, HuntBonus, ShockwaveBonus, LifeStealRatio, SuppressionBonus,
        /// FocusBonus, RapidDrawBonus, ClusterBombBonus, BlastSlowBonus, DashShockwaveRatio, DashFireTrailRatio,
        /// DashTriggerBonus, DashRenewalBonus, DoubleJumpBonus。
        /// 瞬态（层数/计时、必暴标记、冲刺窗口、火团采样）不保存，换图清零。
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
            state[6] = FocusBonus;
            state[7] = RapidDrawBonus;
            state[8] = ClusterBombBonus;
            state[9] = BlastSlowBonus;
            state[10] = DashShockwaveRatio;
            state[11] = DashFireTrailRatio;
            state[12] = DashTriggerBonus;
            state[13] = DashRenewalBonus;
            state[14] = DoubleJumpBonus;
            state[15] = PistolTempoBonus;
            state[16] = CloseDeterrentBonus;
            state[17] = MeleeRecoverHeal;
            state[18] = SteadyAimBonus;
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
            FocusBonus = Mathf.Max(0f, state[6]);
            RapidDrawBonus = Mathf.Max(0f, state[7]);
            ClusterBombBonus = Mathf.Max(0f, state[8]);
            BlastSlowBonus = Mathf.Max(0f, state[9]);
            DashShockwaveRatio = Mathf.Max(0f, state[10]);
            DashFireTrailRatio = Mathf.Max(0f, state[11]);
            DashTriggerBonus = Mathf.Max(0f, state[12]);
            DashRenewalBonus = Mathf.Max(0f, state[13]);
            DoubleJumpBonus = Mathf.Max(0f, state[14]);
            PistolTempoBonus = Mathf.Max(0f, state[15]);
            CloseDeterrentBonus = Mathf.Max(0f, state[16]);
            MeleeRecoverHeal = Mathf.Max(0f, state[17]);
            SteadyAimBonus = Mathf.Max(0f, state[18]);
            ResetTransient();
        }

        /// <summary>清掉瞬态状态：狂热 / 猎杀 / 压制 / 聚焦层数、必暴标记、冲刺窗口与火团采样（换图 / 换枪时用）。</summary>
        public void ResetTransient()
        {
            _frenzyTimer = 0f;
            _huntStacks = 0;
            _huntTimer = 0f;
            _suppressionStacks = 0;
            _suppressionTarget = null;
            _focusTarget = null;
            _focusStacks = 0;
            _focusTimer = 0f;
            _rapidDrawArmed = false;
            _rapidDrawTimer = 0f;
            _forcedCritThisShot = false;
            _dashTriggerTimer = 0f;
            _dashTriggerShots = 0;
            _dashRenewalTimer = 0f;
            _dashRenewalUsed = false;
            _trailActive = false;
            _nextTrailDistance = 0f;
            _galeStepTimer = 0f;
            _tempoTarget = null;
            _tempoStacks = 0;
            _tempoTimer = 0f;
            _stillTimer = 0f;
            _hasLastStillPosition = false;
            _isSteadyAimActive = false;
            Apply();
        }

        /// <summary>玩家武器击杀敌人时由 PlayerWeapon 触发：刷新狂热、猎杀、快速拔枪与以战续行。</summary>
        private void OnEnemyKilled()
        {
            bool changed = false;
            if (KillFrenzyBonus > 0f)
            {
                if (_frenzyTimer > 0f && HasEvolution(UpgradeEffect.EvolutionStormEye))
                {
                    _frenzyTimer = Mathf.Min(StormEyeDuration, _frenzyTimer + StormEyeExtraPerKill);
                }
                else
                {
                    _frenzyTimer = KillFrenzyDuration;
                }
                changed = true;
            }
            if (HuntBonus > 0f)
            {
                _huntStacks = Mathf.Min(HuntMaxStacks, _huntStacks + 1);
                _huntTimer = HuntDuration;
                changed = true;
            }
            if (RapidDrawBonus > 0f && IsRapidDrawActive)
            {
                _rapidDrawArmed = true;
                _rapidDrawTimer = RapidDrawWindow;
            }
            if (DashRenewalBonus > 0f && _dashRenewalTimer > 0f && !_dashRenewalUsed)
            {
                _dashRenewalUsed = true;
                if (_controller != null) _controller.RestoreDashCharge(1);
            }
            if (changed) Apply();
        }

        /// <summary>换枪：瞬态状态清零（S2：击杀狂热计时 / 猎杀 / 压制；专有卡的必暴与聚焦也在此休眠清零）。</summary>
        private void OnWeaponSwapped()
        {
            ResetTransient();
        }

        /// <summary>
        /// 每次开火扣扳机时触发一次：先把快速拔枪的挂起标记转成"这一枪第 1 颗弹丸必暴"的额度，
        /// PlayerWeapon 在 ShotFired 之后马上取走（读一次即清）。
        /// </summary>
        private void OnShotFired()
        {
            _forcedCritThisShot = false;
            if (!_rapidDrawArmed) return;
            _rapidDrawArmed = false;
            _rapidDrawTimer = 0f;
            if (IsRapidDrawActive) _forcedCritThisShot = true;
        }

        /// <summary>每次开火、每个被直接命中的目标触发一次：步枪聚焦 / 致命连点 / 近身威慑 / 弱点崩解。</summary>
        private void OnShotHit(IDamageable target, float amount, bool crit)
        {
            var enemy = target as EnemyHealth;
            if (enemy == null) return;

            if (crit && HasEvolution(UpgradeEffect.EvolutionWeaknessBreak))
            {
                TriggerWeaknessBreak(enemy);
            }
            if (enemy.IsDead) return;

            if (IsFocusActive)
            {
                if (!ReferenceEquals(enemy, _focusTarget))
                {
                    _focusTarget = enemy;
                    _focusStacks = 0;
                }
                if (_focusStacks < FocusMaxStacks) _focusStacks++;
                _focusTimer = FocusResetSeconds;
            }

            if (PistolTempoBonus > 0f && _weapon != null && _weapon.CurrentWeaponType == WeaponType.Pistol)
            {
                if (!ReferenceEquals(enemy, _tempoTarget))
                {
                    _tempoTarget = enemy;
                    _tempoStacks = 0;
                }
                if (_tempoStacks < PistolTempoMaxStacks) _tempoStacks++;
                _tempoTimer = PistolTempoWindow;
            }

            if (CloseDeterrentBonus > 0f && _weapon != null && _weapon.CurrentWeaponType == WeaponType.Shotgun)
            {
                Vector3 to = enemy.transform.position - _weapon.transform.position;
                to.y = 0f;
                if (to.magnitude <= CloseDeterrentRange)
                {
                    EnemyController motor = enemy.GetComponent<EnemyController>();
                    if (motor != null) motor.ApplySlow(CloseDeterrentSlowPercent, CloseDeterrentDuration);
                }
            }
        }

        /// <summary>弱点崩解：暴击时在目标位置炸开 3 枚破片，每枚对 3.5m 内其他敌人造成 60% 单发伤害；无其他敌人时补 1 枚给原目标。</summary>
        private void TriggerWeaknessBreak(EnemyHealth target)
        {
            if (target == null || _weapon == null) return;
            float damage = _weapon.EffectiveDamage * WeaknessBreakDamageRatio;
            if (damage <= 0f) return;

            Vector3 origin = target.transform.position;
            Collider[] hits = Physics.OverlapSphere(origin, WeaknessBreakRadius, AreaDamage.EnemyLayerMask, QueryTriggerInteraction.Ignore);
            var others = new List<EnemyHealth>();
            for (int i = 0; i < hits.Length; i++)
            {
                Collider hit = hits[i];
                if (hit == null) continue;
                EnemyHealth candidate = hit.GetComponentInParent<EnemyHealth>();
                if (candidate == null || candidate.IsDead || ReferenceEquals(candidate, target)) continue;
                if (others.Contains(candidate)) continue;
                Vector3 delta = candidate.transform.position - origin;
                delta.y = 0f;
                if (delta.sqrMagnitude > WeaknessBreakRadius * WeaknessBreakRadius) continue;
                others.Add(candidate);
            }

            if (others.Count == 0)
            {
                if (!target.IsDead)
                {
                    target.TakeDamage(damage, origin);
                    DamageText.Spawn(origin + Vector3.up * 0.35f, damage, false);
                }
                return;
            }

            for (int i = 0; i < WeaknessBreakFragments; i++)
            {
                List<EnemyHealth> alive = others.FindAll(e => e != null && !e.IsDead);
                if (alive.Count == 0) break;
                EnemyHealth victim = alive[Random.Range(0, alive.Count)];
                Vector3 point = victim.transform.position;
                victim.TakeDamage(damage, point);
                DamageText.Spawn(point + Vector3.up * 0.35f, damage, false);
            }
            ImpactFlash.Spawn(origin + Vector3.up * 0.5f, WeaknessBreakRadius);
        }

        /// <summary>冲刺开始：开始按距离采样火油轨迹。</summary>
        private void OnDashStarted(Vector3 direction)
        {
            _trailActive = true;
            _nextTrailDistance = 0f;
        }

        /// <summary>冲刺结束：补完剩余火团、释放残影冲击、开启灵动扳机与以战续行窗口。</summary>
        private void OnDashEnded(Vector3 endPosition)
        {
            if (_controller != null) SpawnTrailPatchesUpTo(_controller.DashDistanceMoved);
            _trailActive = false;

            if (DashShockwaveRatio > 0f && _weapon != null)
            {
                float damage = DashShockwaveRatio * _weapon.EffectiveDamage;
                if (damage > 0f) ApplyDashShockwave(endPosition, damage);
            }

            if (DashTriggerBonus > 0f)
            {
                _dashTriggerTimer = DashTriggerWindow;
                _dashTriggerShots = DashTriggerShots;
            }

            if (DashRenewalBonus > 0f)
            {
                _dashRenewalTimer = DashRenewalWindow;
                _dashRenewalUsed = false;
            }

            if (HasCoreRelic(CoreRelicCatalog.GaleStepId))
            {
                _galeStepTimer = GaleStepWindow;
            }
        }

        /// <summary>残影冲击：4 m 范围内敌人吃 150%×层数 武器伤害并被击退 4 m（派生伤害不再触发其他命中类效果）。</summary>
        private void ApplyDashShockwave(Vector3 center, float damage)
        {
            var targets = new HashSet<IDamageable>();
            AreaDamage.Collect(center, DashShockwaveRadius, AreaDamage.EnemyLayerMask, targets, horizontalOnly: true);
            foreach (IDamageable target in targets)
            {
                if (target == null || target.IsDead) continue;

                Vector3 point = target is Component component ? component.transform.position : center;
                Vector3 push = point - center;
                push.y = 0f;
                if (push.sqrMagnitude < 0.0001f)
                {
                    push = _controller != null ? _controller.DashDirection : Vector3.forward;
                }

                target.TakeDamage(damage, point);
                var enemy = target as EnemyHealth;
                if (enemy == null) continue;

                DamageText.Spawn(point + Vector3.up * 0.35f, damage, false);
                if (enemy.IsDead) continue;

                EnemyController motor = enemy.GetComponent<EnemyController>();
                if (motor != null) motor.ApplyKnockbackDistance(push, DashShockwaveKnockback);
            }

            ImpactFlash.Spawn(center + Vector3.up * 0.5f, DashShockwaveRadius * 0.55f);
        }

        /// <summary>冲刺路径每 1 m 留一团火；只在真正推进过距离后生成，避免每帧重复。</summary>
        private void SpawnTrailPatchesUpTo(float distanceMoved)
        {
            if (DashFireTrailRatio <= 0f || _controller == null || _weapon == null) return;

            float damagePerSecond = DashFireTrailRatio * _weapon.EffectiveDamage;
            if (damagePerSecond <= 0f) return;

            float maxDistance = _controller.DashDistance;
            while (_nextTrailDistance <= distanceMoved + 0.0001f && _nextTrailDistance < maxDistance - 0.0001f)
            {
                Vector3 point = ProjectToGround(_controller.DashPointAt(_nextTrailDistance));
                DashFireTrail.Spawn(point, damagePerSecond, DashFireTrailDuration);
                _nextTrailDistance += DashFireTrailSpacing;
            }
        }

        /// <summary>把空中冲刺的轨迹点投到地面（排除玩家 / 敌人层，找不到地面就用原点）。</summary>
        private static Vector3 ProjectToGround(Vector3 point)
        {
            int mask = ~0;
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) mask &= ~(1 << playerLayer);
            int enemyLayer = LayerMask.NameToLayer("Enemy");
            if (enemyLayer >= 0) mask &= ~(1 << enemyLayer);
            if (Physics.Raycast(point + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 12f, mask, QueryTriggerInteraction.Ignore))
            {
                return hit.point;
            }
            return point;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_frenzyTimer > 0f) _frenzyTimer -= dt;
            if (_huntTimer > 0f)
            {
                _huntTimer -= dt;
                if (_huntTimer <= 0f)
                {
                    _huntTimer = 0f;
                    _huntStacks = 0;
                }
            }
            if (_focusTimer > 0f)
            {
                _focusTimer -= dt;
                if (_focusTimer <= 0f)
                {
                    _focusTimer = 0f;
                    _focusStacks = 0;
                    _focusTarget = null;
                }
            }
            if (_rapidDrawTimer > 0f)
            {
                _rapidDrawTimer -= dt;
                if (_rapidDrawTimer <= 0f)
                {
                    _rapidDrawTimer = 0f;
                    _rapidDrawArmed = false;
                }
            }
            if (_dashTriggerTimer > 0f)
            {
                _dashTriggerTimer -= dt;
                if (_dashTriggerTimer <= 0f)
                {
                    _dashTriggerTimer = 0f;
                    _dashTriggerShots = 0;
                }
            }
            if (_dashRenewalTimer > 0f)
            {
                _dashRenewalTimer -= dt;
                if (_dashRenewalTimer <= 0f) _dashRenewalTimer = 0f;
            }
            if (_galeStepTimer > 0f)
            {
                _galeStepTimer -= dt;
                if (_galeStepTimer <= 0f) _galeStepTimer = 0f;
            }
            if (_tempoTimer > 0f)
            {
                _tempoTimer -= dt;
                if (_tempoTimer <= 0f)
                {
                    _tempoTimer = 0f;
                    _tempoStacks = 0;
                    _tempoTarget = null;
                }
            }
            if (_trailActive && _controller != null)
            {
                SpawnTrailPatchesUpTo(_controller.DashDistanceMoved);
            }

            // 屏息定点：静止 0.6 秒且手持狙击时生效，移动即清零。
            if (SteadyAimBonus > 0f && _weapon != null && _weapon.CurrentWeaponType == WeaponType.Sniper && _controller != null)
            {
                Vector3 position = _controller.transform.position;
                if (_hasLastStillPosition && dt > 0.0001f)
                {
                    Vector3 delta = position - _lastStillPosition;
                    delta.y = 0f;
                    float speed = delta.magnitude / dt;
                    _stillTimer = speed <= 0.15f ? _stillTimer + dt : 0f;
                }
                _lastStillPosition = position;
                _hasLastStillPosition = true;
                _isSteadyAimActive = _stillTimer >= SteadyAimStillTime;
            }
            else
            {
                _stillTimer = 0f;
                _isSteadyAimActive = false;
            }

            Apply();

            // 狂战士之血：低于阈值时每秒回复 2% 最大生命。
            if (HasEvolution(UpgradeEffect.EvolutionBerserkerBlood) && IsLowHealthActive && _health != null && !_health.IsDead)
            {
                _health.Heal(_health.MaxHealth * BerserkerBloodHealPerSecond * dt);
            }
        }

        /// <summary>只更新条件是否成立；倍率由 DamageMultiplier / FireRateMultiplier 在读取时算，不写武器。</summary>
        private void Apply()
        {
            IsLowHealthActive = LowHealthDamageBonus > 0f
                && _health != null
                && !_health.IsDead
                && _health.MaxHealth > 0f
                && _health.Health / _health.MaxHealth <= LowHealthThreshold;
        }
    }
}
