using System;
using RogueTPS.Enemies;
using UnityEngine;

namespace RogueTPS.Waves
{
    /// <summary>波次配表里一类敌人的生成参数。数值都集中在这里，在 WaveTable 资产上调。</summary>
    [Serializable]
    public sealed class EnemyTypeConfig
    {
        public EnemyKind kind = EnemyKind.Swarm;

        [Tooltip("专属预制体。留空时按类型序号从刷怪器的兜底预制体数组里取。")]
        public GameObject prefab;

        [Tooltip("血量 = 预制体血量 × 该值 + healthPerWave ×（波次 - 1）")]
        public float healthScale = 1f;

        public float healthPerWave;

        [Tooltip("移动速度。<= 0 时沿用预制体上的速度。")]
        public float moveSpeed;

        public float speedPerWave;

        [Tooltip("速度上限。<= 0 时不封顶。")]
        public float maxSpeed;

        [Tooltip("生成时的体型缩放。")]
        public float scale = 1f;

        [Tooltip("受到击退的倍率。1 = 和原来一样，越小越推不动。")]
        public float knockbackScale = 1f;

        [Tooltip("近战伤害倍率（蜂群 / 重装 / Boss 用，远程 / 自爆忽略）。")]
        public float attackDamageScale = 1f;
    }
}
