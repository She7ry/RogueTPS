using System.Collections.Generic;
using UnityEngine;

namespace RogueTPS.Upgrades
{
    public enum UpgradeEffect
    {
        Damage,
        FireRate,
        MaxHealth,
        MoveSpeed,
        CritChance,
        Multishot,
        LifeOnKill,
        /// <summary>武器卡：换一把枪，数值来自 WeaponCatalog。</summary>
        Weapon,
        /// <summary>条件型：生命比例低于阈值时增伤。</summary>
        LowHealthDamage,
        /// <summary>条件型：击杀后的一段时间内射速提升。</summary>
        KillFrenzy
    }

    /// <summary>稀有度：决定卡片颜色、标签，以及被抽到的权重。</summary>
    public enum UpgradeRarity
    {
        Common,
        Rare,
        Epic
    }

    public sealed class UpgradeDefinition
    {
        public string Title { get; }
        public string Description { get; }
        public UpgradeEffect Effect { get; }
        public float Value { get; }
        public UpgradeRarity Rarity { get; }

        /// <summary>作用范围：通用（换枪保留）/ 专有（绑定一种武器类别）。</summary>
        public UpgradeScope Scope { get; }

        /// <summary>专有卡绑定的武器类别；通用卡和武器卡是 Undefined。</summary>
        public WeaponType WeaponType { get; }

        /// <summary>最多能叠几张（0 = 无上限）。发牌过滤在冲刺 1 实现，这里只是数据。</summary>
        public int MaxStacks { get; }

        /// <summary>只有武器卡有值：选中后换到哪把枪。</summary>
        public WeaponDefinition Weapon { get; }

        /// <summary>这张是不是武器卡（判定候选里哪张是武器卡就用它）。</summary>
        public bool IsWeapon => Effect == UpgradeEffect.Weapon && Weapon != null;

        /// <summary>武器卡的模型名；不是武器卡时为 null。</summary>
        public string WeaponName => Weapon != null ? Weapon.Name : null;

        /// <summary>这张卡在指定类别的武器上是否生效：通用卡恒为 true，专有卡要类别相同。</summary>
        public bool AppliesTo(WeaponType type)
        {
            if (Scope != UpgradeScope.Exclusive) return true;
            return this.WeaponType != WeaponType.Undefined && this.WeaponType == type;
        }

        public UpgradeDefinition(string title, string description, UpgradeEffect effect, float value)
            : this(title, description, effect, value, UpgradeRarity.Common, null)
        {
        }

        public UpgradeDefinition(string title, string description, UpgradeEffect effect, float value, UpgradeRarity rarity)
            : this(title, description, effect, value, rarity, null)
        {
        }

        public UpgradeDefinition(string title, string description, UpgradeEffect effect, float value, UpgradeRarity rarity,
            WeaponDefinition weapon, UpgradeScope scope = UpgradeScope.General, WeaponType weaponType = WeaponType.Undefined,
            int maxStacks = 0)
        {
            Title = title;
            Description = description;
            Effect = effect;
            Value = value;
            Rarity = rarity;
            Weapon = weapon;
            Scope = scope;
            WeaponType = weaponType;
            MaxStacks = Mathf.Max(0, maxStacks);
        }

        /// <summary>专有卡工厂：绑定一种武器类别，换到别的类别时休眠、换回即恢复。</summary>
        public static UpgradeDefinition Exclusive(string title, string description, UpgradeEffect effect, float value,
            UpgradeRarity rarity, WeaponType weaponType, int maxStacks = 0)
        {
            if (weaponType == WeaponType.Undefined)
            {
                throw new System.ArgumentException("专有卡必须绑定一种武器类别（WeaponType.Undefined 不合法）。", nameof(weaponType));
            }

            return new UpgradeDefinition(title, description, effect, value, rarity, null,
                UpgradeScope.Exclusive, weaponType, maxStacks);
        }
    }

    /// <summary>全部可选增益。要加新增益，在这里加一条，再在 GameDirector.ApplyUpgrade 里加对应处理。</summary>
    public static class UpgradeCatalog
    {
        /// <summary>
        /// 稀有度权重：先按这里的权重抽稀有度，再在同稀有度的候选里等概率抽一张。
        /// 改成 0 表示这个稀有度不出现。数值由策划调。
        /// </summary>
        public static readonly Dictionary<UpgradeRarity, float> RarityWeights = new Dictionary<UpgradeRarity, float>
        {
            { UpgradeRarity.Common, 60f },
            { UpgradeRarity.Rare, 30f },
            { UpgradeRarity.Epic, 10f },
        };

        /// <summary>全部候选：现有 7 条增益 + 2 条条件型增益 + 14 张武器卡。</summary>
        public static readonly IReadOnlyList<UpgradeDefinition> All = BuildAll();

        public static float GetWeight(UpgradeRarity rarity)
        {
            return RarityWeights.TryGetValue(rarity, out float weight) ? Mathf.Max(0f, weight) : 0f;
        }

        /// <summary>按模型名找对应的武器卡实例（重掷和发牌时用它排除"当前已经拿着的枪"）。</summary>
        public static UpgradeDefinition FindWeaponCard(string weaponName)
        {
            if (string.IsNullOrEmpty(weaponName)) return null;
            for (int i = 0; i < All.Count; i++)
            {
                UpgradeDefinition candidate = All[i];
                if (candidate.IsWeapon && candidate.WeaponName == weaponName) return candidate;
            }
            return null;
        }

        /// <summary>同一稀有度内专有卡的抽取权重倍数（R4）。</summary>
        public const float ExclusiveWeightMultiplier = 2f;

        /// <summary>按稀有度权重抽 count 张，不放回。</summary>
        public static List<UpgradeDefinition> PickRandom(int count)
        {
            return PickRandom(count, null, null);
        }

        /// <summary>
        /// 按稀有度权重抽 count 张，不放回；exclude 里的候选（按引用比较）本次不出现。
        /// 池子里凑不够时返回的数量会少于 count。
        /// </summary>
        public static List<UpgradeDefinition> PickRandom(int count, IReadOnlyList<UpgradeDefinition> exclude)
        {
            var filter = new OfferFilter { Exclude = exclude };
            return PickRandom(count, filter, null);
        }

        /// <summary>
        /// 按稀有度权重抽 count 张，不放回；filter 负责过滤（排除、类别、叠满、只要 Buff），
        /// source 为空时用正式卡池。池子里凑不够时返回的数量会少于 count。
        /// </summary>
        public static List<UpgradeDefinition> PickRandom(int count, OfferFilter filter, IReadOnlyList<UpgradeDefinition> source)
        {
            IReadOnlyList<UpgradeDefinition> candidates = source ?? All;

            var pool = new List<UpgradeDefinition>();
            for (int i = 0; i < candidates.Count; i++)
            {
                UpgradeDefinition candidate = candidates[i];
                if (filter != null && !filter.Allows(candidate)) continue;
                if (GetWeight(candidate.Rarity) <= 0f) continue;
                pool.Add(candidate);
            }

            var result = new List<UpgradeDefinition>();
            for (int i = 0; i < count && pool.Count > 0; i++)
            {
                int index = PickWeightedIndex(pool);
                result.Add(pool[index]);
                pool.RemoveAt(index);
            }
            return result;
        }

        /// <summary>先按稀有度权重选稀有度，再在这个稀有度剩下的候选里等概率选一张。</summary>
        private static int PickWeightedIndex(List<UpgradeDefinition> pool)
        {
            // 池子里还剩哪些稀有度：每个稀有度只算一次权重，跟它下面有几张卡无关。
            var rarities = new List<UpgradeRarity>(3);
            var weights = new List<float>(3);
            for (int i = 0; i < pool.Count; i++)
            {
                UpgradeRarity rarity = pool[i].Rarity;
                if (rarities.Contains(rarity)) continue;
                float weight = GetWeight(rarity);
                if (weight <= 0f) continue;
                rarities.Add(rarity);
                weights.Add(weight);
            }

            // 一个稀有度都不剩时退回等概率，至少不让发牌卡住。
            if (rarities.Count == 0) return Random.Range(0, pool.Count);

            float total = 0f;
            for (int i = 0; i < weights.Count; i++) total += weights[i];

            UpgradeRarity chosen = rarities[rarities.Count - 1];
            float roll = Random.Range(0f, total);
            for (int i = 0; i < rarities.Count; i++)
            {
                chosen = rarities[i];
                roll -= weights[i];
                if (roll < 0f) break;
            }

            // 同稀有度内加权蓄水池（R4）：通用 1、专有 ×2；权重全为 1 时退化为原来的等概率。
            float weightTotal = 0f;
            int pick = -1;
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i].Rarity != chosen) continue;
                float w = pool[i].Scope == UpgradeScope.Exclusive ? ExclusiveWeightMultiplier : 1f;
                weightTotal += w;
                if (Random.value * weightTotal < w) pick = i;
            }
            return pick >= 0 ? pick : Random.Range(0, pool.Count);
        }

        private static IReadOnlyList<UpgradeDefinition> BuildAll()
        {
            var list = new List<UpgradeDefinition>
            {
                // —— 现有 7 条：标题、描述、效果、数值都没动，只补了稀有度和叠加上限（R4）——
                new UpgradeDefinition("火力强化", "伤害 +25%", UpgradeEffect.Damage, 0.25f, UpgradeRarity.Common, null, maxStacks: 0),
                new UpgradeDefinition("快速扳机", "射速 +20%", UpgradeEffect.FireRate, 0.2f, UpgradeRarity.Common, null, maxStacks: 6),
                new UpgradeDefinition("急救包", "生命上限 +25，并回满", UpgradeEffect.MaxHealth, 25f, UpgradeRarity.Common, null, maxStacks: 0),
                new UpgradeDefinition("轻装", "移动速度 +12%", UpgradeEffect.MoveSpeed, 0.12f, UpgradeRarity.Common, null, maxStacks: 4),
                new UpgradeDefinition("致命瞄准", "暴击率 +15%", UpgradeEffect.CritChance, 0.15f, UpgradeRarity.Rare, null, maxStacks: 6),
                new UpgradeDefinition("多重射击", "每次开火 +1 弹丸（霰弹类 +3），最多叠 2 层", UpgradeEffect.Multishot, 1f, UpgradeRarity.Rare, null, maxStacks: 2),
                new UpgradeDefinition("以战养战", "每次击杀回复 4 点生命", UpgradeEffect.LifeOnKill, 4f, UpgradeRarity.Rare, null, maxStacks: 4),

                // —— 条件型增益：条件判定在 ConditionalBuffs 里，阈值和时长是那里的字段 ——
                new UpgradeDefinition("背水一战",
                    $"生命低于 {ConditionalBuffs.DefaultLowHealthThreshold * 100f:0}% 时伤害 +40%",
                    UpgradeEffect.LowHealthDamage, 0.4f, UpgradeRarity.Rare, null, maxStacks: 2),
                new UpgradeDefinition("击杀狂热",
                    $"击杀后 {ConditionalBuffs.DefaultKillFrenzyDuration:0.#} 秒内射速 +35%",
                    UpgradeEffect.KillFrenzy, 0.35f, UpgradeRarity.Rare, null, maxStacks: 2),
            };

            // —— 武器卡：14 把枪各一张 ——
            for (int i = 0; i < WeaponCatalog.All.Count; i++)
            {
                list.Add(WeaponCatalog.CreateCard(WeaponCatalog.All[i]));
            }
            return list;
        }
    }
}
