using System.Collections.Generic;
using UnityEngine;

namespace RogueTPS.Upgrades
{
    /// <summary>武器类别的显示名与类别色（卡片描述与 HUD 共用）。</summary>
    public static class WeaponTypeInfo
    {
        private static readonly Dictionary<WeaponType, string> Names = new Dictionary<WeaponType, string>
        {
            { WeaponType.Rifle, "步枪" },
            { WeaponType.Pistol, "手枪" },
            { WeaponType.Shotgun, "霰弹" },
            { WeaponType.Melee, "近战" },
            { WeaponType.Sniper, "狙击" },
            { WeaponType.Explosive, "爆炸" },
        };

        private static readonly Dictionary<WeaponType, UnityEngine.Color> Colors = new Dictionary<WeaponType, UnityEngine.Color>
        {
            { WeaponType.Rifle, new UnityEngine.Color(0.36f, 0.84f, 0.48f) },
            { WeaponType.Pistol, new UnityEngine.Color(0.38f, 0.68f, 1.0f) },
            { WeaponType.Shotgun, new UnityEngine.Color(1.0f, 0.62f, 0.18f) },
            { WeaponType.Melee, new UnityEngine.Color(0.92f, 0.30f, 0.28f) },
            { WeaponType.Sniper, new UnityEngine.Color(0.72f, 0.42f, 1.0f) },
            { WeaponType.Explosive, new UnityEngine.Color(1.0f, 0.84f, 0.25f) },
        };

        /// <summary>类别显示名；未知类别返回"未知"。</summary>
        public static string DisplayName(WeaponType type)
        {
            return Names.TryGetValue(type, out string name) ? name : "未知";
        }

        /// <summary>类别色；未知类别返回白色。</summary>
        public static UnityEngine.Color Color(WeaponType type)
        {
            return Colors.TryGetValue(type, out UnityEngine.Color color) ? color : UnityEngine.Color.white;
        }
    }
}
