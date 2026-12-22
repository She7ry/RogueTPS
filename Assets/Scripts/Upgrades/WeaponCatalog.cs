using System.Collections.Generic;

namespace RogueTPS.Upgrades
{
    /// <summary>
    /// 一把枪的数值表。Name 必须和 CharacterVisual.WeaponNames 里的模型名一致，
    /// 选中武器卡后 GameDirector 用这张表改写 PlayerWeapon，并切到同名模型。
    /// </summary>
    public sealed class WeaponDefinition
    {
        /// <summary>模型名（等于 CharacterVisual.WeaponNames 里的一项）。</summary>
        public string Name { get; }
        /// <summary>卡片上显示的名字。</summary>
        public string Title { get; }
        /// <summary>单发伤害。</summary>
        public float Damage { get; }
        /// <summary>每秒发射数。</summary>
        public float FireRate { get; }
        /// <summary>射程（米）。</summary>
        public float Range { get; }
        /// <summary>散布（度）。</summary>
        public float SpreadDegrees { get; }
        /// <summary>命中击退冲量。</summary>
        public float KnockbackImpulse { get; }
        public UpgradeRarity Rarity { get; }

        /// <summary>武器类别（专有增益按类别分槽保存）。</summary>
        public WeaponType WeaponType { get; }

        public WeaponDefinition(string name, string title, float damage, float fireRate, float range,
            float spreadDegrees, float knockbackImpulse, UpgradeRarity rarity, WeaponType weaponType = WeaponType.Undefined)
        {
            Name = name;
            Title = title;
            Damage = damage;
            FireRate = fireRate;
            Range = range;
            SpreadDegrees = spreadDegrees;
            KnockbackImpulse = knockbackImpulse;
            Rarity = rarity;
            WeaponType = weaponType;
        }

        /// <summary>卡片描述：直接列出这张表里的数值，改表卡片跟着变。</summary>
        public string Description => $"伤害 {Damage:0.#} · 射速 {FireRate:0.#}/秒 · 射程 {Range:0.#}";
    }

    /// <summary>
    /// 14 把枪的数值表（每把枪一行）。AK 一行和 Player.prefab 上 PlayerWeapon 的初始值一致，
    /// 其它行是初版数值，等策划调。武器卡不改暴击率、多重射击、击杀回血——那三项是增益叠出来的。
    /// </summary>
    public static class WeaponCatalog
    {
        public static readonly IReadOnlyList<WeaponDefinition> All = new[]
        {
            // 名称, 卡片名, 伤害, 射速, 射程, 散布, 击退, 稀有度, 类别（R1：设计定稿 6 类）
            new WeaponDefinition("AK", "突击步枪", 20f, 6f, 90f, 1.2f, 2.5f, UpgradeRarity.Common, WeaponType.Rifle),
            new WeaponDefinition("SMG", "冲锋枪", 12f, 11f, 60f, 2.6f, 1.6f, UpgradeRarity.Common, WeaponType.Rifle),
            new WeaponDefinition("Pistol", "手枪", 24f, 5f, 70f, 0.8f, 2.0f, UpgradeRarity.Common, WeaponType.Pistol),
            new WeaponDefinition("Revolver_Small", "小左轮", 28f, 4.2f, 75f, 1.0f, 2.2f, UpgradeRarity.Common, WeaponType.Pistol),
            new WeaponDefinition("Knife_1", "匕首", 60f, 2.6f, 9f, 3.0f, 3.0f, UpgradeRarity.Common, WeaponType.Melee),
            new WeaponDefinition("Revolver", "左轮", 45f, 2.6f, 80f, 0.6f, 3.0f, UpgradeRarity.Rare, WeaponType.Pistol),
            new WeaponDefinition("Shotgun", "霰弹枪", 34f, 2.8f, 35f, 4.5f, 5.0f, UpgradeRarity.Rare, WeaponType.Shotgun),
            new WeaponDefinition("ShortCannon", "短管炮", 42f, 2.2f, 65f, 2.2f, 4.0f, UpgradeRarity.Rare, WeaponType.Shotgun),
            new WeaponDefinition("GrenadeLauncher", "榴弹发射器", 60f, 1.8f, 70f, 2.0f, 5.0f, UpgradeRarity.Rare, WeaponType.Explosive),
            new WeaponDefinition("Knife_2", "战术刀", 75f, 2.2f, 10f, 2.5f, 3.5f, UpgradeRarity.Rare, WeaponType.Melee),
            new WeaponDefinition("Shovel", "铁锹", 110f, 1.5f, 11f, 3.0f, 6.0f, UpgradeRarity.Rare, WeaponType.Melee),
            new WeaponDefinition("Sniper", "狙击枪", 110f, 1.0f, 160f, 0.1f, 4.0f, UpgradeRarity.Epic, WeaponType.Sniper),
            new WeaponDefinition("Sniper_2", "重型狙击枪", 150f, 0.85f, 180f, 0.05f, 5.0f, UpgradeRarity.Epic, WeaponType.Sniper),
            new WeaponDefinition("RocketLauncher", "火箭筒", 100f, 1.2f, 100f, 1.0f, 6.0f, UpgradeRarity.Epic, WeaponType.Explosive),
        };

        /// <summary>按模型名找数值表；找不到返回 null。</summary>
        public static WeaponDefinition Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            for (int i = 0; i < All.Count; i++)
            {
                if (All[i].Name == name) return All[i];
            }
            return null;
        }

        /// <summary>把一行数值表包成一张武器卡（UpgradeCatalog.All 里存的就是这些实例）。</summary>
        public static UpgradeDefinition CreateCard(WeaponDefinition weapon)
        {
            if (weapon == null) return null;
            return new UpgradeDefinition(weapon.Title, weapon.Description, UpgradeEffect.Weapon, 0f, weapon.Rarity, weapon);
        }
    }
}
