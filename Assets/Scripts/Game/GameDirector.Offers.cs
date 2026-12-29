using System;
using System.Collections.Generic;
using RogueTPS.Audio;
using RogueTPS.Inputs;
using RogueTPS.Maps;
using RogueTPS.Progression;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Game
{
    /// <summary>
    /// 三选一 / 特殊发牌系统：普通奖励、核心异能、觉醒、稀有宝箱、无伤试炼专属奖励，
    /// 以及 B3 进化、C4 超频、F3 月相 6% 替换、F2 指挥权柄分页与锁定重掷。
    /// </summary>
    public sealed partial class GameDirector
    {
        public enum OfferMode
        {
            Normal,
            CoreRelic,
            Awakening,
            RareOrEpic,
            PerfectChallenge
        }

        private OfferMode _offerMode = OfferMode.Normal;
        private bool _offerFromWaveFlow;
        private bool _inExternalOfferChain;
        private Phase _externalOfferReturnPhase = Phase.Intro;
        private readonly Queue<OfferMode> _queuedOfferModes = new Queue<OfferMode>();
        private readonly bool[] _lockedSlots = new bool[3];
        private List<CoreRelicDefinition> _coreRelicChoices;
        private List<UpgradeDefinition> _awakeningChoices;
        private List<UpgradeDefinition> _commandPool;
        private int _commandPage;
        private const int CommandPageSize = 3;

        /// <summary>当前是否核心异能三选一（HUD 与旧代码读取）。</summary>
        public bool IsCoreRelicOffer => _offerMode == OfferMode.CoreRelic;

        /// <summary>当前是否为指挥权柄（自选列表）模式。</summary>
        private bool IsCommandAuthorityActive =>
            RunModifiers.CommandAuthority
            && _offer != null
            && _commandPool != null
            && (_offerMode == OfferMode.Normal || _offerMode == OfferMode.RareOrEpic);

        public bool IsCommandAuthorityOffer => IsCommandAuthorityActive;

        // —— HUD 读取的发牌界面文案 ——
        public string OfferTitleText
        {
            get
            {
                switch (_offerMode)
                {
                    case OfferMode.CoreRelic: return "选择核心异能";
                    case OfferMode.Awakening: return $"{ArchetypeTitle} · 觉醒强化";
                    case OfferMode.RareOrEpic: return "选择秘宝";
                    case OfferMode.PerfectChallenge: return "无伤试炼 · 完美奖励";
                    default: return "选择一项增益";
                }
            }
        }

        public string OfferSubtitleText
        {
            get
            {
                switch (_offerMode)
                {
                    case OfferMode.CoreRelic:
                        return "本局限选一次 · 选择后进入第 1 波";
                    case OfferMode.Awakening:
                        return "Boss 掉落觉醒强化 · 三选一";
                    case OfferMode.RareOrEpic:
                        return $"{MapTitle} · 稀有以上奖励";
                    case OfferMode.PerfectChallenge:
                        return "全程未受伤 · 任选其一";
                }
                if (!_offerFromWaveFlow) return "额外奖励 · 三选一";
                bool bossWave = spawner != null && spawner.IsBossWave;
                if (!bossWave) return $"{MapTitle} · 第 {Wave} 波结算";
                return IsLastMap
                    ? $"{MapTitle} · Boss 已击破"
                    : $"{MapTitle} · Boss 已击破 · 选完开启入口";
            }
        }

        public string OfferHintText
        {
            get
            {
                if (IsCommandAuthorityActive) return "点击卡片或按 1 / 2 / 3 选择 · Q 翻到下一页";
                if (_offerMode == OfferMode.CoreRelic || _offerMode == OfferMode.Awakening
                    || _offerMode == OfferMode.PerfectChallenge)
                {
                    return "点击卡片，或按 1 / 2 / 3 选择";
                }
                return "点击卡片，或按 1 / 2 / 3 · Q 重掷 · 4 / 5 / 6 锁定卡位";
            }
        }

        public bool CanToggleLock =>
            _offer != null
            && (_offerMode == OfferMode.Normal || _offerMode == OfferMode.RareOrEpic)
            && !IsCommandAuthorityActive;

        public bool IsSlotLocked(int index)
        {
            return index >= 0 && index < _lockedSlots.Length && _lockedSlots[index];
        }

        public void ToggleLockSlot(int index)
        {
            if (!CanToggleLock || index < 0 || index >= _offer.Length) return;
            _lockedSlots[index] = !_lockedSlots[index];
            if (hud != null) hud.RefreshOfferDisplay();
        }

        private int CommandPageCount =>
            _commandPool == null ? 0 : Mathf.Max(1, Mathf.CeilToInt(_commandPool.Count / (float)CommandPageSize));

        public bool CanRerollCurrentOffer
        {
            get
            {
                if (_offer == null) return false;
                if (IsCommandAuthorityActive) return CommandPageCount > 1;
                if (_offerMode != OfferMode.Normal && _offerMode != OfferMode.RareOrEpic) return false;
                return RerollsRemaining > 0;
            }
        }

        public string RerollButtonText
        {
            get
            {
                if (_offer != null && _offerMode == OfferMode.CoreRelic) return "核心异能不可重掷";
                if (_offer != null && (_offerMode == OfferMode.Awakening || _offerMode == OfferMode.PerfectChallenge))
                {
                    return "本次不可重掷";
                }
                if (IsCommandAuthorityActive)
                {
                    return CommandPageCount > 1
                        ? $"下一页 (Q) · {_commandPage + 1}/{CommandPageCount}"
                        : "已显示全部";
                }
                int left = RerollsRemaining;
                return left > 0 ? $"重掷 (Q) · 剩余 {left} 次" : "重掷（已用完）";
            }
        }

        /// <summary>HUD 重掷按钮点击（指令权柄下翻页，其余走重掷）。</summary>
        public void HandleRerollButton()
        {
            if (_offer == null) return;
            if (IsCommandAuthorityActive)
            {
                NextCommandPage();
                return;
            }
            RerollUpgrades();
        }

        // —— 外部发牌入口（开箱 / 挑战奖励 / 路线奖励）——
        public void OpenRewardOffer(RewardOfferKind kind)
        {
            switch (kind)
            {
                case RewardOfferKind.RareOrEpic:
                    _queuedOfferModes.Enqueue(OfferMode.RareOrEpic);
                    break;
                case RewardOfferKind.DoubleNormal:
                    _queuedOfferModes.Enqueue(OfferMode.Normal);
                    _queuedOfferModes.Enqueue(OfferMode.Normal);
                    break;
                case RewardOfferKind.PerfectChallenge:
                    _queuedOfferModes.Enqueue(OfferMode.PerfectChallenge);
                    break;
            }

            if (_offer == null) PresentNextExternal();
        }

        private void PresentNextExternal()
        {
            if (_queuedOfferModes.Count == 0) return;
            OfferMode next = _queuedOfferModes.Dequeue();
            PresentOffer(next, false);
        }

        /// <summary>
        /// 展示一批候选。返回 false 表示这一批被过滤空并被跳过（会继续尝试队列或走完流程）。
        /// </summary>
        private bool PresentOffer(OfferMode mode, bool fromWaveFlow)
        {
            if (!fromWaveFlow && !_inExternalOfferChain)
            {
                _externalOfferReturnPhase = CurrentPhase;
                _inExternalOfferChain = true;
            }
            _offerMode = mode;
            _offerFromWaveFlow = fromWaveFlow;
            _commandPool = null;
            _commandPage = 0;

            UpgradeDefinition[] cards = BuildOfferForMode(mode);
            if (cards == null || cards.Length == 0)
            {
                if (_queuedOfferModes.Count > 0)
                {
                    OfferMode next = _queuedOfferModes.Dequeue();
                    return PresentOffer(next, fromWaveFlow);
                }
                if (fromWaveFlow)
                {
                    _offer = null;
                    CompleteOfferFlow();
                }
                else
                {
                    _inExternalOfferChain = false;
                }
                return false;
            }

            _offer = cards;
            for (int i = 0; i < _lockedSlots.Length; i++) _lockedSlots[i] = false;
            if (hud != null) hud.SetInteractPrompt(string.Empty);
            // 核心异能开局三选一沿用 Phase.Upgrade（旧行为：阶段为选卡），完成后回到外部记录的 Intro。
            if (mode == OfferMode.CoreRelic) CurrentPhase = Phase.Upgrade;
            Time.timeScale = 0f;
            GameInput.GameplayEnabled = false;
            SetCursorLocked(false);
            if (hud != null) hud.ShowUpgrades(_offer);
            return true;
        }

        private UpgradeDefinition[] BuildOfferForMode(OfferMode mode)
        {
            switch (mode)
            {
                case OfferMode.CoreRelic:
                    return BuildCoreRelicOffer();
                case OfferMode.Awakening:
                    return BuildAwakeningOffer();
                case OfferMode.RareOrEpic:
                    return RunModifiers.CommandAuthority ? BuildCommandOffer(OfferMode.RareOrEpic) : DrawRareOffer(null, 3, null);
                case OfferMode.PerfectChallenge:
                    return BuildPerfectChallengeOffer();
                default:
                    if (_forcedOffer != null && _forcedOffer.Count > 0)
                    {
                        UpgradeDefinition[] forced = _forcedOffer.ToArray();
                        _forcedOffer = null;
                        return forced;
                    }
                    if (RunModifiers.CommandAuthority) return BuildCommandOffer(OfferMode.Normal);
                    int count = _offerFromWaveFlow && spawner != null && spawner.IsBossWave
                        ? RunModifiers.BossOfferChoiceCount
                        : RunModifiers.OfferChoiceCount;
                    return DrawOffer(null, null, count);
            }
        }

        private UpgradeDefinition[] BuildCoreRelicOffer()
        {
            _coreRelicChoices = new List<CoreRelicDefinition>();
            var available = new List<CoreRelicDefinition>();
            IReadOnlyList<CoreRelicDefinition> all = CoreRelicCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && UnlockManager.IsRelicUnlocked(all[i].Id)) available.Add(all[i]);
            }
            for (int i = available.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                CoreRelicDefinition swap = available[i];
                available[i] = available[j];
                available[j] = swap;
            }
            int take = Mathf.Min(3, available.Count);
            var cards = new UpgradeDefinition[take];
            for (int i = 0; i < take; i++)
            {
                _coreRelicChoices.Add(available[i]);
                cards[i] = available[i].Card;
            }
            return cards;
        }

        private UpgradeDefinition[] BuildAwakeningOffer()
        {
            string archetypeId = ArchetypeId;
            _awakeningChoices = ArchetypeCatalog.PickAwakeningChoices(archetypeId, _stacks, 3);
            if (_awakeningChoices == null || _awakeningChoices.Count == 0) return new UpgradeDefinition[0];
            var cards = new UpgradeDefinition[_awakeningChoices.Count];
            for (int i = 0; i < _awakeningChoices.Count; i++) cards[i] = _awakeningChoices[i];
            return cards;
        }

        private UpgradeDefinition[] BuildPerfectChallengeOffer()
        {
            var offer = new List<UpgradeDefinition>(3);
            var filter = new OfferFilter
            {
                CurrentWeaponType = CurrentWeaponType,
                Stacks = _stacks,
                BuffOnly = true,
                MaxWeaponCards = 0,
                HasEquipment = Equipment != null && Equipment.Equipment != null,
                TagWeightMultiplier = EffectiveSoftTagWeightMultiplier,
            };

            // 选项 1：随机 Epic Buff。
            UpgradeDefinition epic = PickRandomCard(filter, UpgradeRarity.Epic, offer);
            if (epic != null) offer.Add(epic);

            // 选项 2：当前武器 Mk +1（已满级则替换为随机 Rare/Epic Buff）。
            UpgradeDefinition upgradeCard = WeaponLevel < MaxWeaponLevel
                ? UpgradeCatalog.FindWeaponUpgradeCard(CurrentWeaponName)
                : null;
            if (upgradeCard != null && filter.Allows(upgradeCard) && !offer.Contains(upgradeCard))
            {
                offer.Add(upgradeCard);
            }
            else
            {
                UpgradeDefinition fallback = PickRandomCard(filter, null, offer);
                if (fallback != null) offer.Add(fallback);
            }

            // 选项 3：随机进化卡（可用时）或随机 Rare Buff。
            UpgradeDefinition evolution = EvolutionCatalog.PickAvailable(_stacks);
            if (evolution != null && !offer.Contains(evolution))
            {
                offer.Add(evolution);
            }
            else
            {
                UpgradeDefinition rare = PickRandomCard(filter, UpgradeRarity.Rare, offer);
                if (rare != null) offer.Add(rare);
            }

            // 数量不足时用任意可用 Buff 补齐到 3 张。
            while (offer.Count < 3)
            {
                UpgradeDefinition filler = PickRandomCard(filter, null, offer);
                if (filler == null) break;
                offer.Add(filler);
            }
            return offer.ToArray();
        }

        private UpgradeDefinition PickRandomCard(OfferFilter filter, UpgradeRarity? rarity, List<UpgradeDefinition> excludeExtra)
        {
            var pool = new List<UpgradeDefinition>();
            IReadOnlyList<UpgradeDefinition> all = UpgradeCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                UpgradeDefinition card = all[i];
                if (card == null) continue;
                if (rarity.HasValue && card.Rarity != rarity.Value) continue;
                if (excludeExtra != null && excludeExtra.Contains(card)) continue;
                if (!filter.Allows(card)) continue;
                pool.Add(card);
            }
            if (pool.Count == 0) return null;
            List<UpgradeDefinition> picked = UpgradeCatalog.PickRandom(1, filter, pool);
            return picked.Count > 0 ? picked[0] : null;
        }

        // —— 指挥权柄（F2）：全部可用卡的分页自选 ——
        private UpgradeDefinition[] BuildCommandOffer(OfferMode mode)
        {
            var pool = new List<UpgradeDefinition>();
            var filter = new OfferFilter
            {
                CurrentWeaponType = CurrentWeaponType,
                Stacks = _stacks,
                BuffOnly = false,
                MaxWeaponCards = -1,
                HasEquipment = Equipment != null && Equipment.Equipment != null,
                CurrentWeaponName = CurrentWeaponName,
                WeaponLevel = WeaponLevel,
                MaxWeaponLevel = MaxWeaponLevel,
                TagWeightMultiplier = EffectiveSoftTagWeightMultiplier,
            };
            IReadOnlyList<UpgradeDefinition> all = UpgradeCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                UpgradeDefinition card = all[i];
                if (card == null) continue;
                if (mode == OfferMode.RareOrEpic && card.Rarity == UpgradeRarity.Common) continue;
                if (!filter.Allows(card)) continue;
                pool.Add(card);
            }
            pool.Sort((a, b) => b.Rarity.CompareTo(a.Rarity));
            _commandPool = pool;
            _commandPage = 0;
            return GetCommandPageCards();
        }

        private UpgradeDefinition[] GetCommandPageCards()
        {
            if (_commandPool == null || _commandPool.Count == 0) return new UpgradeDefinition[0];
            int pages = CommandPageCount;
            if (_commandPage >= pages) _commandPage = 0;
            int start = _commandPage * CommandPageSize;
            int count = Mathf.Min(CommandPageSize, _commandPool.Count - start);
            var page = new UpgradeDefinition[Mathf.Max(0, count)];
            for (int i = 0; i < page.Length; i++) page[i] = _commandPool[start + i];
            return page;
        }

        private void NextCommandPage()
        {
            if (_commandPool == null || _commandPool.Count == 0) return;
            _commandPage = (_commandPage + 1) % CommandPageCount;
            _offer = GetCommandPageCards();
            for (int i = 0; i < _lockedSlots.Length; i++) _lockedSlots[i] = false;
            if (hud != null) hud.ShowUpgrades(_offer);
        }

        // —— 稀有奖励发牌（E2 稀有箱 / E4 限时猎杀 / E3 路线奖励）——
        private UpgradeDefinition[] DrawRareOffer(IReadOnlyList<UpgradeDefinition> previous, int choiceCount,
            IReadOnlyList<UpgradeDefinition> extraExclude)
        {
            var exclude = new List<UpgradeDefinition>();
            if (previous != null) exclude.AddRange(previous);
            if (extraExclude != null)
            {
                for (int i = 0; i < extraExclude.Count; i++)
                {
                    if (extraExclude[i] != null && !exclude.Contains(extraExclude[i])) exclude.Add(extraExclude[i]);
                }
            }

            var candidates = new List<UpgradeDefinition>();
            IReadOnlyList<UpgradeDefinition> all = UpgradeCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                UpgradeDefinition card = all[i];
                if (card == null) continue;
                if (card.Rarity == UpgradeRarity.Common) continue;
                if (card.IsEvolution || card.IsCoreRelic || card.IsOverclock || card.IsAwakening || card.IsCursed) continue;
                if (card.IsWeapon || card.IsEquipment || card.IsWeaponUpgrade) continue;
                candidates.Add(card);
            }

            var filter = new OfferFilter
            {
                CurrentWeaponType = CurrentWeaponType,
                Stacks = _stacks,
                Exclude = exclude,
                BuffOnly = true,
                MaxWeaponCards = 0,
                HasEquipment = Equipment != null && Equipment.Equipment != null,
                TagWeightMultiplier = EffectiveSoftTagWeightMultiplier,
            };

            var offer = new List<UpgradeDefinition>();
            List<UpgradeDefinition> picked = UpgradeCatalog.PickRandom(choiceCount, filter, candidates);
            if (picked.Count == 0)
            {
                filter.IgnoreStacks = true;
                picked = UpgradeCatalog.PickRandom(choiceCount, filter, candidates);
            }
            if (picked.Count == 0)
            {
                filter.IgnoreScope = true;
                picked = UpgradeCatalog.PickRandom(choiceCount, filter, candidates);
            }
            offer.AddRange(picked);

            // 保底 1 张当前手持枪的改装卡（未满 Mk.V 时）。
            if (WeaponLevel < MaxWeaponLevel && offer.Count > 0)
            {
                UpgradeDefinition upgradeCard = UpgradeCatalog.FindWeaponUpgradeCard(CurrentWeaponName);
                if (upgradeCard != null && !offer.Contains(upgradeCard) && !exclude.Contains(upgradeCard))
                {
                    if (offer.Count >= choiceCount) offer[offer.Count - 1] = upgradeCard;
                    else offer.Add(upgradeCard);
                }
            }
            return offer.ToArray();
        }

        // —— 普通发牌（带 B3 进化 / C4 超频 / F3 月相 / F1 解锁过滤）——
        private UpgradeDefinition[] DrawOffer(IReadOnlyList<UpgradeDefinition> source, IReadOnlyList<UpgradeDefinition> previous,
            int choiceCount = -1, IReadOnlyList<UpgradeDefinition> extraExclude = null)
        {
            if (choiceCount <= 0) choiceCount = RunModifiers.OfferChoiceCount;
            bool customSource = source != null;
            IReadOnlyList<UpgradeDefinition> candidates = source ?? UpgradeCatalog.All;

            var exclude = new List<UpgradeDefinition>();
            if (previous != null) exclude.AddRange(previous);
            if (extraExclude != null)
            {
                for (int i = 0; i < extraExclude.Count; i++)
                {
                    if (extraExclude[i] != null && !exclude.Contains(extraExclude[i])) exclude.Add(extraExclude[i]);
                }
            }
            UpgradeDefinition currentCard = UpgradeCatalog.FindWeaponCard(CurrentWeaponName);
            if (currentCard != null && !exclude.Contains(currentCard)) exclude.Add(currentCard);
            if (!string.IsNullOrEmpty(_weaponSlots[1]))
            {
                UpgradeDefinition secondaryCard = UpgradeCatalog.FindWeaponCard(_weaponSlots[1]);
                if (secondaryCard != null && !exclude.Contains(secondaryCard)) exclude.Add(secondaryCard);
            }

            // B3：材料凑齐时固定占 1 格放进化卡（重掷也保底保留，同批最多 1 张）。
            UpgradeDefinition evolutionCard = customSource ? null : EvolutionCatalog.PickAvailable(_stacks);
            if (evolutionCard != null && exclude.Contains(evolutionCard)) evolutionCard = null;

            // C4：当前武器达到 Mk.III 后，下一批普通奖励固定占 1 格给该枪未持有的超频改造。
            UpgradeDefinition overclockCard = customSource ? null : PickOverclockForOffer(exclude);

            var offer = new List<UpgradeDefinition>();
            int draws = 0;
            float chance = Mathf.Clamp01(weaponCardChance);
            float equipChance = Mathf.Clamp01(equipmentCardChance);
            bool hasEquipment = Equipment != null && Equipment.Equipment != null;
            do
            {
                offer.Clear();
                int remaining = choiceCount;
                if (evolutionCard != null && remaining > 0)
                {
                    offer.Add(evolutionCard);
                    remaining--;
                }
                if (overclockCard != null && remaining > 0)
                {
                    offer.Add(overclockCard);
                    remaining--;
                }
                bool wantWeapon = remaining > 0 && UnityEngine.Random.value < chance;
                UpgradeDefinition equipmentCard = remaining > 0 && UnityEngine.Random.value < equipChance
                    ? PickEquipmentCardForOffer(candidates, exclude)
                    : null;

                var buffFilter = new OfferFilter
                {
                    CurrentWeaponType = CurrentWeaponType,
                    Stacks = _stacks,
                    Exclude = exclude,
                    BuffOnly = true,
                    MaxWeaponCards = 0,
                    HasEquipment = hasEquipment,
                    TagWeightMultiplier = EffectiveSoftTagWeightMultiplier,
                };

                if (equipmentCard != null && remaining > 0)
                {
                    offer.Add(equipmentCard);
                    remaining--;
                }
                if (wantWeapon && remaining > 0)
                {
                    UpgradeDefinition weaponCard = PickWeaponCardForOffer(candidates, exclude);
                    if (weaponCard != null)
                    {
                        offer.Add(weaponCard);
                        remaining--;
                    }
                }
                if (remaining > 0)
                {
                    List<UpgradeDefinition> buffs = UpgradeCatalog.PickRandom(remaining, buffFilter, candidates);
                    if (buffs.Count == 0)
                    {
                        buffFilter.IgnoreStacks = true;
                        buffs = UpgradeCatalog.PickRandom(remaining, buffFilter, candidates);
                    }
                    if (buffs.Count == 0)
                    {
                        buffFilter.IgnoreScope = true;
                        buffs = UpgradeCatalog.PickRandom(remaining, buffFilter, candidates);
                    }
                    if (!customSource) TryReplaceBuffsWithCursed(buffs, offer, exclude);
                    offer.AddRange(buffs);
                }
                draws++;
            }
            while (IsAllWeapons(offer) && draws <= 1 + MaxWeaponOnlyRedraws);
            LastOfferRedrawCount = draws - 1;

            if (offer.Count == 0) return new UpgradeDefinition[0];

            if (IsAllWeapons(offer))
            {
                var buffFilter = new OfferFilter
                {
                    CurrentWeaponType = CurrentWeaponType,
                    Stacks = _stacks,
                    Exclude = exclude,
                    BuffOnly = true,
                    MaxWeaponCards = 0,
                    HasEquipment = hasEquipment,
                    TagWeightMultiplier = EffectiveSoftTagWeightMultiplier,
                };
                List<UpgradeDefinition> buff = UpgradeCatalog.PickRandom(1, buffFilter, candidates);
                if (buff.Count > 0) offer[offer.Count - 1] = buff[0];
            }
            return offer.ToArray();
        }

        /// <summary>F3：普通三选一中的每个 Buff 卡位有 6% 概率被替换为一张可用月相卡。</summary>
        private void TryReplaceBuffsWithCursed(List<UpgradeDefinition> buffs, List<UpgradeDefinition> offer, List<UpgradeDefinition> exclude)
        {
            if (cursedCardChance <= 0f || buffs.Count == 0) return;
            var cursedPool = new List<UpgradeDefinition>();
            IReadOnlyList<UpgradeDefinition> all = UpgradeCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                UpgradeDefinition card = all[i];
                if (card == null || !card.IsCursed) continue;
                if (!UnlockManager.IsCursedCardUnlocked(card.Title)) continue;
                int stacks = _stacks.TryGetValue(card, out int s) ? s : 0;
                if (card.MaxStacks > 0 && stacks >= card.MaxStacks) continue;
                if (exclude.Contains(card) || offer.Contains(card) || buffs.Contains(card)) continue;
                cursedPool.Add(card);
            }
            if (cursedPool.Count == 0) return;
            for (int i = 0; i < buffs.Count; i++)
            {
                if (UnityEngine.Random.value >= cursedCardChance) continue;
                if (cursedPool.Count == 0) break;
                int pick = UnityEngine.Random.Range(0, cursedPool.Count);
                UpgradeDefinition replacement = cursedPool[pick];
                cursedPool.RemoveAt(pick);
                buffs[i] = replacement;
            }
        }

        /// <summary>挑一张当前武器可用的未持有超频卡（C4 注入用），没有返回 null。</summary>
        private UpgradeDefinition PickOverclockForOffer(List<UpgradeDefinition> exclude)
        {
            if (WeaponLevel < 3) return null;
            string group = WeaponCategoryGroup(CurrentWeaponName);
            if (CountOverclocksForGroup(group) >= 2) return null;
            var pool = new List<UpgradeDefinition>();
            IReadOnlyList<UpgradeDefinition> cards = OverclockCatalog.Cards;
            for (int i = 0; i < cards.Count; i++)
            {
                UpgradeDefinition card = cards[i];
                if (card == null || !card.IsOverclock) continue;
                string cardGroup = WeaponCategoryGroup(card.OverclockWeaponName);
                if (cardGroup != group) continue;
                if (IsOverclockKeyOwned(group, card.SpecialId)) continue;
                if (!UnlockManager.IsOverclockUnlocked(card.SpecialId)) continue;
                if (exclude.Contains(card)) continue;
                pool.Add(card);
            }
            if (pool.Count == 0) return null;
            return pool[UnityEngine.Random.Range(0, pool.Count)];
        }

        private static string WeaponCategoryGroup(string weaponName)
        {
            if (weaponName == "Knife_1" || weaponName == "Knife_2" || weaponName == "Shovel") return "melee";
            if (weaponName == "GrenadeLauncher" || weaponName == "RocketLauncher") return "explosive";
            return weaponName ?? string.Empty;
        }

        private bool IsOverclockKeyOwned(string group, string overclockId)
        {
            string key = group + ":" + overclockId;
            return _overclockKeys.Contains(key);
        }

        private int CountOverclocksForGroup(string group)
        {
            int count = 0;
            string prefix = group + ":";
            for (int i = 0; i < _overclockKeys.Count; i++)
            {
                if (_overclockKeys[i] != null && _overclockKeys[i].StartsWith(prefix, StringComparison.Ordinal)) count++;
            }
            return count;
        }

        private string[] GetOverclockIdsFor(string weaponName)
        {
            string group = WeaponCategoryGroup(weaponName);
            string prefix = group + ":";
            var ids = new List<string>();
            for (int i = 0; i < _overclockKeys.Count; i++)
            {
                string key = _overclockKeys[i];
                if (key == null || !key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                ids.Add(key.Substring(prefix.Length));
            }
            return ids.ToArray();
        }

        /// <summary>当前武器适用的已选超频 ID 列表（测试/展示用）。</summary>
        public IReadOnlyList<string> ActiveOverclockIds => GetOverclockIdsFor(CurrentWeaponName);

        public bool HasOverclock(string overclockId)
        {
            return _overclockKeys.Contains(WeaponCategoryGroup(CurrentWeaponName) + ":" + overclockId);
        }

        // —— 选择与流程推进 ——
        /// <summary>统一的选卡处理入口（HUD 点击 / 1-2-3 键）。</summary>
        public void ChooseUpgrade(int index)
        {
            if (_offer == null || index < 0 || index >= _offer.Length) return;

            if (_offerMode == OfferMode.CoreRelic)
            {
                ChooseCoreRelic(index);
                return;
            }

            UpgradeDefinition chosen = _offer[index];
            if (_offerMode == OfferMode.Awakening)
            {
                ApplyChosenCard(chosen);
                if (_pendingAwakenings > 0) _pendingAwakenings--;
                if (RunState.Instance != null) RunState.Instance.PendingAwakenings = _pendingAwakenings;
                _awakeningChoices?.Clear();
            }
            else
            {
                ApplyChosenCard(chosen);
            }

            SfxPlayer.PlayUpgrade();
            AdvanceAfterChoice();
        }

        /// <summary>应用一张被选中的卡：超频写入超频列表；其余走 ApplyUpgrade + 层数账本 + 解锁计数。</summary>
        private void ApplyChosenCard(UpgradeDefinition chosen)
        {
            if (chosen == null) return;

            if (chosen.IsOverclock)
            {
                ApplyOverclockChoice(chosen);
                return;
            }

            int before = GetStacks(chosen);
            ApplyUpgrade(chosen);

            if (chosen.IsEquipment)
            {
                BuffsChanged?.Invoke();
            }
            else if (!chosen.IsWeapon && !chosen.IsWeaponUpgrade)
            {
                _stacks[chosen] = before + 1;
                if (before == 0) _buffOrder.Add(chosen);
                BuffsChanged?.Invoke();
            }

            if (chosen.IsWeapon) UnlockManager.RecordWeaponCardChosen();
            if (chosen.Scope == UpgradeScope.Exclusive && before == 0) UnlockManager.RecordExclusiveCardChosen();
            if (chosen.IsAwakening)
            {
                RunState run = RunState.Instance;
                if (run != null)
                {
                    if (run.AwakeningIds == null) run.AwakeningIds = new List<string>();
                    if (!run.AwakeningIds.Contains(chosen.SpecialId)) run.AwakeningIds.Add(chosen.SpecialId);
                }
            }
        }

        private void ApplyOverclockChoice(UpgradeDefinition card)
        {
            if (card == null) return;
            string weaponName = !string.IsNullOrEmpty(card.OverclockWeaponName) ? card.OverclockWeaponName : CurrentWeaponName;
            string group = WeaponCategoryGroup(weaponName);
            string key = group + ":" + card.SpecialId;
            if (!_overclockKeys.Contains(key)) _overclockKeys.Add(key);
            if (RunState.Instance != null) RunState.Instance.OverclockKeys = new List<string>(_overclockKeys);
            if (PlayerWeapon != null && WeaponCategoryGroup(CurrentWeaponName) == group)
            {
                PlayerWeapon.SetActiveOverclocks(GetOverclockIdsFor(CurrentWeaponName));
            }
            ShowToast("武器超频：" + card.Title);
        }

        private void ChooseCoreRelic(int index)
        {
            if (_coreRelicChoices == null || index < 0 || index >= _coreRelicChoices.Count) return;
            CoreRelicDefinition relic = _coreRelicChoices[index];
            ApplyCoreRelic(relic);
            _coreRelicChoices.Clear();
            SfxPlayer.PlayUpgrade();
            BuffsChanged?.Invoke();
            if (!TryGrantFortuneBoxCards())
            {
                // 未启用祸福同箱：直接进入正常流程；若还有队列（如路线奖励）会继续弹出。
            }
            AdvanceAfterChoice();
        }

        private void AdvanceAfterChoice()
        {
            _offer = null;
            if (_queuedOfferModes.Count > 0)
            {
                OfferMode next = _queuedOfferModes.Dequeue();
                PresentOffer(next, _offerFromWaveFlow);
                return;
            }
            CompleteOfferFlow();
        }

        /// <summary>当前选择链全部结束：波次流程进整备/开入口，外部奖励恢复原阶段。</summary>
        private void CompleteOfferFlow()
        {
            _offer = null;
            Time.timeScale = 1f;
            GameInput.GameplayEnabled = true;
            SetCursorLocked(true);
            if (hud != null) hud.HideUpgrades();

            if (_offerFromWaveFlow)
            {
                _offerFromWaveFlow = false;
                if (_exitPending)
                {
                    _exitPending = false;
                    OpenExit();
                    return;
                }
                float duration = spawner != null && spawner.IsBossWave ? endlessBossBreatherDuration : breatherDuration;
                StartBreather(duration);
                return;
            }

            CurrentPhase = _externalOfferReturnPhase;
            _inExternalOfferChain = false;
        }

        /// <summary>重掷当前三选一（支持锁定卡位 / 稀有池过滤 / 指挥权柄翻页）。</summary>
        public bool RerollUpgrades()
        {
            if (_offer == null) return false;
            if (IsCommandAuthorityActive)
            {
                NextCommandPage();
                return true;
            }
            if (_offerMode != OfferMode.Normal && _offerMode != OfferMode.RareOrEpic) return false;
            if (RerollsRemaining <= 0) return false;

            int choiceCount = _offer.Length;
            var lockedCards = new List<UpgradeDefinition>();
            bool anyLocked = false;
            for (int i = 0; i < choiceCount && i < _lockedSlots.Length; i++)
            {
                if (!_lockedSlots[i]) continue;
                anyLocked = true;
                lockedCards.Add(_offer[i]);
            }

            UpgradeDefinition[] fresh;
            if (_offerMode == OfferMode.RareOrEpic)
            {
                fresh = DrawRareOffer(_offer, choiceCount, lockedCards);
            }
            else
            {
                fresh = DrawOffer(null, _offer, choiceCount, lockedCards);
            }
            if (fresh == null || fresh.Length == 0) return false;

            UpgradeDefinition[] merged;
            if (!anyLocked)
            {
                merged = fresh;
            }
            else
            {
                merged = new UpgradeDefinition[choiceCount];
                var used = new HashSet<UpgradeDefinition>(lockedCards);
                int freshIndex = 0;
                for (int i = 0; i < choiceCount; i++)
                {
                    if (i < _lockedSlots.Length && _lockedSlots[i])
                    {
                        merged[i] = _offer[i];
                        continue;
                    }
                    while (freshIndex < fresh.Length && (fresh[freshIndex] == null || used.Contains(fresh[freshIndex])))
                    {
                        freshIndex++;
                    }
                    if (freshIndex < fresh.Length)
                    {
                        merged[i] = fresh[freshIndex];
                        used.Add(fresh[freshIndex]);
                        freshIndex++;
                    }
                    else
                    {
                        merged[i] = _offer[i];
                    }
                }
            }

            _offer = merged;
            RerollsRemaining--;
            if (hud != null) hud.ShowUpgrades(_offer);
            return true;
        }

        /// <summary>兼容旧调用：从当前模式构造下一次发牌用的卡组。</summary>
        private UpgradeDefinition[] NextOffer()
        {
            if (_forcedOffer != null && _forcedOffer.Count > 0)
            {
                UpgradeDefinition[] forced = _forcedOffer.ToArray();
                _forcedOffer = null;
                return forced;
            }
            int count = _offerFromWaveFlow && spawner != null && spawner.IsBossWave
                ? RunModifiers.BossOfferChoiceCount
                : RunModifiers.OfferChoiceCount;
            return DrawOffer(null, null, count);
        }

        /// <summary>F2 祸福同箱：开局直接发放 3 张互不相同的 Epic Buff 与 3 张互不相同的月相卡。返回是否启用。</summary>
        private bool TryGrantFortuneBoxCards()
        {
            if (!RunModifiers.FortuneBox) return false;
            RunState run = RunState.Instance;
            if (run != null && run.FortuneBoxGranted) return true;
            if (run != null) run.FortuneBoxGranted = true;

            var filter = new OfferFilter
            {
                CurrentWeaponType = CurrentWeaponType,
                Stacks = _stacks,
                BuffOnly = true,
                MaxWeaponCards = 0,
                HasEquipment = Equipment != null && Equipment.Equipment != null,
                TagWeightMultiplier = EffectiveSoftTagWeightMultiplier,
            };

            var grantedEpic = new List<UpgradeDefinition>();
            for (int i = 0; i < 3; i++)
            {
                UpgradeDefinition epic = PickRandomCard(filter, UpgradeRarity.Epic, grantedEpic);
                if (epic == null) break;
                grantedEpic.Add(epic);
                ApplyChosenCard(epic);
            }

            var grantedCursed = new List<UpgradeDefinition>();
            var cursedPool = new List<UpgradeDefinition>();
            IReadOnlyList<UpgradeDefinition> all = UpgradeCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                UpgradeDefinition card = all[i];
                if (card == null || !card.IsCursed) continue;
                if (!UnlockManager.IsCursedCardUnlocked(card.Title)) continue;
                int stacks = _stacks.TryGetValue(card, out int s) ? s : 0;
                if (card.MaxStacks > 0 && stacks >= card.MaxStacks) continue;
                cursedPool.Add(card);
            }
            for (int i = 0; i < 3 && cursedPool.Count > 0; i++)
            {
                int pick = UnityEngine.Random.Range(0, cursedPool.Count);
                UpgradeDefinition cursed = cursedPool[pick];
                cursedPool.RemoveAt(pick);
                if (grantedCursed.Contains(cursed)) continue;
                grantedCursed.Add(cursed);
                ApplyChosenCard(cursed);
            }
            ShowToast("祸福同箱：获得 3 张史诗卡与月相卡");
            BuffsChanged?.Invoke();
            return true;
        }
    }
}
