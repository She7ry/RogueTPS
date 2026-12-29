using System;
using System.Collections.Generic;
using RogueTPS.Talents;
using UnityEngine;

namespace RogueTPS.Progression
{
    /// <summary>惩罚契约静态定义；档位越高 Heat 与惩罚同步提升。</summary>
    public sealed class PactDefinition
    {
        /// <summary>稳定 ID，用于持久化与编码。</summary>
        public string Id { get; }

        /// <summary>契约标题。</summary>
        public string Title { get; }

        /// <summary>契约效果说明。</summary>
        public string Description { get; }

        /// <summary>最高可选档位（1 或 2）。</summary>
        public int MaxTier { get; }

        /// <summary>每一档提供的 Heat。</summary>
        public int HeatPerTier { get; }

        public PactDefinition(string id, string title, string description, int maxTier, int heatPerTier)
        {
            Id = id;
            Title = title;
            Description = description;
            MaxTier = Mathf.Max(1, maxTier);
            HeatPerTier = Mathf.Max(0, heatPerTier);
        }
    }

    /// <summary>规则变体试炼定义。</summary>
    public sealed class ChallengePackDefinition
    {
        /// <summary>规则包枚举 ID。</summary>
        public ChallengePackId Id { get; }

        /// <summary>规则包标题。</summary>
        public string Title { get; }

        /// <summary>规则包效果说明。</summary>
        public string Description { get; }

        public ChallengePackDefinition(ChallengePackId id, string title, string description)
        {
            Id = id;
            Title = title;
            Description = description;
        }
    }

    /// <summary>
    /// F2 惩罚契约与规则变体试炼：静态数据、营地选择持久化、RunModifiers 叠加与天赋封印辅助。
    /// 规则包与 Heat 互斥：选择规则包时保留契约选择但不生效，切回标准规则后恢复。
    /// </summary>
    public static class ChallengePactCatalog
    {
        /// <summary>营地契约选择的 PlayerPrefs 存档键。</summary>
        public const string SaveKey = "roguetps.pact.v1";

        private const string StandardPackTitle = "标准规则";

        private static readonly string[] NoPacts = new string[0];
        private static readonly List<string> SelectedPacts = new List<string>();
        private static readonly IReadOnlyList<string> SelectedPactsView = SelectedPacts.AsReadOnly();
        private static string _selectedPackId = string.Empty;
        private static bool _loaded;

        /// <summary>全部 12 条惩罚契约。</summary>
        public static readonly IReadOnlyList<PactDefinition> Pacts = BuildPacts();

        /// <summary>全部 6 个规则变体试炼包（不含 None）。</summary>
        public static readonly IReadOnlyList<ChallengePackDefinition> Packs = BuildPacks();

        [Serializable]
        private sealed class SaveData
        {
            public List<string> pactIds = new List<string>();
            public string packId = string.Empty;
        }

        /// <summary>当前营地勾选的契约编码副本（只读视图）；规则包启用时仍保留显示。</summary>
        public static IReadOnlyList<string> SelectedPactIds
        {
            get
            {
                EnsureSelectionLoaded();
                return SelectedPactsView;
            }
        }

        /// <summary>当前选择的规则包枚举名；标准规则为空串。</summary>
        public static string SelectedPackId
        {
            get
            {
                EnsureSelectionLoaded();
                return _selectedPackId;
            }
        }

        /// <summary>实际生效的契约列表；启用规则包时为空。</summary>
        public static IReadOnlyList<string> EffectivePactIds
        {
            get
            {
                EnsureSelectionLoaded();
                return _selectedPackId.Length == 0 ? SelectedPactsView : NoPacts;
            }
        }

        /// <summary>按稳定 ID 查找惩罚契约；找不到返回 null。</summary>
        public static PactDefinition FindPact(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            string value = id.Trim();
            for (int i = 0; i < Pacts.Count; i++)
            {
                PactDefinition pact = Pacts[i];
                if (string.Equals(pact.Id, value, StringComparison.OrdinalIgnoreCase)) return pact;
            }
            return null;
        }

        /// <summary>按枚举名查找规则包；空串、None 或无效值返回 null。</summary>
        public static ChallengePackDefinition FindPack(string packId)
        {
            if (string.IsNullOrWhiteSpace(packId)) return null;
            string value = packId.Trim();
            if (string.Equals(value, "None", StringComparison.OrdinalIgnoreCase)) return null;
            for (int i = 0; i < Packs.Count; i++)
            {
                ChallengePackDefinition pack = Packs[i];
                if (string.Equals(pack.Id.ToString(), value, StringComparison.OrdinalIgnoreCase)) return pack;
            }
            return null;
        }

        /// <summary>编码契约 "id:tier"；无效 ID 或 tier &lt;= 0 返回空串，超出上限会夹紧。</summary>
        public static string EncodePact(string id, int tier)
        {
            PactDefinition pact = FindPact(id);
            if (pact == null || tier <= 0) return string.Empty;
            int clamped = Mathf.Clamp(tier, 1, pact.MaxTier);
            return pact.Id + ":" + clamped;
        }

        /// <summary>解析契约列表并累加 Heat；无效项与 0 档忽略，超过上限的档位夹紧。</summary>
        public static int ComputeHeat(IReadOnlyList<string> pactIds)
        {
            if (pactIds == null) return 0;
            int heat = 0;
            for (int i = 0; i < pactIds.Count; i++)
            {
                if (!TryParseEntry(pactIds[i], out PactDefinition pact, out int tier)) continue;
                heat += pact.HeatPerTier * tier;
            }
            return heat;
        }

        /// <summary>读取指定契约在列表中的档位；未选择或无效返回 0。</summary>
        public static int GetPactTier(IReadOnlyList<string> pactIds, string id)
        {
            PactDefinition target = FindPact(id);
            if (target == null || pactIds == null) return 0;
            int tier = 0;
            for (int i = 0; i < pactIds.Count; i++)
            {
                if (!TryParseEntry(pactIds[i], out PactDefinition pact, out int parsedTier)) continue;
                if (!string.Equals(pact.Id, target.Id, StringComparison.OrdinalIgnoreCase)) continue;
                if (parsedTier > tier) tier = parsedTier;
            }
            return tier;
        }

        /// <summary>确保营地选择已从 PlayerPrefs 读取并清理非法项。</summary>
        public static void EnsureSelectionLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            SelectedPacts.Clear();
            _selectedPackId = string.Empty;

            string json = PlayerPrefs.GetString(SaveKey, string.Empty);
            if (string.IsNullOrEmpty(json)) return;

            SaveData data = null;
            try
            {
                data = JsonUtility.FromJson<SaveData>(json);
            }
            catch (Exception)
            {
                // 存档损坏时按空选择处理，不阻塞营地启动。
                data = null;
            }
            if (data == null) return;

            if (data.packId != null)
            {
                ChallengePackDefinition pack = FindPack(data.packId);
                _selectedPackId = pack != null ? pack.Id.ToString() : string.Empty;
            }

            if (data.pactIds == null) return;
            for (int i = 0; i < data.pactIds.Count; i++)
            {
                if (!TryParseEntry(data.pactIds[i], out PactDefinition pact, out int tier)) continue;
                string encoded = EncodePact(pact.Id, tier);
                int existing = IndexOfSelectedPact(pact.Id);
                if (existing >= 0) SelectedPacts[existing] = encoded;
                else SelectedPacts.Add(encoded);
            }
        }

        /// <summary>设置契约档位并立即保存；tier &lt;= 0 移除，超过上限夹紧。</summary>
        public static void SetPactTier(string id, int tier)
        {
            EnsureSelectionLoaded();
            PactDefinition pact = FindPact(id);
            if (pact == null) return;

            int index = IndexOfSelectedPact(pact.Id);
            if (tier <= 0)
            {
                if (index >= 0) SelectedPacts.RemoveAt(index);
            }
            else
            {
                string encoded = EncodePact(pact.Id, tier);
                if (index >= 0) SelectedPacts[index] = encoded;
                else SelectedPacts.Add(encoded);
            }
            SaveSelection();
        }

        /// <summary>
        /// 契约档位循环 0→1→…→MaxTier→0，返回新档位。
        /// 已启用规则包时互斥不修改并返回 -1；无效 ID 返回 0。
        /// </summary>
        public static int CyclePactTier(string id)
        {
            EnsureSelectionLoaded();
            PactDefinition pact = FindPact(id);
            if (pact == null) return 0;
            if (_selectedPackId.Length > 0) return -1;

            int current = GetPactTier(SelectedPactsView, pact.Id);
            int next = current >= pact.MaxTier ? 0 : current + 1;
            SetPactTier(pact.Id, next);
            return next;
        }

        /// <summary>选择规则包并立即保存；空串或 None 表示标准规则，无效值忽略。</summary>
        public static void SelectPack(string packId)
        {
            EnsureSelectionLoaded();
            string value = packId != null ? packId.Trim() : string.Empty;
            if (value.Length == 0 || string.Equals(value, "None", StringComparison.OrdinalIgnoreCase))
            {
                _selectedPackId = string.Empty;
                SaveSelection();
                return;
            }

            ChallengePackDefinition pack = FindPack(value);
            if (pack == null) return;
            _selectedPackId = pack.Id.ToString();
            SaveSelection();
        }

        /// <summary>清空全部契约与规则包选择并立即保存。</summary>
        public static void ClearSelection()
        {
            EnsureSelectionLoaded();
            SelectedPacts.Clear();
            _selectedPackId = string.Empty;
            SaveSelection();
        }

        /// <summary>把当前营地选择写入 PlayerPrefs。</summary>
        public static void SaveSelection()
        {
            EnsureSelectionLoaded();
            SaveData data = new SaveData();
            data.pactIds = new List<string>(SelectedPacts);
            data.packId = _selectedPackId ?? string.Empty;
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
        }

        /// <summary>
        /// 在调用方已完成 RunModifiers.Reset 与 ApplyRoute 后，叠加契约或规则包并写入静态修正字段。
        /// 规则包启用时 Heat 记 0，契约不生效；规则包无效或为空时按标准规则叠加契约。
        /// </summary>
        public static void Apply(IReadOnlyList<string> pactIds, string packId)
        {
            ChallengePackDefinition pack = FindPack(packId);
            if (pack != null)
            {
                RunModifiers.ActiveHeat = 0;
                RunModifiers.ActivePack = pack.Id;
                RunModifiers.ActivePackTitle = pack.Title;
                ApplyPack(pack);
                return;
            }

            RunModifiers.ActivePack = ChallengePackId.None;
            RunModifiers.ActivePackTitle = StandardPackTitle;
            int heat = 0;
            if (pactIds != null)
            {
                for (int i = 0; i < pactIds.Count; i++)
                {
                    if (!TryParseEntry(pactIds[i], out PactDefinition pact, out int tier)) continue;
                    heat += pact.HeatPerTier * tier;
                    ApplyPact(pact.Id, tier);
                }
            }
            RunModifiers.ActiveHeat = heat;
        }

        /// <summary>
        /// 生成天赋封印后的等级字典副本：根节点优先，其余按 TalentTree.Nodes 顺序扣减已加点 rank。
        /// 不修改 TalentTree 存档；sealedRanks &lt;= 0 时返回全部节点当前等级的副本。
        /// </summary>
        public static Dictionary<string, int> BuildSealedTalentRanks(int sealedRanks)
        {
            Dictionary<string, int> result = new Dictionary<string, int>();
            IReadOnlyList<TalentNode> nodes = TalentTree.Nodes;
            if (nodes == null) return result;

            for (int i = 0; i < nodes.Count; i++)
            {
                TalentNode node = nodes[i];
                if (node == null || string.IsNullOrEmpty(node.Id)) continue;
                result[node.Id] = TalentTree.GetRank(node.Id);
            }

            int remaining = Mathf.Max(0, sealedRanks);
            if (remaining <= 0) return result;

            // 第一轮只扣无前置根节点，第二轮再按 Nodes 顺序扣其余节点。
            for (int pass = 0; pass < 2 && remaining > 0; pass++)
            {
                for (int i = 0; i < nodes.Count && remaining > 0; i++)
                {
                    TalentNode node = nodes[i];
                    if (node == null || string.IsNullOrEmpty(node.Id)) continue;
                    bool isRoot = string.IsNullOrEmpty(node.RequiresId);
                    if (pass == 0 && !isRoot) continue;
                    if (pass == 1 && isRoot) continue;
                    if (!result.TryGetValue(node.Id, out int rank) || rank <= 0) continue;

                    int deduct = Mathf.Min(rank, remaining);
                    result[node.Id] = rank - deduct;
                    remaining -= deduct;
                }
            }
            return result;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _loaded = false;
            SelectedPacts.Clear();
            _selectedPackId = string.Empty;
        }

        private static bool TryParseEntry(string raw, out PactDefinition pact, out int tier)
        {
            pact = null;
            tier = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string value = raw.Trim();
            string id;
            int colon = value.IndexOf(':');
            if (colon >= 0)
            {
                id = value.Substring(0, colon).Trim();
                string tierText = value.Substring(colon + 1).Trim();
                if (!int.TryParse(tierText, out int parsedTier) || parsedTier <= 0) return false;
                tier = parsedTier;
            }
            else
            {
                id = value;
                tier = 1;
            }

            pact = FindPact(id);
            if (pact == null)
            {
                tier = 0;
                return false;
            }
            tier = Mathf.Clamp(tier, 1, pact.MaxTier);
            return true;
        }

        private static int IndexOfSelectedPact(string pactId)
        {
            for (int i = 0; i < SelectedPacts.Count; i++)
            {
                if (!TryParseEntry(SelectedPacts[i], out PactDefinition pact, out int _)) continue;
                if (string.Equals(pact.Id, pactId, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        private static void ApplyPact(string pactId, int tier)
        {
            switch (pactId)
            {
                case "enemy_overwhelm":
                    RunModifiers.EnemyCountMultiplier *= tier == 1 ? 1.25f : 1.5f;
                    break;
                case "elite_rush":
                    RunModifiers.ExtraElitesPerWave += tier;
                    break;
                case "fragile":
                    RunModifiers.PlayerDamageTakenMultiplier *= tier == 1 ? 1.2f : 1.4f;
                    break;
                case "lean_choice":
                    RunModifiers.OfferChoiceCount = 2;
                    break;
                case "energy_barrier":
                    RunModifiers.EnemyStartingShield += 20f;
                    break;
                case "wild_run":
                    RunModifiers.EnemySpeedMultiplier *= 1.15f;
                    RunModifiers.EnemyAttackIntervalMultiplier *= 0.85f;
                    break;
                case "scarcity":
                    RunModifiers.HealthDropChanceMultiplier *= 0.5f;
                    RunModifiers.ShopPriceMultiplier *= 1.3f;
                    break;
                case "talent_seal":
                    RunModifiers.SealedTalentRanks += tier == 1 ? 4 : 8;
                    break;
                case "bullet_proliferation":
                    RunModifiers.EnemyProjectileScaleMultiplier *= 1.35f;
                    RunModifiers.EnemyProjectileSpeedMultiplier *= 1.2f;
                    break;
                case "rage_moment":
                    RunModifiers.BossRageDelaySeconds = 40f;
                    RunModifiers.BossRageGrowthPerSecond = 0.03f;
                    RunModifiers.BossRageMaxBonus = 0.6f;
                    break;
                case "fragile_shield":
                    RunModifiers.ExtraShieldRegenDelaySeconds += 3f;
                    break;
                case "chain_panic":
                    RunModifiers.BomberRadiusMultiplier *= 1.5f;
                    RunModifiers.BomberFuseMultiplier *= 0.75f;
                    break;
            }
        }

        private static void ApplyPack(ChallengePackDefinition pack)
        {
            switch (pack.Id)
            {
                case ChallengePackId.GlassBalance:
                    RunModifiers.GlassBalance = true;
                    RunModifiers.AllDamageMultiplier = 3f;
                    RunModifiers.UnitHealthMultiplier = 0.3f;
                    break;
                case ChallengePackId.CommandAuthority:
                    RunModifiers.CommandAuthority = true;
                    break;
                case ChallengePackId.HoardCurse:
                    RunModifiers.HoardCurse = true;
                    RunModifiers.HoardCurseHealthPenalty = true;
                    RunModifiers.CoinsDropMultiplier *= 2f;
                    RunModifiers.ShopPriceMultiplier *= 0.5f;
                    break;
                case ChallengePackId.FortuneBox:
                    RunModifiers.FortuneBox = true;
                    RunModifiers.ExtraEpicWeight += 30f;
                    break;
                case ChallengePackId.ElementalStorm:
                    RunModifiers.ElementalStorm = true;
                    break;
                case ChallengePackId.BerserkFury:
                    RunModifiers.BerserkFury = true;
                    RunModifiers.BerserkThreshold = 0.35f;
                    RunModifiers.BerserkSpeedBonus = 0.4f;
                    RunModifiers.BerserkDamageBonus = 0.25f;
                    break;
            }
        }

        private static IReadOnlyList<PactDefinition> BuildPacts()
        {
            return new List<PactDefinition>
            {
                new PactDefinition("enemy_overwhelm", "敌潮汹涌",
                    "每波敌人数量 +25% / +50%", 2, 2),
                new PactDefinition("elite_rush", "精英横行",
                    "每张非首图额外 +1 / +2 只精英", 2, 2),
                new PactDefinition("fragile", "脆弱之躯",
                    "玩家受到的所有伤害 +20% / +40%", 2, 2),
                new PactDefinition("lean_choice", "精简抉择",
                    "普通波三选一变为二选一（Boss 仍三选一）", 1, 4),
                new PactDefinition("energy_barrier", "能量屏障",
                    "所有非 Boss 敌人出场自带 20 点护盾", 1, 2),
                new PactDefinition("wild_run", "荒野狂奔",
                    "敌人移速 +15%、攻击间隔 -15%", 1, 2),
                new PactDefinition("scarcity", "物资紧缩",
                    "血包掉率减半、商店与宝箱价格 +30%", 1, 2),
                new PactDefinition("talent_seal", "天赋封印",
                    "开局封印 4 / 8 个已加点天赋 rank", 2, 2),
                new PactDefinition("bullet_proliferation", "弹幕增殖",
                    "敌方远程/Boss 弹丸体积 +35%、弹速 +20%", 1, 3),
                new PactDefinition("rage_moment", "狂暴时刻",
                    "Boss 战超过 40 秒后攻速与移速每秒 +3%（上限 +60%）", 1, 2),
                new PactDefinition("fragile_shield", "脆弱的护盾",
                    "护盾被打碎后的回复延迟 +3 秒", 1, 1),
                new PactDefinition("chain_panic", "连锁恐慌",
                    "自爆怪爆炸半径 +50%、引信时间 -25%", 1, 3),
            };
        }

        private static IReadOnlyList<ChallengePackDefinition> BuildPacks()
        {
            return new List<ChallengePackDefinition>
            {
                new ChallengePackDefinition(ChallengePackId.GlassBalance, "玻璃天平",
                    "所有单位造成伤害 ×3，生命上限 ×0.3（护盾同缩）。"),
                new ChallengePackDefinition(ChallengePackId.CommandAuthority, "指挥权柄",
                    "三选一改为从所有可用卡中自选（分页），重掷禁用。"),
                new ChallengePackDefinition(ChallengePackId.HoardCurse, "囤货诅咒",
                    "每持有 20 晶币最大生命 -2（最低 15）；晶币掉落翻倍、商店与宝箱价格减半。"),
                new ChallengePackDefinition(ChallengePackId.FortuneBox, "祸福同箱",
                    "开局直接发放 3 张互不相同的 Epic Buff + 3 张互不相同的月相卡，本局后续 Epic 权重 +30。"),
                new ChallengePackDefinition(ChallengePackId.ElementalStorm, "元素风暴",
                    "每张地图随机一种元素伤害 ×2、另一种元素失效；第 3 张图起每波轮换。"),
                new ChallengePackDefinition(ChallengePackId.BerserkFury, "残血狂暴",
                    "非 Boss 敌人生命首次低于 35% 时移速 +40%、伤害 +25%、体型涨红。"),
            };
        }
    }
}
