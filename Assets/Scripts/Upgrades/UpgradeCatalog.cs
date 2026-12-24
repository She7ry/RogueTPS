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
        KillFrenzy,
        /// <summary>暴击伤害倍率加成（0.5 = 暴击倍率 +50%）。</summary>
        CritDamage,
        /// <summary>命中附带溅射：主值 = 溅射伤害比例；无溅射武器默认半径见 WeaponStatModel.DefaultSplashRadius。</summary>
        Splash,
        /// <summary>击杀时对周围敌人造成武器伤害的一部分。</summary>
        KillShockwave,
        /// <summary>造成伤害的一部分转化为生命。</summary>
        LifeSteal,
        /// <summary>护盾上限与当前护盾。</summary>
        Shield,
        /// <summary>受伤时反弹给最近敌人的伤害。</summary>
        Thorns,
        /// <summary>受到的伤害减免比例。</summary>
        Armor,
        /// <summary>击杀后短时间内的暴击率加成（可叠层）。</summary>
        HuntInstinct,
        /// <summary>连续命中同一目标时逐次增伤。</summary>
        Suppression,
        /// <summary>每层多重射击额外增加的弹丸数。</summary>
        PelletPerMultishot,
        /// <summary>当前武器改装等级 +1（Mk 等级，上限由 GameDirector.MaxWeaponLevel 控制）。</summary>
        WeaponUpgrade,
        /// <summary>击退冲量加成比例（震荡弹）。</summary>
        Knockback,
        /// <summary>散布修正（比例，可为负）：只改散布、不动射速；目前只作为「疾风装填」的次效果使用。</summary>
        Spread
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

        /// <summary>前置卡：Stacks 里已有这张卡且层数 &gt; 0 时才进候选；null = 无前置。</summary>
        public UpgradeDefinition Requires { get; }

        /// <summary>组合卡的第二条效果；SecondaryValue 为 0 表示没有（默认 Damage/0）。</summary>
        public UpgradeEffect SecondaryEffect { get; }

        /// <summary>组合卡第二效果的数值；0 = 无。</summary>
        public float SecondaryValue { get; }

        /// <summary>是否有第二效果。</summary>
        public bool HasSecondary => SecondaryValue != 0f;

        /// <summary>只有武器卡有值：选中后换到哪把枪。</summary>
        public WeaponDefinition Weapon { get; }

        /// <summary>这张是不是武器卡（判定候选里哪张是武器卡就用它）。</summary>
        public bool IsWeapon => Effect == UpgradeEffect.Weapon && Weapon != null;

        /// <summary>这张是不是武器改装卡（升当前武器的 Mk 等级）。</summary>
        public bool IsWeaponUpgrade => Effect == UpgradeEffect.WeaponUpgrade;

        /// <summary>武器类卡（换枪卡或改装卡）：发牌时占用每批的武器卡名额。</summary>
        public bool IsWeaponCard => IsWeapon || IsWeaponUpgrade;

        /// <summary>武器卡 / 改装卡对应的武器模型名；不是武器类卡时为 null。</summary>
        public string WeaponName => Weapon != null ? Weapon.Name : UpgradeTargetWeaponName;

        /// <summary>改装卡的目标武器模型名；不是改装卡时为 null。</summary>
        public string UpgradeTargetWeaponName { get; }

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
            int maxStacks = 0, UpgradeDefinition requires = null, UpgradeEffect secondaryEffect = UpgradeEffect.Damage,
            float secondaryValue = 0f, string upgradeTargetWeaponName = null)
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
            Requires = requires;
            SecondaryEffect = secondaryEffect;
            SecondaryValue = secondaryValue;
            UpgradeTargetWeaponName = upgradeTargetWeaponName;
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

        /// <summary>武器改装卡工厂：绑定一把枪，只有玩家正拿着它且未满级时才进候选。</summary>
        public static UpgradeDefinition WeaponUpgrade(string title, string description, string weaponName, UpgradeRarity rarity)
        {
            return new UpgradeDefinition(title, description, UpgradeEffect.WeaponUpgrade, 0f, rarity, null,
                UpgradeScope.General, WeaponType.Undefined, 0, null, UpgradeEffect.Damage, 0f, weaponName);
        }
    }

    /// <summary>全部可选增益。要加新增益，在这里加一条，再在 GameDirector.ApplyUpgrade 里加对应处理。</summary>
    public static class UpgradeCatalog
    {
        /// <summary>
        /// 稀有度权重：先按这里的权重抽稀有度，再在同稀有度的候选里等概率抽一张。
        /// 改成 0 表示这个稀有度不出现。Epic 的实际权重 = 这里的值 + 天赋加成（见 GetWeight）。
        /// </summary>
        public static readonly Dictionary<UpgradeRarity, float> RarityWeights = new Dictionary<UpgradeRarity, float>
        {
            { UpgradeRarity.Common, 60f },
            { UpgradeRarity.Rare, 30f },
            { UpgradeRarity.Epic, 10f },
        };

        /// <summary>全部候选：基础 Buff、条件型 Buff、构筑卡（S4）、14 张武器卡与 14 张改装卡。</summary>
        public static readonly IReadOnlyList<UpgradeDefinition> All = BuildAll();

        /// <summary>天赋对 Epic 权重的加成（0 = 无加成）。每局开始由 ResetRarityBonuses 清零。</summary>
        private static float _epicWeightBonus;

        /// <summary>幸运骰等天赋改 Epic 权重用的加成；undefined = 不改。</summary>
        public static void SetEpicWeightBonus(float bonus)
        {
            _epicWeightBonus = Mathf.Max(0f, bonus);
        }

        /// <summary>清掉所有稀有度权重加成（新一局开始时调用）。</summary>
        public static void ResetRarityBonuses()
        {
            _epicWeightBonus = 0f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _epicWeightBonus = 0f;
        }

        public static float GetWeight(UpgradeRarity rarity)
        {
            if (!RarityWeights.TryGetValue(rarity, out float weight)) return 0f;
            if (rarity == UpgradeRarity.Epic) weight += _epicWeightBonus;
            return Mathf.Max(0f, weight);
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

        /// <summary>按模型名找对应的武器改装卡实例；找不到返回 null。</summary>
        public static UpgradeDefinition FindWeaponUpgradeCard(string weaponName)
        {
            if (string.IsNullOrEmpty(weaponName)) return null;
            for (int i = 0; i < All.Count; i++)
            {
                UpgradeDefinition candidate = All[i];
                if (candidate.IsWeaponUpgrade && candidate.UpgradeTargetWeaponName == weaponName) return candidate;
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
        /// 按稀有度权重抽 count 张，不放回；filter 负责过滤（排除、类别、叠满、前置、武器卡数量上限、只要 Buff），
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
            int weaponPicked = 0;
            for (int i = 0; i < count && pool.Count > 0; i++)
            {
                // 武器类卡数量上限：达到上限后把剩下武器类卡从池子里剔除，剩余名额只抽 Buff。
                if (filter != null && filter.MaxWeaponCards >= 0 && weaponPicked >= filter.MaxWeaponCards)
                {
                    pool.RemoveAll(card => card.IsWeaponCard);
                    if (pool.Count == 0) break;
                }

                int index = PickWeightedIndex(pool);
                UpgradeDefinition picked = pool[index];
                result.Add(picked);
                pool.RemoveAt(index);
                if (picked.IsWeaponCard) weaponPicked++;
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
            // 前置卡先建出来，后面新卡按引用挂 Requires。
            var critChance = new UpgradeDefinition("致命瞄准", "暴击率 +15%", UpgradeEffect.CritChance, 0.15f, UpgradeRarity.Rare, null, maxStacks: 6);
            var multishot = new UpgradeDefinition("多重射击", "每次开火 +1 弹丸（霰弹类 +3），最多叠 2 层", UpgradeEffect.Multishot, 1f, UpgradeRarity.Rare, null, maxStacks: 2);
            var splash = new UpgradeDefinition("高爆弹头", "命中附带 2.5 m 溅射（35% 伤害）", UpgradeEffect.Splash, 0.35f, UpgradeRarity.Epic, null, maxStacks: 2);
            var lifeSteal = new UpgradeDefinition("嗜血", "造成伤害的 6% 转化为生命", UpgradeEffect.LifeSteal, 0.06f, UpgradeRarity.Rare, null, maxStacks: 3);
            var shield = new UpgradeDefinition("能量护盾", "护盾 +40，脱战 4 秒后每秒回复 10 点", UpgradeEffect.Shield, 40f, UpgradeRarity.Epic, null, maxStacks: 2);

            var list = new List<UpgradeDefinition>
            {
                // —— 现有 7 条：标题、描述、效果、数值都没动，只补了稀有度和叠加上限（R4）——
                new UpgradeDefinition("火力强化", "伤害 +25%", UpgradeEffect.Damage, 0.25f, UpgradeRarity.Common, null, maxStacks: 0),
                new UpgradeDefinition("快速扳机", "射速 +20%", UpgradeEffect.FireRate, 0.2f, UpgradeRarity.Common, null, maxStacks: 6),
                new UpgradeDefinition("急救包", "生命上限 +25，并回满", UpgradeEffect.MaxHealth, 25f, UpgradeRarity.Common, null, maxStacks: 0),
                new UpgradeDefinition("轻装", "移动速度 +12%", UpgradeEffect.MoveSpeed, 0.12f, UpgradeRarity.Common, null, maxStacks: 4),
                critChance,
                multishot,
                new UpgradeDefinition("以战养战", "每次击杀回复 4 点生命", UpgradeEffect.LifeOnKill, 4f, UpgradeRarity.Rare, null, maxStacks: 4),

                // —— 条件型增益：条件判定在 ConditionalBuffs 里，阈值和时长是那里的字段 ——
                new UpgradeDefinition("背水一战",
                    $"生命低于 {ConditionalBuffs.DefaultLowHealthThreshold * 100f:0}% 时伤害 +40%",
                    UpgradeEffect.LowHealthDamage, 0.4f, UpgradeRarity.Rare, null, maxStacks: 2),
                new UpgradeDefinition("击杀狂热",
                    $"击杀后 {ConditionalBuffs.DefaultKillFrenzyDuration:0.#} 秒内射速 +35%",
                    UpgradeEffect.KillFrenzy, 0.35f, UpgradeRarity.Rare, null, maxStacks: 2),

                // —— 冲刺 4 新构筑卡（17 张）——
                new UpgradeDefinition("处决", "暴击伤害 +50%", UpgradeEffect.CritDamage, 0.5f, UpgradeRarity.Rare, null,
                    maxStacks: 2, requires: critChance),
                new UpgradeDefinition("猎杀本能", "击杀后 3 秒内暴击率 +15%，最多叠 3 层", UpgradeEffect.HuntInstinct, 0.15f, UpgradeRarity.Rare, null,
                    maxStacks: 1),
                // 散布修正放在次效果里：射速效果本身不再附带降散布，否则「快速扳机」「枪林弹雨」会超出描述变强。
                new UpgradeDefinition("疾风装填", "射速 +25%，散布 −25%", UpgradeEffect.FireRate, 0.25f, UpgradeRarity.Rare, null,
                    maxStacks: 2, secondaryEffect: UpgradeEffect.Spread, secondaryValue: -0.25f),
                new UpgradeDefinition("弹幕风暴", "每层多重射击额外 +1 弹丸（霰弹 +2）", UpgradeEffect.PelletPerMultishot, 1f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requires: multishot),
                new UpgradeDefinition("压制", "连续命中同一敌人每次 +8% 伤害，最多 5 层，换目标重置", UpgradeEffect.Suppression, 0.08f, UpgradeRarity.Epic, null,
                    maxStacks: 1),
                splash,
                new UpgradeDefinition("冲击波", "击杀时对 4 m 内其他敌人造成 30% 武器伤害", UpgradeEffect.KillShockwave, 0.3f, UpgradeRarity.Epic, null,
                    maxStacks: 2),
                new UpgradeDefinition("震荡弹", "击退 +80%", UpgradeEffect.Knockback, 0.8f, UpgradeRarity.Common, null,
                    maxStacks: 3),
                lifeSteal,
                shield,
                new UpgradeDefinition("荆棘", "受伤时对 2.5 m 内最近的敌人造成 15 点伤害", UpgradeEffect.Thorns, 15f, UpgradeRarity.Rare, null,
                    maxStacks: 2),
                new UpgradeDefinition("不屈", "受到的伤害 −10%", UpgradeEffect.Armor, 0.10f, UpgradeRarity.Common, null,
                    maxStacks: 3),
                // 组合卡：主效果 + SecondaryEffect/SecondaryValue。次效果与主效果同为 Splash / Shield 时，
                // 次效果分别表示「溅射半径加成（米）」与「护盾回复延迟减少（秒）」，其余按普通效果应用。
                new UpgradeDefinition("枪林弹雨", "射速 +25%，多重射击 +1", UpgradeEffect.FireRate, 0.25f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requires: multishot, secondaryEffect: UpgradeEffect.Multishot, secondaryValue: 1f),
                new UpgradeDefinition("爆破专家", "溅射范围 +1.5 m，溅射比例 +20%", UpgradeEffect.Splash, 0.2f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requires: splash, secondaryEffect: UpgradeEffect.Splash, secondaryValue: 1.5f),
                new UpgradeDefinition("猎手终结", "暴击率 +15%，暴击伤害 +50%", UpgradeEffect.CritChance, 0.15f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requires: critChance, secondaryEffect: UpgradeEffect.CritDamage, secondaryValue: 0.5f),
                new UpgradeDefinition("不朽意志", "护盾 +40，护盾回复延迟 −1 秒", UpgradeEffect.Shield, 40f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requires: shield, secondaryEffect: UpgradeEffect.Shield, secondaryValue: 1f),
                new UpgradeDefinition("狂血", "吸血 +4%，击杀回血 +4", UpgradeEffect.LifeSteal, 0.04f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requires: lifeSteal, secondaryEffect: UpgradeEffect.LifeOnKill, secondaryValue: 4f),
            };

            // —— 武器卡：14 把枪各一张 ——
            for (int i = 0; i < WeaponCatalog.All.Count; i++)
            {
                list.Add(WeaponCatalog.CreateCard(WeaponCatalog.All[i]));
            }

            // —— 武器改装卡：14 把枪各一张（改当前武器 Mk 等级）——
            for (int i = 0; i < WeaponCatalog.All.Count; i++)
            {
                list.Add(WeaponCatalog.CreateUpgradeCard(WeaponCatalog.All[i]));
            }
            return list;
        }
    }
}
