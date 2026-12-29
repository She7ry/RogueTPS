namespace RogueTPS.Progression
{
    /// <summary>
    /// 一条横向解锁项：描述解锁条件与它放出的内容（武器 / 月相卡 / 超频 / 装备 / 核心异能 / 角色）。
    /// 目录是静态只读数据，解锁状态由 UnlockManager 持久化。
    /// </summary>
    public sealed class UnlockDefinition
    {
        /// <summary>稳定 ID（存档与查询用，不要改）。</summary>
        public string Id { get; }

        /// <summary>显示名（如「左轮」）。</summary>
        public string Title { get; }

        /// <summary>解锁条件描述（如「单局累计暴击击杀 40 次」）。</summary>
        public string Description { get; }

        /// <summary>分类键：weapon / cursed / overclock / equipment / relic / archetype。</summary>
        public string Category { get; }

        /// <summary>该解锁项放出的内容键（武器名 / 卡牌标题 / 装备 ID / 灵佑 ID / 角色 ID / 超频 ID）。</summary>
        public string ContentKey { get; }

        /// <summary>分类中文名（面板直接显示）。</summary>
        public string CategoryLabel { get; }

        public UnlockDefinition(string id, string title, string description, string category, string contentKey)
        {
            Id = id ?? string.Empty;
            Title = title ?? string.Empty;
            Description = description ?? string.Empty;
            Category = category ?? string.Empty;
            ContentKey = contentKey ?? string.Empty;
            CategoryLabel = LabelFor(category);
        }

        private static string LabelFor(string category)
        {
            switch (category)
            {
                case "weapon": return "武器";
                case "cursed": return "月相卡";
                case "overclock": return "超频改造";
                case "equipment": return "主动装备";
                case "relic": return "核心异能";
                case "archetype": return "角色";
                default: return string.Empty;
            }
        }
    }
}
