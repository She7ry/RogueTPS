using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// 血包掉落判定：概率掉落 + 保底。纯函数，不依赖场景对象，可以脱离游戏直接验证。
    /// </summary>
    public static class HealthDropRule
    {
        /// <summary>
        /// 保底：连续 guaranteedEveryKills 次击杀都没掉时，这一次必掉。
        /// guaranteedEveryKills &lt;= 0 表示关闭保底。
        /// </summary>
        public static bool IsGuaranteed(int killsSinceLastDrop, int guaranteedEveryKills)
        {
            return guaranteedEveryKills > 0 && killsSinceLastDrop >= guaranteedEveryKills;
        }

        /// <summary>
        /// 这次击杀要不要掉血包。
        /// killsSinceLastDrop：距离上一次掉落已经连续击杀的敌人数（含当前这次）。
        /// random01：0~1 的随机数，真实运行时传 Random.value。
        /// </summary>
        public static bool ShouldDrop(int killsSinceLastDrop, float dropChance, int guaranteedEveryKills, float random01)
        {
            if (IsGuaranteed(killsSinceLastDrop, guaranteedEveryKills)) return true;
            // dropChance 拉满时必须真的必掉：Random.value 可能恰好返回 1.0，不能让它否决。
            if (dropChance >= 1f) return true;
            return random01 < Mathf.Clamp01(dropChance);
        }
    }
}
