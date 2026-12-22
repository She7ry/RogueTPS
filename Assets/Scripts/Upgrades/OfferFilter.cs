using System.Collections.Generic;

namespace RogueTPS.Upgrades
{
    /// <summary>
    /// 发牌过滤器：候选池在抽卡前按"排除、当前武器类别、叠加上限、是否只要 Buff"过滤。
    /// 空池兜底时由调用方逐级放宽 IgnoreStacks / IgnoreScope。
    /// </summary>
    public sealed class OfferFilter
    {
        /// <summary>玩家当前武器的类别：专有卡只在持有同类武器时出现（R1）。</summary>
        public WeaponType CurrentWeaponType;

        /// <summary>已选卡片的层数（按引用查）；null 表示不做叠满过滤。</summary>
        public IReadOnlyDictionary<UpgradeDefinition, int> Stacks;

        /// <summary>本次不出现的卡（上一批候选、当前已经拿着的武器卡）。</summary>
        public IReadOnlyList<UpgradeDefinition> Exclude;

        /// <summary>只要 Buff 卡（三选一保底用）。</summary>
        public bool BuffOnly;

        /// <summary>空池兜底：忽略叠满过滤。</summary>
        public bool IgnoreStacks;

        /// <summary>空池兜底：忽略专有卡的类别过滤。</summary>
        public bool IgnoreScope;

        public bool Allows(UpgradeDefinition candidate)
        {
            if (candidate == null) return false;
            if (Contains(Exclude, candidate)) return false;
            if (BuffOnly && candidate.IsWeapon) return false;

            // R1：玩家当前没有这类武器时，专有卡不进候选池。
            if (!IgnoreScope && candidate.Scope == UpgradeScope.Exclusive && !candidate.AppliesTo(CurrentWeaponType)) return false;

            // R2：叠满上限的卡不再出现。
            if (!IgnoreStacks && candidate.MaxStacks > 0 && Stacks != null
                && Stacks.TryGetValue(candidate, out int stacks) && stacks >= candidate.MaxStacks) return false;

            return true;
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
