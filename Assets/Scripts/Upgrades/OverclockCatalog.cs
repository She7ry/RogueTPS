using System.Collections.Generic;

namespace RogueTPS.Upgrades
{
    /// <summary>一个武器超频改造的静态定义（C4）：Id 为稳定标识，WeaponName 为绑定/代表武器。</summary>
    public sealed class OverclockDefinition
    {
        public string Id { get; }
        public string WeaponName { get; }
        public string Title { get; }
        public string Description { get; }

        public OverclockDefinition(string id, string weaponName, string title, string description)
        {
            Id = id;
            WeaponName = weaponName;
            Title = title;
            Description = description;
        }
    }

    /// <summary>
    /// 8 个武器超频改造（C4）。卡片走 UpgradeDefinition.Overclock 工厂，
    /// 实际行为由 PlayerWeapon 按当前武器收到的 id 列表接入 Fire 链路。
    /// </summary>
    public static class OverclockCatalog
    {
        public const string AkBurstId = "ak_burst";
        public const string AkArcId = "ak_arc";
        public const string ShotgunSlugId = "shotgun_slug";
        public const string ShotgunDragonId = "shotgun_dragon";
        public const string MeleeBoomerangId = "melee_boomerang";
        public const string MeleeWhirlwindId = "melee_whirlwind";
        public const string SniperRailId = "sniper_rail";
        public const string ExplosiveCarpetId = "explosive_carpet";

        private static readonly string[] MeleeWeaponNames = { "Knife_1", "Knife_2", "Shovel" };
        private static readonly string[] ExplosiveWeaponNames = { "GrenadeLauncher", "RocketLauncher" };

        /// <summary>全部超频定义（与 Cards 同序）。</summary>
        public static readonly IReadOnlyList<OverclockDefinition> All = new[]
        {
            new OverclockDefinition(AkBurstId, "AK", "三连爆发",
                "按住扳机改为一次 3 发短促点射（点射内间隔 0.06 秒），轮间冷却按原射速 ×0.85，每发伤害 +20%"),
            new OverclockDefinition(AkArcId, "AK", "电弧跳弹",
                "子弹直击命中后向 7 米内另一名敌人弹跳 1 次，造成该发伤害 65%；弹跳不触发跳弹或超频递归"),
            new OverclockDefinition(ShotgunSlugId, "Shotgun", "独头重炮",
                "8 颗弹丸合并为 1 颗重型穿甲弹：伤害为原总弹丸伤害的 75%，射程 110 米，额外穿透 +3，散布 0.2°"),
            new OverclockDefinition(ShotgunDragonId, "Shotgun", "龙息弹",
                "所有弹丸附带 3 秒灼烧（每秒 30% 单发伤害）；散布 +25%，命中点留下 2.5 秒火焰区（1.8 米，每秒 40% 单发伤害，不叠加）"),
            new OverclockDefinition(MeleeBoomerangId, "Knife_1", "回旋飞刃",
                "普攻改为掷出回旋飞刃（最远为近战射程的 2.2 倍），去程与回程对同一敌人各命中 1 次，单刃造成 75% 近战伤害"),
            new OverclockDefinition(MeleeWhirlwindId, "Knife_1", "旋风横扫",
                "近战挥击弧扩大至 360°，挥击伤害 +15%，挥击距离 -10%"),
            new OverclockDefinition(SniperRailId, "Sniper", "磁轨贯穿",
                "穿透 +2，且穿透伤害不再衰减（保留率 100%），射速 -20%"),
            new OverclockDefinition(ExplosiveCarpetId, "GrenadeLauncher", "子母地毯",
                "母弹爆炸后在 6 米内随机落点延迟 0.35 秒落地起爆 6 枚小炸弹，每枚 1.8 米范围造成母弹 45% 伤害；替代普通子母弹头"),
        };

        /// <summary>8 张超频改造卡（静态创建，供 UpgradeCatalog / RunState 引用）。</summary>
        public static readonly IReadOnlyList<UpgradeDefinition> Cards = BuildCards();

        private static IReadOnlyList<UpgradeDefinition> BuildCards()
        {
            var cards = new UpgradeDefinition[All.Count];
            for (int i = 0; i < All.Count; i++)
            {
                OverclockDefinition def = All[i];
                cards[i] = UpgradeDefinition.Overclock(def.Title, def.Description, def.WeaponName, def.Id);
            }
            return cards;
        }

        /// <summary>按超频 ID 找定义；找不到返回 null。</summary>
        public static OverclockDefinition Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < All.Count; i++)
            {
                if (All[i].Id == id) return All[i];
            }
            return null;
        }

        /// <summary>按超频 ID 找卡片；找不到返回 null。</summary>
        public static UpgradeDefinition FindCard(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Cards.Count; i++)
            {
                if (Cards[i].SpecialId == id) return Cards[i];
            }
            return null;
        }

        /// <summary>当前武器可用的超频定义；近战与爆炸类按类别共享对应超频。</summary>
        public static IReadOnlyList<OverclockDefinition> ForWeapon(string weaponName)
        {
            var result = new List<OverclockDefinition>();
            if (string.IsNullOrEmpty(weaponName)) return result;
            for (int i = 0; i < All.Count; i++)
            {
                if (Matches(All[i], weaponName)) result.Add(All[i]);
            }
            return result;
        }

        /// <summary>当前武器可用的超频 ID 列表（供 GameDirector 推送给 PlayerWeapon）。</summary>
        public static List<string> IdsForWeapon(string weaponName)
        {
            var ids = new List<string>();
            if (string.IsNullOrEmpty(weaponName)) return ids;
            for (int i = 0; i < All.Count; i++)
            {
                if (Matches(All[i], weaponName)) ids.Add(All[i].Id);
            }
            return ids;
        }

        private static bool Matches(OverclockDefinition def, string weaponName)
        {
            if (def == null) return false;
            if (def.WeaponName == weaponName) return true;
            if (IsMeleeWeapon(weaponName) && (def.Id == MeleeBoomerangId || def.Id == MeleeWhirlwindId)) return true;
            if (IsExplosiveWeapon(weaponName) && def.Id == ExplosiveCarpetId) return true;
            return false;
        }

        private static bool IsMeleeWeapon(string weaponName)
        {
            for (int i = 0; i < MeleeWeaponNames.Length; i++)
            {
                if (MeleeWeaponNames[i] == weaponName) return true;
            }
            return false;
        }

        private static bool IsExplosiveWeapon(string weaponName)
        {
            for (int i = 0; i < ExplosiveWeaponNames.Length; i++)
            {
                if (ExplosiveWeaponNames[i] == weaponName) return true;
            }
            return false;
        }
    }
}
