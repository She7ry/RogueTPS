using System.Collections.Generic;

namespace RogueTPS.Upgrades
{
    /// <summary>
    /// 发牌过滤器：候选池在抽卡前按"排除、当前武器类别、叠加上限、前置卡、是否只要 Buff、武器类卡数量"过滤。
    /// 空池兜底时由调用方逐级放宽 IgnoreStacks / IgnoreScope。
    /// </summary>
    public sealed class OfferFilter
    {
        /// <summary>玩家当前武器的类别：专有卡只在持有同类武器时出现（R1）。</summary>
        public WeaponType CurrentWeaponType;

        /// <summary>已选卡片的层数（按引用查）；null 表示不做叠满 / 前置过滤。</summary>
        public IReadOnlyDictionary<UpgradeDefinition, int> Stacks;

        /// <summary>本次不出现的卡（上一批候选、当前已经拿着的武器卡）。</summary>
        public IReadOnlyList<UpgradeDefinition> Exclude;

        /// <summary>只要 Buff 卡（三选一保底用）。</summary>
        public bool BuffOnly;

        /// <summary>空池兜底：忽略叠满过滤。</summary>
        public bool IgnoreStacks;

        /// <summary>空池兜底：忽略专有卡的类别过滤。</summary>
        public bool IgnoreScope;

        /// <summary>空池兜底：忽略前置卡过滤（默认不允许）。</summary>
        public bool IgnoreRequires;

        /// <summary>每批最多几张武器类卡（换枪卡 + 改装卡）；-1 = 不限。</summary>
        public int MaxWeaponCards = -1;

        /// <summary>只允许武器改装卡进候选（挑「武器类卡」名额的改装侧时用）。</summary>
        public bool WeaponUpgradeOnly;

        /// <summary>玩家当前拿着的武器模型名：改装卡只匹配这把枪；空 = 不按名字过滤。</summary>
        public string CurrentWeaponName;

        /// <summary>当前武器的改装等级（1 = Mk.I）。</summary>
        public int WeaponLevel = 1;

        /// <summary>改装等级上限（GameDirector.MaxWeaponLevel）；达到后改装卡不再进候选。</summary>
        public int MaxWeaponLevel;

        /// <summary>
        /// 流派软定向倍率（1 = 关闭）：在"已按稀有度选出稀有度"之后的同稀有度池里，
        /// 对玩家已持有同 Tag ≥2 层的卡把权重乘上它；不改变稀有度总权重。
        /// </summary>
        public float TagWeightMultiplier = 1f;

        /// <summary>玩家当前是否持有主动装备（「自动释放协议」这类前置卡用）。</summary>
        public bool HasEquipment;

        /// <summary>是否允许月相 / 诅咒卡进入候选（仅 F2 祸福同箱、F3 月相池专用发牌时打开）。</summary>
        public bool AllowCursed;

        /// <summary>是否允许角色觉醒卡进入候选（仅 F4 觉醒三选一专用发牌时打开）。</summary>
        public bool AllowAwakening;

        /// <summary>忽略解锁/封存过滤（仅极端空池兜底或测试用，默认 false）。</summary>
        public bool IgnoreUnlocks;

        public bool Allows(UpgradeDefinition candidate)
        {
            if (candidate == null) return false;
            if (candidate.IsEvolution) return false; // 进化卡只由 GameDirector 的进化注入放进取舍
            if (candidate.IsCoreRelic) return false; // 核心异能走开局专属三选一
            if (candidate.IsOverclock) return false; // 超频卡只由 GameDirector 的武器超频注入
            if (candidate.IsCursed && !AllowCursed) return false;
            if (candidate.IsAwakening && !AllowAwakening) return false;
            if (!IgnoreUnlocks && !candidate.IsAwakening
                && !RogueTPS.Progression.UnlockManager.AllowsCard(candidate)) return false;
            if (Contains(Exclude, candidate)) return false;
            if (BuffOnly && (candidate.IsWeaponCard || candidate.IsEquipment || candidate.IsCursed || candidate.IsAwakening)) return false;
            if (WeaponUpgradeOnly && !candidate.IsWeaponUpgrade) return false;

            // 改装卡：只认当前拿着的枪，且等级未满。
            if (candidate.IsWeaponUpgrade)
            {
                if (!string.IsNullOrEmpty(CurrentWeaponName) && candidate.UpgradeTargetWeaponName != CurrentWeaponName) return false;
                if (MaxWeaponLevel > 0 && WeaponLevel >= MaxWeaponLevel) return false;
            }

            // 前置卡：必须在 Stacks 里拿过且层数 > 0。
            if (!IgnoreRequires && candidate.Requires != null)
            {
                bool met = Stacks != null && Stacks.TryGetValue(candidate.Requires, out int requiredStacks) && requiredStacks > 0;
                if (!met) return false;
            }

            // 前置：需要已持有主动装备（自动释放协议）。
            if (!IgnoreRequires && candidate.RequiresEquipment && !HasEquipment) return false;

            // 前置：需要至少持有两种不同元素卡（反应炉心）。
            if (!IgnoreRequires && candidate.RequiresTwoElements && CountElementCards() < 2) return false;

            // R1：玩家当前没有这类武器时，专有卡不进候选池。
            if (!IgnoreScope && candidate.Scope == UpgradeScope.Exclusive && !candidate.AppliesTo(CurrentWeaponType)) return false;

            // R2：叠满上限的卡不再出现。
            if (!IgnoreStacks && candidate.MaxStacks > 0 && Stacks != null
                && Stacks.TryGetValue(candidate, out int stacks) && stacks >= candidate.MaxStacks) return false;

            return true;
        }

        private int CountElementCards()
        {
            if (Stacks == null) return 0;
            int fire = 0;
            int frost = 0;
            int thunder = 0;
            foreach (var pair in Stacks)
            {
                if (pair.Key == null || pair.Value <= 0) continue;
                switch (pair.Key.Effect)
                {
                    case UpgradeEffect.FireBullet: fire = 1; break;
                    case UpgradeEffect.FrostBullet: frost = 1; break;
                    case UpgradeEffect.ThunderBullet: thunder = 1; break;
                }
            }
            return fire + frost + thunder;
        }

        private static bool Contains(IReadOnlyList<UpgradeDefinition> list, UpgradeDefinition candidate)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], candidate)) return true;
            }
            return false;
        }
    }
}
