using System.Collections.Generic;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Game
{
    /// <summary>结算回顾里的一张已获得卡牌条目。</summary>
    public sealed class RunSummaryCardEntry
    {
        /// <summary>卡片标题。</summary>
        public string Title;

        /// <summary>合并后的层数。</summary>
        public int Stacks;

        /// <summary>卡牌类别键：normal / exclusive / evolution / cursed / awakening / equipment / overclock。</summary>
        public string Kind;

        /// <summary>卡牌类别中文标签：通用 / 专有 / 进化 / 月相 / 觉醒 / 装备 / 超频。</summary>
        public string KindLabel;
    }

    /// <summary>一局结束（阵亡或撤退）时的结算回顾数据。</summary>
    public sealed class RunSummaryData
    {
        public bool Retreated;
        public int MapIndex;
        public string MapTitle;
        public int Wave;
        public float TimeSeconds;
        public int Kills;
        public float TotalDamageDealt;
        public float BestSingleHit;
        public int BossesKilled;
        public int CoinsEarned;
        public int CoinsLeft;
        public string WeaponTitle;
        public int WeaponLevel;
        public string CoreRelicTitle;
        public string ArchetypeTitle;
        public int ActiveHeat;
        public string PackTitle;
        public List<RunSummaryCardEntry> Cards = new List<RunSummaryCardEntry>();
        public List<string> NewlyUnlocked = new List<string>();
    }

    /// <summary>把 GameDirector 的本局统计与已获得卡牌组装成结算回顾数据。</summary>
    public static class RunSummaryBuilder
    {
        private const string KindNormal = "normal";
        private const string KindExclusive = "exclusive";
        private const string KindEvolution = "evolution";
        private const string KindCursed = "cursed";
        private const string KindAwakening = "awakening";
        private const string KindEquipment = "equipment";
        private const string KindOverclock = "overclock";

        /// <summary>从当前对局读取本局数据；game 为空时返回空数据。</summary>
        public static RunSummaryData Build(GameDirector game, bool retreated)
        {
            RunSummaryData data = new RunSummaryData();
            data.Retreated = retreated;
            if (game == null) return data;

            data.MapIndex = game.MapIndex;
            data.MapTitle = game.MapTitle;
            data.Wave = game.Wave;
            data.TimeSeconds = game.RunTimeSeconds;
            data.Kills = game.TotalKills;
            data.TotalDamageDealt = game.TotalDamageDealt;
            data.BestSingleHit = game.BestSingleHit;
            data.BossesKilled = game.BossesKilled;
            data.CoinsEarned = game.CoinsEarned;
            data.CoinsLeft = game.Coins;
            data.WeaponTitle = game.CurrentWeaponTitle;
            data.WeaponLevel = game.WeaponLevel;
            data.CoreRelicTitle = game.CoreRelicTitle;
            data.ArchetypeTitle = game.ArchetypeTitle;
            data.ActiveHeat = game.ActiveHeat;
            data.PackTitle = game.ActivePackTitle;
            data.Cards = BuildCards(game.AcquiredBuffs);
            data.NewlyUnlocked = CopyUnlocked(game.NewlyUnlockedTitles);
            return data;
        }

        /// <summary>把秒数格式化为 mm:ss。</summary>
        public static string FormatTime(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            int minutes = total / 60;
            int remainder = total % 60;
            return $"{minutes:00}:{remainder:00}";
        }

        /// <summary>把已获得 Buff 映射为卡片条目：同一张卡按层数合并，保持首次获得的顺序。</summary>
        private static List<RunSummaryCardEntry> BuildCards(IReadOnlyList<GameDirector.AcquiredBuff> buffs)
        {
            List<RunSummaryCardEntry> result = new List<RunSummaryCardEntry>();
            if (buffs == null) return result;

            Dictionary<UpgradeDefinition, int> indexByCard = new Dictionary<UpgradeDefinition, int>();
            for (int i = 0; i < buffs.Count; i++)
            {
                GameDirector.AcquiredBuff buff = buffs[i];
                UpgradeDefinition card = buff.Card;
                if (card == null) continue;

                int stacks = buff.Stacks > 0 ? buff.Stacks : 1;
                if (indexByCard.TryGetValue(card, out int existingIndex))
                {
                    result[existingIndex].Stacks += stacks;
                    continue;
                }

                indexByCard[card] = result.Count;
                result.Add(CreateEntry(card, stacks));
            }
            return result;
        }

        private static RunSummaryCardEntry CreateEntry(UpgradeDefinition card, int stacks)
        {
            string kind = ResolveKind(card);
            RunSummaryCardEntry entry = new RunSummaryCardEntry();
            entry.Title = card.Title;
            entry.Stacks = stacks;
            entry.Kind = kind;
            entry.KindLabel = ResolveKindLabel(kind);
            return entry;
        }

        private static string ResolveKind(UpgradeDefinition card)
        {
            if (card.IsEvolution) return KindEvolution;
            if (card.IsCursed) return KindCursed;
            if (card.IsAwakening) return KindAwakening;
            if (card.IsOverclock) return KindOverclock;
            if (card.IsEquipment) return KindEquipment;
            if (card.Scope == UpgradeScope.Exclusive) return KindExclusive;
            return KindNormal;
        }

        private static string ResolveKindLabel(string kind)
        {
            switch (kind)
            {
                case KindExclusive: return "专有";
                case KindEvolution: return "进化";
                case KindCursed: return "月相";
                case KindAwakening: return "觉醒";
                case KindEquipment: return "装备";
                case KindOverclock: return "超频";
                default: return "通用";
            }
        }

        private static List<string> CopyUnlocked(IReadOnlyList<string> titles)
        {
            List<string> result = new List<string>();
            if (titles == null) return result;
            for (int i = 0; i < titles.Count; i++)
            {
                string title = titles[i];
                if (!string.IsNullOrEmpty(title)) result.Add(title);
            }
            return result;
        }
    }
}
