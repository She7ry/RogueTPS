using System;
using RogueTPS.Enemies;
using UnityEngine;

namespace RogueTPS.Waves
{
    /// <summary>波次配表的一行：这一波各类敌人各出几只。Boss 不在这里，由 bossEveryWaves 决定。</summary>
    [Serializable]
    public sealed class WaveRow
    {
        [Tooltip("波次号（从 1 开始）。")]
        public int wave = 1;

        public int swarm;
        public int heavy;
        public int ranged;
        public int bomber;

        public int GetCount(EnemyKind kind)
        {
            switch (kind)
            {
                case EnemyKind.Swarm: return swarm;
                case EnemyKind.Heavy: return heavy;
                case EnemyKind.Ranged: return ranged;
                case EnemyKind.Bomber: return bomber;
                default: return 0;
            }
        }
    }
}
