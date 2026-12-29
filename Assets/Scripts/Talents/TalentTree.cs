using System;
using System.Collections.Generic;
using RogueTPS.Game;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Talents
{
    /// <summary>
    /// 一个天赋节点的定义。数值字段都是「每级」的量，0 = 该节点不提供这类加成。
    /// 节点顺序固定为三分支各 5 个（火力 → 生存 → 运气），面板按这个顺序排布。
    /// </summary>
    public sealed class TalentNode
    {
        private readonly Func<int, string> _description;

        public string Id { get; }
        /// <summary>0 火力 / 1 生存 / 2 运气。</summary>
        public int Branch { get; }
        public string Title { get; }
        public int MaxRank { get; }
        /// <summary>前置节点 Id；空 = 无前置。</summary>
        public string RequiresId { get; }

        public float MaxHealthAdd { get; }
        public float ArmorAdd { get; }
        public float MoveSpeedMult { get; }
        public float DamageAdd { get; }
        public float FireRateAdd { get; }
        public float CritChanceAdd { get; }
        public int ExtraRerolls { get; }
        public float EpicWeightBonus { get; }
        public int WeaponLevelBonus { get; }
        public float StartingShield { get; }
        public bool StartWithRareWeapon { get; }

        /// <summary>护盾每秒回复加成（「再生」）。</summary>
        public float ShieldRegenAdd { get; }

        /// <summary>换枪卡在发牌时的权重倍数（「寻宝者」），1 = 不变。</summary>
        public float WeaponCardWeightMult { get; }

        /// <summary>武器改装卡在发牌时的权重倍数（「改装匠」），1 = 不变。</summary>
        public float UpgradeCardWeightMult { get; }

        public TalentNode(string id, int branch, string title, int maxRank, Func<int, string> description,
            string requiresId = null, float maxHealthAdd = 0f, float armorAdd = 0f, float moveSpeedMult = 0f,
            float damageAdd = 0f, float fireRateAdd = 0f, float critChanceAdd = 0f, int extraRerolls = 0,
            float epicWeightBonus = 0f, int weaponLevelBonus = 0, float startingShield = 0f,
            bool startWithRareWeapon = false, float shieldRegenAdd = 0f, float weaponCardWeightMult = 1f,
            float upgradeCardWeightMult = 1f)
        {
            Id = id;
            Branch = branch;
            Title = title;
            MaxRank = Mathf.Max(1, maxRank);
            _description = description;
            RequiresId = requiresId;
            MaxHealthAdd = maxHealthAdd;
            ArmorAdd = armorAdd;
            MoveSpeedMult = moveSpeedMult;
            DamageAdd = damageAdd;
            FireRateAdd = fireRateAdd;
            CritChanceAdd = critChanceAdd;
            ExtraRerolls = extraRerolls;
            EpicWeightBonus = epicWeightBonus;
            WeaponLevelBonus = weaponLevelBonus;
            StartingShield = startingShield;
            StartWithRareWeapon = startWithRareWeapon;
            ShieldRegenAdd = shieldRegenAdd;
            WeaponCardWeightMult = weaponCardWeightMult;
            UpgradeCardWeightMult = upgradeCardWeightMult;
        }

        /// <summary>该节点在指定等级下的累计效果描述；0 级返回「未解锁」。</summary>
        public string Description(int rank)
        {
            if (rank <= 0) return "未解锁";
            return _description(Mathf.Min(rank, MaxRank));
        }
    }

    /// <summary>
    /// 天赋树的静态数据与存档：三分支各 5 个节点，点数来自每局结算（到达地图数 × 2 + 波次 / 5），
    /// 加成在开局由 GameDirector.Awake 调 ApplyTo 应用到本局。存档写在 PlayerPrefs 的 JSON 里。
    /// </summary>
    public static class TalentTree
    {
        /// <summary>每张到达的地图结算的基础点数。</summary>
        public const int PointsPerBoss = 2;
        /// <summary>每多少波折算 1 点天赋点。</summary>
        public const int WavesPerPoint = 5;
        /// <summary>PlayerPrefs 存档键（格式版本 v1）。</summary>
        public const string SaveKey = "roguetps.talents.v1";
        public const int BranchCount = 3;

        private const int BranchFire = 0;
        private const int BranchSurvival = 1;
        private const int BranchLuck = 2;

        private const string BigWinnerId = "big_winner";
        private const string TreasureHunterId = "treasure_hunter";
        private const string ModMasterId = "mod_master";

        /// <summary>「大赢家」每张地图额外 +1 点。</summary>
        private const int BigWinnerBonusPerMap = 1;
        private const float TreasureHunterMult = 1.3f;
        private const float ModMasterMult = 1.5f;

        /// <summary>存档用的可序列化包装：JsonUtility 不支持 Dictionary，所以用条目列表。</summary>
        [Serializable]
        private sealed class RankEntry
        {
            public string id;
            public int rank;
        }

        [Serializable]
        private sealed class SaveData
        {
            public int points;
            public List<RankEntry> ranks = new List<RankEntry>();
        }

        private static readonly TalentNode[] AllNodes = BuildNodes();
        private static readonly Dictionary<string, TalentNode> NodeById = BuildIndex();
        private static readonly Dictionary<string, int> Ranks = new Dictionary<string, int>();

        private static int _points;
        private static bool _loaded;

        /// <summary>当前可用（未花掉）的天赋点。</summary>
        public static int Points
        {
            get
            {
                EnsureLoaded();
                return _points;
            }
        }

        /// <summary>全部节点：按火力、生存、运气三支顺序各 5 个。</summary>
        public static IReadOnlyList<TalentNode> Nodes => AllNodes;

        /// <summary>花掉的点数变化、获得点数或重置后触发（面板据此刷新）。</summary>
        public static event Action Changed;

        /// <summary>某节点的当前等级；未知 Id 返回 0。</summary>
        public static int GetRank(string nodeId)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(nodeId)) return 0;
            return Ranks.TryGetValue(nodeId, out int rank) ? rank : 0;
        }

        /// <summary>按 Id 找节点；找不到返回 null。</summary>
        public static TalentNode FindNode(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId)) return null;
            return NodeById.TryGetValue(nodeId, out TalentNode node) ? node : null;
        }

        /// <summary>点数够、未满级、且前置节点已解锁时才能继续投入。</summary>
        public static bool CanSpend(string nodeId)
        {
            EnsureLoaded();
            if (_points <= 0) return false;
            if (!NodeById.TryGetValue(nodeId ?? string.Empty, out TalentNode node)) return false;
            if (GetRank(nodeId) >= node.MaxRank) return false;
            if (!string.IsNullOrEmpty(node.RequiresId) && GetRank(node.RequiresId) <= 0) return false;
            return true;
        }

        /// <summary>扣 1 点升 1 级并立即存档；不满足条件返回 false 且不改状态。</summary>
        public static bool Spend(string nodeId)
        {
            if (!CanSpend(nodeId)) return false;

            TalentNode node = NodeById[nodeId];
            Ranks[nodeId] = GetRank(nodeId) + 1;
            _points--;
            Save();
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// 一局结束（玩家死亡）时结算天赋点：到达地图数 × 2（「大赢家」每张地图再 +1）+ 波次 / 5。
        /// </summary>
        public static void AwardRun(int mapsReached, int wave)
        {
            EnsureLoaded();
            int maps = Mathf.Max(0, mapsReached);
            int bonusPerMap = PointsPerBoss + (GetRank(BigWinnerId) > 0 ? BigWinnerBonusPerMap : 0);
            int points = maps * bonusPerMap + Mathf.Max(0, wave) / WavesPerPoint;
            if (points <= 0) return;

            _points += points;
            Save();
            Changed?.Invoke();
        }

        /// <summary>
        /// 直接发放结算天赋点（F6 统一结算函数调用）。points &lt;= 0 时不发；发放后立即存档并触发 Changed。
        /// </summary>
        public static int GrantPoints(int points)
        {
            EnsureLoaded();
            if (points <= 0) return 0;
            _points += points;
            Save();
            Changed?.Invoke();
            return points;
        }

        /// <summary>「大赢家」天赋对每个已击败 Boss 地图的结算额外点数（未点为 0）。</summary>
        public static int BigWinnerBonusPerBoss
        {
            get
            {
                EnsureLoaded();
                return GetRank(BigWinnerId) > 0 ? BigWinnerBonusPerMap : 0;
            }
        }

        /// <summary>
        /// 开局（新一局）把累计天赋加成应用到本局：生命、护甲、移速、武器通用修正、重掷次数、
        /// Epic 权重、武器改装等级、开局护盾与护盾回复、开局随机 Rare 武器。未投入任何点数时几乎无副作用。
        /// rankOverride 非 null 时（F2 天赋封印 Heat 词条）按覆盖后的 ranks 计算，绝不修改存档真实天赋。
        /// </summary>
        public static void ApplyTo(GameDirector game)
        {
            ApplyTo(game, null);
        }

        /// <summary>带 ranks 覆盖版本（F2 天赋封印用）：只读副本，不改动玩家真实天赋存档。</summary>
        public static void ApplyTo(GameDirector game, IReadOnlyDictionary<string, int> rankOverride)
        {
            if (game == null) return;
            EnsureLoaded();

            float maxHealth = 0f;
            float armor = 0f;
            float moveSpeed = 0f;
            float damage = 0f;
            float fireRate = 0f;
            float crit = 0f;
            float shield = 0f;
            float shieldRegen = 0f;
            float epicWeight = 0f;
            int rerolls = 0;
            int weaponLevels = 0;
            bool rareWeapon = false;

            for (int i = 0; i < AllNodes.Length; i++)
            {
                TalentNode node = AllNodes[i];
                int rank;
                if (rankOverride != null)
                {
                    rankOverride.TryGetValue(node.Id, out rank);
                    rank = Mathf.Clamp(rank, 0, node.MaxRank);
                }
                else
                {
                    rank = GetRank(node.Id);
                }
                if (rank <= 0) continue;

                maxHealth += node.MaxHealthAdd * rank;
                armor += node.ArmorAdd * rank;
                moveSpeed += node.MoveSpeedMult * rank;
                damage += node.DamageAdd * rank;
                fireRate += node.FireRateAdd * rank;
                crit += node.CritChanceAdd * rank;
                shield += node.StartingShield * rank;
                shieldRegen += node.ShieldRegenAdd * rank;
                epicWeight += node.EpicWeightBonus * rank;
                rerolls += node.ExtraRerolls * rank;
                weaponLevels += node.WeaponLevelBonus * rank;
                if (node.StartWithRareWeapon) rareWeapon = true;
            }

            if (game.PlayerHealth != null)
            {
                if (maxHealth > 0f) game.PlayerHealth.AddMaxHealth(maxHealth, true);
                if (armor > 0f) game.PlayerHealth.AddArmor(armor);
                if (shield > 0f) game.PlayerHealth.AddShield(shield);
                if (shieldRegen > 0f) game.PlayerHealth.AddShieldRegenPerSecond(shieldRegen);
            }

            if (game.PlayerController != null && moveSpeed > 0f)
            {
                game.PlayerController.MoveSpeed *= 1f + moveSpeed;
            }

            if (game.PlayerWeapon != null && (damage > 0f || fireRate > 0f || crit > 0f))
            {
                game.PlayerWeapon.AddGeneralModifier(new WeaponModifiers
                {
                    DamageAdd = damage,
                    FireRateAdd = fireRate,
                    CritChanceAdd = crit,
                });
            }

            if (rerolls > 0) game.AddRerolls(rerolls);
            if (epicWeight > 0f) UpgradeCatalog.SetEpicWeightBonus(epicWeight);

            // 寻宝者 / 改装匠：换枪卡与武器改装卡在武器类卡名额里的权重倍数（未解锁为 1）。
            game.WeaponSwapCardWeightMultiplier = WeaponCardWeightMultiplier;
            game.WeaponUpgradeCardWeightMultiplier = UpgradeCardWeightMultiplier;

            // 先换到开局 Rare 武器再给改装等级：武器大师的 +N 级要落在真正拿着的枪上。
            if (rareWeapon)
            {
                WeaponDefinition rare = PickRandomWeapon(UpgradeRarity.Rare);
                if (rare != null) game.ApplyWeapon(rare);
            }
            if (weaponLevels > 0) game.GrantWeaponLevels(weaponLevels);
        }

        /// <summary>清空天赋存档（调试与面板的「重置天赋」用）。</summary>
        public static void ResetAll()
        {
            EnsureLoaded();
            _points = 0;
            Ranks.Clear();
            PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>「寻宝者」对换枪卡权重的倍数（未解锁时 1）。</summary>
        public static float WeaponCardWeightMultiplier
        {
            get { return GetRank(TreasureHunterId) > 0 ? TreasureHunterMult : 1f; }
        }

        /// <summary>「改装匠」对武器改装卡权重的倍数（未解锁时 1）。</summary>
        public static float UpgradeCardWeightMultiplier
        {
            get { return GetRank(ModMasterId) > 0 ? ModMasterMult : 1f; }
        }

        /// <summary>分支显示名。</summary>
        public static string BranchTitle(int branch)
        {
            switch (branch)
            {
                case BranchFire: return "火力";
                case BranchSurvival: return "生存";
                case BranchLuck: return "运气";
                default: return string.Empty;
            }
        }

        private static WeaponDefinition PickRandomWeapon(UpgradeRarity rarity)
        {
            IReadOnlyList<WeaponDefinition> all = WeaponCatalog.All;
            var pool = new List<WeaponDefinition>();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Rarity != rarity) continue;
                if (!RogueTPS.Progression.UnlockManager.IsWeaponUnlocked(all[i].Name)) continue;
                pool.Add(all[i]);
            }
            if (pool.Count == 0) return null;
            return pool[UnityEngine.Random.Range(0, pool.Count)];
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            _points = 0;
            Ranks.Clear();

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

            _points = Mathf.Max(0, data.points);
            if (data.ranks == null) return;
            for (int i = 0; i < data.ranks.Count; i++)
            {
                RankEntry entry = data.ranks[i];
                if (entry == null || string.IsNullOrEmpty(entry.id)) continue;
                if (!NodeById.TryGetValue(entry.id, out TalentNode node)) continue;
                int rank = Mathf.Clamp(entry.rank, 0, node.MaxRank);
                if (rank > 0) Ranks[entry.id] = rank;
            }
        }

        private static void Save()
        {
            var data = new SaveData { points = _points };
            for (int i = 0; i < AllNodes.Length; i++)
            {
                TalentNode node = AllNodes[i];
                if (Ranks.TryGetValue(node.Id, out int rank) && rank > 0)
                {
                    data.ranks.Add(new RankEntry { id = node.Id, rank = rank });
                }
            }
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
        }

        private static Dictionary<string, TalentNode> BuildIndex()
        {
            var index = new Dictionary<string, TalentNode>(AllNodes.Length);
            for (int i = 0; i < AllNodes.Length; i++) index[AllNodes[i].Id] = AllNodes[i];
            return index;
        }

        private static TalentNode[] BuildNodes()
        {
            return new[]
            {
                // —— 火力：伤害 → 射速 → 暴击 → 改装等级 → 开局 Rare 武器 ——
                new TalentNode("muscle_memory", BranchFire, "肌肉记忆", 3,
                    rank => $"伤害 +{5 * rank}%", damageAdd: 0.05f),
                new TalentNode("quick_trigger", BranchFire, "快速扳机", 3,
                    rank => $"射速 +{4 * rank}%", requiresId: "muscle_memory", fireRateAdd: 0.04f),
                new TalentNode("eagle_eye", BranchFire, "鹰眼", 2,
                    rank => $"暴击率 +{3 * rank}%", requiresId: "quick_trigger", critChanceAdd: 0.03f),
                new TalentNode("weapon_master", BranchFire, "武器大师", 1,
                    rank => "当前武器改装等级 +1", requiresId: "eagle_eye", weaponLevelBonus: 1),
                new TalentNode("armory", BranchFire, "军械库", 1,
                    rank => "开局随机获得一把稀有（Rare）武器", requiresId: "weapon_master", startWithRareWeapon: true),

                // —— 生存：生命 → 减伤 → 移速 → 开局护盾 → 护盾回复 ——
                new TalentNode("tough_body", BranchSurvival, "强健体魄", 3,
                    rank => $"生命上限 +{15 * rank}", maxHealthAdd: 15f),
                new TalentNode("thick_armor", BranchSurvival, "厚甲", 2,
                    rank => $"受到的伤害 −{4 * rank}%", requiresId: "tough_body", armorAdd: 0.04f),
                new TalentNode("light_step", BranchSurvival, "轻步", 2,
                    rank => $"移动速度 +{3 * rank}%", requiresId: "thick_armor", moveSpeedMult: 0.03f),
                new TalentNode("starting_shield", BranchSurvival, "先发护盾", 1,
                    rank => $"开局护盾 +{(int)(30f * rank)}", requiresId: "light_step", startingShield: 30f),
                new TalentNode("shield_regen", BranchSurvival, "再生", 1,
                    rank => $"护盾回复 +{(int)(5f * rank)}/秒", requiresId: "starting_shield", shieldRegenAdd: 5f),

                // —— 运气：Epic 权重 → 重掷 → 换枪卡权重 → 改装卡权重 → 每图额外点数 ——
                new TalentNode("epic_luck", BranchLuck, "天选之人", 2,
                    rank => $"史诗（Epic）卡权重 +{4 * rank}", epicWeightBonus: 4f),
                new TalentNode("lucky_dice", BranchLuck, "幸运骰", 2,
                    rank => $"每局重掷次数 +{rank}", requiresId: "epic_luck", extraRerolls: 1),
                new TalentNode("treasure_hunter", BranchLuck, "寻宝者", 1,
                    rank => "换枪卡权重 ×1.3", requiresId: "lucky_dice", weaponCardWeightMult: TreasureHunterMult),
                new TalentNode("mod_master", BranchLuck, "改装匠", 1,
                    rank => "改装卡权重 ×1.5", requiresId: "treasure_hunter", upgradeCardWeightMult: ModMasterMult),
                new TalentNode(BigWinnerId, BranchLuck, "大赢家", 1,
                    rank => $"每张地图结算额外 +{BigWinnerBonusPerMap} 点", requiresId: ModMasterId),
            };
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _loaded = false;
            _points = 0;
            Ranks.Clear();
            Changed = null;
        }
    }
}
