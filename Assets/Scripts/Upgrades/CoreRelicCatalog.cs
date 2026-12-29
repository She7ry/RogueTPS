using System.Collections.Generic;

namespace RogueTPS.Upgrades
{
    /// <summary>核心异能（B4 灵佑式开局三选一）定义。只存稳定 ID 到 RunState，不进卡层数字典。</summary>
    public sealed class CoreRelicDefinition
    {
        public string Id { get; }
        public string Title { get; }
        public string Description { get; }

        /// <summary>三选一面板展示用卡（静态实例，IsCoreRelic = true）。</summary>
        public UpgradeDefinition Card { get; }

        public CoreRelicDefinition(string id, string title, string description)
        {
            Id = id;
            Title = title;
            Description = description;
            Card = new UpgradeDefinition(title, description, UpgradeEffect.CoreRelic, 0f, UpgradeRarity.Epic, null,
                maxStacks: 1, tag: "coreRelic");
        }
    }

    /// <summary>
    /// 8 个核心异能静态表：新开局三选一，选定后写 RunState.CoreRelicId 跨图保留。
    /// 数值作用点分散在 ConditionalBuffs / PlayerWeapon / PlayerHealth / PlayerController / PlayerEquipment，
    /// 永久属性在选中时应用并随 RunState 快照保存，动态效果按 CoreRelicId 实时读取。
    /// </summary>
    public static class CoreRelicCatalog
    {
        public const string BarrageOverlordId = "barrage_overlord";
        public const string BladeMasterId = "blade_master";
        public const string OverloadCoreId = "overload_core";
        public const string MagnetShieldId = "magnet_shield";
        public const string ExecutionHourId = "execution_hour";
        public const string GaleStepId = "gale_step";
        public const string GlassCodexId = "glass_codex";
        public const string LoneWolfId = "lone_wolf";

        public static readonly CoreRelicDefinition BarrageOverlord = new CoreRelicDefinition(
            BarrageOverlordId,
            "弹幕主宰",
            "所有枪械弹丸 +1（霰弹额外 +1），单发基础伤害 -12%");

        public static readonly CoreRelicDefinition BladeMaster = new CoreRelicDefinition(
            BladeMasterId,
            "利刃宗师",
            "枪械伤害 -65%；近战伤害 +120%、挥击弧 +80%，近战挥击额外发出 12 米穿透剑气（70% 挥击伤害）");

        public static readonly CoreRelicDefinition OverloadCore = new CoreRelicDefinition(
            OverloadCoreId,
            "过载核心",
            "连续按住开火超过 1.5 秒后，射速随开火时间每秒 +15%（最高 +75%）；停火超过 1 秒后清零");

        public static readonly CoreRelicDefinition MagnetShield = new CoreRelicDefinition(
            MagnetShieldId,
            "磁能护盾",
            "生命上限 -25（不低于 50），护盾上限 +80，护盾每秒回复额外 +8");

        public static readonly CoreRelicDefinition ExecutionHour = new CoreRelicDefinition(
            ExecutionHourId,
            "处刑时刻",
            "对生命低于 20% 的非 Boss 敌人伤害 +50%；Boss 生命低于 15% 时伤害 +25%");

        public static readonly CoreRelicDefinition GaleStep = new CoreRelicDefinition(
            GaleStepId,
            "疾风步",
            "冲刺充能恢复时间 -35%；冲刺结束后 1.5 秒内射击无额外散布且射速 +25%");

        public static readonly CoreRelicDefinition GlassCodex = new CoreRelicDefinition(
            GlassCodexId,
            "玻璃圣典",
            "主动装备冷却 -30%；每 5 秒未开火后的第一枪伤害 +100%");

        public static readonly CoreRelicDefinition LoneWolf = new CoreRelicDefinition(
            LoneWolfId,
            "孤狼",
            "每张生效中的专有 Buff 提供全武器伤害 +4%，每张普通通用 Buff 提供全武器伤害 +1.5%");

        public static readonly IReadOnlyList<CoreRelicDefinition> All = new List<CoreRelicDefinition>
        {
            BarrageOverlord,
            BladeMaster,
            OverloadCore,
            MagnetShield,
            ExecutionHour,
            GaleStep,
            GlassCodex,
            LoneWolf,
        };

        /// <summary>按稳定 ID 找核心异能；找不到返回 null。</summary>
        public static CoreRelicDefinition Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < All.Count; i++)
            {
                if (All[i].Id == id) return All[i];
            }
            return null;
        }

        /// <summary>随机抽 count 个不重复的核心异能（三选一用）。</summary>
        public static List<CoreRelicDefinition> Pick(int count)
        {
            var pool = new List<CoreRelicDefinition>(All);
            var result = new List<CoreRelicDefinition>();
            int target = UnityEngine.Mathf.Clamp(count, 0, pool.Count);
            for (int i = 0; i < target; i++)
            {
                int index = UnityEngine.Random.Range(0, pool.Count);
                result.Add(pool[index]);
                pool.RemoveAt(index);
            }
            return result;
        }
    }
}
