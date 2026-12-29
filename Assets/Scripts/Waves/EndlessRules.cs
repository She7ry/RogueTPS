using RogueTPS.Enemies;
using UnityEngine;

namespace RogueTPS.Waves
{
    /// <summary>末位地图无尽尾段（F5）每波随机附加的全局怪物强化词条。</summary>
    public enum WaveMutation
    {
        None = 0,
        /// <summary>迅捷之风：本波怪移速 +25%。</summary>
        SwiftWind = 1,
        /// <summary>厚质甲壳：本波怪生命 +40%、护甲减伤 2 点（保底 50%）。</summary>
        ThickShell = 2,
        /// <summary>自爆狂热：本波小怪死亡 15% 概率原地小爆炸。</summary>
        VolatileDeath = 3,
        /// <summary>能量护盾：本波怪出场自带 30 点护盾。</summary>
        EnergyShield = 4,
        /// <summary>巨大化：体型 ×1.25、击退抗性提升、血量 +30%。</summary>
        Giant = 5
    }

    /// <summary>无尽词条的名称、说明与数值常量。</summary>
    public static class EndlessRules
    {
        public const float SwiftSpeedMultiplier = 1.25f;
        public const float ThickShellHealthMultiplier = 1.4f;
        public const float ThickShellArmorFlat = 2f;
        public const float VolatileChance = 0.15f;
        public const float VolatilePlayerDamage = 10f;
        public const float VolatileEnemyDamage = 30f;
        public const float VolatileRadius = 2.5f;
        public const float EnergyShieldAmount = 30f;
        public const float GiantScaleMultiplier = 1.25f;
        public const float GiantHealthMultiplier = 1.3f;
        public const float GiantKnockbackScale = 0.5f;

        /// <summary>无尽几何血量成长：第 10 波后每多 1 波 ×1.04。</summary>
        public const float EndlessGeometricGrowth = 1.04f;
        public const int EndlessGrowthStartWave = 10;

        private static readonly WaveMutation[] Pool =
        {
            WaveMutation.SwiftWind,
            WaveMutation.ThickShell,
            WaveMutation.VolatileDeath,
            WaveMutation.EnergyShield,
            WaveMutation.Giant,
        };

        public static string DisplayName(WaveMutation mutation)
        {
            switch (mutation)
            {
                case WaveMutation.SwiftWind: return "迅捷之风";
                case WaveMutation.ThickShell: return "厚质甲壳";
                case WaveMutation.VolatileDeath: return "自爆狂热";
                case WaveMutation.EnergyShield: return "能量护盾";
                case WaveMutation.Giant: return "巨大化";
                default: return "无";
            }
        }

        public static string Description(WaveMutation mutation)
        {
            switch (mutation)
            {
                case WaveMutation.SwiftWind: return "本波怪物移速 +25%";
                case WaveMutation.ThickShell: return "本波怪物生命 +40%、护甲减伤 2 点";
                case WaveMutation.VolatileDeath: return "本波小怪死亡有 15% 概率原地小爆炸";
                case WaveMutation.EnergyShield: return "本波怪物出场自带 30 点护盾";
                case WaveMutation.Giant: return "本波怪物巨大化：体型 ×1.25、血量 +30%";
                default: return string.Empty;
            }
        }

        /// <summary>抽一个与上一波不同的词条；首次随机。</summary>
        public static WaveMutation Pick(WaveMutation previous)
        {
            var candidates = new System.Collections.Generic.List<WaveMutation>(Pool.Length);
            for (int i = 0; i < Pool.Length; i++)
            {
                if (Pool[i] != previous) candidates.Add(Pool[i]);
            }
            if (candidates.Count == 0) return WaveMutation.None;
            return candidates[Random.Range(0, candidates.Count)];
        }

        /// <summary>无尽几何血量倍率：wave ≤ 10 为 1，之后每多一波 ×1.04。</summary>
        public static float GeometricHealthMultiplier(int wave)
        {
            if (wave <= EndlessGrowthStartWave) return 1f;
            return Mathf.Pow(EndlessGeometricGrowth, wave - EndlessGrowthStartWave);
        }
    }
}
