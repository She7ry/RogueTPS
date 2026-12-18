namespace RogueTPS.Enemies
{
    /// <summary>
    /// 敌人类型。血量 / 速度 / 缩放这些生成参数在 Waves 目录的波次配表（WaveTable）里按类型配置。
    /// 枚举值同时用作「兜底预制体数组」的下标（见 WaveSpawner.ResolvePrefab）。
    /// </summary>
    public enum EnemyKind
    {
        /// <summary>蜂群：近战，血少速度快，体型小。</summary>
        Swarm = 0,

        /// <summary>重装：近战，血厚速度慢，体型大。</summary>
        Heavy = 1,

        /// <summary>远程：和玩家保持距离并发射弹丸。</summary>
        Ranged = 2,

        /// <summary>自爆：贴近后引爆，对范围内玩家造成伤害。</summary>
        Bomber = 3,

        /// <summary>Boss：每 5 波一只的放大版近战。</summary>
        Boss = 4
    }
}
