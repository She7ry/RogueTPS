using UnityEngine;

namespace RogueTPS.Progression
{
    /// <summary>Boss 后分支光柱路线（E3）。</summary>
    public enum RouteModifier
    {
        Normal,
        /// <summary>险径 · 精英潮：下一图每波多 1 只精英，进入时送高稀有三选一 + 40 晶币。</summary>
        EliteGauntlet,
        /// <summary>宝藏迷径：下一图额外 3 个免费普通宝箱 + 1 个行脚商（首件半价），敌人数量 +25%。</summary>
        TreasurePath,
        /// <summary>血战速推：下一图刷怪间隔 -30%、敌人移速 +15%，Buff 稀有度 Rare +10 / Epic +8，通关 Boss 额外送一次三选一。</summary>
        BloodRush
    }

    /// <summary>规则变体试炼包（F2 B 区）。</summary>
    public enum ChallengePackId
    {
        None = 0,
        GlassBalance = 1,
        CommandAuthority = 2,
        HoardCurse = 3,
        FortuneBox = 4,
        ElementalStorm = 5,
        BerserkFury = 6
    }

    /// <summary>
    /// 一局/一张地图运行时聚合的修正配置：由路线（E3）、惩罚契约 Heat 与规则变体（F2）统一写入，
    /// 各系统（刷怪、伤害、发牌、商店、Boss、宝箱）只读这里，不各自查询字符串。
    /// 每次开局与切图时由 GameDirector 重建（Reset + ApplyRoute + ChallengePactCatalog.Apply）。
    /// </summary>
    public static class RunModifiers
    {
        // —— 基础信息 ——
        public static int ActiveHeat;
        public static ChallengePackId ActivePack = ChallengePackId.None;
        public static RouteModifier ActiveRoute = RouteModifier.Normal;
        public static string ActivePackTitle = string.Empty;

        // —— 发牌 / 构筑 ——
        /// <summary>普通波三选一的候选张数（默认 3；「精简抉择」为 2）。</summary>
        public static int OfferChoiceCount = 3;
        /// <summary>Boss 波三选一的候选张数（默认 3，不随「精简抉择」减少）。</summary>
        public static int BossOfferChoiceCount = 3;
        public static float ExtraRareWeight;
        public static float ExtraEpicWeight;
        public static bool CommandAuthority;

        // —— 敌人 ——
        public static float EnemyCountMultiplier = 1f;
        public static float RouteEnemyCountMultiplier = 1f;
        /// <summary>每张非首图每波额外精英数（Heat 精英横行 + 险径精英潮）。</summary>
        public static int ExtraElitesPerWave;
        public static float EnemyStartingShield;
        public static float EnemySpeedMultiplier = 1f;
        public static float EnemyAttackIntervalMultiplier = 1f;
        public static float EnemySpawnIntervalMultiplier = 1f;
        public static float EnemyProjectileScaleMultiplier = 1f;
        public static float EnemyProjectileSpeedMultiplier = 1f;
        public static float EnemyHealthMultiplier = 1f;
        public static float EnemyDamageMultiplier = 1f;
        /// <summary>Boss 战持续超过该秒数后每秒攻速/移速 +3%（0 = 未启用）。</summary>
        public static float BossRageDelaySeconds;
        public static float BossRageGrowthPerSecond = 0.03f;
        public static float BossRageMaxBonus = 0.6f;
        public static float BomberRadiusMultiplier = 1f;
        public static float BomberFuseMultiplier = 1f;
        /// <summary>残血狂暴（规则包）：非 Boss 敌人生命首次低于该比例时触发（0 = 关闭）。</summary>
        public static float BerserkThreshold;
        public static float BerserkSpeedBonus;
        public static float BerserkDamageBonus;

        // —— 玩家 / 生存 ——
        public static float PlayerDamageTakenMultiplier = 1f;
        public static float ExtraShieldRegenDelaySeconds;
        public static float ShieldRegenSpeedMultiplier = 1f;
        /// <summary>玻璃天平：全场伤害倍率（玩家与敌人双方）。</summary>
        public static float AllDamageMultiplier = 1f;
        /// <summary>玻璃天平：全场单位生命上限倍率。</summary>
        public static float UnitHealthMultiplier = 1f;
        public static bool GlassBalance;
        public static bool HoardCurse;
        public static bool FortuneBox;
        public static bool ElementalStorm;
        public static bool BerserkFury;

        // —— 经济 ——
        public static float HealthDropChanceMultiplier = 1f;
        public static float ShopPriceMultiplier = 1f;
        public static float CoinsDropMultiplier = 1f;
        /// <summary>囤货诅咒：每持有 20 晶币最大生命 -2（实时重算）。</summary>
        public static bool HoardCurseHealthPenalty;
        public static float HoardCursePenaltyPer20Coins = 2f;
        public static float HoardCurseMinHealth = 15f;

        // —— 局外 / 天赋 ——
        public static int SealedTalentRanks;
        public static float RewardPointMultiplier = 1f;

        // —— 路线（E3）专属一次性奖励标记（进入下一图时触发一次） ——
        public static int RouteGrantCoins;
        public static bool RouteGrantHighRarityOffer;
        public static bool RouteGrantBossExtraOffer;
        public static int RouteExtraFreeChests;
        public static int RouteExtraVendorStands;
        public static float RouteVendorFirstDiscount = 1f;

        /// <summary>总敌人数量倍率（Heat 契约 × 路线）。</summary>
        public static float TotalEnemyCountMultiplier => Mathf.Max(0.1f, EnemyCountMultiplier * RouteEnemyCountMultiplier);

        /// <summary>重置为无任何修正的默认值（新开局与每次切图重建前调用）。</summary>
        public static void Reset()
        {
            ActiveHeat = 0;
            ActivePack = ChallengePackId.None;
            ActiveRoute = RouteModifier.Normal;
            ActivePackTitle = string.Empty;

            OfferChoiceCount = 3;
            BossOfferChoiceCount = 3;
            ExtraRareWeight = 0f;
            ExtraEpicWeight = 0f;
            CommandAuthority = false;

            EnemyCountMultiplier = 1f;
            RouteEnemyCountMultiplier = 1f;
            ExtraElitesPerWave = 0;
            EnemyStartingShield = 0f;
            EnemySpeedMultiplier = 1f;
            EnemyAttackIntervalMultiplier = 1f;
            EnemySpawnIntervalMultiplier = 1f;
            EnemyProjectileScaleMultiplier = 1f;
            EnemyProjectileSpeedMultiplier = 1f;
            EnemyHealthMultiplier = 1f;
            EnemyDamageMultiplier = 1f;
            BossRageDelaySeconds = 0f;
            BossRageGrowthPerSecond = 0.03f;
            BossRageMaxBonus = 0.6f;
            BomberRadiusMultiplier = 1f;
            BomberFuseMultiplier = 1f;
            BerserkThreshold = 0f;
            BerserkSpeedBonus = 0f;
            BerserkDamageBonus = 0f;

            PlayerDamageTakenMultiplier = 1f;
            ExtraShieldRegenDelaySeconds = 0f;
            ShieldRegenSpeedMultiplier = 1f;
            AllDamageMultiplier = 1f;
            UnitHealthMultiplier = 1f;
            GlassBalance = false;
            HoardCurse = false;
            FortuneBox = false;
            ElementalStorm = false;
            BerserkFury = false;

            HealthDropChanceMultiplier = 1f;
            ShopPriceMultiplier = 1f;
            CoinsDropMultiplier = 1f;
            HoardCurseHealthPenalty = false;
            HoardCursePenaltyPer20Coins = 2f;
            HoardCurseMinHealth = 15f;

            SealedTalentRanks = 0;
            RewardPointMultiplier = 1f;

            RouteGrantCoins = 0;
            RouteGrantHighRarityOffer = false;
            RouteGrantBossExtraOffer = false;
            RouteExtraFreeChests = 0;
            RouteExtraVendorStands = 0;
            RouteVendorFirstDiscount = 1f;
        }

        /// <summary>把路线枚举写入 RunModifiers（E3）；在 Reset 之后、契约计算之前调用。</summary>
        public static void ApplyRoute(RouteModifier route)
        {
            ActiveRoute = route;
            switch (route)
            {
                case RouteModifier.EliteGauntlet:
                    ExtraElitesPerWave += 1;
                    RouteGrantHighRarityOffer = true;
                    RouteGrantCoins = 40;
                    break;
                case RouteModifier.TreasurePath:
                    RouteExtraFreeChests = 3;
                    RouteExtraVendorStands = 1;
                    RouteVendorFirstDiscount = 0.5f;
                    RouteEnemyCountMultiplier = 1.25f;
                    break;
                case RouteModifier.BloodRush:
                    EnemySpawnIntervalMultiplier *= 0.7f;
                    EnemySpeedMultiplier *= 1.15f;
                    ExtraRareWeight += 10f;
                    ExtraEpicWeight += 8f;
                    RouteGrantBossExtraOffer = true;
                    break;
            }
        }

        public static RouteModifier ParseRoute(string value)
        {
            if (string.IsNullOrEmpty(value)) return RouteModifier.Normal;
            return System.Enum.TryParse(value, out RouteModifier parsed) ? parsed : RouteModifier.Normal;
        }

        public static ChallengePackId ParsePack(string value)
        {
            if (string.IsNullOrEmpty(value)) return ChallengePackId.None;
            return System.Enum.TryParse(value, out ChallengePackId parsed) ? parsed : ChallengePackId.None;
        }
    }
}
