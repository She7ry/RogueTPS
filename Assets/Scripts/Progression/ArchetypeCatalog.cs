using System;
using System.Collections.Generic;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Progression
{
    /// <summary>F4 角色战术原型定义：初始装备、被动与专属觉醒卡池。</summary>
    public sealed class ArchetypeDefinition
    {
        public string Id { get; }
        public string Title { get; }
        public Color Color { get; }
        public Color32 Color32 { get; }
        public string Description { get; }
        public string StartingWeaponName { get; }
        public string StartingEquipmentId { get; }
        public string PassiveDescription { get; }
        public IReadOnlyList<UpgradeDefinition> AwakeningPool { get; }
        public string PassiveKey { get; }

        public ArchetypeDefinition(string id, string title, Color32 color, string description,
            string startingWeaponName, string startingEquipmentId, string passiveDescription,
            string passiveKey, IReadOnlyList<UpgradeDefinition> awakeningPool)
        {
            Id = id;
            Title = title;
            Color32 = color;
            Color = color;
            Description = description;
            StartingWeaponName = startingWeaponName;
            StartingEquipmentId = startingEquipmentId;
            PassiveDescription = passiveDescription;
            PassiveKey = passiveKey;
            AwakeningPool = awakeningPool ?? Array.Empty<UpgradeDefinition>();
        }
    }

    /// <summary>
    /// 4 个角色战术原型与 35 张觉醒卡静态表（每角色 8 张专属 + 3 张通用）。
    /// 静态卡实例直接通过 UpgradeDefinition.Awakening 创建，不读取 UpgradeCatalog.All，避免静态初始化循环。
    /// </summary>
    public static class ArchetypeCatalog
    {
        public const string VanguardId = "vanguard";
        public const string RangerId = "ranger";
        public const string DemolitionistId = "demolitionist";
        public const string BulwarkId = "bulwark";

        /// <summary>角色选择持久化的 PlayerPrefs 键。</summary>
        public const string PlayerPrefsKey = "roguetps.archetype.v1";

        /// <summary>先锋波初增益基础时长（秒）。</summary>
        public const float VanguardOpeningBaseWindow = 6f;
        /// <summary>先锋觉醒「先发制人强化」延长后的波初增益时长（秒）。</summary>
        public const float VanguardOpeningExtendedWindow = 10f;
        /// <summary>先锋被动波初射速加成。</summary>
        public const float VanguardOpeningFireRateBonus = 0.15f;
        /// <summary>先锋被动波初移速加成。</summary>
        public const float VanguardOpeningMoveSpeedBonus = 0.10f;

        // —— 先锋突击手专属觉醒卡（8 张）——
        public static readonly UpgradeDefinition VanguardOpening = UpgradeDefinition.Awakening(
            "先发制人强化", "每波开始后的波初增益延长到 10 秒",
            VanguardId, "vanguard.opening");
        public static readonly UpgradeDefinition VanguardRifle = UpgradeDefinition.Awakening(
            "步枪专精", "手持步枪类武器时伤害 +20%",
            VanguardId, "vanguard.rifle");
        public static readonly UpgradeDefinition VanguardGrenade = UpgradeDefinition.Awakening(
            "手雷扩容", "集束手雷分裂小弹 +4",
            VanguardId, "vanguard.grenade");
        public static readonly UpgradeDefinition VanguardVeteran = UpgradeDefinition.Awakening(
            "战场老兵", "每击杀 1 个精英本局永久 +4% 伤害，可无限叠",
            VanguardId, "vanguard.veteran");
        public static readonly UpgradeDefinition VanguardFireRate = UpgradeDefinition.Awakening(
            "火力压制", "射速 +15%",
            VanguardId, "vanguard.firerate");
        public static readonly UpgradeDefinition VanguardDashShot = UpgradeDefinition.Awakening(
            "冲刺突袭", "冲刺结束后下一发伤害 +60%",
            VanguardId, "vanguard.dash_shot");
        public static readonly UpgradeDefinition VanguardArmor = UpgradeDefinition.Awakening(
            "强化护甲", "护甲 +10%",
            VanguardId, "vanguard.armor");
        public static readonly UpgradeDefinition VanguardCrit = UpgradeDefinition.Awakening(
            "致命一击", "暴击率 +10%",
            VanguardId, "vanguard.crit");

        // —— 幽灵游侠专属觉醒卡（8 张）——
        public static readonly UpgradeDefinition RangerCombo = UpgradeDefinition.Awakening(
            "幻影连击", "每次暴击后 1.5 秒内射速 +5%，最多叠 8 层",
            RangerId, "ranger.combo");
        public static readonly UpgradeDefinition RangerTrail = UpgradeDefinition.Awakening(
            "寒霜足迹", "移动时每隔 0.5 秒在脚下留下持续 1.5 秒的微霜区，减速踩过的小怪 30%",
            RangerId, "ranger.trail");
        public static readonly UpgradeDefinition RangerInstinct = UpgradeDefinition.Awakening(
            "游侠直觉", "生命低于 40% 时暴击率 +20%",
            RangerId, "ranger.instinct");
        public static readonly UpgradeDefinition RangerDual = UpgradeDefinition.Awakening(
            "双枪之心", "切枪冷却降至 0.05 秒",
            RangerId, "ranger.dual");
        public static readonly UpgradeDefinition RangerSpeed = UpgradeDefinition.Awakening(
            "疾影", "移速 +10%",
            RangerId, "ranger.speed");
        public static readonly UpgradeDefinition RangerCritDamage = UpgradeDefinition.Awakening(
            "精准猎杀", "暴击伤害 +40%",
            RangerId, "ranger.critdamage");
        public static readonly UpgradeDefinition RangerDashCharge = UpgradeDefinition.Awakening(
            "灵巧闪避", "冲刺最大充能 +1",
            RangerId, "ranger.dashcharge");
        public static readonly UpgradeDefinition RangerSteady = UpgradeDefinition.Awakening(
            "狙击姿态", "静止 1 秒后伤害 +15%",
            RangerId, "ranger.steady");

        // —— 爆破狂人专属觉醒卡（8 张）——
        public static readonly UpgradeDefinition DemoScorch = UpgradeDefinition.Awakening(
            "焦土政策", "爆炸位置留下持续 3 秒的燃烧地面，每秒造成 50% 武器伤害",
            DemolitionistId, "demo.scorch");
        public static readonly UpgradeDefinition DemoChain = UpgradeDefinition.Awakening(
            "连锁反应", "爆炸击杀敌人时 40% 概率再引爆 2.5 米小爆炸，递归深度上限 2",
            DemolitionistId, "demo.chain");
        public static readonly UpgradeDefinition DemoBore = UpgradeDefinition.Awakening(
            "大口径装药", "溅射比例 +40%，射速 -10%",
            DemolitionistId, "demo.bore");
        public static readonly UpgradeDefinition DemoShield = UpgradeDefinition.Awakening(
            "爆破护盾", "单次爆炸命中至少 4 个敌人时回复 15 点护盾，冷却 1 秒",
            DemolitionistId, "demo.shield");
        public static readonly UpgradeDefinition DemoRadius = UpgradeDefinition.Awakening(
            "高爆精通", "溅射半径 +1 米",
            DemolitionistId, "demo.radius");
        public static readonly UpgradeDefinition DemoDamage = UpgradeDefinition.Awakening(
            "烈性炸药", "爆炸类武器伤害 +20%",
            DemolitionistId, "demo.damage");
        public static readonly UpgradeDefinition DemoHealth = UpgradeDefinition.Awakening(
            "强健体格", "生命上限 +30",
            DemolitionistId, "demo.health");
        public static readonly UpgradeDefinition DemoCooldown = UpgradeDefinition.Awakening(
            "快速装填", "主动装备冷却 -15%",
            DemolitionistId, "demo.cooldown");

        // —— 重装壁垒专属觉醒卡（8 张）——
        public static readonly UpgradeDefinition BulwarkWall = UpgradeDefinition.Awakening(
            "厚重壁垒", "护盾上限 +50，能量屏障持续时间 +2 秒",
            BulwarkId, "bulwark.wall");
        public static readonly UpgradeDefinition BulwarkReflect = UpgradeDefinition.Awakening(
            "反射力场", "能量屏障拦截敌弹时反弹 80% 伤害子弹",
            BulwarkId, "bulwark.reflect");
        public static readonly UpgradeDefinition BulwarkBash = UpgradeDefinition.Awakening(
            "盾击冲撞", "冲刺结束时震退 4 米内敌人并 +20 护盾",
            BulwarkId, "bulwark.bash");
        public static readonly UpgradeDefinition BulwarkGuard = UpgradeDefinition.Awakening(
            "不屈防线", "护盾归零后 3 秒内减伤 40%，冷却 10 秒",
            BulwarkId, "bulwark.guard");
        public static readonly UpgradeDefinition BulwarkShield = UpgradeDefinition.Awakening(
            "坚实壁垒", "护盾上限 +40",
            BulwarkId, "bulwark.shield");
        public static readonly UpgradeDefinition BulwarkArmor = UpgradeDefinition.Awakening(
            "重甲", "护甲 +10%",
            BulwarkId, "bulwark.armor");
        public static readonly UpgradeDefinition BulwarkRegen = UpgradeDefinition.Awakening(
            "能量循环", "护盾回复 +5/秒",
            BulwarkId, "bulwark.regen");
        public static readonly UpgradeDefinition BulwarkMelee = UpgradeDefinition.Awakening(
            "近战反击", "近战伤害 +30%",
            BulwarkId, "bulwark.melee");

        // —— 通用觉醒卡（3 张）——
        public static readonly UpgradeDefinition UniversalFission = UpgradeDefinition.Awakening(
            "通用强化·裂变", "伤害 +15%",
            null, "universal.fission");
        public static readonly UpgradeDefinition UniversalVitality = UpgradeDefinition.Awakening(
            "通用强化·体魄", "生命上限 +20",
            null, "universal.vitality");
        public static readonly UpgradeDefinition UniversalBastion = UpgradeDefinition.Awakening(
            "通用强化·壁垒", "护盾 +30",
            null, "universal.bastion");

        private static readonly UpgradeDefinition[] VanguardPool =
        {
            VanguardOpening,
            VanguardRifle,
            VanguardGrenade,
            VanguardVeteran,
            VanguardFireRate,
            VanguardDashShot,
            VanguardArmor,
            VanguardCrit,
        };

        private static readonly UpgradeDefinition[] RangerPool =
        {
            RangerCombo,
            RangerTrail,
            RangerInstinct,
            RangerDual,
            RangerSpeed,
            RangerCritDamage,
            RangerDashCharge,
            RangerSteady,
        };

        private static readonly UpgradeDefinition[] DemolitionistPool =
        {
            DemoScorch,
            DemoChain,
            DemoBore,
            DemoShield,
            DemoRadius,
            DemoDamage,
            DemoHealth,
            DemoCooldown,
        };

        private static readonly UpgradeDefinition[] BulwarkPool =
        {
            BulwarkWall,
            BulwarkReflect,
            BulwarkBash,
            BulwarkGuard,
            BulwarkShield,
            BulwarkArmor,
            BulwarkRegen,
            BulwarkMelee,
        };

        public static readonly IReadOnlyList<UpgradeDefinition> UniversalAwakeningCards = new List<UpgradeDefinition>
        {
            UniversalFission,
            UniversalVitality,
            UniversalBastion,
        };

        public static readonly ArchetypeDefinition Vanguard = new ArchetypeDefinition(
            VanguardId,
            "先锋突击手",
            new Color32(0xE8, 0x70, 0x3A, 0xFF),
            "全面均衡的突击手，擅长在每波开局抢占先机。",
            "AK",
            EquipmentCatalog.ClusterGrenade.Id,
            "每波开始后前 6 秒内射速 +15%、移速 +10%",
            "vanguard_passive",
            VanguardPool);

        public static readonly ArchetypeDefinition Ranger = new ArchetypeDefinition(
            RangerId,
            "幽灵游侠",
            new Color32(0x6F, 0xC8, 0xFF, 0xFF),
            "高机动游走猎手，依靠暴击与移速穿梭战场。",
            "SMG",
            EquipmentCatalog.FrostNova.Id,
            "移速 +15%、暴击率 +5%，暴击击杀后 2 秒内移速额外 +20%",
            "ranger_passive",
            RangerPool);

        public static readonly ArchetypeDefinition Demolitionist = new ArchetypeDefinition(
            DemolitionistId,
            "爆破狂人",
            new Color32(0xFF, 0x5A, 0x3C, 0xFF),
            "以爆炸与溅射覆盖战场的重火力专家。",
            "GrenadeLauncher",
            EquipmentCatalog.ClusterGrenade.Id,
            "所有溅射与爆炸范围 +20%、溅射比例 +15%，自身受到爆炸伤害 -35%",
            "demolitionist_passive",
            DemolitionistPool);

        public static readonly ArchetypeDefinition Bulwark = new ArchetypeDefinition(
            BulwarkId,
            "重装壁垒",
            new Color32(0xFF, 0xC0, 0x4A, 0xFF),
            "展开能量屏障保护队友的重装防御者。",
            "Shotgun",
            EquipmentCatalog.EnergyBarrier.Id,
            "最大护盾 +40，受到击退减少 50%，护盾值高于 50% 时伤害 +12%",
            "bulwark_passive",
            BulwarkPool);

        public static readonly IReadOnlyList<ArchetypeDefinition> All = new List<ArchetypeDefinition>
        {
            Vanguard,
            Ranger,
            Demolitionist,
            Bulwark,
        };

        public static readonly IReadOnlyList<UpgradeDefinition> AllAwakeningCards = BuildAllAwakeningCards();

        /// <summary>未选择时使用的默认角色。</summary>
        public static ArchetypeDefinition Default => Vanguard;

        /// <summary>读取当前选中的角色 ID；无效或未设置时回退到默认角色。</summary>
        public static string GetSelectedId()
        {
            string id = PlayerPrefs.GetString(PlayerPrefsKey, VanguardId);
            return IsValid(id) ? id : VanguardId;
        }

        /// <summary>保存选中的角色 ID（无效 ID 直接忽略）。</summary>
        public static void SetSelectedId(string id)
        {
            if (!IsValid(id)) return;
            PlayerPrefs.SetString(PlayerPrefsKey, id);
            PlayerPrefs.Save();
        }

        /// <summary>角色 ID 是否存在于角色表。</summary>
        public static bool IsValid(string id)
        {
            return Find(id) != null;
        }

        /// <summary>按角色 ID 查找定义；找不到返回 null。</summary>
        public static ArchetypeDefinition Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < All.Count; i++)
            {
                ArchetypeDefinition definition = All[i];
                if (definition != null && string.Equals(definition.Id, id, StringComparison.Ordinal)) return definition;
            }
            return null;
        }

        /// <summary>
        /// 把角色前缀与觉醒短键拼成 SpecialId（例如 "vanguard" + "opening" = "vanguard.opening"）；
        /// key 已包含 "."、为空或角色为空时原样返回。
        /// </summary>
        public static string SpecialIdOf(string archetypeId, string key)
        {
            if (string.IsNullOrEmpty(key)) return key;
            if (key.IndexOf('.') >= 0) return key;
            if (string.IsNullOrEmpty(archetypeId)) return key;
            return archetypeId + "." + key;
        }

        /// <summary>
        /// 抽取 count 张觉醒候选：优先未持有的角色专属卡，不足补未持有的通用卡，仍不足时从剩余卡中补齐。
        /// stacks 为当前已持有的卡层数字典（可为 null）。
        /// </summary>
        public static List<UpgradeDefinition> PickAwakeningChoices(string archetypeId,
            IReadOnlyDictionary<UpgradeDefinition, int> stacks, int count = 3)
        {
            var result = new List<UpgradeDefinition>();
            if (count <= 0) return result;

            ArchetypeDefinition definition = Find(archetypeId);
            var exclusiveUnowned = new List<UpgradeDefinition>();
            var universalUnowned = new List<UpgradeDefinition>();
            var ownedFallback = new List<UpgradeDefinition>();

            if (definition != null && definition.AwakeningPool != null)
            {
                for (int i = 0; i < definition.AwakeningPool.Count; i++)
                {
                    UpgradeDefinition card = definition.AwakeningPool[i];
                    if (card == null) continue;
                    if (IsOwned(card, stacks)) ownedFallback.Add(card);
                    else exclusiveUnowned.Add(card);
                }
            }

            for (int i = 0; i < UniversalAwakeningCards.Count; i++)
            {
                UpgradeDefinition card = UniversalAwakeningCards[i];
                if (card == null) continue;
                if (IsOwned(card, stacks)) ownedFallback.Add(card);
                else universalUnowned.Add(card);
            }

            TakeRandom(exclusiveUnowned, result, count);
            TakeRandom(universalUnowned, result, count);
            TakeRandom(ownedFallback, result, count);
            return result;
        }

        private static bool IsOwned(UpgradeDefinition card, IReadOnlyDictionary<UpgradeDefinition, int> stacks)
        {
            return stacks != null && stacks.TryGetValue(card, out int owned) && owned > 0;
        }

        private static void TakeRandom(List<UpgradeDefinition> pool, List<UpgradeDefinition> result, int targetCount)
        {
            while (result.Count < targetCount && pool.Count > 0)
            {
                int index = UnityEngine.Random.Range(0, pool.Count);
                result.Add(pool[index]);
                pool.RemoveAt(index);
            }
        }

        private static IReadOnlyList<UpgradeDefinition> BuildAllAwakeningCards()
        {
            var list = new List<UpgradeDefinition>(35);
            for (int i = 0; i < VanguardPool.Length; i++) list.Add(VanguardPool[i]);
            for (int i = 0; i < RangerPool.Length; i++) list.Add(RangerPool[i]);
            for (int i = 0; i < DemolitionistPool.Length; i++) list.Add(DemolitionistPool[i]);
            for (int i = 0; i < BulwarkPool.Length; i++) list.Add(BulwarkPool[i]);
            for (int i = 0; i < UniversalAwakeningCards.Count; i++) list.Add(UniversalAwakeningCards[i]);
            return list;
        }
    }
}
