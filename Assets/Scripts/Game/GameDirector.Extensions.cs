using System;
using System.Collections;
using System.Collections.Generic;
using RogueTPS.Audio;
using RogueTPS.Combat;
using RogueTPS.Enemies;
using RogueTPS.Inputs;
using RogueTPS.Maps;
using RogueTPS.Player;
using RogueTPS.Progression;
using RogueTPS.Props;
using RogueTPS.UI;
using RogueTPS.Upgrades;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RogueTPS.Game
{
    /// <summary>
    /// GameDirector 的跨模块扩展：经济（E1/E2）、双武器槽（B2）、弹匣（C3）、超频（C4）、
    /// 契约与路线修正（E3/F2）、角色原型（F4）、局内统计与结局（F6）及外部倍率聚合。
    /// 只由主流程在固定节点调用，避免各系统直接改 PlayerWeapon / PlayerHealth 的字段。
    /// </summary>
    public sealed partial class GameDirector
    {
        [Header("整备与特殊发牌（E2-0 / F3）")]
        [SerializeField] private float breatherDuration = 15f;
        [SerializeField] private float endlessBossBreatherDuration = 12f;
        [SerializeField] private float challengeReturnBreatherReset = 10f;
        [SerializeField, Range(0f, 1f)] private float cursedCardChance = 0.06f;
        [SerializeField] private float weaponSwitchLockSeconds = 0.2f;

        private const string EndlessBestWaveKey = "roguetps.endless.bestWave";

        // —— 经济（E1）——
        private int _coins;
        private int _coinsEarned;

        // —— 双武器槽（B2）——
        private readonly string[] _weaponSlots = new string[2];
        private int _activeSlot;

        // —— 弹匣（C3）——
        private readonly Dictionary<string, int> _weaponAmmo = new Dictionary<string, int>();

        // —— 超频（C4）——
        private readonly List<string> _overclockKeys = new List<string>();

        // —— 整备 / 挑战房状态 ——
        private float _breatherRemaining;
        private bool _inChallengeRoom;

        // —— 玩家扩展组件 ——
        private SummonManager _summonManager;
        private CursedCardEffects _cursedEffects;
        private ArchetypeRuntime _archetypeRuntime;

        // —— 局内统计（F6）——
        private float _runTimeSeconds;
        private int _totalKills;
        private float _totalDamageDealt;
        private float _bestSingleHit;
        private int _bossesKilled;
        private readonly List<string> _newlyUnlockedTitles = new List<string>();
        private bool _waveDamaged;
        private int _meleeMultiFrame = -1;
        private int _meleeMultiCount;
        private int _explosionKillWindowCount;
        private float _lastExplosionKillTime = -10f;
        private bool _mapBossDefeatedForCleared;
        private bool _routeBossExtraQueued;
        private int _pendingAwakenings;
        private int _endlessBossBonusPoints;

        // —— 面板 ——
        private PauseMenuPanel _pausePanel;
        private CompendiumPanel _compendiumPanel;
        private RunSummaryPanel _summaryPanel;
        private bool _pauseOpen;
        private bool _compendiumOpen;
        private bool _summaryOpen;
        private bool _panelsBuilt;

        // —— 屯货诅咒基准 ——
        private float _hoardBaseMaxHealth;
        private float _hoardAppliedPenalty;
        private float _appliedArchetypeRegenAdd;
        private int _appliedDashChargeBonus;

        // —— 路线进入奖励（Awake 缓存到 Start 处理）——
        private bool _pendingRouteRareOffer;
        private bool _worldExtensionsInitialized;

        /// <summary>HUD 引用（交互物管理器 / 各扩展模块用）。</summary>
        public HudController Hud => hud;

        /// <summary>当前是否正在藏宝室挑战房中。</summary>
        public bool IsInChallengeRoom => _inChallengeRoom;

        /// <summary>当前是否允许进入藏宝室挑战（整备阶段或 Boss 后光柱阶段）。</summary>
        public bool CanEnterChallengeRoom => CurrentPhase == Phase.Breather || CurrentPhase == Phase.ExitOpen;

        /// <summary>整备阶段剩余秒数。</summary>
        public float BreatherRemaining => Mathf.Max(0f, _breatherRemaining);

        /// <summary>交互/面板是否阻断场景交互提示（视角/选卡/死亡/过场/暂停/图鉴/当前有弹出选择）。</summary>
        public bool IsBlockingInteraction =>
            CurrentPhase == Phase.Upgrade || CurrentPhase == Phase.Dead || CurrentPhase == Phase.Transition
            || _offer != null || _pauseOpen || _compendiumOpen || _summaryOpen;

        // —— 经济 ——
        public int Coins => _coins;
        public int CoinsEarned => _coinsEarned;

        public void ShowToast(string text)
        {
            if (hud != null) hud.ShowToast(text);
        }

        public void AddCoins(int amount, bool countAsEarned = true)
        {
            if (amount <= 0) return;
            _coins += amount;
            if (countAsEarned) _coinsEarned += amount;
            SyncCoinsToRunState();
            RefreshHoardCurse();
        }

        public bool TrySpendCoins(int amount)
        {
            if (amount <= 0) return true;
            if (_coins < amount) return false;
            _coins -= amount;
            SyncCoinsToRunState();
            RefreshHoardCurse();
            return true;
        }

        private void SyncCoinsToRunState()
        {
            RunState live = RunState.Instance;
            if (live == null) return;
            live.Coins = _coins;
            live.CoinsEarned = _coinsEarned;
        }

        // —— 双武器槽显示 ——
        public int ActiveWeaponSlot => _activeSlot;
        public bool HasSecondaryWeapon => !string.IsNullOrEmpty(_weaponSlots[1]);

        public string GetWeaponSlotTitle(int slot)
        {
            if (slot < 0 || slot >= 2) return string.Empty;
            string name = _weaponSlots[slot];
            if (string.IsNullOrEmpty(name)) return string.Empty;
            WeaponDefinition def = WeaponCatalog.Find(name);
            string title = def != null ? def.Title : name;
            int level = GetWeaponLevel(name);
            return level <= 1 ? title : $"{title} Mk.{RomanLevel(level)}";
        }

        public string WeaponDisplayText
        {
            get
            {
                string mainTitle = GetWeaponSlotTitle(0);
                string secondaryTitle = HasSecondaryWeapon ? GetWeaponSlotTitle(1) : string.Empty;
                if (string.IsNullOrEmpty(secondaryTitle)) return _activeSlot == 1 ? secondaryTitle : mainTitle;
                return _activeSlot == 1
                    ? $"主 {mainTitle}  | > 副 {secondaryTitle}"
                    : $"> 主 {mainTitle}  | 副 {secondaryTitle}";
            }
        }

        /// <summary>HUD 右下角弹药/换弹显示（C3）。</summary>
        public string AmmoDisplayText
        {
            get
            {
                PlayerWeapon weapon = PlayerWeapon;
                if (weapon == null) return string.Empty;
                int mag = weapon.CurrentMagazineSize;
                if (mag <= 0) return "无限弹药";
                if (weapon.IsReloading) return $"换弹中 {weapon.ReloadRemaining:0.0}s";
                return $"弹匣 {weapon.CurrentAmmoInMag} / {mag}";
            }
        }

        /// <summary>HUD 右上角的 Heat / 试炼规则摘要。</summary>
        public string RunModifierSummary
        {
            get
            {
                if (RunModifiers.ActivePack != ChallengePackId.None)
                {
                    return $"试炼：{RunModifiers.ActivePackTitle}";
                }
                if (RunModifiers.ActiveHeat > 0)
                {
                    return $"契约 Heat {RunModifiers.ActiveHeat}";
                }
                if (RunModifiers.ActiveRoute != RouteModifier.Normal)
                {
                    switch (RunModifiers.ActiveRoute)
                    {
                        case RouteModifier.EliteGauntlet: return "路线：险径 · 精英潮";
                        case RouteModifier.TreasurePath: return "路线：宝藏迷径";
                        case RouteModifier.BloodRush: return "路线：血战速推";
                    }
                }
                return string.Empty;
            }
        }

        public string ArchetypeTitle
        {
            get
            {
                ArchetypeDefinition def = ArchetypeCatalog.Find(ArchetypeId);
                return def != null ? def.Title : string.Empty;
            }
        }

        public string ArchetypeId => _archetypeId;

        private string _archetypeId = "vanguard";

        public int ActiveHeat => RunModifiers.ActiveHeat;
        public string ActivePackTitle => RunModifiers.ActivePackTitle;

        // —— 发牌 / 卡牌辅助 ——
        /// <summary>按 SpecialId 统计已获得的特殊卡层数（觉醒卡 / 特殊机制用）。</summary>
        public int GetSpecialCardStacks(string specialId)
        {
            if (string.IsNullOrEmpty(specialId)) return 0;
            int total = 0;
            foreach (var pair in _stacks)
            {
                if (pair.Key == null || pair.Value <= 0) continue;
                if (pair.Key.SpecialId == specialId) total += pair.Value;
            }
            return total;
        }

        public bool HasAwakening(string awakeningId)
        {
            return GetSpecialCardStacks(awakeningId) > 0;
        }

        /// <summary>直接授予一张 Buff 卡（开箱 / 挑战奖励用）；返回授予的卡，池空返回 null。</summary>
        public UpgradeDefinition GrantRandomBuffCard(UpgradeRarity? rarity = null, bool rareOrEpicOnly = false)
        {
            var filter = new OfferFilter
            {
                CurrentWeaponType = CurrentWeaponType,
                Stacks = _stacks,
                BuffOnly = true,
                MaxWeaponCards = 0,
                HasEquipment = Equipment != null && Equipment.Equipment != null,
                TagWeightMultiplier = EffectiveSoftTagWeightMultiplier,
            };

            var pool = new List<UpgradeDefinition>();
            IReadOnlyList<UpgradeDefinition> all = UpgradeCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                UpgradeDefinition card = all[i];
                if (card == null) continue;
                if (rarity.HasValue && card.Rarity != rarity.Value) continue;
                if (rareOrEpicOnly && card.Rarity == UpgradeRarity.Common) continue;
                if (!filter.Allows(card)) continue;
                pool.Add(card);
            }
            if (pool.Count == 0)
            {
                filter.IgnoreStacks = true;
                for (int i = 0; i < all.Count; i++)
                {
                    UpgradeDefinition card = all[i];
                    if (card == null) continue;
                    if (rarity.HasValue && card.Rarity != rarity.Value) continue;
                    if (rareOrEpicOnly && card.Rarity == UpgradeRarity.Common) continue;
                    if (!filter.Allows(card)) continue;
                    pool.Add(card);
                }
            }
            if (pool.Count == 0) return null;

            List<UpgradeDefinition> picked = UpgradeCatalog.PickRandom(1, filter, pool);
            if (picked.Count == 0) return null;
            UpgradeDefinition chosen = picked[0];
            ApplyChosenCard(chosen);
            return chosen;
        }

        /// <summary>直接授予/替换指定主动装备（行脚商、角色初始装备、恢复用）。</summary>
        public void GrantEquipment(EquipmentDefinition definition)
        {
            if (definition == null || Equipment == null) return;
            EquipmentDefinition current = Equipment.Equipment;
            if (current != null && current.Id != definition.Id)
            {
                UpgradeDefinition oldCard = UpgradeCatalog.FindEquipmentCard(current.Id);
                if (oldCard != null) _stacks.Remove(oldCard);
            }
            Equipment.SetEquipment(definition, 1, true);
            UpgradeDefinition card = UpgradeCatalog.FindEquipmentCard(definition.Id);
            if (card != null) _stacks[card] = 1;
            BuffsChanged?.Invoke();
        }

        // —— 外部倍率聚合（PlayerWeapon / PlayerHealth 钩子）——
        private float ResolveExternalDamageMultiplier()
        {
            float multiplier = Mathf.Max(0.05f, RunModifiers.AllDamageMultiplier);
            if (_cursedEffects != null) multiplier *= _cursedEffects.DamageMultiplier;
            if (_archetypeRuntime != null) multiplier *= _archetypeRuntime.GetDamageMultiplier(CurrentWeaponType);
            return Mathf.Max(0.05f, multiplier);
        }

        private float ResolveExternalFireRateMultiplier()
        {
            float multiplier = 1f;
            if (_cursedEffects != null) multiplier *= _cursedEffects.FireRateMultiplier;
            if (_archetypeRuntime != null) multiplier *= _archetypeRuntime.GetFireRateMultiplier();
            return Mathf.Max(0.05f, multiplier);
        }

        private float ResolveExternalCritChanceAdd()
        {
            float bonus = 0f;
            if (_cursedEffects != null) bonus += _cursedEffects.CritChanceAdd;
            if (_archetypeRuntime != null) bonus += _archetypeRuntime.GetCritChanceAdd();
            return bonus;
        }

        private float ResolveExternalCritDamageAdd()
        {
            float bonus = 0f;
            if (_cursedEffects != null) bonus += _cursedEffects.CritDamageAdd;
            if (_archetypeRuntime != null) bonus += _archetypeRuntime.GetCritDamageAdd();
            return bonus;
        }

        private float ResolveExternalSpreadMultiplier()
        {
            if (_cursedEffects != null) return Mathf.Max(0f, _cursedEffects.SpreadMultiplier);
            return 1f;
        }

        private float ResolveExternalRangeMultiplier()
        {
            if (_cursedEffects != null) return Mathf.Max(0.1f, _cursedEffects.RangeMultiplier);
            return 1f;
        }

        private float ResolveExternalKnockbackMultiplier()
        {
            if (_cursedEffects != null) return Mathf.Max(0f, _cursedEffects.KnockbackMultiplier);
            return 1f;
        }

        /// <summary>玩家受到伤害的聚合倍率（PlayerHealth.TakeDamage 读取）。</summary>
        public float GetIncomingDamageMultiplier()
        {
            float multiplier = Mathf.Max(0.05f, RunModifiers.AllDamageMultiplier * RunModifiers.PlayerDamageTakenMultiplier);
            if (_cursedEffects != null) multiplier *= _cursedEffects.DamageTakenMultiplier;
            if (_archetypeRuntime != null) multiplier *= _archetypeRuntime.GetDamageTakenMultiplier();
            return Mathf.Max(0.05f, multiplier);
        }

        /// <summary>冲刺充能恢复时间的额外倍率（被 PlayerController 读取）。</summary>
        public float GetDashRechargeMultiplier()
        {
            return 1f;
        }

        /// <summary>切枪锁定时间（游侠觉醒「双枪之心」可压到 0.05 秒）。</summary>
        private float GetSwitchLockDuration()
        {
            float baseLock = Mathf.Max(0.05f, weaponSwitchLockSeconds);
            if (_archetypeRuntime != null) return _archetypeRuntime.GetSwitchLockDuration(baseLock);
            return baseLock;
        }

        /// <summary>护盾吸收统计（PlayerHealth 在护盾吸收伤害后调用，供 F1 解锁计数）。</summary>
        public void NotifyShieldAbsorbed(float amount)
        {
            if (amount > 0f) UnlockManager.RecordShieldAbsorbed(amount);
        }

        /// <summary>每帧刷新依赖诅咒卡 / 契约的动态属性（护盾回复倍率、移速等）。</summary>
        private void RefreshDynamicPlayerState()
        {
            if (PlayerHealth != null)
            {
                float regenMultiplier = Mathf.Max(0.05f, RunModifiers.ShieldRegenSpeedMultiplier);
                if (_cursedEffects != null) regenMultiplier *= Mathf.Max(0.05f, _cursedEffects.ShieldRegenMultiplier);
                PlayerHealth.ShieldRegenMultiplier = regenMultiplier;

                if (_archetypeRuntime != null)
                {
                    float wantRegenAdd = _archetypeRuntime.GetIncomingShieldRegenAdd();
                    float deltaRegen = wantRegenAdd - _appliedArchetypeRegenAdd;
                    if (Mathf.Abs(deltaRegen) > 0.001f)
                    {
                        PlayerHealth.AddShieldRegenPerSecond(deltaRegen);
                        _appliedArchetypeRegenAdd = wantRegenAdd;
                    }
                }
            }
            if (PlayerController != null)
            {
                if (_cursedEffects != null)
                {
                    PlayerController.SetExternalSpeedMultiplier(this, Mathf.Max(0.2f, _cursedEffects.MoveSpeedMultiplier));
                }
                else
                {
                    PlayerController.ClearExternalSpeedMultiplier(this);
                }
                if (_archetypeRuntime != null)
                {
                    int wantDashBonus = _archetypeRuntime.GetMaxDashChargeBonus();
                    if (wantDashBonus > _appliedDashChargeBonus)
                    {
                        PlayerController.AddMaxDashCharges(wantDashBonus - _appliedDashChargeBonus);
                        _appliedDashChargeBonus = wantDashBonus;
                    }
                    PlayerController.KnockbackTakenMultiplier = _archetypeRuntime.GetKnockbackTakenMultiplier();
                }
            }
            if (PlayerWeapon != null && _cursedEffects != null)
            {
                PlayerWeapon.SuppressKillHeal = _cursedEffects.DisablesKillHeal;
                PlayerWeapon.SuppressLifeSteal = _cursedEffects.DisablesLifeSteal;
            }
        }

        // —— 局内统计 getter（F6 面板与结算）——
        public float RunTimeSeconds => _runTimeSeconds;
        public int TotalKills => _totalKills;
        public float TotalDamageDealt => _totalDamageDealt;
        public float BestSingleHit => _bestSingleHit;
        public int BossesKilled => _bossesKilled;
        public IReadOnlyList<string> NewlyUnlockedTitles => _newlyUnlockedTitles;

        // —— 诅咒卡一次性效果常量（来自 CursedCardCatalog）——
        private void RefreshHoardCurse()
        {
            if (!RunModifiers.HoardCurseHealthPenalty || PlayerHealth == null) return;
            if (_hoardBaseMaxHealth <= 0f)
            {
                _hoardBaseMaxHealth = PlayerHealth.MaxHealth;
            }
            float targetPenalty = Mathf.Floor(_coins / 20f) * RunModifiers.HoardCursePenaltyPer20Coins;
            float newMax = Mathf.Max(RunModifiers.HoardCurseMinHealth, _hoardBaseMaxHealth - targetPenalty);
            float delta = newMax - PlayerHealth.MaxHealth;
            if (Mathf.Abs(delta) < 0.01f)
            {
                _hoardAppliedPenalty = targetPenalty;
                return;
            }
            PlayerHealth.AddMaxHealth(delta, false);
            _hoardAppliedPenalty = targetPenalty;
        }

        private void ApplyHoardCurseBaseline()
        {
            if (!RunModifiers.HoardCurseHealthPenalty || PlayerHealth == null) return;
            // 跨图恢复时 state.MaxHealth 已含上次惩罚；先还原基准再按当前钱包重算，避免重复累扣。
            _hoardBaseMaxHealth = PlayerHealth.MaxHealth + _hoardAppliedPenalty;
            _hoardAppliedPenalty = 0f;
            RefreshHoardCurse();
        }

        private static int EndlessBestWave
        {
            get => PlayerPrefs.GetInt(EndlessBestWaveKey, 0);
            set
            {
                if (value <= PlayerPrefs.GetInt(EndlessBestWaveKey, 0)) return;
                PlayerPrefs.SetInt(EndlessBestWaveKey, value);
                PlayerPrefs.Save();
            }
        }

        private void UpdateBestEndlessWave(int wave)
        {
            if (IsLastMap && wave > 0) EndlessBestWave = wave;
        }
    }
}
