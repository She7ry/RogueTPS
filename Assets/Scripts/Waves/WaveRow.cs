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

        /// <summary>复制这一行，只把波次号改成 wave（无尽行用）。</summary>
        public WaveRow Clone(int wave)
        {
            return new WaveRow
            {
                wave = wave,
                swarm = swarm,
                heavy = heavy,
                ranged = ranged,
                bomber = bomber
            };
        }

        /// <summary>给某一类敌人再加 extra 只（无尽行用）。Boss 不在行里，加了也没用。</summary>
        public void AddCount(EnemyKind kind, int extra)
        {
            switch (kind)
            {
                case EnemyKind.Swarm: swarm += extra; break;
                case EnemyKind.Heavy: heavy += extra; break;
                case EnemyKind.Ranged: ranged += extra; break;
                case EnemyKind.Bomber: bomber += extra; break;
            }
        }
    }
}
