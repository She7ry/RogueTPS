using System.Collections.Generic;
using RogueTPS.Progression;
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
        Spread,
        /// <summary>步枪专有：连续命中同一敌人叠层增伤（步枪聚焦）。</summary>
        RifleFocus,
        /// <summary>手枪专有：击杀后下一枪的第 1 个弹丸必定暴击（快速拔枪）。</summary>
        RapidDraw,
        /// <summary>霰弹专有：每层弹丸 +2、散布 +1°（双管齐发）。</summary>
        DoubleBarrel,
        /// <summary>近战专有：挥击弧与单次挥击命中上限加成（横扫千军）。</summary>
        WideSweep,
        /// <summary>狙击专有：穿透 +1、穿透伤害保留率提升（贯穿弹）。</summary>
        PiercingRound,
        /// <summary>通用：每波开始额外增援悬赏蜂群（血猎悬赏）。</summary>
        BountyHunt,
        /// <summary>爆炸专有：溅射半径、溅射比例与直击伤害加成（温压弹头）。</summary>
        Thermobaric,
        /// <summary>爆炸专有：爆炸时分裂 3 颗不递归的子弹（子母弹头）。</summary>
        ClusterBomb,
        /// <summary>爆炸专有：爆炸击退与减速（爆燃冲击）。</summary>
        BlastSlow,
        /// <summary>通用：冲刺结束位置释放冲击波（残影冲击）。</summary>
        DashShockwave,
        /// <summary>通用：冲刺路径留下火团（火油轨迹）。</summary>
        DashFireTrail,
        /// <summary>通用：冲刺后短时间射速与暴击加成（灵动扳机）。</summary>
        DashTrigger,
        /// <summary>通用：冲刺后短时间击杀恢复冲刺充能（以战续行）。</summary>
        DashRenewal,
        /// <summary>通用：解锁空中额外跳跃（轻盈二段跳）。</summary>
        DoubleJump,
        /// <summary>装备卡：获得 / 替换 / 升星主动装备（层数 = 星级）。</summary>
        Equipment,
        /// <summary>通用：主动装备冷却缩减（超频电容）。</summary>
        EquipmentCooldown,
        /// <summary>通用：主动装备最大充能层数 +1（备用电池）。</summary>
        EquipmentMaxCharge,
        /// <summary>通用：主动装备冷却就绪自动释放，但输出 -20%（自动释放协议）。</summary>
        EquipmentAutoRelease,
        /// <summary>通用：子弹直击附加灼烧（烈焰弹头）。</summary>
        FireBullet,
        /// <summary>通用：命中附加寒霜层数（寒霜弹头）。</summary>
        FrostBullet,
        /// <summary>通用：命中概率触发连锁闪电（雷霆弹头）。</summary>
        ThunderBullet,
        /// <summary>通用：所有元素异常与反应伤害加成（元素增幅）。</summary>
        ElementalAmplify,
        /// <summary>通用：连锁闪电跳跃数与距离加成（连锁引雷）。</summary>
        ChainLightningUpgrade,
        /// <summary>通用：元素反应范围与伤害加成（反应炉心）。</summary>
        ReactorCore,
        /// <summary>专有：手枪连续命中同一目标提升射速（致命连点）。</summary>
        PistolTempo,
        /// <summary>专有：霰弹近距命中减速与击退加成（近身威慑）。</summary>
        CloseDeterrent,
        /// <summary>专有：近战击杀回复生命（收刀回气）。</summary>
        MeleeRecover,
        /// <summary>专有：狙击静止后增伤且零散布（屏息定点）。</summary>
        SteadyAim,
        /// <summary>双卡进化：霰裂星雨。</summary>
        EvolutionStarRain,
        /// <summary>双卡进化：弱点崩解。</summary>
        EvolutionWeaknessBreak,
        /// <summary>双卡进化：血潮震荡。</summary>
        EvolutionBloodWave,
        /// <summary>双卡进化：金属风暴。</summary>
        EvolutionMetalStorm,
        /// <summary>双卡进化：反震力场。</summary>
        EvolutionReflectionField,
        /// <summary>双卡进化：狂战士之血。</summary>
        EvolutionBerserkerBlood,
        /// <summary>双卡进化：风暴之眼。</summary>
        EvolutionStormEye,
        /// <summary>双卡进化：爆裂护盾。</summary>
        EvolutionShieldBurst,
        /// <summary>展示用：核心异能三选一卡片（不进入普通卡池/层数字典）。</summary>
        CoreRelic,

        // —— B6 召唤与炮台流派 ——
        /// <summary>召唤环绕浮游无人机（每层 1 架，上限 3）。</summary>
        SummonDrone,
        /// <summary>每波自动部署机枪炮台（每层 1 座，上限 2）。</summary>
        SummonTurret,
        /// <summary>所有召唤物与主动装备伤害/攻速强化。</summary>
        SummonEmpower,
        /// <summary>召唤物击杀触发回血与装备冷却缩减。</summary>
        SummonResonance,

        // —— C3 弹匣与换弹 ——
        MagExtend,
        MagReloadSpeed,
        LastRound,
        TacticalReload,
        ReloadStorm,

        // —— C4 武器超频改造（特殊展示卡，不进普通随机池、不进 Stacks） ——
        WeaponOverclock,

        // —— F3 月相 / 诅咒卡 ——
        CursedGlass,
        CursedStoneShoulder,
        CursedLightShoulder,
        CursedBloodThirst,
        CursedBloodBoil,
        CursedHeavySight,
        CursedGreedCore,
        CursedRetaliate,
        CursedAllIn,
        CursedOverdrive,

        // —— F4 角色专属觉醒卡（SpecialId 标识具体觉醒效果） ——
        ArchetypeAwakening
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

        /// <summary>流派标签（如 crit / splash / multishot / dash / equipment）：仅用于同稀有度内软定向加权，空 = 不参与。</summary>
        public string Tag { get; }

        /// <summary>只有装备卡有值：选中后获得 / 替换 / 升星哪件主动装备。</summary>
        public EquipmentDefinition Equipment { get; }

        /// <summary>这张是不是装备卡（三选一单独占装备名额，不进普通 Buff 池）。</summary>
        public bool IsEquipment => Effect == UpgradeEffect.Equipment && Equipment != null;

        /// <summary>前置条件：玩家当前必须持有主动装备才进候选（如「自动释放协议」）。</summary>
        public bool RequiresEquipment { get; }

        /// <summary>是不是双卡进化卡：随机发牌永远排除，只能由进化注入放进取舍。</summary>
        public bool IsEvolution { get; }

        /// <summary>前置条件：需要同时持有至少两种不同元素卡（反应炉心）。</summary>
        public bool RequiresTwoElements { get; }

        /// <summary>是不是核心异能展示卡（不进普通卡池、不进 Stacks）。</summary>
        public bool IsCoreRelic => Effect == UpgradeEffect.CoreRelic;

        /// <summary>是不是月相 / 诅咒卡（F3）：默认不进普通随机池，只由低概率替换或特殊规则注入。</summary>
        public bool IsCursed { get; }

        /// <summary>是不是角色专属觉醒卡（F4）：只由觉醒三选一发放。</summary>
        public bool IsAwakening { get; }

        /// <summary>是不是武器超频改造卡（C4）：特殊展示卡，选择后写入 RunState.OverclockKeys。</summary>
        public bool IsOverclock { get; }

        /// <summary>特殊标识：超频 ID / 觉醒 ID / 诅咒 ID 等；普通卡为 null。</summary>
        public string SpecialId { get; }

        /// <summary>专属角色 ID（F4）；空 = 通用。</summary>
        public string ArchetypeId { get; }

        /// <summary>超频改造卡绑定的武器模型名；不是超频卡时为 null。</summary>
        public string OverclockWeaponName { get; }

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
            float secondaryValue = 0f, string upgradeTargetWeaponName = null, string tag = null,
            EquipmentDefinition equipment = null, bool requiresEquipment = false,
            bool isEvolution = false, bool requiresTwoElements = false,
            bool isCursed = false, bool isAwakening = false, string specialId = null, string archetypeId = null,
            bool isOverclock = false, string overclockWeaponName = null)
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
            Tag = string.IsNullOrEmpty(tag) ? null : tag;
            Equipment = equipment;
            RequiresEquipment = requiresEquipment;
            IsEvolution = isEvolution;
            RequiresTwoElements = requiresTwoElements;
            IsCursed = isCursed;
            IsAwakening = isAwakening;
            IsOverclock = isOverclock;
            SpecialId = string.IsNullOrEmpty(specialId) ? null : specialId;
            ArchetypeId = string.IsNullOrEmpty(archetypeId) ? null : archetypeId;
            OverclockWeaponName = string.IsNullOrEmpty(overclockWeaponName) ? null : overclockWeaponName;
        }

        /// <summary>进化卡工厂：史诗品质、唯一、通用作用域、IsEvolution = true（不进随机池）。</summary>
        public static UpgradeDefinition Evolution(string title, string description, UpgradeEffect effect)
        {
            return new UpgradeDefinition(title, description, effect, 1f, UpgradeRarity.Epic, null,
                UpgradeScope.General, WeaponType.Undefined, maxStacks: 1, tag: "evolution", isEvolution: true);
        }

        /// <summary>专有卡工厂：绑定一种武器类别，换到别的类别时休眠、换回即恢复。</summary>
        public static UpgradeDefinition Exclusive(string title, string description, UpgradeEffect effect, float value,
            UpgradeRarity rarity, WeaponType weaponType, int maxStacks = 0, string tag = null)
        {
            if (weaponType == WeaponType.Undefined)
            {
                throw new System.ArgumentException("专有卡必须绑定一种武器类别（WeaponType.Undefined 不合法）。", nameof(weaponType));
            }

            return new UpgradeDefinition(title, description, effect, value, rarity, null,
                UpgradeScope.Exclusive, weaponType, maxStacks, tag: tag);
        }

        /// <summary>武器改装卡工厂：绑定一把枪，只有玩家正拿着它且未满级时才进候选。</summary>
        public static UpgradeDefinition WeaponUpgrade(string title, string description, string weaponName, UpgradeRarity rarity)
        {
            return new UpgradeDefinition(title, description, UpgradeEffect.WeaponUpgrade, 0f, rarity, null,
                UpgradeScope.General, WeaponType.Undefined, 0, null, UpgradeEffect.Damage, 0f, weaponName);
        }

        /// <summary>月相 / 诅咒卡工厂（F3）：写入 All 供 RunState 引用，但默认排除在普通随机池外。</summary>
        public static UpgradeDefinition Cursed(string title, string description, UpgradeEffect effect, float value,
            UpgradeRarity rarity, int maxStacks, string specialId = null, string tag = "cursed")
        {
            return new UpgradeDefinition(title, description, effect, value, rarity, null,
                UpgradeScope.General, WeaponType.Undefined, maxStacks, null, UpgradeEffect.Damage, 0f, null, tag,
                null, false, false, false, true, false, specialId, null, false, null);
        }

        /// <summary>角色觉醒卡工厂（F4）：绑定所属角色，只由觉醒三选一发放。</summary>
        public static UpgradeDefinition Awakening(string title, string description, string archetypeId, string awakeningId,
            float value = 1f)
        {
            return new UpgradeDefinition(title, description, UpgradeEffect.ArchetypeAwakening, value, UpgradeRarity.Epic, null,
                UpgradeScope.General, WeaponType.Undefined, 1, null, UpgradeEffect.Damage, 0f, null, "awakening",
                null, false, false, false, false, true, awakeningId, archetypeId, false, null);
        }

        /// <summary>武器超频改造卡工厂（C4）：绑定一把枪，选择后写入 RunState.OverclockKeys。</summary>
        public static UpgradeDefinition Overclock(string title, string description, string weaponName, string overclockId)
        {
            return new UpgradeDefinition(title, description, UpgradeEffect.WeaponOverclock, 1f, UpgradeRarity.Epic, null,
                UpgradeScope.General, WeaponType.Undefined, 1, null, UpgradeEffect.Damage, 0f, null, "overclock",
                null, false, false, false, false, false, overclockId, null, true, weaponName);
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

        /// <summary>全部候选：基础 Buff、条件型 Buff、构筑卡（S4）、专有卡与冲刺卡、14 张武器卡与 14 张改装卡。</summary>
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
            if (rarity == UpgradeRarity.Rare) weight += RogueTPS.Progression.RunModifiers.ExtraRareWeight;
            if (rarity == UpgradeRarity.Epic)
            {
                weight += _epicWeightBonus + RogueTPS.Progression.RunModifiers.ExtraEpicWeight;
            }
            return Mathf.Max(0f, weight);
        }

        /// <summary>按 SpecialId 找卡（觉醒 / 超频 / 月相等特殊卡）；找不到返回 null。</summary>
        public static UpgradeDefinition FindBySpecialId(string specialId)
        {
            if (string.IsNullOrEmpty(specialId)) return null;
            for (int i = 0; i < All.Count; i++)
            {
                UpgradeDefinition candidate = All[i];
                if (candidate != null && candidate.SpecialId == specialId) return candidate;
            }
            return null;
        }

        /// <summary>月相卡池（F3）：只含 10 张 IsCursed 卡，供 6% 替换与祸福同箱抽取。</summary>
        public static IEnumerable<UpgradeDefinition> CursedCards
        {
            get
            {
                for (int i = 0; i < All.Count; i++)
                {
                    if (All[i] != null && All[i].IsCursed) yield return All[i];
                }
            }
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

        /// <summary>按标题找 Buff 卡实例（测试与特殊规则查静态卡引用用）；找不到返回 null。</summary>
        public static UpgradeDefinition FindByTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return null;
            for (int i = 0; i < All.Count; i++)
            {
                UpgradeDefinition candidate = All[i];
                if (candidate.Title == title) return candidate;
            }
            return null;
        }

        /// <summary>同一稀有度内专有卡的抽取权重倍数（R4）。</summary>
        public const float ExclusiveWeightMultiplier = 2f;

        /// <summary>按装备 ID 找对应的装备卡实例；找不到返回 null。</summary>
        public static UpgradeDefinition FindEquipmentCard(string equipmentId)
        {
            if (string.IsNullOrEmpty(equipmentId)) return null;
            for (int i = 0; i < All.Count; i++)
            {
                UpgradeDefinition candidate = All[i];
                if (candidate.IsEquipment && candidate.Equipment.Id == equipmentId) return candidate;
            }
            return null;
        }

        /// <summary>软定向判定：玩家已持有同一 Tag 的卡合计层数是否达到 2 层。</summary>
        public static bool MeetsTagSynergy(UpgradeDefinition card, IReadOnlyDictionary<UpgradeDefinition, int> stacks)
        {
            if (card == null || string.IsNullOrEmpty(card.Tag) || stacks == null) return false;
            int total = 0;
            foreach (var pair in stacks)
            {
                if (pair.Key != null && pair.Key.Tag == card.Tag) total += pair.Value;
            }
            return total >= 2;
        }

        /// <summary>卡片在同稀有度内的软定向权重倍率：未达 2 层或倍率 &lt;= 1 返回 1，达标返回倍率。</summary>
        public static float TagWeightMultiplierFor(UpgradeDefinition card,
            IReadOnlyDictionary<UpgradeDefinition, int> stacks, float softTagMultiplier)
        {
            if (softTagMultiplier <= 1f) return 1f;
            return MeetsTagSynergy(card, stacks) ? softTagMultiplier : 1f;
        }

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
            if (filter == null) filter = new OfferFilter();

            var pool = new List<UpgradeDefinition>();
            for (int i = 0; i < candidates.Count; i++)
            {
                UpgradeDefinition candidate = candidates[i];
                if (!filter.Allows(candidate)) continue;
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

                int index = PickWeightedIndex(pool, filter);
                UpgradeDefinition picked = pool[index];
                result.Add(picked);
                pool.RemoveAt(index);
                if (picked.IsWeaponCard) weaponPicked++;
            }
            return result;
        }

        /// <summary>
        /// 先按稀有度权重选稀有度，再在这个稀有度剩下的候选里按卡牌权重抽一张。
        /// 软定向只乘在第二段的同稀有度池里（专有 ×2 与流派 ×倍率相乘），第一段稀有度总权重保持不变，
        /// 否则流派标签会把 Epic 的实际出现率一起抬高。
        /// </summary>
        private static int PickWeightedIndex(List<UpgradeDefinition> pool, OfferFilter filter)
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

            // 同稀有度内加权蓄水池（R4）：通用 1、专有 ×2；流派软定向对已持有 ≥2 层同 Tag 的卡再乘倍率。
            float softMultiplier = filter != null ? filter.TagWeightMultiplier : 1f;
            IReadOnlyDictionary<UpgradeDefinition, int> stacks = filter != null ? filter.Stacks : null;
            float weightTotal = 0f;
            int pick = -1;
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i].Rarity != chosen) continue;
                float w = pool[i].Scope == UpgradeScope.Exclusive ? ExclusiveWeightMultiplier : 1f;
                w *= TagWeightMultiplierFor(pool[i], stacks, softMultiplier);
                weightTotal += w;
                if (Random.value * weightTotal < w) pick = i;
            }
            return pick >= 0 ? pick : Random.Range(0, pool.Count);
        }

        private static IReadOnlyList<UpgradeDefinition> BuildAll()
        {
            // 前置卡先建出来，后面新卡按引用挂 Requires。
            var critChance = new UpgradeDefinition("致命瞄准", "暴击率 +15%", UpgradeEffect.CritChance, 0.15f, UpgradeRarity.Rare, null, maxStacks: 6, tag: "crit");
            var multishot = new UpgradeDefinition("多重射击", "每次开火 +1 弹丸（霰弹类 +3），最多叠 2 层", UpgradeEffect.Multishot, 1f, UpgradeRarity.Rare, null, maxStacks: 2, tag: "multishot");
            var splash = new UpgradeDefinition("高爆弹头", "命中附带 2.5 m 溅射（35% 伤害）", UpgradeEffect.Splash, 0.35f, UpgradeRarity.Epic, null, maxStacks: 2, tag: "splash");
            var lifeSteal = new UpgradeDefinition("嗜血", "造成伤害的 6% 转化为生命", UpgradeEffect.LifeSteal, 0.06f, UpgradeRarity.Rare, null, maxStacks: 3, tag: "sustain");
            var shield = new UpgradeDefinition("能量护盾", "护盾 +40，脱战 4 秒后每秒回复 10 点", UpgradeEffect.Shield, 40f, UpgradeRarity.Epic, null, maxStacks: 2, tag: "survive");
            var thunderBullet = new UpgradeDefinition("雷霆弹头",
                "命中 25% 概率触发连锁闪电，跳向 6 米内最多 2 个敌人各 60% 武器伤害",
                UpgradeEffect.ThunderBullet, 1f, UpgradeRarity.Rare, null, maxStacks: 1, tag: "element");
            var summonDrone = new UpgradeDefinition("浮游无人机",
                "召唤 1 架环绕无人机，每 0.7 秒攻击 20 米内最近敌人造成 70% 武器伤害，最多 3 层",
                UpgradeEffect.SummonDrone, 1f, UpgradeRarity.Epic, null, maxStacks: 3, tag: "summon");

            var list = new List<UpgradeDefinition>
            {
                // —— 现有 7 条：标题、描述、效果、数值都没动，只补了稀有度、叠加上限（R4）与流派 Tag ——
                new UpgradeDefinition("火力强化", "伤害 +25%", UpgradeEffect.Damage, 0.25f, UpgradeRarity.Common, null, maxStacks: 0, tag: "damage"),
                new UpgradeDefinition("快速扳机", "射速 +20%", UpgradeEffect.FireRate, 0.2f, UpgradeRarity.Common, null, maxStacks: 6, tag: "fireRate"),
                new UpgradeDefinition("急救包", "生命上限 +25，并回满", UpgradeEffect.MaxHealth, 25f, UpgradeRarity.Common, null, maxStacks: 0, tag: "survive"),
                new UpgradeDefinition("轻装", "移动速度 +12%", UpgradeEffect.MoveSpeed, 0.12f, UpgradeRarity.Common, null, maxStacks: 4, tag: "move"),
                critChance,
                multishot,
                new UpgradeDefinition("以战养战", "每次击杀回复 4 点生命", UpgradeEffect.LifeOnKill, 4f, UpgradeRarity.Rare, null, maxStacks: 4, tag: "sustain"),

                // —— 条件型增益：条件判定在 ConditionalBuffs 里，阈值和时长是那里的字段 ——
                new UpgradeDefinition("背水一战",
                    $"生命低于 {ConditionalBuffs.DefaultLowHealthThreshold * 100f:0}% 时伤害 +40%",
                    UpgradeEffect.LowHealthDamage, 0.4f, UpgradeRarity.Rare, null, maxStacks: 2, tag: "survive"),
                new UpgradeDefinition("击杀狂热",
                    $"击杀后 {ConditionalBuffs.DefaultKillFrenzyDuration:0.#} 秒内射速 +35%",
                    UpgradeEffect.KillFrenzy, 0.35f, UpgradeRarity.Rare, null, maxStacks: 2, tag: "fireRate"),

                // —— 冲刺 4 新构筑卡（17 张）——
                new UpgradeDefinition("处决", "暴击伤害 +50%", UpgradeEffect.CritDamage, 0.5f, UpgradeRarity.Rare, null,
                    maxStacks: 2, requires: critChance, tag: "crit"),
                new UpgradeDefinition("猎杀本能", "击杀后 3 秒内暴击率 +15%，最多叠 3 层", UpgradeEffect.HuntInstinct, 0.15f, UpgradeRarity.Rare, null,
                    maxStacks: 1, tag: "crit"),
                // 散布修正放在次效果里：射速效果本身不再附带降散布，否则「快速扳机」「枪林弹雨」会超出描述变强。
                new UpgradeDefinition("疾风装填", "射速 +25%，散布 −25%", UpgradeEffect.FireRate, 0.25f, UpgradeRarity.Rare, null,
                    maxStacks: 2, secondaryEffect: UpgradeEffect.Spread, secondaryValue: -0.25f, tag: "fireRate"),
                new UpgradeDefinition("弹幕风暴", "每层多重射击额外 +1 弹丸（霰弹 +2）", UpgradeEffect.PelletPerMultishot, 1f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requires: multishot, tag: "multishot"),
                new UpgradeDefinition("压制", "连续命中同一敌人每次 +8% 伤害，最多 5 层，换目标重置", UpgradeEffect.Suppression, 0.08f, UpgradeRarity.Epic, null,
                    maxStacks: 1, tag: "focus"),
                splash,
                new UpgradeDefinition("冲击波", "击杀时对 4 m 内其他敌人造成 30% 武器伤害", UpgradeEffect.KillShockwave, 0.3f, UpgradeRarity.Epic, null,
                    maxStacks: 2, tag: "splash"),
                new UpgradeDefinition("震荡弹", "击退 +80%", UpgradeEffect.Knockback, 0.8f, UpgradeRarity.Common, null,
                    maxStacks: 3, tag: "control"),
                lifeSteal,
                shield,
                new UpgradeDefinition("荆棘", "受伤时对 2.5 m 内最近的敌人造成 15 点伤害", UpgradeEffect.Thorns, 15f, UpgradeRarity.Rare, null,
                    maxStacks: 2, tag: "survive"),
                new UpgradeDefinition("不屈", "受到的伤害 −10%", UpgradeEffect.Armor, 0.10f, UpgradeRarity.Common, null,
                    maxStacks: 3, tag: "survive"),
                // 组合卡：主效果 + SecondaryEffect/SecondaryValue。次效果与主效果同为 Splash / Shield 时，
                // 次效果分别表示「溅射半径加成（米）」与「护盾回复延迟减少（秒）」，其余按普通效果应用。
                new UpgradeDefinition("枪林弹雨", "射速 +25%，多重射击 +1", UpgradeEffect.FireRate, 0.25f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requires: multishot, secondaryEffect: UpgradeEffect.Multishot, secondaryValue: 1f, tag: "multishot"),
                new UpgradeDefinition("爆破专家", "溅射范围 +1.5 m，溅射比例 +20%", UpgradeEffect.Splash, 0.2f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requires: splash, secondaryEffect: UpgradeEffect.Splash, secondaryValue: 1.5f, tag: "splash"),
                new UpgradeDefinition("猎手终结", "暴击率 +15%，暴击伤害 +50%", UpgradeEffect.CritChance, 0.15f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requires: critChance, secondaryEffect: UpgradeEffect.CritDamage, secondaryValue: 0.5f, tag: "crit"),
                new UpgradeDefinition("不朽意志", "护盾 +40，护盾回复延迟 −1 秒", UpgradeEffect.Shield, 40f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requires: shield, secondaryEffect: UpgradeEffect.Shield, secondaryValue: 1f, tag: "survive"),
                new UpgradeDefinition("狂血", "吸血 +4%，击杀回血 +4", UpgradeEffect.LifeSteal, 0.04f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requires: lifeSteal, secondaryEffect: UpgradeEffect.LifeOnKill, secondaryValue: 4f, tag: "sustain"),

                // —— 冲刺 5A：A1 专有卡第一批（6 张）——
                UpgradeDefinition.Exclusive("步枪聚焦",
                    "连续命中同一敌人每层伤害 +6%，最多 5 层；1.5 秒未命中或换目标清零",
                    UpgradeEffect.RifleFocus, 0.06f, UpgradeRarity.Rare, WeaponType.Rifle, maxStacks: 1, tag: "focus"),
                UpgradeDefinition.Exclusive("快速拔枪",
                    "击杀后 2 秒内下一枪的第 1 个弹丸必定暴击",
                    UpgradeEffect.RapidDraw, 1f, UpgradeRarity.Rare, WeaponType.Pistol, maxStacks: 1, tag: "crit"),
                UpgradeDefinition.Exclusive("双管齐发",
                    "每层弹丸 +2、散布 +1°，受弹丸上限限制",
                    UpgradeEffect.DoubleBarrel, 2f, UpgradeRarity.Rare, WeaponType.Shotgun, maxStacks: 2, tag: "multishot"),
                UpgradeDefinition.Exclusive("横扫千军",
                    "近战挥击弧 120°→160°，单次挥击命中上限 +2",
                    UpgradeEffect.WideSweep, 40f, UpgradeRarity.Rare, WeaponType.Melee, maxStacks: 1, tag: "melee"),
                UpgradeDefinition.Exclusive("贯穿弹",
                    "穿透 +1，穿透伤害保留率 75%→85%",
                    UpgradeEffect.PiercingRound, 1f, UpgradeRarity.Epic, WeaponType.Sniper, maxStacks: 1, tag: "pierce"),
                new UpgradeDefinition("血猎悬赏",
                    "每波开始额外刷 2 只悬赏蜂群：移速 +10%、金色标记、击杀必掉血包",
                    UpgradeEffect.BountyHunt, 2f, UpgradeRarity.Rare, null, maxStacks: 1, tag: "summon"),

                // —— 冲刺 5A：A1 专有卡第二批（爆炸专有 3 张）——
                UpgradeDefinition.Exclusive("温压弹头",
                    "每层溅射半径 +1.5 m、溅射比例 +15%、直击伤害 +10%",
                    UpgradeEffect.Thermobaric, 1.5f, UpgradeRarity.Rare, WeaponType.Explosive, maxStacks: 2, tag: "splash"),
                UpgradeDefinition.Exclusive("子母弹头",
                    "爆炸时分裂 3 颗子弹，每颗造成 35% 武器单发伤害（1.5 m 溅射 30%），子弹不再分裂",
                    UpgradeEffect.ClusterBomb, 0.35f, UpgradeRarity.Epic, WeaponType.Explosive, maxStacks: 1, tag: "splash"),
                UpgradeDefinition.Exclusive("爆燃冲击",
                    "爆炸击退 +80%，被爆炸命中的敌人 3 秒内移速 −20%",
                    UpgradeEffect.BlastSlow, 0.8f, UpgradeRarity.Rare, WeaponType.Explosive, maxStacks: 1, tag: "splash"),

                // —— 冲刺 5A 补遗：A1 专有卡第三批（4 张，其余 4 类各 1 张）——
                UpgradeDefinition.Exclusive("致命连点",
                    "手枪连续命中同一目标时每层射速 +8%，最多 4 层；打空或换目标清零",
                    UpgradeEffect.PistolTempo, 0.08f, UpgradeRarity.Epic, WeaponType.Pistol, maxStacks: 1, tag: "fireRate"),
                UpgradeDefinition.Exclusive("近身威慑",
                    "霰弹 10 米内命中使目标减速 25% 持续 1.5 秒；每层击退 +25%",
                    UpgradeEffect.CloseDeterrent, 0.25f, UpgradeRarity.Rare, WeaponType.Shotgun, maxStacks: 2, tag: "control"),
                UpgradeDefinition.Exclusive("收刀回气",
                    "近战击杀立即回复 6 点生命，每次挥击最多触发一次；每层叠加回复量",
                    UpgradeEffect.MeleeRecover, 6f, UpgradeRarity.Rare, WeaponType.Melee, maxStacks: 2, tag: "melee"),
                UpgradeDefinition.Exclusive("屏息定点",
                    "静止站立 0.6 秒后，狙击伤害 +35% 且散布为 0，移动即失效",
                    UpgradeEffect.SteadyAim, 0.35f, UpgradeRarity.Rare, WeaponType.Sniper, maxStacks: 1, tag: "crit"),

                // —— B1 元素异常与双元素反应 ——
                new UpgradeDefinition("烈焰弹头",
                    "子弹直击附加灼烧 3 秒，每秒 40% 武器单发伤害，最多 3 层",
                    UpgradeEffect.FireBullet, 1f, UpgradeRarity.Rare, null, maxStacks: 1, tag: "element"),
                new UpgradeDefinition("寒霜弹头",
                    "命中附加 1 层寒霜（每层减速 12%，最多 3 层，3 秒）；叠满冻结 1.2 秒（Boss/精英 0.42 秒）",
                    UpgradeEffect.FrostBullet, 1f, UpgradeRarity.Rare, null, maxStacks: 1, tag: "element"),
                thunderBullet,
                new UpgradeDefinition("元素增幅",
                    "所有元素异常与反应伤害 +35%",
                    UpgradeEffect.ElementalAmplify, 0.35f, UpgradeRarity.Rare, null, maxStacks: 3, tag: "element"),
                new UpgradeDefinition("连锁引雷",
                    "雷电链跳跃目标 +2、跳跃距离 +3 米",
                    UpgradeEffect.ChainLightningUpgrade, 1f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requires: thunderBullet, tag: "element"),
                new UpgradeDefinition("反应炉心",
                    "元素反应范围 +30%、反应伤害 +40%（需持有任意两张不同元素卡）",
                    UpgradeEffect.ReactorCore, 1f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requires: null, tag: "element", requiresTwoElements: true),

                // —— 冲刺 5A：C1 冲刺配套卡（5 张，通用池）——
                new UpgradeDefinition("残影冲击",
                    "冲刺结束位置释放 4 m 冲击波，造成 150% 武器单发伤害并击退 4 m，最多叠 2 层",
                    UpgradeEffect.DashShockwave, 1.5f, UpgradeRarity.Rare, null, maxStacks: 2, tag: "dash"),
                new UpgradeDefinition("火油轨迹",
                    "冲刺路径每 1 m 留下火团，持续 3 秒，每秒对站在上面的敌人造成 50% 武器伤害",
                    UpgradeEffect.DashFireTrail, 0.5f, UpgradeRarity.Epic, null, maxStacks: 1, tag: "dash"),
                new UpgradeDefinition("灵动扳机",
                    "冲刺后 2 秒内射速 +30%，前 3 发暴击率 +40%，最多叠 2 层",
                    UpgradeEffect.DashTrigger, 0.3f, UpgradeRarity.Rare, null, maxStacks: 2, tag: "dash"),
                new UpgradeDefinition("以战续行",
                    "冲刺结束后 1 秒内击杀敌人立即恢复 1 点冲刺充能（每次冲刺最多 1 次）",
                    UpgradeEffect.DashRenewal, 1f, UpgradeRarity.Epic, null, maxStacks: 1, tag: "dash"),
                new UpgradeDefinition("轻盈二段跳",
                    "解锁空中额外跳跃 1 次（高度与普通跳相同）",
                    UpgradeEffect.DoubleJump, 1f, UpgradeRarity.Rare, null, maxStacks: 1, tag: "dash"),

                // —— 冲刺 5A：B5 主动装备槽配套被动（3 张，通用池）——
                new UpgradeDefinition("超频电容",
                    "主动装备冷却 −20%（乘法叠乘，总缩减上限 50%）",
                    UpgradeEffect.EquipmentCooldown, 0.2f, UpgradeRarity.Rare, null, maxStacks: 2, tag: "equipment"),
                new UpgradeDefinition("备用电池",
                    "主动装备最大充能 +1（可连续释放两次，每层独立冷却）",
                    UpgradeEffect.EquipmentMaxCharge, 1f, UpgradeRarity.Epic, null, maxStacks: 1, tag: "equipment"),
                new UpgradeDefinition("自动释放协议",
                    "主动装备冷却就绪时自动释放，但装备伤害与护盾量 −20%",
                    UpgradeEffect.EquipmentAutoRelease, 0.2f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requiresEquipment: true, tag: "equipment"),

                // —— B6 召唤与炮台流派（4 张，通用池）——
                summonDrone,
                new UpgradeDefinition("自动机炮部署",
                    "每波开始自动部署 1 座机枪塔，持续 20 秒，每 0.3 秒射击 22 米内敌人造成 50% 武器伤害，最多 2 层",
                    UpgradeEffect.SummonTurret, 1f, UpgradeRarity.Epic, null, maxStacks: 2, tag: "summon"),
                new UpgradeDefinition("械灵强化",
                    "所有召唤物与主动装备伤害 +30%，攻击速度 +15%",
                    UpgradeEffect.SummonEmpower, 0.3f, UpgradeRarity.Rare, null, maxStacks: 3, tag: "summon"),
                new UpgradeDefinition("械灵共鸣",
                    "召唤物击杀敌人时 50% 概率触发以战养战回血（无则以 1 生命代替），并减少主动装备冷却 0.5 秒",
                    UpgradeEffect.SummonResonance, 1f, UpgradeRarity.Epic, null,
                    maxStacks: 1, requires: summonDrone, tag: "summon"),

                // —— C3 弹匣与换弹配套卡（5 张，通用池）——
                new UpgradeDefinition("扩容弹仓",
                    "弹匣容量 +25%（向上取整）",
                    UpgradeEffect.MagExtend, 0.25f, UpgradeRarity.Common, null, maxStacks: 3, tag: "magazine"),
                new UpgradeDefinition("快速弹匣",
                    "换弹时间 −20%",
                    UpgradeEffect.MagReloadSpeed, 0.2f, UpgradeRarity.Rare, null, maxStacks: 3, tag: "magazine"),
                new UpgradeDefinition("末弹重击",
                    "弹匣最后一发伤害 +150%，并附带 3 米范围爆炸",
                    UpgradeEffect.LastRound, 1.5f, UpgradeRarity.Epic, null, maxStacks: 1, tag: "magazine"),
                new UpgradeDefinition("战术换弹",
                    "换弹完成后 2.5 秒内射速 +25%",
                    UpgradeEffect.TacticalReload, 0.25f, UpgradeRarity.Rare, null, maxStacks: 2, tag: "magazine"),
                new UpgradeDefinition("换弹雷暴",
                    "换弹前弹匣剩余不超过 50% 时，换弹完成释放 6 米电击造成 150% 武器伤害",
                    UpgradeEffect.ReloadStorm, 1.5f, UpgradeRarity.Epic, null, maxStacks: 1, tag: "magazine"),
            };

            // —— B3 双卡进化卡（8 张，静态实例注册进 All 供 RunState 引用；随机池由 OfferFilter 排除）——
            for (int i = 0; i < EvolutionCatalog.Cards.Count; i++)
            {
                list.Add(EvolutionCatalog.Cards[i]);
            }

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

            // —— 主动装备卡：6 件装备各一张（单独占装备卡名额，不进普通 Buff 池）——
            for (int i = 0; i < EquipmentCatalog.All.Count; i++)
            {
                EquipmentDefinition equipment = EquipmentCatalog.All[i];
                list.Add(new UpgradeDefinition(
                    equipment.Title,
                    EquipmentCatalog.CardDescription(equipment),
                    UpgradeEffect.Equipment,
                    0f,
                    UpgradeRarity.Rare,
                    null,
                    maxStacks: EquipmentCatalog.MaxCardStacks,
                    equipment: equipment,
                    tag: "equipment"));
            }

            // —— C4 武器超频改造卡（8 张；OfferFilter 默认排除，由 GameDirector 超频注入）——
            for (int i = 0; i < OverclockCatalog.Cards.Count; i++)
            {
                list.Add(OverclockCatalog.Cards[i]);
            }

            // —— F3 月相 / 诅咒卡（10 张；OfferFilter 默认排除，由低概率事件/特殊规则注入）——
            for (int i = 0; i < CursedCardCatalog.Cards.Count; i++)
            {
                list.Add(CursedCardCatalog.Cards[i]);
            }

            // —— F4 角色觉醒卡（35 张；OfferFilter 默认排除，由觉醒三选一发放）——
            for (int i = 0; i < ArchetypeCatalog.AllAwakeningCards.Count; i++)
            {
                list.Add(ArchetypeCatalog.AllAwakeningCards[i]);
            }
            return list;
        }
    }
}
