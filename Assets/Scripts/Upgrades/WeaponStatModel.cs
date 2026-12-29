using System.Collections.Generic;
using UnityEngine;

namespace RogueTPS.Upgrades
{
    /// <summary>
    /// 武器数值的四层模型（纯 C#，不依赖 MonoBehaviour，可以脱离场景直接验算）：
    /// 比例型 = 基础值(WeaponDefinition) × (1 + Σ通用比例) × (1 + Σ专有比例[当前类别]) × (1 + Σ等级比例)；
    /// 绝对型 = 钳制(玩家固有基线 + Σ通用绝对值 + Σ专有绝对值[当前类别] + Σ等级绝对值)。
    /// 条件倍率（背水一战、击杀狂热）不在这里算，由 PlayerWeapon 读取时再乘。
    /// </summary>
    public sealed class WeaponStatModel
    {
        /// <summary>无溅射武器获得溅射时的默认半径（高爆弹头 = 2.5 m）。</summary>
        public const float DefaultSplashRadius = 2.5f;

        /// <summary>穿透链的基础伤害保留率（贯穿弹 +0.10 → 0.85）。</summary>
        public const float BasePierceDamageRetention = 0.75f;

        private readonly Dictionary<WeaponType, WeaponModifiers> _exclusive = new Dictionary<WeaponType, WeaponModifiers>();
        private WeaponModifiers _exclusiveCurrent;
        private readonly WeaponModifiers _level = new WeaponModifiers();

        private float _intrinsicCritChance;
        private int _intrinsicMultishot;
        private float _intrinsicLifeOnKill;
        private float _intrinsicCritMultiplier = 2f;

        /// <summary>当前武器的基础数值表。</summary>
        public WeaponDefinition Base { get; private set; }

        /// <summary>当前武器的类别。</summary>
        public WeaponType CurrentType { get; private set; } = WeaponType.Undefined;

        /// <summary>通用修正（换枪保留）。</summary>
        public WeaponModifiers General { get; } = new WeaponModifiers();

        /// <summary>按类别保存的专有修正（换枪不丢失，换回即恢复）。</summary>
        public IReadOnlyDictionary<WeaponType, WeaponModifiers> Exclusive => _exclusive;

        /// <summary>等级修正（每把枪的改装等级不同，由 PlayerWeapon.SetLevelModifier 写入）。</summary>
        public WeaponModifiers Level => _level;

        /// <summary>玩家固有基线：暴击率、多重射击、击杀回血（换枪不动）。</summary>
        public void SetIntrinsic(float critChance, int multishot, float lifeOnKill)
        {
            _intrinsicCritChance = critChance;
            _intrinsicMultishot = multishot;
            _intrinsicLifeOnKill = lifeOnKill;
        }

        /// <summary>暴击倍率基线（默认 2 倍）；CritDamageAdd 在它之上乘 (1 + 加成)。</summary>
        public void SetIntrinsicCritMultiplier(float multiplier)
        {
            _intrinsicCritMultiplier = Mathf.Max(1f, multiplier);
        }

        /// <summary>换武器：整体替换 5 项基础值，并切换到它所属类别的专有槽。</summary>
        public void ApplyBase(WeaponDefinition weapon)
        {
            Base = weapon;
            CurrentType = weapon != null ? weapon.WeaponType : WeaponType.Undefined;
            _exclusiveCurrent = _exclusive.TryGetValue(CurrentType, out WeaponModifiers slot) ? slot : null;
        }

        public void AddGeneral(WeaponModifiers modifier)
        {
            if (modifier == null) return;
            General.Add(modifier);
        }

        public void AddExclusive(WeaponType type, WeaponModifiers modifier)
        {
            if (modifier == null) return;

            if (!_exclusive.TryGetValue(type, out WeaponModifiers slot))
            {
                slot = new WeaponModifiers();
                _exclusive[type] = slot;
            }
            slot.Add(modifier);

            // 只有加到当前类别时才换缓存；加到别的类别只是存起来，等换到那一类再读。
            if (type == CurrentType) _exclusiveCurrent = slot;
        }

        /// <summary>整体替换等级修正层（换枪 / 升级时由 PlayerWeapon 调用）。</summary>
        public void SetLevelModifier(WeaponModifiers modifier)
        {
            _level.Clear();
            if (modifier != null) _level.Add(modifier);
        }

        public bool HasExclusive(WeaponType type)
        {
            return _exclusive.ContainsKey(type);
        }

        /// <summary>
        /// 用快照整体替换通用层和专有层（换图恢复用）：先清空再按快照重建，
        /// 最后按当前武器类别重新解析专有槽缓存。等级层不在这里，由 GameDirector 按武器等级重设。
        /// </summary>
        public void ImportSnapshot(WeaponModifiers general, IReadOnlyDictionary<WeaponType, WeaponModifiers> exclusive)
        {
            General.Clear();
            if (general != null) General.Add(general);

            _exclusive.Clear();
            _exclusiveCurrent = null;
            if (exclusive != null)
            {
                foreach (var pair in exclusive) AddExclusive(pair.Key, pair.Value);
            }

            _exclusiveCurrent = _exclusive.TryGetValue(CurrentType, out WeaponModifiers slot) ? slot : null;
        }

        // —— 比例型：基础值 × (1 + 通用) × (1 + 专有[当前类别]) × (1 + 等级)，再钳制 ——

        /// <summary>单发伤害（≥ 0）。</summary>
        public float Damage => Mathf.Max(0f, Scale(BaseDamage, General.DamageAdd, ExclusiveDamageAdd, LevelDamageAdd));

        /// <summary>每秒发射数（≥ 0.1）。</summary>
        public float FireRate => Mathf.Max(0.1f, Scale(BaseFireRate, General.FireRateAdd, ExclusiveFireRateAdd, LevelFireRateAdd));

        /// <summary>射程（≥ 0.5）。</summary>
        public float Range => Mathf.Max(0.5f, Scale(BaseRange, General.RangeAdd, ExclusiveRangeAdd, LevelRangeAdd));

        /// <summary>散布（≥ 0）：比例层乘完后再加绝对度数（双管齐发 +1°/层）。</summary>
        public float SpreadDegrees => Mathf.Max(0f,
            Scale(BaseSpread, General.SpreadAdd, ExclusiveSpreadAdd, LevelSpreadAdd)
            + General.SpreadDegreesAdd + ExclusiveSpreadDegreesAdd + LevelSpreadDegreesAdd);

        /// <summary>每次开火的弹丸数加成（绝对，不含多重射击层数）：双管齐发 +2/层。</summary>
        public int BonusPelletCount => General.PelletCountAdd + ExclusivePelletCountAdd + LevelPelletCountAdd;

        /// <summary>近战挥击弧（度）：基础弧 + 绝对加成；非近战为 0。</summary>
        public float MeleeArcDegrees
        {
            get
            {
                if (Base == null || !Base.IsMelee) return 0f;
                return Mathf.Max(0f, Base.MeleeArcDegrees
                    + General.MeleeArcDegreesAdd + ExclusiveMeleeArcDegreesAdd + LevelMeleeArcDegreesAdd);
            }
        }

        /// <summary>一次开火最多命中几个目标：近战取命中上限加成，其余 = 基础上限 + 额外穿透数。</summary>
        public int MaxHitTargets
        {
            get
            {
                if (Base == null) return 1;
                if (Base.IsMelee)
                {
                    int meleeBonus = General.MeleeMaxHitTargetsAdd + ExclusiveMeleeMaxHitTargetsAdd + LevelMeleeMaxHitTargetsAdd;
                    return Mathf.Max(1, Base.MaxHitTargets + meleeBonus);
                }
                int pierce = General.PierceCountAdd + ExclusivePierceCountAdd + LevelPierceCountAdd;
                return Mathf.Max(1, Base.MaxHitTargets + pierce);
            }
        }

        /// <summary>穿透链伤害保留率（0.05~1）：基础 0.75 + 绝对加成（贯穿弹 +0.10）。</summary>
        public float PierceDamageRetention => Mathf.Clamp(
            BasePierceDamageRetention
            + General.PierceRetentionAdd + ExclusivePierceRetentionAdd + LevelPierceRetentionAdd,
            0.05f, 1f);

        /// <summary>命中击退冲量（≥ 0）。</summary>
        public float KnockbackImpulse => Mathf.Max(0f, Scale(BaseKnockback, General.KnockbackAdd, ExclusiveKnockbackAdd, LevelKnockbackAdd));

        // —— 绝对型：玩家固有基线 + 通用 + 专有[当前类别] + 等级，再钳制 ——

        /// <summary>暴击率（0~1）。</summary>
        public float CritChance => Mathf.Clamp01(_intrinsicCritChance + General.CritChanceAdd + ExclusiveCritChanceAdd + LevelCritChanceAdd);

        /// <summary>暴击倍率 = 基础倍率（2）× (1 + 暴击伤害加成)。</summary>
        public float CritDamageMultiplier => Mathf.Max(1f, _intrinsicCritMultiplier
            * (1f + General.CritDamageAdd + ExclusiveCritDamageAdd + LevelCritDamageAdd));

        /// <summary>每次开火的弹丸数（≥ 1）。这是"层数口径"：固有 1 + 层数；换算成实际弹丸数见 PlayerWeapon.EffectivePelletCount。</summary>
        public int Multishot => Mathf.Max(1, _intrinsicMultishot + General.MultishotAdd + ExclusiveMultishotAdd + LevelMultishotAdd);

        /// <summary>多重射击的层数（通用 + 专有[当前类别] + 等级），不小于 0。</summary>
        public int MultishotStacks => Mathf.Max(0, General.MultishotAdd + ExclusiveMultishotAdd + LevelMultishotAdd);

        /// <summary>每层多重射击增加的弹丸数：基础值 + 弹幕风暴加成（霰弹类基础 &gt; 1 时额外弹丸 ×2）。</summary>
        public int PelletPerMultishot
        {
            get
            {
                int basePer = Base != null ? Base.MultishotPelletsPerStack : 1;
                int add = General.PelletPerMultishotAdd + ExclusivePelletPerMultishotAdd + LevelPelletPerMultishotAdd;
                if (add > 0 && basePer > 1) add *= 2;
                return Mathf.Max(1, basePer + add);
            }
        }

        /// <summary>击杀回血（≥ 0）。</summary>
        public float LifeOnKill => Mathf.Max(0f, _intrinsicLifeOnKill + General.LifeOnKillAdd + ExclusiveLifeOnKillAdd + LevelLifeOnKillAdd);

        /// <summary>溅射伤害比例（0~1）：基础有溅射则基础值 + 加成，否则只用加成。</summary>
        public float SplashRatio
        {
            get
            {
                float added = General.SplashRatioAdd + ExclusiveSplashRatioAdd + LevelSplashRatioAdd;
                float ratio = Base != null && Base.HasSplash ? Base.SplashRatio + added : added;
                return Mathf.Clamp01(ratio);
            }
        }

        /// <summary>溅射半径（米）：基础有溅射则基础值 + 加成；否则有溅射比例时用默认半径 + 加成，没有溅射为 0。</summary>
        public float SplashRadius
        {
            get
            {
                float added = General.SplashRadiusAdd + ExclusiveSplashRadiusAdd + LevelSplashRadiusAdd;
                if (Base != null && Base.HasSplash) return Mathf.Max(0f, Base.SplashRadius + added);
                if (SplashRatio <= 0f) return 0f;
                return Mathf.Max(0f, DefaultSplashRadius + added);
            }
        }

        /// <summary>当前武器有没有溅射（基础自带 或 加成给了溅射）。</summary>
        public bool HasSplash => SplashRadius > 0f && SplashRatio > 0f;

        private float BaseDamage => Base != null ? Base.Damage : 0f;
        private float BaseFireRate => Base != null ? Base.FireRate : 0f;
        private float BaseRange => Base != null ? Base.Range : 0f;
        private float BaseSpread => Base != null ? Base.SpreadDegrees : 0f;
        private float BaseKnockback => Base != null ? Base.KnockbackImpulse : 0f;

        private float ExclusiveDamageAdd => _exclusiveCurrent != null ? _exclusiveCurrent.DamageAdd : 0f;
        private float ExclusiveFireRateAdd => _exclusiveCurrent != null ? _exclusiveCurrent.FireRateAdd : 0f;
        private float ExclusiveRangeAdd => _exclusiveCurrent != null ? _exclusiveCurrent.RangeAdd : 0f;
        private float ExclusiveSpreadAdd => _exclusiveCurrent != null ? _exclusiveCurrent.SpreadAdd : 0f;
        private float ExclusiveKnockbackAdd => _exclusiveCurrent != null ? _exclusiveCurrent.KnockbackAdd : 0f;
        private float ExclusiveCritChanceAdd => _exclusiveCurrent != null ? _exclusiveCurrent.CritChanceAdd : 0f;
        private int ExclusiveMultishotAdd => _exclusiveCurrent != null ? _exclusiveCurrent.MultishotAdd : 0;
        private float ExclusiveLifeOnKillAdd => _exclusiveCurrent != null ? _exclusiveCurrent.LifeOnKillAdd : 0f;
        private float ExclusiveCritDamageAdd => _exclusiveCurrent != null ? _exclusiveCurrent.CritDamageAdd : 0f;
        private float ExclusiveSplashRadiusAdd => _exclusiveCurrent != null ? _exclusiveCurrent.SplashRadiusAdd : 0f;
        private float ExclusiveSplashRatioAdd => _exclusiveCurrent != null ? _exclusiveCurrent.SplashRatioAdd : 0f;
        private int ExclusivePelletPerMultishotAdd => _exclusiveCurrent != null ? _exclusiveCurrent.PelletPerMultishotAdd : 0;
        private int ExclusivePelletCountAdd => _exclusiveCurrent != null ? _exclusiveCurrent.PelletCountAdd : 0;
        private float ExclusiveSpreadDegreesAdd => _exclusiveCurrent != null ? _exclusiveCurrent.SpreadDegreesAdd : 0f;
        private float ExclusiveMeleeArcDegreesAdd => _exclusiveCurrent != null ? _exclusiveCurrent.MeleeArcDegreesAdd : 0f;
        private int ExclusiveMeleeMaxHitTargetsAdd => _exclusiveCurrent != null ? _exclusiveCurrent.MeleeMaxHitTargetsAdd : 0;
        private int ExclusivePierceCountAdd => _exclusiveCurrent != null ? _exclusiveCurrent.PierceCountAdd : 0;
        private float ExclusivePierceRetentionAdd => _exclusiveCurrent != null ? _exclusiveCurrent.PierceRetentionAdd : 0f;

        private float LevelDamageAdd => _level.DamageAdd;
        private float LevelFireRateAdd => _level.FireRateAdd;
        private float LevelRangeAdd => _level.RangeAdd;
        private float LevelSpreadAdd => _level.SpreadAdd;
        private float LevelKnockbackAdd => _level.KnockbackAdd;
        private float LevelCritChanceAdd => _level.CritChanceAdd;
        private int LevelMultishotAdd => _level.MultishotAdd;
        private float LevelLifeOnKillAdd => _level.LifeOnKillAdd;
        private float LevelCritDamageAdd => _level.CritDamageAdd;
        private float LevelSplashRadiusAdd => _level.SplashRadiusAdd;
        private float LevelSplashRatioAdd => _level.SplashRatioAdd;
        private int LevelPelletPerMultishotAdd => _level.PelletPerMultishotAdd;
        private int LevelPelletCountAdd => _level.PelletCountAdd;
        private float LevelSpreadDegreesAdd => _level.SpreadDegreesAdd;
        private float LevelMeleeArcDegreesAdd => _level.MeleeArcDegreesAdd;
        private int LevelMeleeMaxHitTargetsAdd => _level.MeleeMaxHitTargetsAdd;
        private int LevelPierceCountAdd => _level.PierceCountAdd;
        private float LevelPierceRetentionAdd => _level.PierceRetentionAdd;

        private static float Scale(float baseValue, float generalAdd, float exclusiveAdd, float levelAdd)
        {
            return baseValue * (1f + generalAdd) * (1f + exclusiveAdd) * (1f + levelAdd);
        }
    }
}
