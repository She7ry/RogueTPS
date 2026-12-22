using UnityEngine;

namespace RogueTPS.Upgrades
{
    /// <summary>
    /// 一条增益对武器数值的修正。同类修正通过 Add 累加，不逐项相乘。
    /// 比例项：0.25 = +25%；绝对项：直接加到玩家固有基线上。
    /// </summary>
    public sealed class WeaponModifiers
    {
        public float DamageAdd;        // 比例：0.25 = +25%
        public float FireRateAdd;      // 比例
        public float RangeAdd;         // 比例（预留）
        public float SpreadAdd;        // 比例，可为负（预留）
        public float KnockbackAdd;     // 比例（预留）
        public float CritChanceAdd;    // 绝对
        public int MultishotAdd;       // 绝对
        public float LifeOnKillAdd;    // 绝对

        /// <summary>
        /// 把一张增益卡翻译成数值修正。只认武器数值类的效果（伤害、射速、暴击率、多重射击、击杀回血）；
        /// 玩家属性（生命上限、移速）、条件型和武器卡返回 false，result 为空修正。
        /// </summary>
        public static bool TryFromEffect(UpgradeEffect effect, float value, out WeaponModifiers result)
        {
            result = new WeaponModifiers();
            switch (effect)
            {
                case UpgradeEffect.Damage:
                    result.DamageAdd = value;
                    return true;
                case UpgradeEffect.FireRate:
                    result.FireRateAdd = value;
                    return true;
                case UpgradeEffect.CritChance:
                    result.CritChanceAdd = value;
                    return true;
                case UpgradeEffect.Multishot:
                    result.MultishotAdd = Mathf.RoundToInt(value);
                    return true;
                case UpgradeEffect.LifeOnKill:
                    result.LifeOnKillAdd = value;
                    return true;
                default:
                    return false;
            }
        }

        public void Add(WeaponModifiers other)
        {
            if (other == null) return;
            DamageAdd += other.DamageAdd;
            FireRateAdd += other.FireRateAdd;
            RangeAdd += other.RangeAdd;
            SpreadAdd += other.SpreadAdd;
            KnockbackAdd += other.KnockbackAdd;
            CritChanceAdd += other.CritChanceAdd;
            MultishotAdd += other.MultishotAdd;
            LifeOnKillAdd += other.LifeOnKillAdd;
        }

        public void Clear()
        {
            DamageAdd = 0f;
            FireRateAdd = 0f;
            RangeAdd = 0f;
            SpreadAdd = 0f;
            KnockbackAdd = 0f;
            CritChanceAdd = 0f;
            MultishotAdd = 0;
            LifeOnKillAdd = 0f;
        }
    }
}
