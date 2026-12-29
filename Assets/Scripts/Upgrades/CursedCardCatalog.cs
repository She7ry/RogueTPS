using System.Collections.Generic;

namespace RogueTPS.Upgrades
{
    /// <summary>
    /// F3 月相 / 诅咒卡目录：10 张高风险高回报卡片的静态定义与数值常量。
    /// 由 GameDirector 注册进 UpgradeCatalog.All；本类不反向读取 UpgradeCatalog.All。
    /// </summary>
    public static class CursedCardCatalog
    {
        /// <summary>塑形玻璃：伤害加成比例。</summary>
        public const float ShapeGlassDamageBonus = 1f;
        /// <summary>塑形玻璃：生命上限倍率。</summary>
        public const float ShapeGlassMaxHealthFactor = 0.5f;

        /// <summary>石流肩甲：生命上限增加量。</summary>
        public const float StoneShoulderHealthAdd = 60f;
        /// <summary>石流肩甲：立即回复量。</summary>
        public const float StoneShoulderHeal = 60f;
        /// <summary>石流肩甲：移速修正。</summary>
        public const float StoneShoulderMoveSpeedAdd = -0.12f;

        /// <summary>轻灵肩甲：移速修正。</summary>
        public const float LightShoulderMoveSpeedAdd = 0.20f;
        /// <summary>轻灵肩甲：受到伤害修正。</summary>
        public const float LightShoulderDamageTakenAdd = 0.15f;

        /// <summary>鲜血渴望：暴击率加成。</summary>
        public const float BloodThirstCritChanceAdd = 0.25f;
        /// <summary>鲜血渴望：暴击伤害加成。</summary>
        public const float BloodThirstCritDamageAdd = 0.5f;

        /// <summary>狂血沸涌：每秒流失最大生命比例。</summary>
        public const float BloodBoilDrainPerSecond = 0.01f;
        /// <summary>狂血沸涌：停止流失的生命比例下限。</summary>
        public const float BloodBoilMinHealthRatio = 0.15f;
        /// <summary>狂血沸涌：伤害加成。</summary>
        public const float BloodBoilDamageAdd = 0.45f;
        /// <summary>狂血沸涌：移速加成。</summary>
        public const float BloodBoilMoveSpeedAdd = 0.15f;

        /// <summary>沉重准星：每层散布修正。</summary>
        public const float HeavySightSpreadAdd = -0.5f;
        /// <summary>沉重准星：每层射程加成。</summary>
        public const float HeavySightRangeAdd = 0.3f;
        /// <summary>沉重准星：每层射速修正。</summary>
        public const float HeavySightFireRateAdd = -0.15f;

        /// <summary>贪婪核心：每层额外掉落概率。</summary>
        public const float GreedCoreExtraDropChance = 0.2f;
        /// <summary>贪婪核心：每层护盾回复速度修正。</summary>
        public const float GreedCoreShieldRegenAdd = -0.4f;

        /// <summary>反震直觉：冲击波半径（米）。</summary>
        public const float RetaliateRadius = 6f;
        /// <summary>反震直觉：伤害倍率（相对武器实际伤害）。</summary>
        public const float RetaliateDamageRatio = 2.5f;
        /// <summary>反震直觉：冷却（秒）。</summary>
        public const float RetaliateCooldown = 1.5f;
        /// <summary>反震直觉：生命上限代价。</summary>
        public const float RetaliateMaxHealthCost = 20f;

        /// <summary>孤注一掷：生命比例阈值。</summary>
        public const float AllInHealthThreshold = 0.8f;
        /// <summary>孤注一掷：高生命时伤害加成。</summary>
        public const float AllInHighHealthDamageAdd = 0.7f;
        /// <summary>孤注一掷：低生命时伤害修正。</summary>
        public const float AllInLowHealthDamageAdd = -0.1f;

        /// <summary>过载扳机：射速加成。</summary>
        public const float OverdriveFireRateAdd = 0.6f;
        /// <summary>过载扳机：单发伤害修正。</summary>
        public const float OverdriveDamageAdd = -0.18f;
        /// <summary>过载扳机：散布修正。</summary>
        public const float OverdriveSpreadAdd = 0.8f;
        /// <summary>过载扳机：击退修正。</summary>
        public const float OverdriveKnockbackAdd = -0.3f;

        /// <summary>诅咒卡特殊标识：塑形玻璃。</summary>
        public const string ShapeGlassId = "shape_glass";
        /// <summary>诅咒卡特殊标识：石流肩甲。</summary>
        public const string StoneShoulderId = "stone_shoulder";
        /// <summary>诅咒卡特殊标识：轻灵肩甲。</summary>
        public const string LightShoulderId = "light_shoulder";
        /// <summary>诅咒卡特殊标识：鲜血渴望。</summary>
        public const string BloodThirstId = "blood_thirst";
        /// <summary>诅咒卡特殊标识：狂血沸涌。</summary>
        public const string BloodBoilId = "blood_boil";
        /// <summary>诅咒卡特殊标识：沉重准星。</summary>
        public const string HeavySightId = "heavy_sight";
        /// <summary>诅咒卡特殊标识：贪婪核心。</summary>
        public const string GreedCoreId = "greed_core";
        /// <summary>诅咒卡特殊标识：反震直觉。</summary>
        public const string RetaliateId = "retaliate";
        /// <summary>诅咒卡特殊标识：孤注一掷。</summary>
        public const string AllInId = "all_in";
        /// <summary>诅咒卡特殊标识：过载扳机。</summary>
        public const string OverdriveId = "overdrive";

        /// <summary>10 张静态月相 / 诅咒卡定义。</summary>
        public static readonly IReadOnlyList<UpgradeDefinition> Cards = BuildCards();

        /// <summary>按效果查找诅咒卡；不是诅咒卡的 Effects 返回 null。</summary>
        public static UpgradeDefinition FindByEffect(UpgradeEffect effect)
        {
            for (int i = 0; i < Cards.Count; i++)
            {
                UpgradeDefinition card = Cards[i];
                if (card.Effect == effect) return card;
            }
            return null;
        }

        /// <summary>按标题精确查找诅咒卡；找不到返回 null。</summary>
        public static UpgradeDefinition FindByTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return null;
            for (int i = 0; i < Cards.Count; i++)
            {
                UpgradeDefinition card = Cards[i];
                if (card.Title == title) return card;
            }
            return null;
        }

        private static IReadOnlyList<UpgradeDefinition> BuildCards()
        {
            return new List<UpgradeDefinition>
            {
                UpgradeDefinition.Cursed("塑形玻璃",
                    "伤害 +100%，生命上限 -50%（选取时立即等比压缩当前生命，最低保留 1 点生命）",
                    UpgradeEffect.CursedGlass, ShapeGlassDamageBonus, UpgradeRarity.Rare, 1, ShapeGlassId),
                UpgradeDefinition.Cursed("石流肩甲",
                    "生命上限 +60 并立即回复 60 点生命，移动速度 -12%",
                    UpgradeEffect.CursedStoneShoulder, StoneShoulderHealthAdd, UpgradeRarity.Common, 2, StoneShoulderId),
                UpgradeDefinition.Cursed("轻灵肩甲",
                    "移动速度 +20%，受到的伤害 +15%",
                    UpgradeEffect.CursedLightShoulder, LightShoulderMoveSpeedAdd, UpgradeRarity.Common, 2, LightShoulderId),
                UpgradeDefinition.Cursed("鲜血渴望",
                    "普通「以战养战」与击杀回血效果全部失效，暴击率 +25%，暴击伤害 +50%",
                    UpgradeEffect.CursedBloodThirst, BloodThirstCritChanceAdd, UpgradeRarity.Rare, 1, BloodThirstId),
                UpgradeDefinition.Cursed("狂血沸涌",
                    "每秒流失最大生命的 1%（生命低于 15% 时停止），伤害 +45%，移动速度 +15%",
                    UpgradeEffect.CursedBloodBoil, BloodBoilDamageAdd, UpgradeRarity.Epic, 1, BloodBoilId),
                UpgradeDefinition.Cursed("沉重准星",
                    "每层：散布 -50%、射程 +30%、射速 -15%",
                    UpgradeEffect.CursedHeavySight, HeavySightSpreadAdd, UpgradeRarity.Rare, 2, HeavySightId),
                UpgradeDefinition.Cursed("贪婪核心",
                    "每层：击杀敌人有 20% 概率额外掉落晶币或血包，护盾回复速度 -40%",
                    UpgradeEffect.CursedGreedCore, GreedCoreExtraDropChance, UpgradeRarity.Common, 2, GreedCoreId),
                UpgradeDefinition.Cursed("反震直觉",
                    "受到伤害时向四周释放冲击波，对 6 米内敌人造成 250% 伤害（冷却 1.5 秒），生命上限 -20",
                    UpgradeEffect.CursedRetaliate, RetaliateDamageRatio, UpgradeRarity.Rare, 1, RetaliateId),
                UpgradeDefinition.Cursed("孤注一掷",
                    "生命高于 80% 时伤害 +70%，低于 80% 时伤害 -10%",
                    UpgradeEffect.CursedAllIn, AllInHighHealthDamageAdd, UpgradeRarity.Epic, 1, AllInId),
                UpgradeDefinition.Cursed("过载扳机",
                    "射速 +60%，单发伤害 -18%，散布 +80%，击退 -30%",
                    UpgradeEffect.CursedOverdrive, OverdriveFireRateAdd, UpgradeRarity.Epic, 1, OverdriveId),
            };
        }
    }
}
