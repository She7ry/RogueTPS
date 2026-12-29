using System.Collections.Generic;

namespace RogueTPS.Upgrades
{
    /// <summary>主动装备效果类型：运行时由 PlayerEquipment 按它分派。</summary>
    public enum EquipmentKind
    {
        ClusterGrenade,
        Railgun,
        FrostNova,
        Decoy,
        Sentry,
        ShieldPulse,
        /// <summary>角色「重装壁垒」专属主动装备：展开可拦截敌弹的能量盾墙（不在普通装备池中）。</summary>
        EnergyBarrier
    }

    /// <summary>主动装备数据（纯 C# 静态表，跨场景引用稳定）。</summary>
    public sealed class EquipmentDefinition
    {
        /// <summary>稳定 ID，RunState 用它做跨图持久化。</summary>
        public string Id { get; }

        public string Title { get; }

        /// <summary>装备效果说明（不含卡面固定前缀）。</summary>
        public string Description { get; }

        /// <summary>1 星基础冷却（秒）。</summary>
        public float Cooldown { get; }

        public EquipmentKind Kind { get; }

        public EquipmentDefinition(string id, string title, string description, float cooldown, EquipmentKind kind)
        {
            Id = id;
            Title = title;
            Description = description;
            Cooldown = cooldown;
            Kind = kind;
        }
    }

    /// <summary>
    /// 首批 6 个主动装备。默认携带集束手雷；其余通过三选一装备卡获得。
    /// </summary>
    public static class EquipmentCatalog
    {
        public const string DefaultEquipmentId = "ClusterGrenade";
        public const int MaxStars = 3;
        public const int MaxCardStacks = 3;

        public static readonly EquipmentDefinition ClusterGrenade = new EquipmentDefinition(
            "ClusterGrenade",
            "集束手雷",
            "向准星落点投掷手雷，4.5 米范围 300% 伤害，并向外射出 5 颗子弹各造成 80% 伤害",
            8f,
            EquipmentKind.ClusterGrenade);

        public static readonly EquipmentDefinition Railgun = new EquipmentDefinition(
            "Railgun",
            "电磁轨道炮",
            "沿准星方向瞬发 45 米穿透光束，对路径所有敌人造成 600% 伤害",
            14f,
            EquipmentKind.Railgun);

        public static readonly EquipmentDefinition FrostNova = new EquipmentDefinition(
            "FrostNova",
            "寒冰新星",
            "以自身为中心释放 8 米冰环，造成 150% 伤害并冻结敌人 2 秒（Boss 改为减速 40%）",
            10f,
            EquipmentKind.FrostNova);

        public static readonly EquipmentDefinition Decoy = new EquipmentDefinition(
            "Decoy",
            "诱饵投影",
            "在前方 5 米放置全息分身（50% 最大生命，持续 6 秒），10 米内近战敌人优先追击它，远程敌人 50% 概率转火，Boss 免疫",
            16f,
            EquipmentKind.Decoy);

        public static readonly EquipmentDefinition Sentry = new EquipmentDefinition(
            "Sentry",
            "哨戒炮台",
            "在身旁部署自动炮台，持续 12 秒，25 米内每 0.35 秒射击最近敌人（60% 武器伤害），最多同时存在 2 座",
            20f,
            EquipmentKind.Sentry);

        public static readonly EquipmentDefinition ShieldPulse = new EquipmentDefinition(
            "ShieldPulse",
            "能量护盾脉冲",
            "立即获得 45 点护盾（上限为 2 倍最大护盾）并击退 5 米内敌人",
            18f,
            EquipmentKind.ShieldPulse);

        /// <summary>重装壁垒专属装备：不在 All 中，不作为普通装备卡进池；由角色初始装备/恢复使用。</summary>
        public static readonly EquipmentDefinition EnergyBarrier = new EquipmentDefinition(
            "EnergyBarrier",
            "能量屏障",
            "在前方展开宽 4.5 米、高 2.6 米的能量盾墙持续 5 秒，拦截敌方弹丸；期间站在后方每秒回复 12 点护盾；再次按 F 可提前关闭并释放前方冲击波",
            14f,
            EquipmentKind.EnergyBarrier);

        public static readonly IReadOnlyList<EquipmentDefinition> All = new List<EquipmentDefinition>
        {
            ClusterGrenade,
            Railgun,
            FrostNova,
            Decoy,
            Sentry,
            ShieldPulse,
        };

        /// <summary>默认初始装备（集束手雷）。</summary>
        public static EquipmentDefinition Default => ClusterGrenade;

        /// <summary>按稳定 ID 找装备；找不到返回 null。</summary>
        public static EquipmentDefinition Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (id == EnergyBarrier.Id) return EnergyBarrier;
            for (int i = 0; i < All.Count; i++)
            {
                if (All[i].Id == id) return All[i];
            }
            return null;
        }

        /// <summary>装备卡卡面描述：统一以「获得/替换主动装备：{名称}」开头，附冷却与升星说明。</summary>
        public static string CardDescription(EquipmentDefinition definition)
        {
            if (definition == null) return string.Empty;
            return $"获得/替换主动装备：{definition.Title}\n冷却 {definition.Cooldown:0.#} 秒 · {definition.Description}\n" +
                   "重复获得升星：每星冷却 -15%（最高 3 星）";
        }
    }
}
