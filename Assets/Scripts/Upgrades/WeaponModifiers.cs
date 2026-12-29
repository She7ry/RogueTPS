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
        public float SpreadAdd;        // 比例，可为负
        public float KnockbackAdd;     // 比例
        public float CritChanceAdd;    // 绝对
        public int MultishotAdd;       // 绝对
        public float LifeOnKillAdd;    // 绝对
        public float CritDamageAdd;    // 比例：0.5 = 暴击倍率 +50%
        public float SplashRadiusAdd;  // 绝对（米）：无溅射武器的默认半径之上再加
        public float SplashRatioAdd;   // 比例：0.35 = 溅射伤害 +35%
        public int PelletPerMultishotAdd; // 绝对：每层多重射击额外弹丸数

        // —— 冲刺 5A 专有 / 机制卡新增的绝对项（与比例层互不干扰）——
        public int PelletCountAdd;        // 绝对：每次开火的弹丸数加成（双管齐发）
        public float SpreadDegreesAdd;    // 绝对（度）：散布度数加成（双管齐发）
        public float MeleeArcDegreesAdd;  // 绝对（度）：近战挥击弧加成（横扫千军）
        public int MeleeMaxHitTargetsAdd; // 绝对：近战单次挥击命中上限加成（横扫千军）
        public int PierceCountAdd;        // 绝对：额外穿透目标数（贯穿弹）
        public float PierceRetentionAdd;  // 绝对：穿透伤害保留率加成（贯穿弹 +0.10）

        /// <summary>
        /// 把一张增益卡翻译成数值修正。只认武器数值类的效果（伤害、射速、散布、暴击率/暴击伤害、多重射击、
        /// 每层多重弹丸、击杀回血、击退、溅射）；玩家属性（生命上限、移速）、条件型、护盾/荆棘/护甲、
        /// 改装卡与武器卡返回 false，result 为空修正。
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
                case UpgradeEffect.Spread:
                    result.SpreadAdd = value;
                    return true;
                case UpgradeEffect.CritChance:
                    result.CritChanceAdd = value;
                    return true;
                case UpgradeEffect.CritDamage:
                    result.CritDamageAdd = value;
                    return true;
                case UpgradeEffect.Multishot:
                    result.MultishotAdd = Mathf.RoundToInt(value);
                    return true;
                case UpgradeEffect.PelletPerMultishot:
                    result.PelletPerMultishotAdd = Mathf.RoundToInt(value);
                    return true;
                case UpgradeEffect.Splash:
                    result.SplashRatioAdd = value;
                    return true;
                case UpgradeEffect.Knockback:
                    result.KnockbackAdd = value;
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
            CritDamageAdd += other.CritDamageAdd;
            SplashRadiusAdd += other.SplashRadiusAdd;
            SplashRatioAdd += other.SplashRatioAdd;
            PelletPerMultishotAdd += other.PelletPerMultishotAdd;
            PelletCountAdd += other.PelletCountAdd;
            SpreadDegreesAdd += other.SpreadDegreesAdd;
            MeleeArcDegreesAdd += other.MeleeArcDegreesAdd;
            MeleeMaxHitTargetsAdd += other.MeleeMaxHitTargetsAdd;
            PierceCountAdd += other.PierceCountAdd;
            PierceRetentionAdd += other.PierceRetentionAdd;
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
            CritDamageAdd = 0f;
            SplashRadiusAdd = 0f;
            SplashRatioAdd = 0f;
            PelletPerMultishotAdd = 0;
            PelletCountAdd = 0;
            SpreadDegreesAdd = 0f;
            MeleeArcDegreesAdd = 0f;
            MeleeMaxHitTargetsAdd = 0;
            PierceCountAdd = 0;
            PierceRetentionAdd = 0f;
        }
    }
}
