namespace RogueTPS.Game
{
    /// <summary>特殊奖励三选一类型（E2 稀有宝箱、E4 挑战房、E3 路线奖励、F5 无尽额外奖励）。</summary>
    public enum RewardOfferKind
    {
        /// <summary>限定 Rare/Epic 稀有度池的三选一（候选不足时用剩余池补齐）。</summary>
        RareOrEpic = 0,
        /// <summary>连续两次普通三选一（诅咒宝箱奖励）。</summary>
        DoubleNormal = 1,
        /// <summary>无伤试炼专属三选一：随机 Epic Buff / 当前武器 Mk+1（满级改 80 晶币）/ 随机进化或 Rare Buff。</summary>
        PerfectChallenge = 2
    }
}
