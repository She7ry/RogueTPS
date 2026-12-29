using System;
using System.Collections.Generic;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Progression
{
    /// <summary>
    /// F1 横向解锁池：解锁目录、PlayerPrefs 持久化、跨局累计计数、条件判定与 Buff 封存。
    /// 只负责数据与计数；运行时事件到这里的接线由 GameDirector 完成。
    /// </summary>
    public static class UnlockManager
    {
        /// <summary>PlayerPrefs 存档键（格式版本 v1）。</summary>
        public const string SaveKey = "roguetps.unlocks.v1";

        private const string CategoryWeapon = "weapon";
        private const string CategoryCursed = "cursed";
        private const string CategoryOverclock = "overclock";
        private const string CategoryEquipment = "equipment";
        private const string CategoryRelic = "relic";
        private const string CategoryArchetype = "archetype";

        private const string WeaponRevolverUnlockId = "weapon_revolver";
        private const string WeaponKnife2UnlockId = "weapon_knife2";
        private const string WeaponShovelUnlockId = "weapon_shovel";
        private const string WeaponShortCannonUnlockId = "weapon_shortcannon";
        private const string WeaponSniper2UnlockId = "weapon_sniper2";
        private const string WeaponRocketUnlockId = "weapon_rocket";

        private const string CursedGlassUnlockId = "cursed_glass";
        private const string CursedGlassTitle = "塑形玻璃";

        private const string OverclockAkBurstId = "ak_burst";
        private const string OverclockAkArcId = "ak_arc";
        private const string OverclockShotgunSlugId = "shotgun_slug";
        private const string OverclockShotgunDragonId = "shotgun_dragon";
        private const string OverclockMeleeBoomerangId = "melee_boomerang";
        private const string OverclockMeleeWhirlwindId = "melee_whirlwind";
        private const string OverclockSniperRailId = "sniper_rail";
        private const string OverclockExplosiveCarpetId = "explosive_carpet";

        private const string OverclockAkBurstUnlockId = "overclock_ak_burst";
        private const string OverclockAkArcUnlockId = "overclock_ak_arc";
        private const string OverclockShotgunSlugUnlockId = "overclock_shotgun_slug";
        private const string OverclockShotgunDragonUnlockId = "overclock_shotgun_dragon";
        private const string OverclockMeleeBoomerangUnlockId = "overclock_melee_boomerang";
        private const string OverclockMeleeWhirlwindUnlockId = "overclock_melee_whirlwind";
        private const string OverclockSniperRailUnlockId = "overclock_sniper_rail";
        private const string OverclockExplosiveCarpetUnlockId = "overclock_explosive_carpet";

        private const string EquipmentRailgunUnlockId = "equipment_railgun";
        private const string EquipmentSentryUnlockId = "equipment_sentry";
        private const string EquipmentShieldPulseUnlockId = "equipment_shieldpulse";

        private const string RelicBladeMasterUnlockId = "relic_blade_master";
        private const string RelicLoneWolfUnlockId = "relic_lone_wolf";
        private const string RelicGaleStepUnlockId = "relic_gale_step";

        private const string ArchetypeRangerUnlockId = "archetype_ranger";
        private const string ArchetypeDemolitionistUnlockId = "archetype_demolitionist";
        private const string ArchetypeBulwarkUnlockId = "archetype_bulwark";

        private const string MeleeKillsCounterKey = "meleeKills";
        private const string ExplosionKillsCounterKey = "explosionKills";
        private const string EquipmentUsesCounterKey = "equipmentUses";
        private const string DashesCounterKey = "dashes";
        private const string ShieldAbsorbedCounterKey = "shieldAbsorbed";

        private const int CritKillsForRevolver = 40;
        private const long MeleeKillsForKnife2 = 80;
        private const int MeleeMultiHitForShovel = 3;
        private const float SingleHitDamageForSniper2 = 400f;
        private const long ExplosionKillsForRocket = 100;
        private const long ExplosionKillsForDemolitionist = 300;
        private const int ExplosionMultiKillForRailgun = 6;
        private const long EquipmentUsesForSentry = 100;
        private const int NoDamageWaveForShieldPulse = 2;
        private const long DashesForGaleStep = 100;
        private const long DashesForRanger = 200;
        private const long ShieldAbsorbedForBulwark = 3000;
        private const int FirstMapIndex = 0;
        private const int SecondMapIndex = 1;
        private const float LowHealthBossRatio = 0.2f;
        private const int ExclusiveCardsForLoneWolf = 4;

        /// <summary>存档用的可序列化包装：JsonUtility 不支持 Dictionary / HashSet，所以用条目列表。</summary>
        [Serializable]
        private sealed class CounterEntry
        {
            public string key;
            public long value;
        }

        [Serializable]
        private sealed class SaveData
        {
            public List<string> unlockedIds = new List<string>();
            public List<string> bannedTitles = new List<string>();
            public List<CounterEntry> counters = new List<CounterEntry>();
        }

        private static readonly UnlockDefinition[] Catalog = BuildCatalog();
        private static readonly Dictionary<string, UnlockDefinition> UnlockById = BuildIndex();
        private static readonly Dictionary<string, IReadOnlyList<UnlockDefinition>> UnlocksByCategory = BuildCategoryIndex();
        private static readonly UnlockDefinition[] EmptyUnlocks = new UnlockDefinition[0];

        private static readonly HashSet<string> UnlockedIds = new HashSet<string>();
        private static readonly List<string> BannedTitleList = new List<string>();
        private static readonly Dictionary<string, long> Counters = new Dictionary<string, long>();
        private static readonly List<int> RunBossMaps = new List<int>();

        private static bool _loaded;
        private static int _runCritKills;
        private static int _runWeaponCardsChosen;
        private static int _runExclusiveCardsChosen;
        // 护盾吸收用 double 累加，写档时四舍五入为整数，避免 float 逐次累加出现 2999.9999。
        private static double _shieldAbsorbedExact;
        private static int _maxBannedCache;
        private static bool _maxBannedCached;

        /// <summary>全部 24 条横向解锁项，顺序固定供解锁面板展示。</summary>
        public static IReadOnlyList<UnlockDefinition> All => Catalog;

        /// <summary>某条解锁项从「未解锁」变为「已解锁」时触发一次。</summary>
        public static event Action<UnlockDefinition> Unlocked;

        /// <summary>存档或封存列表变化后触发（面板刷新用，可选订阅）。</summary>
        public static event Action Changed;

        /// <summary>按稳定 ID 找解锁项；找不到返回 null。</summary>
        public static UnlockDefinition Find(string id)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(id)) return null;
            return UnlockById.TryGetValue(id, out UnlockDefinition definition) ? definition : null;
        }

        /// <summary>按分类取解锁项（weapon / cursed / overclock / equipment / relic / archetype）。</summary>
        public static IReadOnlyList<UnlockDefinition> GetUnlocksForCategory(string category)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(category)) return EmptyUnlocks;
            return UnlocksByCategory.TryGetValue(category, out IReadOnlyList<UnlockDefinition> list) ? list : EmptyUnlocks;
        }

        /// <summary>指定解锁项是否已解锁；未知 ID 恒为 false。</summary>
        public static bool IsUnlocked(string unlockId)
        {
            EnsureLoaded();
            return IsUnlockedInternal(unlockId);
        }

        /// <summary>
        /// 解锁指定项：首次解锁时置位、立即存档并触发 Unlocked；已解锁返回 false 且不重复触发。
        /// 未知 ID 返回 false。
        /// </summary>
        public static bool Unlock(string unlockId)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(unlockId)) return false;
            if (!UnlockById.TryGetValue(unlockId, out UnlockDefinition definition)) return false;
            if (!UnlockedIds.Add(unlockId)) return false;

            InvalidateMaxBannedCache();
            Save();
            Unlocked?.Invoke(definition);
            Changed?.Invoke();
            return true;
        }

        // —— 内容解锁查询：不在解锁目录里的内容一律按初始开放处理 ——

        /// <summary>某把武器是否开放（6 把稀有武器需解锁，其余初始开放）。</summary>
        public static bool IsWeaponUnlocked(string weaponName)
        {
            EnsureLoaded();
            switch (weaponName)
            {
                case "Revolver": return IsUnlockedInternal(WeaponRevolverUnlockId);
                case "Knife_2": return IsUnlockedInternal(WeaponKnife2UnlockId);
                case "Shovel": return IsUnlockedInternal(WeaponShovelUnlockId);
                case "ShortCannon": return IsUnlockedInternal(WeaponShortCannonUnlockId);
                case "Sniper_2": return IsUnlockedInternal(WeaponSniper2UnlockId);
                case "RocketLauncher": return IsUnlockedInternal(WeaponRocketUnlockId);
                default: return true;
            }
        }

        /// <summary>某件主动装备是否开放（能量屏障是重装壁垒专属，恒开放）。</summary>
        public static bool IsEquipmentUnlocked(string equipmentId)
        {
            EnsureLoaded();
            switch (equipmentId)
            {
                case "Railgun": return IsUnlockedInternal(EquipmentRailgunUnlockId);
                case "Sentry": return IsUnlockedInternal(EquipmentSentryUnlockId);
                case "ShieldPulse": return IsUnlockedInternal(EquipmentShieldPulseUnlockId);
                case "EnergyBarrier": return true;
                default: return true;
            }
        }

        /// <summary>某个核心异能是否开放（3 个灵佑式核心需解锁，其余初始开放）。</summary>
        public static bool IsRelicUnlocked(string relicId)
        {
            EnsureLoaded();
            switch (relicId)
            {
                case CoreRelicCatalog.BladeMasterId: return IsUnlockedInternal(RelicBladeMasterUnlockId);
                case CoreRelicCatalog.LoneWolfId: return IsUnlockedInternal(RelicLoneWolfUnlockId);
                case CoreRelicCatalog.GaleStepId: return IsUnlockedInternal(RelicGaleStepUnlockId);
                default: return true;
            }
        }

        /// <summary>月相卡是否开放（仅「塑形玻璃」需解锁，其余月相卡初始开放）。</summary>
        public static bool IsCursedCardUnlocked(string cardTitle)
        {
            EnsureLoaded();
            if (cardTitle == CursedGlassTitle) return IsUnlockedInternal(CursedGlassUnlockId);
            return true;
        }

        /// <summary>某个武器超频是否开放（8 个超频均需通关对应武器的 Mk.V 解锁）。</summary>
        public static bool IsOverclockUnlocked(string overclockId)
        {
            EnsureLoaded();
            switch (overclockId)
            {
                case OverclockAkBurstId: return IsUnlockedInternal(OverclockAkBurstUnlockId);
                case OverclockAkArcId: return IsUnlockedInternal(OverclockAkArcUnlockId);
                case OverclockShotgunSlugId: return IsUnlockedInternal(OverclockShotgunSlugUnlockId);
                case OverclockShotgunDragonId: return IsUnlockedInternal(OverclockShotgunDragonUnlockId);
                case OverclockMeleeBoomerangId: return IsUnlockedInternal(OverclockMeleeBoomerangUnlockId);
                case OverclockMeleeWhirlwindId: return IsUnlockedInternal(OverclockMeleeWhirlwindUnlockId);
                case OverclockSniperRailId: return IsUnlockedInternal(OverclockSniperRailUnlockId);
                case OverclockExplosiveCarpetId: return IsUnlockedInternal(OverclockExplosiveCarpetUnlockId);
                default: return true;
            }
        }

        /// <summary>某个角色是否开放（vanguard 恒开放，其余 3 个需解锁）。</summary>
        public static bool IsArchetypeUnlocked(string archetypeId)
        {
            EnsureLoaded();
            switch (archetypeId)
            {
                case "vanguard": return true;
                case "ranger": return IsUnlockedInternal(ArchetypeRangerUnlockId);
                case "demolitionist": return IsUnlockedInternal(ArchetypeDemolitionistUnlockId);
                case "bulwark": return IsUnlockedInternal(ArchetypeBulwarkUnlockId);
                default: return true;
            }
        }

        /// <summary>
        /// 这张卡当前能否进发牌候选：进化 / 核心异能 / 超频 / 觉醒走专用通道恒返回 false；
        /// 月相卡、武器卡、改装卡、装备卡按内容解锁状态过滤；普通 Buff 检查封存列表。
        /// </summary>
        public static bool AllowsCard(UpgradeDefinition card)
        {
            if (card == null) return false;
            EnsureLoaded();
            return AllowsCardCore(card, false);
        }

        // —— 封存（Ban）：局外屏蔽不想再看到的普通 Buff 卡 ——

        /// <summary>
        /// 可封存数量上限：可用普通 Buff 卡数量的 20%（向下取整），最少 1 张。
        /// 惰性计算并缓存，避免静态初始化阶段读取 UpgradeCatalog.All 引起初始化顺序问题。
        /// </summary>
        public static int MaxBannedCount
        {
            get
            {
                EnsureLoaded();
                if (!_maxBannedCached)
                {
                    _maxBannedCache = ComputeMaxBannedCount();
                    _maxBannedCached = true;
                }
                return _maxBannedCache;
            }
        }

        /// <summary>当前已封存的卡牌标题（只读视图）。</summary>
        public static IReadOnlyCollection<string> BannedTitles
        {
            get
            {
                EnsureLoaded();
                return BannedTitleList;
            }
        }

        /// <summary>当前已封存数量。</summary>
        public static int BannedCount
        {
            get
            {
                EnsureLoaded();
                return BannedTitleList.Count;
            }
        }

        /// <summary>某张卡牌标题是否已封存。</summary>
        public static bool IsBanned(string cardTitle)
        {
            EnsureLoaded();
            return IsBannedInternal(cardTitle);
        }

        /// <summary>
        /// 设置封存状态：封存时要求卡牌是可封存的普通 Buff、未达上限且当前可用；
        /// 取消封存直接移除。状态发生变化后存档并返回 true，否则返回 false。
        /// </summary>
        public static bool SetBanned(string cardTitle, bool banned)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(cardTitle)) return false;

            bool currentlyBanned = IsBannedInternal(cardTitle);
            if (banned)
            {
                if (currentlyBanned) return false;
                if (BannedTitleList.Count >= MaxBannedCount) return false;
                if (!CanBanTitle(cardTitle)) return false;
                BannedTitleList.Add(cardTitle);
            }
            else
            {
                if (!currentlyBanned) return false;
                BannedTitleList.Remove(cardTitle);
            }

            Save();
            Changed?.Invoke();
            return true;
        }

        /// <summary>切换某张卡的封存状态；返回状态是否成功变化。</summary>
        public static bool ToggleBanned(string cardTitle)
        {
            if (IsBanned(cardTitle)) return SetBanned(cardTitle, false);
            return SetBanned(cardTitle, true);
        }

        /// <summary>清空全部封存。</summary>
        public static void ClearBans()
        {
            EnsureLoaded();
            if (BannedTitleList.Count == 0) return;
            BannedTitleList.Clear();
            Save();
            Changed?.Invoke();
        }

        // —— 局内计数与解锁条件（主控在对应事件里调用） ——

        /// <summary>新一局开始：清零只在本局内累计的临时计数。</summary>
        public static void BeginRun()
        {
            EnsureLoaded();
            ResetRunCounters();
        }

        /// <summary>单局暴击击杀 +1；累计 40 次解锁左轮。</summary>
        public static void RecordCriticalKill()
        {
            EnsureLoaded();
            _runCritKills++;
            if (_runCritKills >= CritKillsForRevolver) Unlock(WeaponRevolverUnlockId);
        }

        /// <summary>近战击杀 +1（跨局持久）；累计 80 次解锁战术刀。</summary>
        public static void RecordMeleeKill()
        {
            EnsureLoaded();
            AddCounter(MeleeKillsCounterKey, 1L);
            Save();
            if (GetCounterInternal(MeleeKillsCounterKey) >= MeleeKillsForKnife2) Unlock(WeaponKnife2UnlockId);
        }

        /// <summary>单次近战挥击命中数；同时命中至少 3 只解锁铁锹。</summary>
        public static void RecordMeleeMultiHit(int hitCount)
        {
            EnsureLoaded();
            if (hitCount >= MeleeMultiHitForShovel) Unlock(WeaponShovelUnlockId);
        }

        /// <summary>单次直击伤害；至少 400 解锁重型狙击枪。</summary>
        public static void RecordSingleHitDamage(float amount)
        {
            EnsureLoaded();
            if (amount >= SingleHitDamageForSniper2) Unlock(WeaponSniper2UnlockId);
        }

        /// <summary>爆炸 / 溅射击杀 +1（跨局持久）；100 次解锁火箭筒，300 次解锁爆破狂人。</summary>
        public static void RecordExplosionKill()
        {
            EnsureLoaded();
            AddCounter(ExplosionKillsCounterKey, 1L);
            Save();
            long kills = GetCounterInternal(ExplosionKillsCounterKey);
            if (kills >= ExplosionKillsForRocket) Unlock(WeaponRocketUnlockId);
            if (kills >= ExplosionKillsForDemolitionist) Unlock(ArchetypeDemolitionistUnlockId);
        }

        /// <summary>单次爆炸击杀数；至少 6 只解锁电磁轨道炮。</summary>
        public static void RecordExplosionMultiKill(int killsInSingleBlast)
        {
            EnsureLoaded();
            if (killsInSingleBlast >= ExplosionMultiKillForRailgun) Unlock(EquipmentRailgunUnlockId);
        }

        /// <summary>释放主动装备 +1（跨局持久）；累计 100 次解锁哨戒炮台。</summary>
        public static void RecordEquipmentUse()
        {
            EnsureLoaded();
            AddCounter(EquipmentUsesCounterKey, 1L);
            Save();
            if (GetCounterInternal(EquipmentUsesCounterKey) >= EquipmentUsesForSentry) Unlock(EquipmentSentryUnlockId);
        }

        /// <summary>零伤清完一波（非第 1 波）解锁能量护盾脉冲。</summary>
        public static void RecordWaveClearedNoDamage(int wave)
        {
            EnsureLoaded();
            if (wave >= NoDamageWaveForShieldPulse) Unlock(EquipmentShieldPulseUnlockId);
        }

        /// <summary>冲刺 +1（跨局持久）；累计 100 次解锁疾风步，200 次解锁幽灵游侠。</summary>
        public static void RecordDash()
        {
            EnsureLoaded();
            AddCounter(DashesCounterKey, 1L);
            Save();
            long dashes = GetCounterInternal(DashesCounterKey);
            if (dashes >= DashesForGaleStep) Unlock(RelicGaleStepUnlockId);
            if (dashes >= DashesForRanger) Unlock(ArchetypeRangerUnlockId);
        }

        /// <summary>护盾吸收伤害累计（跨局持久）；达到 3000 解锁重装壁垒。</summary>
        public static void RecordShieldAbsorbed(float amount)
        {
            EnsureLoaded();
            float positive = Mathf.Max(0f, amount);
            if (positive > 0f)
            {
                _shieldAbsorbedExact += positive;
                Counters[ShieldAbsorbedCounterKey] = (long)Math.Round(_shieldAbsorbedExact, MidpointRounding.AwayFromZero);
                Save();
            }
            if (GetCounterInternal(ShieldAbsorbedCounterKey) >= ShieldAbsorbedForBulwark) Unlock(ArchetypeBulwarkUnlockId);
        }

        /// <summary>
        /// 击败地图 Boss：第 1 张图解锁短管炮；残血（≤20%）获胜解锁塑形玻璃。
        /// </summary>
        public static void RecordBossKilled(int mapIndex, float playerHealthRatio)
        {
            EnsureLoaded();
            RunBossMaps.Add(mapIndex);
            if (mapIndex == FirstMapIndex) Unlock(WeaponShortCannonUnlockId);
            if (playerHealthRatio <= LowHealthBossRatio) Unlock(CursedGlassUnlockId);
        }

        /// <summary>本局选择了武器类卡（换枪 / 改装）。</summary>
        public static void RecordWeaponCardChosen()
        {
            EnsureLoaded();
            _runWeaponCardsChosen++;
        }

        /// <summary>本局选择了专有卡（利刃宗师 / 孤狼条件用）。</summary>
        public static void RecordExclusiveCardChosen()
        {
            EnsureLoaded();
            _runExclusiveCardsChosen++;
        }

        /// <summary>通关某张地图：第 2 张图按本局构筑解锁利刃宗师 / 孤狼。</summary>
        public static void RecordMapCleared(int mapIndex)
        {
            EnsureLoaded();
            if (mapIndex != SecondMapIndex) return;
            if (_runWeaponCardsChosen == 0) Unlock(RelicBladeMasterUnlockId);
            if (_runExclusiveCardsChosen >= ExclusiveCardsForLoneWolf) Unlock(RelicLoneWolfUnlockId);
        }

        /// <summary>某把武器首次升到 Mk.V 时解锁对应的超频组（同组两个一起解）。</summary>
        public static void RecordWeaponLevelMaxed(string weaponName)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(weaponName)) return;
            switch (weaponName)
            {
                case "AK":
                    Unlock(OverclockAkBurstUnlockId);
                    Unlock(OverclockAkArcUnlockId);
                    break;
                case "Shotgun":
                    Unlock(OverclockShotgunSlugUnlockId);
                    Unlock(OverclockShotgunDragonUnlockId);
                    break;
                case "Knife_1":
                case "Knife_2":
                case "Shovel":
                    Unlock(OverclockMeleeBoomerangUnlockId);
                    Unlock(OverclockMeleeWhirlwindUnlockId);
                    break;
                case "Sniper":
                case "Sniper_2":
                    Unlock(OverclockSniperRailUnlockId);
                    break;
                case "GrenadeLauncher":
                case "RocketLauncher":
                    Unlock(OverclockExplosiveCarpetUnlockId);
                    break;
            }
        }

        /// <summary>读取持久计数（测试与调试用）；未知 key 返回 0。</summary>
        public static long GetCounter(string key)
        {
            EnsureLoaded();
            return GetCounterInternal(key);
        }

        // —— 测试 / 维护 ——

        /// <summary>清空解锁、封存、计数存档与内存缓存（保留事件订阅）。</summary>
        public static void ResetAll()
        {
            EnsureLoaded();
            UnlockedIds.Clear();
            BannedTitleList.Clear();
            Counters.Clear();
            _shieldAbsorbedExact = 0d;
            ResetRunCounters();
            InvalidateMaxBannedCache();
            PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>验收用：一次性解锁全部目录项并保存（不逐条触发 Unlocked 横幅）。</summary>
        public static void GrantAllForTest()
        {
            EnsureLoaded();
            for (int i = 0; i < Catalog.Length; i++) UnlockedIds.Add(Catalog[i].Id);
            InvalidateMaxBannedCache();
            Save();
            Changed?.Invoke();
        }

        private static bool AllowsCardCore(UpgradeDefinition card, bool ignoreBan)
        {
            if (card.IsEvolution) return false;
            if (card.IsCoreRelic) return false;
            if (card.IsOverclock) return false;
            if (card.IsAwakening) return false;
            if (card.IsCursed) return IsCursedCardUnlocked(card.Title);
            if (card.IsWeapon) return IsWeaponUnlocked(card.WeaponName);
            if (card.IsWeaponUpgrade) return IsWeaponUnlocked(card.UpgradeTargetWeaponName);
            if (card.IsEquipment) return IsEquipmentUnlocked(card.Equipment.Id);
            if (!ignoreBan && IsBannedInternal(card.Title)) return false;
            return true;
        }

        private static bool IsBannableBuff(UpgradeDefinition card)
        {
            if (card == null) return false;
            if (card.IsWeaponCard || card.IsEquipment || card.IsEvolution || card.IsCoreRelic
                || card.IsOverclock || card.IsAwakening || card.IsCursed)
            {
                return false;
            }
            return true;
        }

        private static bool CanBanTitle(string cardTitle)
        {
            UpgradeDefinition card = UpgradeCatalog.FindByTitle(cardTitle);
            if (card == null) return false;
            if (!IsBannableBuff(card)) return false;
            // 调用时该卡尚未封存，所以这里等价于「普通 Buff 且通过 AllowsCard 的全部过滤」。
            return AllowsCardCore(card, false);
        }

        private static int ComputeMaxBannedCount()
        {
            IReadOnlyList<UpgradeDefinition> all = UpgradeCatalog.All;
            int eligible = 0;
            for (int i = 0; i < all.Count; i++)
            {
                UpgradeDefinition card = all[i];
                if (!IsBannableBuff(card)) continue;
                // 计数时忽略封存自身：已封存的卡仍然占可封存基数，否则封存会让上限自己缩小。
                if (!AllowsCardCore(card, true)) continue;
                eligible++;
            }
            return Mathf.Max(1, eligible / 5);
        }

        private static bool IsUnlockedInternal(string unlockId)
        {
            if (string.IsNullOrEmpty(unlockId)) return false;
            return UnlockedIds.Contains(unlockId);
        }

        private static bool IsBannedInternal(string cardTitle)
        {
            if (string.IsNullOrEmpty(cardTitle)) return false;
            return BannedTitleList.Contains(cardTitle);
        }

        private static long GetCounterInternal(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0L;
            return Counters.TryGetValue(key, out long value) ? value : 0L;
        }

        private static void AddCounter(string key, long delta)
        {
            Counters.TryGetValue(key, out long current);
            Counters[key] = current + delta;
        }

        private static void ResetRunCounters()
        {
            _runCritKills = 0;
            _runWeaponCardsChosen = 0;
            _runExclusiveCardsChosen = 0;
            RunBossMaps.Clear();
        }

        private static void InvalidateMaxBannedCache()
        {
            _maxBannedCached = false;
            _maxBannedCache = 0;
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;

            UnlockedIds.Clear();
            BannedTitleList.Clear();
            Counters.Clear();
            _shieldAbsorbedExact = 0d;
            InvalidateMaxBannedCache();

            string json = PlayerPrefs.GetString(SaveKey, string.Empty);
            if (string.IsNullOrEmpty(json)) return;

            SaveData data = null;
            try
            {
                data = JsonUtility.FromJson<SaveData>(json);
            }
            catch (Exception)
            {
                // 存档损坏时按空档处理，不让读档异常卡住开局。
                data = null;
            }
            if (data == null) return;

            if (data.unlockedIds != null)
            {
                for (int i = 0; i < data.unlockedIds.Count; i++)
                {
                    string id = data.unlockedIds[i];
                    if (string.IsNullOrEmpty(id)) continue;
                    if (!UnlockById.ContainsKey(id)) continue;
                    UnlockedIds.Add(id);
                }
            }

            if (data.bannedTitles != null)
            {
                for (int i = 0; i < data.bannedTitles.Count; i++)
                {
                    string title = data.bannedTitles[i];
                    if (string.IsNullOrEmpty(title)) continue;
                    if (!BannedTitleList.Contains(title)) BannedTitleList.Add(title);
                }
            }

            if (data.counters != null)
            {
                for (int i = 0; i < data.counters.Count; i++)
                {
                    CounterEntry entry = data.counters[i];
                    if (entry == null || string.IsNullOrEmpty(entry.key)) continue;
                    if (entry.value <= 0L) continue;
                    Counters[entry.key] = entry.value;
                }
            }
            _shieldAbsorbedExact = GetCounterInternal(ShieldAbsorbedCounterKey);
        }

        private static void Save()
        {
            EnsureLoaded();
            var data = new SaveData();

            for (int i = 0; i < Catalog.Length; i++)
            {
                if (UnlockedIds.Contains(Catalog[i].Id)) data.unlockedIds.Add(Catalog[i].Id);
            }
            for (int i = 0; i < BannedTitleList.Count; i++) data.bannedTitles.Add(BannedTitleList[i]);
            foreach (KeyValuePair<string, long> pair in Counters)
            {
                if (string.IsNullOrEmpty(pair.Key) || pair.Value <= 0L) continue;
                data.counters.Add(new CounterEntry { key = pair.Key, value = pair.Value });
            }

            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
        }

        private static Dictionary<string, UnlockDefinition> BuildIndex()
        {
            var index = new Dictionary<string, UnlockDefinition>(Catalog.Length);
            for (int i = 0; i < Catalog.Length; i++) index[Catalog[i].Id] = Catalog[i];
            return index;
        }

        private static Dictionary<string, IReadOnlyList<UnlockDefinition>> BuildCategoryIndex()
        {
            var buckets = new Dictionary<string, List<UnlockDefinition>>();
            for (int i = 0; i < Catalog.Length; i++)
            {
                UnlockDefinition definition = Catalog[i];
                if (!buckets.TryGetValue(definition.Category, out List<UnlockDefinition> bucket))
                {
                    bucket = new List<UnlockDefinition>();
                    buckets[definition.Category] = bucket;
                }
                bucket.Add(definition);
            }

            var index = new Dictionary<string, IReadOnlyList<UnlockDefinition>>(buckets.Count);
            foreach (KeyValuePair<string, List<UnlockDefinition>> pair in buckets)
            {
                index[pair.Key] = pair.Value.ToArray();
            }
            return index;
        }

        private static UnlockDefinition[] BuildCatalog()
        {
            const string overclockDescription = "把对应武器改装到 Mk.V";
            return new[]
            {
                // —— 武器（6 把需解锁）——
                new UnlockDefinition(WeaponRevolverUnlockId, "左轮", "单局累计暴击击杀 40 次", CategoryWeapon, "Revolver"),
                new UnlockDefinition(WeaponKnife2UnlockId, "战术刀", "用近战武器累计击杀 80 只敌人", CategoryWeapon, "Knife_2"),
                new UnlockDefinition(WeaponShovelUnlockId, "铁锹", "用近战武器单次挥击同时命中至少 3 只敌人", CategoryWeapon, "Shovel"),
                new UnlockDefinition(WeaponShortCannonUnlockId, "短管炮", "通关第 1 张地图（击败冰封科研站 Boss）", CategoryWeapon, "ShortCannon"),
                new UnlockDefinition(WeaponSniper2UnlockId, "重型狙击枪", "单次直击造成至少 400 点伤害", CategoryWeapon, "Sniper_2"),
                new UnlockDefinition(WeaponRocketUnlockId, "火箭筒", "用爆炸或溅射伤害累计击杀 100 只敌人", CategoryWeapon, "RocketLauncher"),

                // —— 月相卡（1 张需解锁）——
                new UnlockDefinition(CursedGlassUnlockId, CursedGlassTitle, "生命低于 20% 时击败一张地图的 Boss 并获胜", CategoryCursed, CursedGlassTitle),

                // —— 超频改造（8 个，把对应武器升到 Mk.V 解锁）——
                new UnlockDefinition(OverclockAkBurstUnlockId, "三连爆发", overclockDescription, CategoryOverclock, OverclockAkBurstId),
                new UnlockDefinition(OverclockAkArcUnlockId, "电弧跳弹", overclockDescription, CategoryOverclock, OverclockAkArcId),
                new UnlockDefinition(OverclockShotgunSlugUnlockId, "独头重炮", overclockDescription, CategoryOverclock, OverclockShotgunSlugId),
                new UnlockDefinition(OverclockShotgunDragonUnlockId, "龙息弹", overclockDescription, CategoryOverclock, OverclockShotgunDragonId),
                new UnlockDefinition(OverclockMeleeBoomerangUnlockId, "回旋飞刃", overclockDescription, CategoryOverclock, OverclockMeleeBoomerangId),
                new UnlockDefinition(OverclockMeleeWhirlwindUnlockId, "旋风横扫", overclockDescription, CategoryOverclock, OverclockMeleeWhirlwindId),
                new UnlockDefinition(OverclockSniperRailUnlockId, "磁轨贯穿", overclockDescription, CategoryOverclock, OverclockSniperRailId),
                new UnlockDefinition(OverclockExplosiveCarpetUnlockId, "子母地毯", overclockDescription, CategoryOverclock, OverclockExplosiveCarpetId),

                // —— 主动装备（3 件需解锁）——
                new UnlockDefinition(EquipmentRailgunUnlockId, "电磁轨道炮", "集束手雷单次爆炸炸死至少 6 只敌人", CategoryEquipment, "Railgun"),
                new UnlockDefinition(EquipmentSentryUnlockId, "哨戒炮台", "累计释放主动装备 100 次", CategoryEquipment, "Sentry"),
                new UnlockDefinition(EquipmentShieldPulseUnlockId, "能量护盾脉冲", "零伤清完任意一波（非第 1 波）", CategoryEquipment, "ShieldPulse"),

                // —— 核心异能（3 个需解锁）——
                new UnlockDefinition(RelicBladeMasterUnlockId, "利刃宗师", "不选任何武器卡通关第 2 张地图", CategoryRelic, CoreRelicCatalog.BladeMasterId),
                new UnlockDefinition(RelicLoneWolfUnlockId, "孤狼", "一局拿到至少 4 张专有卡并通关第 2 张地图", CategoryRelic, CoreRelicCatalog.LoneWolfId),
                new UnlockDefinition(RelicGaleStepUnlockId, "疾风步", "累计冲刺 100 次", CategoryRelic, CoreRelicCatalog.GaleStepId),

                // —— 角色（3 个需解锁）——
                new UnlockDefinition(ArchetypeRangerUnlockId, "幽灵游侠", "累计冲刺 200 次", CategoryArchetype, "ranger"),
                new UnlockDefinition(ArchetypeDemolitionistUnlockId, "爆破狂人", "累计用爆炸或溅射击杀 300 只敌人", CategoryArchetype, "demolitionist"),
                new UnlockDefinition(ArchetypeBulwarkUnlockId, "重装壁垒", "累计护盾吸收伤害达到 3000", CategoryArchetype, "bulwark"),
            };
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _loaded = false;
            UnlockedIds.Clear();
            BannedTitleList.Clear();
            Counters.Clear();
            _shieldAbsorbedExact = 0d;
            ResetRunCounters();
            InvalidateMaxBannedCache();
            Unlocked = null;
            Changed = null;
        }
    }
}
