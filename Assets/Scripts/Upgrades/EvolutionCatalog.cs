using System.Collections.Generic;

namespace RogueTPS.Upgrades
{
    /// <summary>
    /// 一张双卡进化配方：材料 A 若干层 + 材料 B 若干层 → 进化卡。
    /// 材料按标题延迟解析到 UpgradeCatalog 的静态实例，保证和 RunState.Stacks 的引用键一致。
    /// </summary>
    public sealed class EvolutionRecipe
    {
        public string Id { get; }
        public UpgradeDefinition Card { get; }
        public string MaterialTitleA { get; }
        public int StacksA { get; }
        public string MaterialTitleB { get; }
        public int StacksB { get; }

        /// <summary>解析后的材料卡实例（首次查询时绑定）。</summary>
        public UpgradeDefinition MaterialA { get; private set; }
        public UpgradeDefinition MaterialB { get; private set; }

        public EvolutionRecipe(string id, UpgradeDefinition card, string materialTitleA, int stacksA, string materialTitleB, int stacksB)
        {
            Id = id;
            Card = card;
            MaterialTitleA = materialTitleA;
            StacksA = stacksA;
            MaterialTitleB = materialTitleB;
            StacksB = stacksB;
        }

        internal void Bind()
        {
            if (MaterialA != null && MaterialB != null) return;
            MaterialA = UpgradeCatalog.FindByTitle(MaterialTitleA);
            MaterialB = UpgradeCatalog.FindByTitle(MaterialTitleB);
        }

        /// <summary>材料是否满足且尚未拥有该进化卡。</summary>
        public bool IsSatisfied(IReadOnlyDictionary<UpgradeDefinition, int> stacks)
        {
            if (stacks == null) return false;
            Bind();
            if (MaterialA == null || MaterialB == null) return false;
            if (GetStacks(stacks, Card) > 0) return false;
            return GetStacks(stacks, MaterialA) >= StacksA && GetStacks(stacks, MaterialB) >= StacksB;
        }

        /// <summary>当前已凑齐的材料总层数（用于多个配方同时满足时选更接近成型的那个）。</summary>
        public int MaterialTotal(IReadOnlyDictionary<UpgradeDefinition, int> stacks)
        {
            if (stacks == null) return 0;
            Bind();
            if (MaterialA == null || MaterialB == null) return 0;
            return GetStacks(stacks, MaterialA) + GetStacks(stacks, MaterialB);
        }

        private static int GetStacks(IReadOnlyDictionary<UpgradeDefinition, int> stacks, UpgradeDefinition card)
        {
            if (card == null) return 0;
            return stacks.TryGetValue(card, out int value) ? value : 0;
        }
    }

    /// <summary>
    /// 双卡进化配方表（B3，首批 8 个）。所有进化卡是静态实例，会注册进 UpgradeCatalog.All，
    /// 但普通随机发牌通过 UpgradeDefinition.IsEvolution 排除，只允许发牌注入逻辑放出。
    /// </summary>
    public static class EvolutionCatalog
    {
        public static readonly EvolutionRecipe StarRainRecipe;
        public static readonly EvolutionRecipe WeaknessBreakRecipe;
        public static readonly EvolutionRecipe BloodWaveRecipe;
        public static readonly EvolutionRecipe MetalStormRecipe;
        public static readonly EvolutionRecipe ReflectionFieldRecipe;
        public static readonly EvolutionRecipe BerserkerBloodRecipe;
        public static readonly EvolutionRecipe StormEyeRecipe;
        public static readonly EvolutionRecipe ShieldBurstRecipe;

        public static readonly IReadOnlyList<EvolutionRecipe> Recipes;
        public static readonly IReadOnlyList<UpgradeDefinition> Cards;

        static EvolutionCatalog()
        {
            UpgradeDefinition starRain = UpgradeDefinition.Evolution(
                "霰裂星雨",
                "材料：多重射击 ×2 + 高爆弹头 ×1\n每颗直击弹丸在命中点产生 1.2 米小溅射，造成本次直击伤害 25%（同一目标单次开火最多受 1 次星雨溅射）",
                UpgradeEffect.EvolutionStarRain);
            UpgradeDefinition weaknessBreak = UpgradeDefinition.Evolution(
                "弱点崩解",
                "材料：致命瞄准 ×2 + 处决 ×1\n暴击时在目标位置炸开 3 枚破片，每枚对 3.5 米内其他敌人造成 60% 单发伤害（无其他敌人时额外对原目标补 1 枚）",
                UpgradeEffect.EvolutionWeaknessBreak);
            UpgradeDefinition bloodWave = UpgradeDefinition.Evolution(
                "血潮震荡",
                "材料：嗜血 ×1 + 冲击波 ×2\n冲击波范围 4 米 → 7 米；冲击波每命中 1 个敌人回复 1.5 生命（单次击杀上限 12）",
                UpgradeEffect.EvolutionBloodWave);
            UpgradeDefinition metalStorm = UpgradeDefinition.Evolution(
                "金属风暴",
                "材料：压制 ×1 + 弹幕风暴 ×1\n压制最大层数 5 → 12；每层压制额外提供 +4% 射速（满层 +48%）",
                UpgradeEffect.EvolutionMetalStorm);
            UpgradeDefinition reflectionField = UpgradeDefinition.Evolution(
                "反震力场",
                "材料：能量护盾 ×1 + 荆棘 ×1\n护盾 > 0 时荆棘范围 2.5 米 → 6 米，伤害改为 250% 武器单发伤害并命中范围内所有敌人",
                UpgradeEffect.EvolutionReflectionField);
            UpgradeDefinition berserkerBlood = UpgradeDefinition.Evolution(
                "狂战士之血",
                "材料：背水一战 ×1 + 狂血 ×1\n背水一战阈值 35% → 50%；生命低于阈值时每秒回复 2% 最大生命",
                UpgradeEffect.EvolutionBerserkerBlood);
            UpgradeDefinition stormEye = UpgradeDefinition.Evolution(
                "风暴之眼",
                "材料：快速扳机 ×4 + 击杀狂热 ×2\n击杀狂热持续 3 秒 → 6 秒；狂热期间移速 +15%，每次击杀额外延长 0.5 秒（上限 6 秒）",
                UpgradeEffect.EvolutionStormEye);
            UpgradeDefinition shieldBurst = UpgradeDefinition.Evolution(
                "爆裂护盾",
                "材料：急救包 ×2 + 不屈 ×2\n满血时溢出的治疗 100% 转化为护盾；护盾被打破时释放 6 米冰爆，造成 250% 伤害并减速 2 秒（冷却 5 秒）",
                UpgradeEffect.EvolutionShieldBurst);

            StarRainRecipe = new EvolutionRecipe("star_rain", starRain, "多重射击", 2, "高爆弹头", 1);
            WeaknessBreakRecipe = new EvolutionRecipe("weakness_break", weaknessBreak, "致命瞄准", 2, "处决", 1);
            BloodWaveRecipe = new EvolutionRecipe("blood_wave", bloodWave, "嗜血", 1, "冲击波", 2);
            MetalStormRecipe = new EvolutionRecipe("metal_storm", metalStorm, "压制", 1, "弹幕风暴", 1);
            ReflectionFieldRecipe = new EvolutionRecipe("reflection_field", reflectionField, "能量护盾", 1, "荆棘", 1);
            BerserkerBloodRecipe = new EvolutionRecipe("berserker_blood", berserkerBlood, "背水一战", 1, "狂血", 1);
            StormEyeRecipe = new EvolutionRecipe("storm_eye", stormEye, "快速扳机", 4, "击杀狂热", 2);
            ShieldBurstRecipe = new EvolutionRecipe("shield_burst", shieldBurst, "急救包", 2, "不屈", 2);

            Recipes = new List<EvolutionRecipe>
            {
                StarRainRecipe,
                WeaknessBreakRecipe,
                BloodWaveRecipe,
                MetalStormRecipe,
                ReflectionFieldRecipe,
                BerserkerBloodRecipe,
                StormEyeRecipe,
                ShieldBurstRecipe,
            };

            var cards = new List<UpgradeDefinition>(Recipes.Count);
            for (int i = 0; i < Recipes.Count; i++) cards.Add(Recipes[i].Card);
            Cards = cards;
        }

        /// <summary>按 ID 找配方；找不到返回 null。</summary>
        public static EvolutionRecipe FindRecipe(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Recipes.Count; i++)
            {
                if (Recipes[i].Id == id) return Recipes[i];
            }
            return null;
        }

        /// <summary>按进化卡找配方；不是进化卡返回 null。</summary>
        public static EvolutionRecipe FindRecipeForCard(UpgradeDefinition card)
        {
            if (card == null) return null;
            for (int i = 0; i < Recipes.Count; i++)
            {
                if (ReferenceEquals(Recipes[i].Card, card)) return Recipes[i];
            }
            return null;
        }

        /// <summary>
        /// 从当前满足材料且尚未获得的配方里挑 1 个：材料总层数更高者优先，并列随机。
        /// 没有可用的返回 null。
        /// </summary>
        public static UpgradeDefinition PickAvailable(IReadOnlyDictionary<UpgradeDefinition, int> stacks)
        {
            if (stacks == null) return null;

            EvolutionRecipe best = null;
            int bestTotal = -1;
            int ties = 0;
            for (int i = 0; i < Recipes.Count; i++)
            {
                EvolutionRecipe recipe = Recipes[i];
                if (!recipe.IsSatisfied(stacks)) continue;

                int total = recipe.MaterialTotal(stacks);
                if (total > bestTotal)
                {
                    best = recipe;
                    bestTotal = total;
                    ties = 1;
                }
                else if (total == bestTotal)
                {
                    ties++;
                    if (UnityEngine.Random.Range(0, ties) == 0) best = recipe;
                }
            }
            return best != null ? best.Card : null;
        }
    }
}
