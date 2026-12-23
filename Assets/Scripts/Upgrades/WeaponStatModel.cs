using System.Collections.Generic;
using UnityEngine;

namespace RogueTPS.Upgrades
{
    /// <summary>
    /// 武器数值的四层模型（纯 C#，不依赖 MonoBehaviour，可以脱离场景直接验算）：
    /// 比例型 = 基础值(WeaponDefinition) × (1 + Σ通用比例) × (1 + Σ专有比例[当前类别])；
    /// 绝对型 = 钳制(玩家固有基线 + Σ通用绝对值 + Σ专有绝对值[当前类别])。
    /// 条件倍率（背水一战、击杀狂热）不在这里算，由 PlayerWeapon 读取时再乘。
    /// </summary>
    public sealed class WeaponStatModel
    {
        private readonly Dictionary<WeaponType, WeaponModifiers> _exclusive = new Dictionary<WeaponType, WeaponModifiers>();
        private WeaponModifiers _exclusiveCurrent;

        private float _intrinsicCritChance;
        private int _intrinsicMultishot;
        private float _intrinsicLifeOnKill;

        /// <summary>当前武器的基础数值表。</summary>
        public WeaponDefinition Base { get; private set; }

        /// <summary>当前武器的类别。</summary>
        public WeaponType CurrentType { get; private set; } = WeaponType.Undefined;

        /// <summary>通用修正（换枪保留）。</summary>
        public WeaponModifiers General { get; } = new WeaponModifiers();

        /// <summary>按类别保存的专有修正（换枪不丢失，换回即恢复）。</summary>
        public IReadOnlyDictionary<WeaponType, WeaponModifiers> Exclusive => _exclusive;

        /// <summary>玩家固有基线：暴击率、多重射击、击杀回血（换枪不动）。</summary>
        public void SetIntrinsic(float critChance, int multishot, float lifeOnKill)
        {
            _intrinsicCritChance = critChance;
            _intrinsicMultishot = multishot;
            _intrinsicLifeOnKill = lifeOnKill;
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

        public bool HasExclusive(WeaponType type)
        {
            return _exclusive.ContainsKey(type);
        }

        /// <summary>
        /// 用快照整体替换通用层和专有层（换图恢复用）：先清空再按快照重建，
        /// 最后按当前武器类别重新解析专有槽缓存。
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

        // —— 比例型：基础值 × (1 + 通用) × (1 + 专有[当前类别])，再钳制 ——

        /// <summary>单发伤害（≥ 0）。</summary>
        public float Damage => Mathf.Max(0f, Scale(BaseDamage, General.DamageAdd, ExclusiveDamageAdd));

        /// <summary>每秒发射数（≥ 0.1）。</summary>
        public float FireRate => Mathf.Max(0.1f, Scale(BaseFireRate, General.FireRateAdd, ExclusiveFireRateAdd));

        /// <summary>射程（≥ 0.5）。</summary>
        public float Range => Mathf.Max(0.5f, Scale(BaseRange, General.RangeAdd, ExclusiveRangeAdd));

        /// <summary>散布（≥ 0）。</summary>
        public float SpreadDegrees => Mathf.Max(0f, Scale(BaseSpread, General.SpreadAdd, ExclusiveSpreadAdd));

        /// <summary>命中击退冲量（≥ 0）。</summary>
        public float KnockbackImpulse => Mathf.Max(0f, Scale(BaseKnockback, General.KnockbackAdd, ExclusiveKnockbackAdd));

        // —— 绝对型：玩家固有基线 + 通用 + 专有[当前类别]，再钳制 ——

        /// <summary>暴击率（0~1）。</summary>
        public float CritChance => Mathf.Clamp01(_intrinsicCritChance + General.CritChanceAdd + ExclusiveCritChanceAdd);

        /// <summary>每次开火的弹丸数（≥ 1）。这是"层数口径"：固有 1 + 层数；换算成实际弹丸数见 PlayerWeapon.EffectivePelletCount。</summary>
        public int Multishot => Mathf.Max(1, _intrinsicMultishot + General.MultishotAdd + ExclusiveMultishotAdd);

        /// <summary>多重射击的层数（通用 + 专有[当前类别]），不小于 0。</summary>
        public int MultishotStacks => Mathf.Max(0, General.MultishotAdd + ExclusiveMultishotAdd);

        /// <summary>击杀回血（≥ 0）。</summary>
        public float LifeOnKill => Mathf.Max(0f, _intrinsicLifeOnKill + General.LifeOnKillAdd + ExclusiveLifeOnKillAdd);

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

        private static float Scale(float baseValue, float generalAdd, float exclusiveAdd)
        {
            return baseValue * (1f + generalAdd) * (1f + exclusiveAdd);
        }
    }
}
