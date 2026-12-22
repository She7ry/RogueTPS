namespace RogueTPS.Upgrades
{
    /// <summary>增益的作用范围。</summary>
    public enum UpgradeScope
    {
        /// <summary>通用：换枪保留。</summary>
        General,

        /// <summary>专有：绑定一种武器类别，换到别的类别时休眠、换回即恢复。</summary>
        Exclusive
    }
}
