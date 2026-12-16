using System.Collections.Generic;
using UnityEngine;

namespace RogueTPS.Upgrades
{
    public enum UpgradeEffect
    {
        Damage,
        FireRate,
        MaxHealth,
        MoveSpeed,
        CritChance,
        Multishot,
        LifeOnKill
    }

    public sealed class UpgradeDefinition
    {
        public string Title { get; }
        public string Description { get; }
        public UpgradeEffect Effect { get; }
        public float Value { get; }

        public UpgradeDefinition(string title, string description, UpgradeEffect effect, float value)
        {
            Title = title;
            Description = description;
            Effect = effect;
            Value = value;
        }
    }

    /// <summary>全部可选增益。要加新增益，在这里加一条，再在 GameDirector.ApplyUpgrade 里加对应处理。</summary>
    public static class UpgradeCatalog
    {
        public static readonly IReadOnlyList<UpgradeDefinition> All = new[]
        {
            new UpgradeDefinition("火力强化", "伤害 +25%", UpgradeEffect.Damage, 0.25f),
            new UpgradeDefinition("快速扳机", "射速 +20%", UpgradeEffect.FireRate, 0.2f),
            new UpgradeDefinition("急救包", "生命上限 +25，并回满", UpgradeEffect.MaxHealth, 25f),
            new UpgradeDefinition("轻装", "移动速度 +12%", UpgradeEffect.MoveSpeed, 0.12f),
            new UpgradeDefinition("致命瞄准", "暴击率 +15%", UpgradeEffect.CritChance, 0.15f),
            new UpgradeDefinition("多重射击", "每次开火多一发子弹", UpgradeEffect.Multishot, 1f),
            new UpgradeDefinition("以战养战", "每次击杀回复 4 点生命", UpgradeEffect.LifeOnKill, 4f),
        };

        public static List<UpgradeDefinition> PickRandom(int count)
        {
            var pool = new List<UpgradeDefinition>(All);
            var result = new List<UpgradeDefinition>();
            for (int i = 0; i < count && pool.Count > 0; i++)
            {
                int index = Random.Range(0, pool.Count);
                result.Add(pool[index]);
                pool.RemoveAt(index);
            }
            return result;
        }
    }
}
