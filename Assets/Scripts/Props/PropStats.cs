using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// 道具线的累计计数，供自动化断言读取。
    /// 每次进入运行时（SubsystemRegistration）自动清零；同一次运行里重开场景不会清零，需要时手动调用 Reset()。
    /// </summary>
    public static class PropStats
    {
        /// <summary>累计掉落（实际生成出来）的血包数量。</summary>
        public static int HealthPickupsDropped { get; internal set; }

        /// <summary>其中靠保底强制掉落的数量。</summary>
        public static int PityDrops { get; internal set; }

        /// <summary>累计被玩家拾取的血包数量。</summary>
        public static int HealthPickupsCollected { get; internal set; }

        /// <summary>累计被掉落组件观察到死亡的敌人数（只统计挂了 HealthPickupDropper 的敌人）。</summary>
        public static int EnemyKills { get; internal set; }

        /// <summary>距离上一次成功掉落已经连续击杀的敌人数（含当前这次）。保底判定读这个值。</summary>
        public static int KillsSinceLastDrop { get; internal set; }

        /// <summary>累计爆炸的桶数量。</summary>
        public static int BarrelExplosions { get; internal set; }

        /// <summary>累计被爆炸范围扣血的敌人数（同一次爆炸里同一个敌人只算一次）。</summary>
        public static int EnemiesDamagedByExplosions { get; internal set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnLoad()
        {
            Reset();
        }

        /// <summary>手动清零全部计数。</summary>
        public static void Reset()
        {
            HealthPickupsDropped = 0;
            PityDrops = 0;
            HealthPickupsCollected = 0;
            EnemyKills = 0;
            KillsSinceLastDrop = 0;
            BarrelExplosions = 0;
            EnemiesDamagedByExplosions = 0;
        }
    }
}
