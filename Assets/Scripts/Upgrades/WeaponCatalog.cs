using System.Collections.Generic;
using UnityEngine;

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
        /// <summary>单发伤害（多弹丸时指单颗弹丸的伤害）。</summary>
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

        /// <summary>每次开火的基础弹丸数（近战时等于一次挥击）。</summary>
        public int PelletCount { get; }
        /// <summary>溅射半径（米）；0 = 无溅射。</summary>
        public float SplashRadius { get; }
        /// <summary>溅射伤害比例（相对该弹丸的直击伤害）。</summary>
        public float SplashRatio { get; }
        /// <summary>穿透的额外目标数；近战时直接表示一次挥击的命中上限。</summary>
        public int PierceCount { get; }
        /// <summary>近战挥击弧（度）；0 = 不是近战。</summary>
        public float MeleeArcDegrees { get; }
        /// <summary>距离衰减的开始距离（米）。</summary>
        public float FalloffStartDistance { get; }
        /// <summary>距离衰减的结束距离（米）。</summary>
        public float FalloffEndDistance { get; }
        /// <summary>衰减到结束距离时的伤害比例。</summary>
        public float FalloffMinRatio { get; }
        /// <summary>总弹丸数上限；0 = 不设上限。</summary>
        public int PelletCap { get; }
        /// <summary>每层多重射击增加的弹丸数（霰弹类 +3，其余 +1）。</summary>
        public int MultishotPelletsPerStack { get; }
        /// <summary>弹匣容量；0 = 无限弹药或近战无弹匣。</summary>
        public int MagazineSize { get; }
        /// <summary>基础换弹时长（秒）；无弹匣时为 0。</summary>
        public float ReloadTime { get; }

        /// <summary>是不是近战武器（按数据判断，不看类别）。</summary>
        public bool IsMelee => MeleeArcDegrees > 0f;

        /// <summary>一次开火最多命中几个目标：近战取命中上限，其余 = 1 + 穿透数。</summary>
        public int MaxHitTargets => IsMelee ? Mathf.Max(1, PierceCount) : 1 + PierceCount;

        /// <summary>有没有溅射。</summary>
        public bool HasSplash => SplashRadius > 0f && SplashRatio > 0f;

        /// <summary>有没有距离衰减。</summary>
        public bool HasFalloff => FalloffEndDistance > FalloffStartDistance;

        public WeaponDefinition(string name, string title, float damage, float fireRate, float range,
            float spreadDegrees, float knockbackImpulse, UpgradeRarity rarity, WeaponType weaponType = WeaponType.Undefined,
            int pelletCount = 1, float splashRadius = 0f, float splashRatio = 0f, int pierceCount = 0,
            float meleeArcDegrees = 0f, float falloffStartDistance = 0f, float falloffEndDistance = 0f,
            float falloffMinRatio = 1f, int pelletCap = 0, int multishotPelletsPerStack = 1,
            int magazineSize = 0, float reloadTime = 0f)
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
            PelletCount = Mathf.Max(1, pelletCount);
            SplashRadius = Mathf.Max(0f, splashRadius);
            SplashRatio = Mathf.Clamp01(splashRatio);
            PierceCount = Mathf.Max(0, pierceCount);
            MeleeArcDegrees = Mathf.Max(0f, meleeArcDegrees);
            FalloffStartDistance = Mathf.Max(0f, falloffStartDistance);
            FalloffEndDistance = Mathf.Max(0f, falloffEndDistance);
            FalloffMinRatio = Mathf.Clamp01(falloffMinRatio);
            PelletCap = Mathf.Max(0, pelletCap);
            MultishotPelletsPerStack = Mathf.Max(1, multishotPelletsPerStack);
            MagazineSize = Mathf.Max(0, magazineSize);
            ReloadTime = Mathf.Max(0f, reloadTime);

            // 穿透与溅射互斥（近战除外：近战的 PierceCount 是命中上限）。
            if (HasSplash && PierceCount > 0 && !IsMelee)
            {
                Debug.LogWarning($"[WeaponCatalog] {name} 同时带溅射和穿透，按设计规格二者应互斥。");
            }
        }

        /// <summary>卡片描述：直接列出这张表里的数值，改表卡片跟着变。</summary>
        public string Description
        {
            get
            {
                string type = WeaponTypeInfo.DisplayName(WeaponType);
                if (IsMelee)
                {
                    return $"{type} · 命中上限 {MaxHitTargets} · 伤害 {Damage:0.##} · 射速 {FireRate:0.##}/秒 · 射程 {Range:0.##} · 挥击弧 {MeleeArcDegrees:0.##}°";
                }

                string text = $"{type} · 弹丸 {PelletCount} · 伤害 {Damage:0.##} · 射速 {FireRate:0.##}/秒 · 射程 {Range:0.##}";
                if (HasSplash) text += $" · 溅射 {SplashRadius:0.##} m / {SplashRatio * 100f:0.##}%";
                if (PierceCount > 0) text += $" · 穿透 {PierceCount}";
                if (MagazineSize > 0) text += $" · 弹匣 {MagazineSize} / 换弹 {ReloadTime:0.##}s";
                return text;
            }
        }
    }

    /// <summary>
    /// 14 把枪的数值表（每把枪一行），数值取自设计规格 5.2。Player.prefab 上 PlayerWeapon 的初始值是旧版 AK 数值，
    /// 开局会按这里的 AK 行重新对齐。武器卡不改暴击率、多重射击、击杀回血——那三项是增益叠出来的。
    /// </summary>
    public static class WeaponCatalog
    {
        public static readonly IReadOnlyList<WeaponDefinition> All = new[]
        {
            // 名称, 卡片名, 伤害, 射速, 射程, 散布, 击退, 稀有度, 类别, 弹丸, 溅射半径, 溅射比例, 穿透, 近战弧, 衰减起, 衰减止, 衰减下限, 弹丸上限, 每层多重
            new WeaponDefinition("AK", "突击步枪", 22f, 6f, 90f, 1.2f, 2.5f, UpgradeRarity.Common, WeaponType.Rifle, magazineSize: 30, reloadTime: 1.4f),
            new WeaponDefinition("SMG", "冲锋枪", 11f, 13f, 55f, 2.6f, 1.6f, UpgradeRarity.Common, WeaponType.Rifle, magazineSize: 40, reloadTime: 1.3f),
            new WeaponDefinition("Pistol", "手枪", 25f, 5f, 70f, 0f, 2.0f, UpgradeRarity.Common, WeaponType.Pistol, magazineSize: 12, reloadTime: 1.0f),
            new WeaponDefinition("Revolver_Small", "小左轮", 32f, 4f, 75f, 0.5f, 2.2f, UpgradeRarity.Common, WeaponType.Pistol, magazineSize: 8, reloadTime: 1.4f),
            new WeaponDefinition("Knife_1", "匕首", 65f, 2.6f, 9f, 0f, 3.0f, UpgradeRarity.Common, WeaponType.Melee, 1, 0f, 0f, 1, 120f),
            new WeaponDefinition("Revolver", "左轮", 52f, 2.5f, 80f, 0.3f, 3.0f, UpgradeRarity.Rare, WeaponType.Pistol, magazineSize: 6, reloadTime: 1.6f),
            new WeaponDefinition("Shotgun", "霰弹枪", 12f, 1.7f, 32f, 4.5f, 5.0f, UpgradeRarity.Rare, WeaponType.Shotgun, 8, 0f, 0f, 0, 0f, 10f, 32f, 0.5f, 18, 3, magazineSize: 8, reloadTime: 1.8f),
            new WeaponDefinition("ShortCannon", "短管炮", 20f, 1.35f, 28f, 3.5f, 7.5f, UpgradeRarity.Rare, WeaponType.Shotgun, 6, 0f, 0f, 0, 0f, 8f, 28f, 0.5f, 16, 3, magazineSize: 6, reloadTime: 1.7f),
            new WeaponDefinition("GrenadeLauncher", "榴弹发射器", 65f, 1.8f, 70f, 2.0f, 5.0f, UpgradeRarity.Rare, WeaponType.Explosive, 1, 4.0f, 0.5f, magazineSize: 6, reloadTime: 1.9f),
            new WeaponDefinition("Knife_2", "战术刀", 80f, 2.2f, 10f, 0f, 3.5f, UpgradeRarity.Rare, WeaponType.Melee, 1, 0f, 0f, 2, 120f),
            new WeaponDefinition("Shovel", "铁锹", 120f, 1.5f, 11f, 0f, 6.0f, UpgradeRarity.Rare, WeaponType.Melee, 1, 0f, 0f, 3, 120f),
            new WeaponDefinition("Sniper", "狙击枪", 120f, 1.0f, 160f, 0.1f, 4.0f, UpgradeRarity.Epic, WeaponType.Sniper, 1, 0f, 0f, 2, magazineSize: 5, reloadTime: 2.0f),
            new WeaponDefinition("Sniper_2", "重型狙击枪", 150f, 0.85f, 180f, 0.05f, 5.0f, UpgradeRarity.Epic, WeaponType.Sniper, 1, 0f, 0f, 3, magazineSize: 4, reloadTime: 2.2f),
            new WeaponDefinition("RocketLauncher", "火箭筒", 100f, 1.2f, 100f, 1.0f, 6.0f, UpgradeRarity.Epic, WeaponType.Explosive, 1, 6.0f, 0.6f, magazineSize: 4, reloadTime: 2.2f),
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

        /// <summary>武器改装卡：每把枪一张，只给当前手持且未满 Mk.V 的枪加 1 级。</summary>
        public static UpgradeDefinition CreateUpgradeCard(WeaponDefinition weapon)
        {
            if (weapon == null) return null;
            string title = $"{weapon.Title} 改装";
            const string description = "当前武器升 1 级：每级伤害 +12%、射速 +6%，可叠加，最高 Mk.V";
            return UpgradeDefinition.WeaponUpgrade(title, description, weapon.Name, weapon.Rarity);
        }
    }
}
