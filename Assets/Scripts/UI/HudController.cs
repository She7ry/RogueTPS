using System.Collections.Generic;
using RogueTPS.Characters;
using RogueTPS.Game;
using RogueTPS.Inputs;
using RogueTPS.Maps;
using RogueTPS.Player;
using RogueTPS.Upgrades;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RogueTPS.UI
{
    /// <summary>界面全部用代码搭出来：生命条、波次、准星、增益三选一、死亡面板。</summary>
    public sealed class HudController : MonoBehaviour
    {
        private const int CardCount = 3;
        private const int BuffSlotCount = 12;
        /// <summary>卡片顶部 3D 预览区高度（像素）。</summary>
        private const float CardPreviewHeight = 150f;
        private const int CardPreviewSize = 256;

        private static readonly Color PanelColor = new Color(0.1f, 0.11f, 0.13f, 0.82f);
        private static readonly Color CardColor = new Color(0.16f, 0.18f, 0.22f, 0.96f);
        private static readonly Color DimColor = new Color(0f, 0f, 0f, 0.55f);
        private static readonly Color HealthColor = new Color(0.36f, 0.84f, 0.48f);
        private static readonly Color TextColor = new Color(0.96f, 0.97f, 0.98f);
        private static readonly Color CommonColor = new Color(0.78f, 0.80f, 0.84f);
        private static readonly Color ExitHintColor = new Color(1f, 0.694f, 0.231f, 1f); // 琥珀 #FFB13B

        /// <summary>入口开启期间顶部第二行的常驻提示。</summary>
        private const string ExitHintText = "入口已开启 · 走进光柱前往下一张地图";
        /// <summary>迷宫地图的入口常驻提示：入口在迷宫深处，靠小地图找。</summary>
        private const string MazeExitHintText = "入口已开启 · 跟着小地图前往迷宫深处";
        private static readonly Color RareColor = new Color(0.38f, 0.68f, 1f);
        private static readonly Color EpicColor = new Color(0.80f, 0.48f, 1f);
        private static readonly Color DashReadyColor = new Color(0.36f, 0.84f, 0.48f, 1f);
        private static readonly Color DashCoolingColor = new Color(0.22f, 0.24f, 0.28f, 0.9f);

        private GameDirector _game;
        private RectTransform _crosshair;
        private Image _healthFill;
        private TextMeshProUGUI _healthText;
        private TextMeshProUGUI _waveText;
        private TextMeshProUGUI _enemiesText;
        private TextMeshProUGUI _bannerText;
        private float _bannerTimer;
        private Image _fadeImage;
        private float _fadeTimer;
        private float _fadeDuration;
        private bool _fading;
        private GameObject _upgradePanel;
        private TextMeshProUGUI _upgradeTitle;
        private TextMeshProUGUI _upgradeSubtitle;
        private TextMeshProUGUI _upgradeHint;
        private TextMeshProUGUI _relicText;
        private TextMeshProUGUI _coinText;
        private TextMeshProUGUI _modifierText;
        private TextMeshProUGUI _ammoText;
        private TextMeshProUGUI _interactPromptText;
        private TextMeshProUGUI _toastText;
        private float _toastTimer;
        private TextMeshProUGUI[] _cardTitles;
        private TextMeshProUGUI[] _cardDescriptions;
        private TextMeshProUGUI[] _cardRarities;
        private TextMeshProUGUI[] _cardLockTexts;
        private Image[] _cardImages;
        private GameObject[] _cardRoots;
        private RawImage[] _cardPreviews;
        private WeaponPreviewRig[] _cardRigs;
        private Button _rerollButton;
        private TextMeshProUGUI _rerollText;
        private GameObject _gameOverPanel;
        private TextMeshProUGUI _gameOverDetail;
        private TextMeshProUGUI _weaponNameText;
        private Image _weaponBadgeImage;
        private TextMeshProUGUI _weaponBadgeText;
        private BuffSlotView[] _buffSlots;
        private WeaponTierVisual _tierVisual;
        private Image[] _dashChargeImages;
        private TextMeshProUGUI _dashCooldownText;
        private Image _equipmentFill;
        private TextMeshProUGUI _equipmentText;

        /// <summary>Buff 条上的一格：底图 + 文字 + 描边。</summary>
        private sealed class BuffSlotView
        {
            public readonly GameObject Root;
            public readonly Image Background;
            public readonly TextMeshProUGUI Label;
            public readonly Outline Border;

            public BuffSlotView(GameObject root, Image background, TextMeshProUGUI label, Outline border)
            {
                Root = root;
                Background = background;
                Label = label;
                Border = border;
            }
        }

        private bool _built;

        private void Awake()
        {
            EnsureBuilt();
        }

        /// <summary>界面只搭一次。GameDirector 可能在 HUD 的 Awake 之前就绑定，所以这里做幂等。</summary>
        public void EnsureBuilt()
        {
            if (_built) return;
            _built = true;
            EnsureEventSystem();
            BuildUi();
        }

        private void OnDestroy()
        {
            DisposeAllCardPreviews();
            if (_game != null && _game.PlayerHealth != null) _game.PlayerHealth.Changed -= OnHealthChanged;
            if (_game != null) _game.BuffsChanged -= OnBuffsChanged;
        }

        public void Bind(GameDirector game)
        {
            EnsureBuilt();

            // 先退订旧的再订阅新的：重复 Bind 不会让同一个回调挂两次。
            if (_game != null)
            {
                if (_game.PlayerHealth != null) _game.PlayerHealth.Changed -= OnHealthChanged;
                _game.BuffsChanged -= OnBuffsChanged;
            }

            _game = game;

            // 竞技场没有单独的预制体引用入口：拿已生成的玩家当预览模板（预览在失活容器里克隆，不会触发玩法脚本）。
            if (_game != null && WeaponPreviewRig.PlayerPrefabSource == null && _game.PlayerTransform != null)
            {
                WeaponPreviewRig.PlayerPrefabSource = _game.PlayerTransform.gameObject;
            }

            if (_game == null || _game.PlayerHealth == null) return;
            _game.PlayerHealth.Changed += OnHealthChanged;
            OnHealthChanged(_game.PlayerHealth.Health, _game.PlayerHealth.MaxHealth);
            _game.BuffsChanged += OnBuffsChanged;
            RefreshWeaponArea();
            RefreshBuffBar();
        }

        private void OnBuffsChanged()
        {
            RefreshWeaponArea();
            RefreshBuffBar();
        }

        private void Update()
        {
            // 准星固定在屏幕中心；选增益和死亡时不显示。
            _crosshair.gameObject.SetActive(GameInput.GameplayEnabled);

            if (_game == null) return;
            _waveText.text = _game.Wave > 0 ? $"{_game.MapTitle} · 第 {_game.Wave} 波" : $"{_game.MapTitle} · 准备";

            bool exitOpen = _game.CurrentPhase == GameDirector.Phase.ExitOpen;
            bool breather = _game.CurrentPhase == GameDirector.Phase.Breather;
            string exitHint = MazeGrid.Current != null ? MazeExitHintText : ExitHintText;
            if (exitOpen)
            {
                string routeHint = _game.ObjectiveStatusText;
                _enemiesText.text = string.IsNullOrEmpty(routeHint) ? exitHint : routeHint;
                _enemiesText.color = ExitHintColor;
            }
            else if (breather)
            {
                _enemiesText.text = $"整备中 · {Mathf.CeilToInt(_game.BreatherRemaining)} s 后下一波开始 · 按 G 立即开战";
                _enemiesText.color = ExitHintColor;
            }
            else
            {
                string objective = _game.ObjectiveStatusText;
                _enemiesText.text = string.IsNullOrEmpty(objective) ? $"剩余敌人 {_game.EnemiesRemaining}" : objective;
                _enemiesText.color = string.IsNullOrEmpty(objective) ? TextColor : new Color(0.55f, 0.85f, 1f);
            }

            RefreshConditionalStates();
            RefreshTierVisual();
            RefreshDashCharges();
            RefreshEquipment();
            RefreshEconomyAndAmmo();

            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
                _toastText.alpha = Mathf.Clamp01(_toastTimer / 0.4f);
                if (_toastTimer <= 0f) _toastText.gameObject.SetActive(false);
            }

            // 三选一面板打开时：4/5/6 切换 1/2/3 号卡位的锁定态（1/2/3 选卡与 Q 重掷由 GameDirector 读）。
            if (_game.IsOfferingUpgrades && _game.CanToggleLock)
            {
                int number = GameInput.ReadNumberKeyPressed();
                if (number >= 4 && number <= 6)
                {
                    _game.ToggleLockSlot(number - 4);
                }
            }

            if (_relicText != null)
            {
                string relicTitle = _game.CoreRelicTitle;
                string relicText = string.IsNullOrEmpty(relicTitle) ? string.Empty : $"核心异能：{relicTitle}";
                if (_relicText.text != relicText) _relicText.text = relicText;
            }

            if (_bannerTimer > 0f)
            {
                _bannerTimer -= Time.unscaledDeltaTime;
                _bannerText.alpha = Mathf.Clamp01(_bannerTimer / 0.5f);
                if (_bannerTimer <= 0f) _bannerText.gameObject.SetActive(false);
            }

            if (_fading)
            {
                _fadeTimer += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(_fadeTimer / _fadeDuration);
                Color color = _fadeImage.color;
                color.a = t;
                _fadeImage.color = color;
                if (t >= 1f) _fading = false;
            }
        }

        /// <summary>显示一条横幅，seconds 秒后淡出（最后 0.5 秒渐隐）。</summary>
        private void ShowBanner(string text, float seconds, float fontSize)
        {
            _bannerText.text = text;
            _bannerText.fontSize = fontSize;
            _bannerText.alpha = 1f;
            _bannerText.gameObject.SetActive(true);
            _bannerTimer = seconds;
        }

        public void OnWaveStarted(int wave)
        {
            bool bossWave = _game != null && _game.Spawner != null && _game.Spawner.IsBossWave;
            if (bossWave)
            {
                string bossName = _game.CurrentMap != null ? _game.CurrentMap.bossName : "BOSS";
                ShowBanner($"第 {wave} 波 · Boss 来袭 · {bossName}", 2.5f, 56f);
                return;
            }

            ShowBanner($"第 {wave} 波来袭", 2f, 72f);
        }

        /// <summary>进图横幅：index 从 1 起。</summary>
        public void OnMapEntered(int index, string title)
        {
            ShowBanner($"第 {index} 张地图 · {title}", 2.5f, 56f);
        }

        /// <summary>入口开启：横幅提示一次，之后顶部第二行常驻（由 GameDirector 的阶段驱动）。</summary>
        public void OnExitOpened()
        {
            if (MazeGrid.Current != null)
            {
                ShowBanner("入口已开启 · 迷宫深处亮起了光柱，跟着小地图走", 2.5f, 40f);
                return;
            }
            ShowBanner("入口已开启 · 前往中心广场的光柱", 2.5f, 56f);
        }

        /// <summary>全屏黑遮罩从透明渐变到全黑（切图过场用，不受 timeScale 影响）。</summary>
        public void FadeOut(float seconds)
        {
            EnsureBuilt();
            _fadeDuration = Mathf.Max(0.01f, seconds);
            _fadeTimer = 0f;
            _fading = true;
            _fadeImage.color = new Color(0f, 0f, 0f, 0f);
            _fadeImage.gameObject.SetActive(true);
        }

        /// <summary>收起黑遮罩。</summary>
        public void FadeIn()
        {
            _fading = false;
            _fadeTimer = 0f;
            if (_fadeImage != null)
            {
                _fadeImage.color = new Color(0f, 0f, 0f, 0f);
                _fadeImage.gameObject.SetActive(false);
            }
        }

        public void ShowUpgrades(IReadOnlyList<UpgradeDefinition> offer)
        {
            for (int i = 0; i < CardCount; i++)
            {
                bool has = i < offer.Count;
                UpgradeDefinition upgrade = has ? offer[i] : null;
                if (_cardRoots != null && _cardRoots[i] != null) _cardRoots[i].SetActive(has);
                if (!has) continue;
                _cardTitles[i].text = upgrade.Title;
                _cardDescriptions[i].text = CardDescription(upgrade) + DormantHint(upgrade);
                _cardRarities[i].text = RarityLabel(upgrade);
                _cardRarities[i].color = RarityColor(upgrade.Rarity);
                _cardImages[i].color = CardColorFor(upgrade);
                RefreshCardPreview(i, upgrade);
            }
            RefreshSubtitle();
            RefreshReroll();
            RefreshOfferLocks();
            if (_upgradeHint != null && _game != null) _upgradeHint.text = _game.OfferHintText;
            _upgradePanel.SetActive(true);
        }

        /// <summary>面板已显示时原地刷新订阅内容（锁定切换/指令模式翻页用，不重建预览）。</summary>
        public void RefreshOfferDisplay()
        {
            if (_game == null) return;
            ShowUpgrades(_game.CurrentOffer);
        }

        /// <summary>刷新卡位锁定角标（4/5/6 切换后调用；由 ShowUpgrades 或 ToggleLockSlot 触发）。</summary>
        private void RefreshOfferLocks()
        {
            if (_cardLockTexts == null || _game == null) return;
            for (int i = 0; i < CardCount; i++)
            {
                TextMeshProUGUI lockText = _cardLockTexts[i];
                if (lockText == null) continue;
                bool visible = _game.IsOfferingUpgrades && _game.CanToggleLock && _game.IsSlotLocked(i);
                lockText.gameObject.SetActive(visible);
            }
        }

        /// <summary>
        /// 卡片顶部 3D 预览：武器卡 / 改装卡显示对应枪模；专有 Buff 卡显示该类别第一把枪；其余清空。
        /// 面板已显示（重掷）时复用同一个相机与 RT，只换枪模。
        /// </summary>
        private void RefreshCardPreview(int index, UpgradeDefinition upgrade)
        {
            RawImage preview = _cardPreviews[index];
            string weaponName = CardPreviewWeaponName(upgrade);

            if (string.IsNullOrEmpty(weaponName))
            {
                DisposeCardPreview(index);
                preview.texture = null;
                preview.color = new Color(1f, 1f, 1f, 0f);
                return;
            }

            WeaponPreviewRig rig = _cardRigs[index];
            if (rig == null)
            {
                rig = WeaponPreviewRig.AttachToImage(preview, weaponName, CardPreviewSize);
                _cardRigs[index] = rig;
            }
            else
            {
                rig.Show(weaponName);
            }

            if (rig == null || !rig.HasModel)
            {
                preview.texture = null;
                preview.color = new Color(1f, 1f, 1f, 0f);
                return;
            }
            preview.texture = rig.Texture;
            preview.color = Color.white;
            preview.enabled = true;
        }

        /// <summary>这张卡应该展示哪把枪：武器卡看 WeaponName，改装卡看 UpgradeTargetWeaponName，专有卡取该类别第一把枪。</summary>
        private static string CardPreviewWeaponName(UpgradeDefinition upgrade)
        {
            if (upgrade == null) return null;
            if (upgrade.IsWeapon) return upgrade.WeaponName;
            if (upgrade.IsWeaponUpgrade) return upgrade.UpgradeTargetWeaponName;
            if (upgrade.WeaponType != WeaponType.Undefined) return FirstWeaponOfType(upgrade.WeaponType);
            return null;
        }

        private static string FirstWeaponOfType(WeaponType type)
        {
            IReadOnlyList<WeaponDefinition> all = WeaponCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].WeaponType == type) return all[i].Name;
            }
            return null;
        }

        private void DisposeCardPreview(int index)
        {
            WeaponPreviewRig rig = _cardRigs[index];
            if (rig == null) return;
            rig.Dispose();
            _cardRigs[index] = null;
        }

        private void DisposeAllCardPreviews()
        {
            if (_cardRigs == null) return;
            for (int i = 0; i < _cardRigs.Length; i++) DisposeCardPreview(i);
        }

        /// <summary>
        /// 三选一副标题：普通波写本波结算；Boss 波写"Boss 已击破"，
        /// 只有不是末位地图（清完 Boss 会开入口）时才追加"选完开启入口"。
        /// </summary>
        private void RefreshSubtitle()
        {
            if (_upgradeSubtitle == null) return;
            if (_game == null)
            {
                _upgradeSubtitle.text = string.Empty;
                return;
            }

            string title = _game.OfferTitleText;
            string subtitle = _game.OfferSubtitleText;
            if (_upgradeTitle != null) _upgradeTitle.text = title;
            _upgradeSubtitle.text = subtitle;
        }

        /// <summary>重掷按钮文案与可点状态由 GameDirector 统一决定（核心异能/指令权柄/稀有宝箱/次数）。</summary>
        private void RefreshReroll()
        {
            if (_game == null) return;
            _rerollText.text = _game.RerollButtonText;
            _rerollButton.interactable = _game.CanRerollCurrentOffer;
        }

        private static string RarityLabel(UpgradeDefinition upgrade)
        {
            string rarity = upgrade.Rarity == UpgradeRarity.Epic ? "史诗"
                : upgrade.Rarity == UpgradeRarity.Rare ? "稀有"
                : "普通";

            if (upgrade.IsCoreRelic) return "核心异能 · 本局限选一次";
            if (upgrade.IsAwakening) return $"角色觉醒 · {rarity}";
            if (upgrade.IsOverclock) return "武器超频改造";
            if (upgrade.IsCursed) return $"月相 · {rarity}";
            if (upgrade.IsEvolution) return $"流派进化 · {rarity}";
            if (upgrade.IsWeapon) return $"武器 · {WeaponTypeInfo.DisplayName(upgrade.Weapon.WeaponType)} · {rarity}";
            if (upgrade.IsEquipment) return $"主动装备 · {rarity}";
            if (upgrade.Scope == UpgradeScope.Exclusive) return $"{WeaponTypeInfo.DisplayName(upgrade.WeaponType)} 专有 · {rarity}";
            return $"通用 · {rarity}";
        }

        /// <summary>卡面描述：武器卡用数值表生成的描述；专有卡在末尾追加换枪休眠说明。</summary>
        private static string CardDescription(UpgradeDefinition upgrade)
        {
            if (upgrade.IsCoreRelic) return $"开局核心异能 · 本局限选一次\n{upgrade.Description}";
            if (upgrade.IsOverclock) return $"仅对当前武器生效，换回该枪时仍保留\n{upgrade.Description}";
            if (upgrade.IsWeapon) return upgrade.Weapon.Description;
            if (upgrade.Scope == UpgradeScope.Exclusive)
            {
                return $"{upgrade.Description}\n换枪后休眠，换回{WeaponTypeInfo.DisplayName(upgrade.WeaponType)}类重新生效";
            }
            return upgrade.Description;
        }

        /// <summary>武器卡卡面的换枪休眠提示（R8）：按该卡类别统计当前处于休眠的专有卡数量。</summary>
        private string DormantHint(UpgradeDefinition upgrade)
        {
            if (_game == null || !upgrade.IsWeapon) return string.Empty;

            WeaponType type = upgrade.Weapon.WeaponType;
            int dormant = 0;
            IReadOnlyList<GameDirector.AcquiredBuff> buffs = _game.AcquiredBuffs;
            for (int i = 0; i < buffs.Count; i++)
            {
                UpgradeDefinition card = buffs[i].Card;
                if (card.Scope == UpgradeScope.Exclusive && card.WeaponType == type && !buffs[i].IsActive) dormant++;
            }
            if (dormant <= 0) return string.Empty;
            return $"\n换枪后休眠：{WeaponTypeInfo.DisplayName(type)}专有 ×{dormant}";
        }

        private static Color RarityColor(UpgradeRarity rarity)
        {
            switch (rarity)
            {
                case UpgradeRarity.Rare: return RareColor;
                case UpgradeRarity.Epic: return EpicColor;
                default: return CommonColor;
            }
        }

        /// <summary>卡片底色：专有卡往底色里掺 16% 类别色，装备卡掺青蓝色，其他卡掺 16% 稀有度颜色。</summary>
        private static Color CardColorFor(UpgradeDefinition upgrade)
        {
            if (upgrade.IsCoreRelic)
            {
                return Color.Lerp(CardColor, new Color(1f, 0.82f, 0.29f, 1f), 0.28f);
            }
            if (upgrade.IsCursed)
            {
                return Color.Lerp(CardColor, new Color(0.36f, 0.12f, 0.46f, 1f), 0.42f);
            }
            if (upgrade.IsAwakening)
            {
                return Color.Lerp(CardColor, new Color(1f, 0.78f, 0.22f, 1f), 0.30f);
            }
            if (upgrade.IsOverclock)
            {
                return Color.Lerp(CardColor, new Color(0.25f, 0.82f, 0.95f, 1f), 0.28f);
            }
            if (upgrade.IsEvolution)
            {
                return Color.Lerp(CardColor, new Color(1f, 0.82f, 0.29f, 1f), 0.24f);
            }
            if (upgrade.Scope == UpgradeScope.Exclusive)
            {
                return Color.Lerp(CardColor, WeaponTypeInfo.Color(upgrade.WeaponType), 0.16f);
            }
            if (upgrade.IsEquipment)
            {
                return Color.Lerp(CardColor, new Color(0.2f, 0.75f, 0.9f, 1f), 0.22f);
            }
            return Color.Lerp(CardColor, RarityColor(upgrade.Rarity), 0.16f);
        }

        public void HideUpgrades()
        {
            // 面板关闭即释放卡片预览的 RenderTexture 与相机。
            DisposeAllCardPreviews();
            _upgradePanel.SetActive(false);
        }

        /// <summary>底部居中交互提示条（InteractableManager 每帧写入；空串隐藏）。</summary>
        public void SetInteractPrompt(string text)
        {
            if (_interactPromptText == null) return;
            bool visible = !string.IsNullOrEmpty(text);
            if (_interactPromptText.gameObject.activeSelf != visible) _interactPromptText.gameObject.SetActive(visible);
            if (visible && _interactPromptText.text != text) _interactPromptText.text = text;
        }

        /// <summary>上方短提示（金币不足、解锁、奖励等）：不抢占波次横幅，2.6 秒后淡出。</summary>
        public void ShowToast(string text)
        {
            EnsureBuilt();
            if (_toastText == null || string.IsNullOrEmpty(text)) return;
            _toastText.text = text;
            _toastText.alpha = 1f;
            _toastText.gameObject.SetActive(true);
            _toastTimer = 2.6f;
        }

        /// <summary>主控（GameDirector）读取的弹药与货币显示刷新。</summary>
        private void RefreshEconomyAndAmmo()
        {
            if (_coinText != null)
            {
                string coins = $"晶币 {_game.Coins}";
                if (_coinText.text != coins) _coinText.text = coins;
            }
            if (_modifierText != null)
            {
                string modifier = _game.RunModifierSummary;
                if (_modifierText.text != modifier) _modifierText.text = modifier;
            }
            if (_ammoText != null)
            {
                string ammo = _game.AmmoDisplayText;
                if (_ammoText.text != ammo) _ammoText.text = ammo;
            }
        }

        /// <summary>死亡面板。文案里的重开提示由 GameDirector.RestartHint 给出（回营地或重开）。</summary>
        public void ShowGameOver(int mapIndex, string mapTitle, int wave)
        {
            string restartHint = _game != null && !string.IsNullOrEmpty(_game.RestartHint) ? _game.RestartHint : "按 R 重新开始";
            _gameOverDetail.text = $"坚持到第 {mapIndex + 1} 张地图 · 第 {wave} 波 · {restartHint}";
            _gameOverPanel.SetActive(true);
        }

        private void OnHealthChanged(float current, float max)
        {
            float fraction = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            // 没有贴图的 Image 不支持 Filled 填充模式，所以直接改右锚点来缩短血条。
            RectTransform fill = _healthFill.rectTransform;
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(fraction, 1f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;
            _healthText.text = $"生命 {Mathf.CeilToInt(current)} / {Mathf.CeilToInt(max)}";
        }

        private static void EnsureEventSystem()
        {
            if (FindObjectOfType<EventSystem>() != null) return;
            // 输入用的是旧版 Input Manager，所以界面点击也用旧版的输入模块。
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        private void BuildUi()
        {
            var canvasGo = new GameObject("HudCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            Transform root = canvasGo.transform;

            BuildHealth(root);
            BuildDashCharges(root);
            BuildEquipmentSlot(root);
            BuildWeaponArea(root);
            BuildStatus(root);
            BuildCrosshair(root);
            BuildBanner(root);
            BuildUpgradePanel(root);
            BuildGameOverPanel(root);
            BuildMinimap(root);
            BuildFadeMask();
        }

        /// <summary>左上角小地图控制器：只在迷宫地图显示，第 1、2 章自动隐藏。</summary>
        private void BuildMinimap(Transform root)
        {
            var minimapGo = new GameObject("Minimap", typeof(RectTransform));
            minimapGo.transform.SetParent(root, false);
            var minimap = minimapGo.AddComponent<MinimapHud>();
            minimap.Initialize(root);
        }

        /// <summary>切图用的全屏黑遮罩，单独一个 Canvas（sortingOrder 20，盖在 HUD 和 Boss 血条之上）。</summary>
        private void BuildFadeMask()
        {
            var canvasGo = new GameObject("FadeCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _fadeImage = CreateImage(canvasGo.transform, "FadeMask", new Color(0f, 0f, 0f, 0f));
            Place(_fadeImage.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            _fadeImage.raycastTarget = false;
            _fadeImage.gameObject.SetActive(false);
        }

        /// <summary>左下角武器区：武器名 + 类别徽标 + 12 格 Buff 条。</summary>
        private void BuildWeaponArea(Transform root)
        {
            _weaponNameText = CreateText(root, "", 22f, TextAlignmentOptions.Left);
            Place(_weaponNameText.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(48f, 6f), new Vector2(300f, 36f));

            _weaponBadgeImage = CreateImage(root, "WeaponTypeBadge", Color.gray);
            Place(_weaponBadgeImage.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(354f, 10f), new Vector2(64f, 26f));

            _weaponBadgeText = CreateText(_weaponBadgeImage.transform, "", 18f, TextAlignmentOptions.Center);
            Place(_weaponBadgeText.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            _weaponBadgeText.color = new Color(0.08f, 0.09f, 0.11f); // 徽标上用深色字

            _buffSlots = new BuffSlotView[BuffSlotCount];
            for (int i = 0; i < BuffSlotCount; i++)
            {
                var slotGo = new GameObject($"BuffSlot{i + 1}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Outline));
                slotGo.transform.SetParent(root, false);
                Place(slotGo.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero, Vector2.zero,
                    new Vector2(440f + i * 78f, 2f), new Vector2(72f, 44f));

                var background = slotGo.GetComponent<Image>();
                background.color = PanelColor;
                background.raycastTarget = false;

                var border = slotGo.GetComponent<Outline>();
                border.enabled = false;
                border.effectDistance = new Vector2(2f, 2f);

                TextMeshProUGUI label = CreateText(slotGo.transform, "", 14f, TextAlignmentOptions.Center);
                Place(label.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
                label.enableAutoSizing = true;
                label.fontSizeMin = 8f;
                label.fontSizeMax = 16f;

                slotGo.SetActive(false);
                _buffSlots[i] = new BuffSlotView(slotGo, background, label, border);
            }
        }

        /// <summary>刷新武器名（带 Mk 等级后缀）与类别徽标。</summary>
        private void RefreshWeaponArea()
        {
            if (_game == null || _weaponNameText == null) return;

            string display = _game.WeaponDisplayText;
            _weaponNameText.text = string.IsNullOrEmpty(display) ? _game.CurrentWeaponName : display;

            WeaponType type = _game.CurrentWeaponType;
            _weaponBadgeText.text = WeaponTypeInfo.DisplayName(type);
            _weaponBadgeImage.color = WeaponTypeInfo.Color(type);
        }

        /// <summary>把当前武器名与改装等级同步给玩家身上的 WeaponTierVisual（首次按需挂载）。</summary>
        private void RefreshTierVisual()
        {
            if (_game == null || _game.PlayerTransform == null) return;

            if (_tierVisual == null)
            {
                GameObject player = _game.PlayerTransform.gameObject;
                _tierVisual = player.GetComponent<WeaponTierVisual>();
                if (_tierVisual == null) _tierVisual = player.AddComponent<WeaponTierVisual>();
            }
            _tierVisual.Refresh(_game.CurrentWeaponName, _game.WeaponLevel);
        }

        /// <summary>刷新 Buff 条：最多显示前 12 张已获得的 Buff 卡。</summary>
        private void RefreshBuffBar()
        {
            if (_game == null || _buffSlots == null) return;

            IReadOnlyList<GameDirector.AcquiredBuff> buffs = _game.AcquiredBuffs;
            for (int i = 0; i < _buffSlots.Length; i++)
            {
                BuffSlotView slot = _buffSlots[i];
                if (i >= buffs.Count)
                {
                    slot.Root.SetActive(false);
                    continue;
                }

                GameDirector.AcquiredBuff buff = buffs[i];
                UpgradeDefinition card = buff.Card;
                slot.Root.SetActive(true);

                bool exclusive = card.Scope == UpgradeScope.Exclusive;
                bool dormant = exclusive && !buff.IsActive;

                // 通用生效：亮色底；专有生效：方形底 + 类别色描边；专有休眠：灰阶、40% 透明度、文字带"休眠"。
                // 圆形底需要内置精灵，Tuanjie 1.11.3 下查不到 "Knob"（查找本身会打一条 Error），按 D9 退回方形底。
                slot.Border.enabled = exclusive && !dormant;
                if (slot.Border.enabled) slot.Border.effectColor = WeaponTypeInfo.Color(card.WeaponType);

                Color background = dormant
                    ? new Color(0.35f, 0.35f, 0.38f, 0.4f)
                    : new Color(0.22f, 0.26f, 0.32f, 0.95f);
                slot.Background.color = background;

                string stacks = card.MaxStacks > 0 ? $"{buff.Stacks}/{card.MaxStacks}" : $"×{buff.Stacks}";
                slot.Label.text = dormant ? $"{card.Title} 休眠" : $"{card.Title} {stacks}";
                slot.Label.color = dormant ? new Color(0.75f, 0.75f, 0.78f, 0.4f) : TextColor;
            }
        }

        /// <summary>条件型状态：背水一战生效时脉冲、击杀狂热显示剩余秒数。字符串变化时才写 text。</summary>
        private void RefreshConditionalStates()
        {
            if (_game == null || _buffSlots == null) return;

            ConditionalBuffs conditional = _game.ConditionalBuffs;
            if (conditional == null) return;

            IReadOnlyList<GameDirector.AcquiredBuff> buffs = _game.AcquiredBuffs;
            for (int i = 0; i < _buffSlots.Length && i < buffs.Count; i++)
            {
                UpgradeDefinition card = buffs[i].Card;
                BuffSlotView slot = _buffSlots[i];

                if (card.Effect == UpgradeEffect.LowHealthDamage)
                {
                    float alpha = conditional.IsLowHealthActive
                        ? 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 8f)
                        : 0.95f;
                    Color color = slot.Background.color;
                    slot.Background.color = new Color(color.r, color.g, color.b, alpha);
                }
                else if (card.Effect == UpgradeEffect.KillFrenzy)
                {
                    string stacks = card.MaxStacks > 0 ? $"{buffs[i].Stacks}/{card.MaxStacks}" : $"×{buffs[i].Stacks}";
                    string text = conditional.IsKillFrenzyActive
                        ? $"{card.Title} {conditional.KillFrenzyTimeLeft:0.0}秒"
                        : $"{card.Title} {stacks}";
                    if (slot.Label.text != text) slot.Label.text = text;
                }
            }
        }

        private void BuildHealth(Transform root)
        {
            Image background = CreateImage(root, "HealthBarBackground", PanelColor);
            Place(background.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(48f, 48f), new Vector2(380f, 30f));

            _healthFill = CreateImage(background.transform, "HealthFill", HealthColor);
            Place(_healthFill.rectTransform, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);

            _healthText = CreateText(root, "生命", 30f, TextAlignmentOptions.Left);
            Place(_healthText.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(48f, 86f), new Vector2(380f, 40f));
        }

        /// <summary>左下角武器区旁（生命文字上方）的主动装备槽：装备名 + 星级 + 冷却填充条 + 秒数。</summary>
        private void BuildEquipmentSlot(Transform root)
        {
            Image background = CreateImage(root, "EquipmentSlot", PanelColor);
            background.raycastTarget = false;
            Place(background.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(48f, 132f), new Vector2(380f, 48f));

            _equipmentFill = CreateImage(background.transform, "EquipmentFill", new Color(0.25f, 0.68f, 0.95f, 0.85f));
            _equipmentFill.raycastTarget = false;
            Place(_equipmentFill.rectTransform, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);

            _equipmentText = CreateText(background.transform, "", 20f, TextAlignmentOptions.Left);
            Place(_equipmentText.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            _equipmentText.rectTransform.offsetMin = new Vector2(12f, 0f);
            _equipmentText.rectTransform.offsetMax = new Vector2(-12f, 0f);
            _equipmentText.enableAutoSizing = true;
            _equipmentText.fontSizeMin = 12f;
            _equipmentText.fontSizeMax = 22f;
        }

        /// <summary>刷新主动装备槽：有就绪充能显示「就绪」，冷却中显示剩余秒数并缩短填充条。</summary>
        private void RefreshEquipment()
        {
            if (_game == null || _equipmentFill == null) return;
            PlayerEquipment equipment = _game.Equipment;
            if (equipment == null || equipment.Equipment == null)
            {
                _equipmentText.text = string.Empty;
                _equipmentFill.rectTransform.anchorMax = new Vector2(0f, 1f);
                return;
            }

            float fraction = equipment.CooldownFillFraction;
            RectTransform fill = _equipmentFill.rectTransform;
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(fraction, 1f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;

            int ready = equipment.ReadyCharges;
            int max = equipment.MaxCharges;
            string state = ready > 0
                ? (max > 1 ? $"就绪 {ready}/{max}" : "就绪")
                : $"{equipment.NextCooldownRemaining:0.0}秒";
            string stars = equipment.Stars >= 2 ? $" {equipment.Stars}星" : string.Empty;
            string text = $"[F] {equipment.Equipment.Title}{stars} · {state}";
            if (_equipmentText.text != text) _equipmentText.text = text;
        }

        /// <summary>左下角生命条右侧的 2 格冲刺充能：亮 = 可用、暗 = 冷却中；冷却时右边显示剩余秒数。</summary>
        private void BuildDashCharges(Transform root)
        {
            _dashChargeImages = new Image[PlayerController.DefaultMaxDashCharges];
            for (int i = 0; i < _dashChargeImages.Length; i++)
            {
                Image slot = CreateImage(root, $"DashCharge{i + 1}", DashReadyColor);
                slot.raycastTarget = false;
                Place(slot.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero,
                    new Vector2(444f + i * 38f, 48f), new Vector2(30f, 30f));
                _dashChargeImages[i] = slot;
            }

            _dashCooldownText = CreateText(root, "", 20f, TextAlignmentOptions.Left);
            Place(_dashCooldownText.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero,
                new Vector2(444f + _dashChargeImages.Length * 38f + 6f, 50f), new Vector2(120f, 26f));
        }

        /// <summary>刷新冲刺充能格：可用亮色、冷却暗色；未满时显示下一层恢复秒数（用已有点阵字形"秒"）。</summary>
        private void RefreshDashCharges()
        {
            if (_game == null || _dashChargeImages == null) return;

            PlayerController controller = _game.PlayerController;
            if (controller == null) return;

            int max = controller.MaxDashCharges;
            int charges = controller.DashCharges;
            for (int i = 0; i < _dashChargeImages.Length; i++)
            {
                bool visible = i < max;
                _dashChargeImages[i].gameObject.SetActive(visible);
                if (!visible) continue;
                _dashChargeImages[i].color = i < charges ? DashReadyColor : DashCoolingColor;
            }

            bool cooling = charges < max;
            string text = cooling ? $"{controller.DashRechargeTimer:0.0}秒" : string.Empty;
            if (_dashCooldownText.text != text) _dashCooldownText.text = text;
        }

        private void BuildStatus(Transform root)
        {
            _waveText = CreateText(root, "准备", 34f, TextAlignmentOptions.Center);
            Place(_waveText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(500f, 56f));

            _enemiesText = CreateText(root, "剩余敌人 0", 28f, TextAlignmentOptions.Center);
            Place(_enemiesText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -88f), new Vector2(500f, 40f));

            _relicText = CreateText(root, "", 22f, TextAlignmentOptions.Right);
            Place(_relicText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-48f, -30f), new Vector2(460f, 36f));

            _coinText = CreateText(root, "晶币 0", 24f, TextAlignmentOptions.Right);
            _coinText.color = new Color(1f, 0.78f, 0.3f);
            Place(_coinText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-48f, -68f), new Vector2(360f, 34f));

            _modifierText = CreateText(root, "", 20f, TextAlignmentOptions.Right);
            _modifierText.color = new Color(0.86f, 0.7f, 1f);
            Place(_modifierText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-48f, -102f), new Vector2(560f, 30f));

            // 右下角弹药显示（C3）：弹匣余量 / 换弹状态。
            _ammoText = CreateText(root, "", 26f, TextAlignmentOptions.Right);
            Place(_ammoText.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-48f, 48f), new Vector2(360f, 40f));

            // 底部中央交互提示条（E 开箱 / 商店 / 裂隙门等）。
            _interactPromptText = CreateText(root, "", 28f, TextAlignmentOptions.Center);
            Place(_interactPromptText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(1000f, 44f));
            _interactPromptText.gameObject.SetActive(false);

            // 顶部短提示（金币不足 / 解锁 / 奖励提示），独立于波次大横幅。
            _toastText = CreateText(root, "", 30f, TextAlignmentOptions.Center);
            _toastText.color = new Color(1f, 0.86f, 0.45f);
            Place(_toastText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -142f), new Vector2(1200f, 44f));
            _toastText.gameObject.SetActive(false);
        }

        private void BuildCrosshair(Transform root)
        {
            var crosshairGo = new GameObject("Crosshair", typeof(RectTransform));
            crosshairGo.transform.SetParent(root, false);
            _crosshair = crosshairGo.GetComponent<RectTransform>();
            Place(_crosshair, Center, Center, Center, Vector2.zero, Vector2.zero);

            Image dot = CreateImage(crosshairGo.transform, "CrosshairDot", TextColor);
            dot.raycastTarget = false;
            Place(dot.rectTransform, Center, Center, Center, Vector2.zero, new Vector2(6f, 6f));
            AddCrosshairBar(crosshairGo.transform, new Vector2(0f, 16f), new Vector2(4f, 14f));
            AddCrosshairBar(crosshairGo.transform, new Vector2(0f, -16f), new Vector2(4f, 14f));
            AddCrosshairBar(crosshairGo.transform, new Vector2(16f, 0f), new Vector2(14f, 4f));
            AddCrosshairBar(crosshairGo.transform, new Vector2(-16f, 0f), new Vector2(14f, 4f));
        }

        private static void AddCrosshairBar(Transform parent, Vector2 offset, Vector2 size)
        {
            Image bar = CreateImage(parent, "CrosshairBar", TextColor);
            bar.raycastTarget = false;
            Place(bar.rectTransform, Center, Center, Center, offset, size);
        }

        private void BuildBanner(Transform root)
        {
            _bannerText = CreateText(root, "", 72f, TextAlignmentOptions.Center);
            Place(_bannerText.rectTransform, Center, Center, Center, new Vector2(0f, 220f), new Vector2(1000f, 100f));
            _bannerText.gameObject.SetActive(false);
        }

        private void BuildUpgradePanel(Transform root)
        {
            _upgradePanel = new GameObject("UpgradePanel", typeof(RectTransform));
            _upgradePanel.transform.SetParent(root, false);
            Place(_upgradePanel.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);

            Image dim = CreateImage(_upgradePanel.transform, "Dim", DimColor);
            Place(dim.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);

            _upgradeTitle = CreateText(_upgradePanel.transform, "选择一项增益", 56f, TextAlignmentOptions.Center);
            Place(_upgradeTitle.rectTransform, Center, Center, Center, new Vector2(0f, 312f), new Vector2(900f, 80f));

            _upgradeSubtitle = CreateText(_upgradePanel.transform, "", 26f, TextAlignmentOptions.Center);
            Place(_upgradeSubtitle.rectTransform, Center, Center, Center, new Vector2(0f, 250f), new Vector2(900f, 36f));

            _upgradeHint = CreateText(_upgradePanel.transform, "点击卡片，或按 1 / 2 / 3 · Q 重掷 · 4 / 5 / 6 锁定卡位", 24f, TextAlignmentOptions.Center);
            Place(_upgradeHint.rectTransform, Center, Center, Center, new Vector2(0f, -270f), new Vector2(1100f, 40f));

            _cardTitles = new TextMeshProUGUI[CardCount];
            _cardDescriptions = new TextMeshProUGUI[CardCount];
            _cardRarities = new TextMeshProUGUI[CardCount];
            _cardLockTexts = new TextMeshProUGUI[CardCount];
            _cardImages = new Image[CardCount];
            _cardRoots = new GameObject[CardCount];
            _cardPreviews = new RawImage[CardCount];
            _cardRigs = new WeaponPreviewRig[CardCount];
            for (int i = 0; i < CardCount; i++)
            {
                var cardGo = new GameObject($"Card{i + 1}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                cardGo.transform.SetParent(_upgradePanel.transform, false);
                Place(cardGo.GetComponent<RectTransform>(), Center, Center, Center, new Vector2((i - 1) * 440f, 0f), new Vector2(400f, 430f));
                _cardRoots[i] = cardGo;

                var image = cardGo.GetComponent<Image>();
                image.color = CardColor;
                _cardImages[i] = image;
                var button = cardGo.GetComponent<Button>();
                button.targetGraphic = image;
                int index = i;
                button.onClick.AddListener(() =>
                {
                    if (_game != null) _game.ChooseUpgrade(index);
                });

                TextMeshProUGUI lockText = CreateText(cardGo.transform, $"[{i + 4}] 锁定", 20f, TextAlignmentOptions.Left);
                lockText.color = new Color(1f, 0.84f, 0.35f);
                Place(lockText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -10f), new Vector2(160f, 28f));
                lockText.gameObject.SetActive(false);
                _cardLockTexts[i] = lockText;

                // 顶部预留 150 px 高的 3D 预览区（RawImage 贴预览相机的 RenderTexture）；无预览时透明清空。
                var previewGo = new GameObject("Preview", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
                previewGo.transform.SetParent(cardGo.transform, false);
                RawImage preview = previewGo.GetComponent<RawImage>();
                preview.color = new Color(1f, 1f, 1f, 0f);
                preview.raycastTarget = false;
                Place(preview.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -8f), new Vector2(360f, CardPreviewHeight));
                _cardPreviews[i] = preview;

                _cardRarities[i] = CreateText(cardGo.transform, "", 22f, TextAlignmentOptions.Center);
                Place(_cardRarities[i].rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -164f), new Vector2(360f, 30f));

                _cardTitles[i] = CreateText(cardGo.transform, "", 34f, TextAlignmentOptions.Center);
                Place(_cardTitles[i].rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -196f), new Vector2(360f, 44f));
                _cardTitles[i].enableAutoSizing = true;
                _cardTitles[i].fontSizeMin = 18f;
                _cardTitles[i].fontSizeMax = 34f;

                _cardDescriptions[i] = CreateText(cardGo.transform, "", 22f, TextAlignmentOptions.Center);
                Place(_cardDescriptions[i].rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -244f), new Vector2(340f, 170f));
                _cardDescriptions[i].enableAutoSizing = true;
                _cardDescriptions[i].fontSizeMin = 12f;
                _cardDescriptions[i].fontSizeMax = 22f;
            }

            var rerollGo = new GameObject("RerollButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            rerollGo.transform.SetParent(_upgradePanel.transform, false);
            Place(rerollGo.GetComponent<RectTransform>(), Center, Center, Center, new Vector2(0f, -350f), new Vector2(340f, 64f));

            var rerollImage = rerollGo.GetComponent<Image>();
            rerollImage.color = CardColor;
            _rerollButton = rerollGo.GetComponent<Button>();
            _rerollButton.targetGraphic = rerollImage;
            _rerollButton.onClick.AddListener(() =>
            {
                if (_game != null) _game.HandleRerollButton();
            });

            _rerollText = CreateText(rerollGo.transform, "", 28f, TextAlignmentOptions.Center);
            Place(_rerollText.rectTransform, Center, Center, Center, Vector2.zero, new Vector2(320f, 48f));
            _rerollText.enableAutoSizing = true;
            _rerollText.fontSizeMin = 16f;
            _rerollText.fontSizeMax = 28f;

            _upgradePanel.SetActive(false);
        }

        private void BuildGameOverPanel(Transform root)
        {
            _gameOverPanel = new GameObject("GameOverPanel", typeof(RectTransform));
            _gameOverPanel.transform.SetParent(root, false);
            Place(_gameOverPanel.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);

            Image dim = CreateImage(_gameOverPanel.transform, "Dim", DimColor);
            Place(dim.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);

            TextMeshProUGUI title = CreateText(_gameOverPanel.transform, "你倒下了", 88f, TextAlignmentOptions.Center);
            Place(title.rectTransform, Center, Center, Center, new Vector2(0f, 60f), new Vector2(1000f, 120f));

            _gameOverDetail = CreateText(_gameOverPanel.transform, "", 34f, TextAlignmentOptions.Center);
            Place(_gameOverDetail.rectTransform, Center, Center, Center, new Vector2(0f, -60f), new Vector2(1000f, 60f));

            _gameOverPanel.SetActive(false);
        }

        private static Vector2 Center => new Vector2(0.5f, 0.5f);

        private static Image CreateImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            return image;
        }

        private static TextMeshProUGUI CreateText(Transform parent, string text, float size, TextAlignmentOptions alignment)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = alignment;
            tmp.color = TextColor;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPosition, Vector2 sizeDelta)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = sizeDelta;
            rect.localScale = Vector3.one;
        }
    }
}
