using System.Collections.Generic;
using RogueTPS.Progression;
using RogueTPS.Upgrades;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RogueTPS.UI
{
    /// <summary>
    /// 战术图鉴（只读）：武器库、构筑与进化、敌人与词缀三个页签。
    /// 纯代码 UGUI，独立 Canvas（sortingOrder 32）；J / Esc 键由 GameDirector 统一读取后调用 Close。
    /// </summary>
    public sealed class CompendiumPanel : MonoBehaviour
    {
        private const float PanelWidth = 1500f;
        private const float PanelHeight = 900f;
        private const int BuffCardPageSize = 12;
        private const int KnowledgePageSize = 8;
        private const int PreviewSize = 256;
        private const int TabWeapons = 0;
        private const int TabBuild = 1;
        private const int TabEnemies = 2;

        private static readonly Color DimColor = new Color(0.04f, 0.05f, 0.07f, 0.9f);
        private static readonly Color PanelColor = new Color(0.09f, 0.10f, 0.13f, 0.96f);
        private static readonly Color CardColor = new Color(0.14f, 0.15f, 0.19f, 0.96f);
        private static readonly Color ButtonColor = new Color(0.16f, 0.18f, 0.22f, 0.96f);
        private static readonly Color DetailColor = new Color(0.11f, 0.12f, 0.15f, 0.92f);
        private static readonly Color TextColor = new Color(0.96f, 0.97f, 0.98f);
        private static readonly Color MutedColor = new Color(0.62f, 0.66f, 0.72f);
        private static readonly Color BodyColor = new Color(0.86f, 0.89f, 0.93f);
        private static readonly Color GoldColor = new Color(1f, 0.84f, 0.35f);
        private static readonly Color LockedColor = new Color(0.55f, 0.58f, 0.64f);
        private static readonly Color GreenColor = new Color(0.42f, 0.85f, 0.52f);
        private static readonly Color WarnColor = new Color(0.95f, 0.52f, 0.38f);
        private static readonly Color PurpleColor = new Color(0.72f, 0.48f, 1f);
        private static readonly Color OrangeColor = new Color(1f, 0.62f, 0.25f);

        /// <summary>武器列表的一格。</summary>
        private sealed class WeaponButtonView
        {
            public readonly Image Background;
            public readonly TextMeshProUGUI Title;
            public readonly TextMeshProUGUI Sub;

            public WeaponButtonView(Image background, TextMeshProUGUI title, TextMeshProUGUI sub)
            {
                Background = background;
                Title = title;
                Sub = sub;
            }
        }

        /// <summary>Buff / 进化 / 月相卡的一格。</summary>
        private sealed class BuffCardView
        {
            public readonly GameObject Root;
            public readonly Image Background;
            public readonly TextMeshProUGUI Title;
            public readonly TextMeshProUGUI Tag;
            public readonly TextMeshProUGUI Description;

            public BuffCardView(GameObject root, Image background, TextMeshProUGUI title, TextMeshProUGUI tag, TextMeshProUGUI description)
            {
                Root = root;
                Background = background;
                Title = title;
                Tag = tag;
                Description = description;
            }
        }

        /// <summary>敌人与词缀知识卡。</summary>
        private sealed class KnowledgeCardView
        {
            public readonly GameObject Root;
            public readonly Image Accent;
            public readonly TextMeshProUGUI Title;
            public readonly TextMeshProUGUI Body;

            public KnowledgeCardView(GameObject root, Image accent, TextMeshProUGUI title, TextMeshProUGUI body)
            {
                Root = root;
                Accent = accent;
                Title = title;
                Body = body;
            }
        }

        /// <summary>静态知识条目：标题、行为说明与对策、强调色。</summary>
        private sealed class KnowledgeEntry
        {
            public readonly string Title;
            public readonly string Body;
            public readonly Color Accent;

            public KnowledgeEntry(string title, string body, Color accent)
            {
                Title = title;
                Body = body;
                Accent = accent;
            }
        }

        private static readonly KnowledgeEntry[] KnowledgeEntries =
        {
            new KnowledgeEntry("普通敌人 · 蜂群",
                "数量多、速度快、血少，成群贴近围攻。对策：用范围武器、霰弹或爆炸伤害快速清理。",
                new Color(0.93f, 0.45f, 0.35f)),
            new KnowledgeEntry("普通敌人 · 重装",
                "血厚、移速慢、近战伤害高。对策：保持距离风筝，优先击杀，或用爆炸与穿透处理。",
                new Color(0.93f, 0.45f, 0.35f)),
            new KnowledgeEntry("普通敌人 · 远程",
                "保持距离发射弹丸。对策：利用掩体，冲刺贴近或优先点杀。",
                new Color(0.93f, 0.45f, 0.35f)),
            new KnowledgeEntry("普通敌人 · 自爆",
                "贴近后白闪引信爆炸。对策：看到白闪立刻冲刺或拉开距离，也可引爆爆炸桶或引去敌群。",
                new Color(0.93f, 0.45f, 0.35f)),
            new KnowledgeEntry("Boss · 每 5 波出现",
                "每 5 波出现一只，带多技能轮盘与地面预警。对策：读地面红圈与红条，用冲刺无敌帧穿弹，在硬直窗口集火输出。",
                new Color(1f, 0.84f, 0.35f)),
            new KnowledgeEntry("战术敌人 · 盾卫兵",
                "正面大盾减伤 80%。对策：绕后攻击，用爆炸溅射越过盾牌，或连续正面攻击打碎 300 点盾值。",
                new Color(0.25f, 0.82f, 0.92f)),
            new KnowledgeEntry("战术敌人 · 激光狙击兵",
                "红色瞄准线持续 1.4 秒，最后 0.4 秒锁定并变粗。对策：在锁定前横移或冲刺躲开。",
                new Color(0.25f, 0.82f, 0.92f)),
            new KnowledgeEntry("战术敌人 · 冲锋破城兵",
                "地面红条 0.8 秒前摇后直线冲锋。对策：侧移躲开，引它撞墙会使其眩晕并受到额外伤害。",
                new Color(0.25f, 0.82f, 0.92f)),
            new KnowledgeEntry("精英词缀 · 迅捷",
                "移速与攻击频率提升，并额外增加生命。对策：优先控制与集火，保持移动拉开距离。",
                new Color(0.72f, 0.48f, 1f)),
            new KnowledgeEntry("精英词缀 · 装甲",
                "每次受击固定减伤，但至少保留一半伤害。对策：用高伤单发或爆炸伤害突破减伤。",
                new Color(0.72f, 0.48f, 1f)),
            new KnowledgeEntry("精英词缀 · 分裂",
                "死亡时分裂出两只较弱的无词缀子体。对策：及时清理子体，用范围伤害一并处理。",
                new Color(0.72f, 0.48f, 1f)),
            new KnowledgeEntry("精英词缀 · 易爆",
                "死亡后延迟爆炸，伤害玩家与周围敌人。对策：击杀后远离尸爆范围，也可引它炸敌群。",
                new Color(0.72f, 0.48f, 1f)),
            new KnowledgeEntry("精英词缀 · 屏障",
                "拥有可自动回复的护盾，护盾存在时免疫击退。对策：集火打破护盾，注意 5 秒后会回盾。",
                new Color(0.72f, 0.48f, 1f)),
            new KnowledgeEntry("精英词缀 · 战旗",
                "为 10 米内非精英敌人提供移速与攻击频率光环。对策：优先击杀战旗精英。",
                new Color(0.72f, 0.48f, 1f)),
            new KnowledgeEntry("地图 Boss · 寒霜指挥官（冰封科研站）",
                "冰弹幕、环形弹与震地跃击，狂暴阶段追加冰锥雨。对策：读预警，冲刺穿过弹幕，狂暴后保持移动。",
                new Color(1f, 0.84f, 0.35f)),
            new KnowledgeEntry("地图 Boss · 赤砂巨像（赤砂废墟）",
                "裂地冲撞、落石雨与震地跃击，半血召唤援军。对策：侧移躲冲撞，避开落石红圈，优先清理援军。",
                new Color(1f, 0.84f, 0.35f)),
            new KnowledgeEntry("地图 Boss · 幽影古王（幽影林苑）",
                "暗影冲撞、弹幕与地刺雨。对策：读地面预警，冲刺无敌帧穿弹，绕背输出。",
                new Color(1f, 0.84f, 0.35f)),
        };

        private RectTransform _root;
        private bool _built;
        private int _tabIndex;
        private bool _recipeMode;
        private int _selectedWeaponIndex;
        private int _cardPage;
        private int _knowledgePage;

        // 页签与页面
        private Image[] _tabImages;
        private TextMeshProUGUI[] _tabLabels;
        private RectTransform _weaponPage;
        private RectTransform _buildPage;
        private RectTransform _enemyPage;

        // 武器库
        private WeaponButtonView[] _weaponButtons;
        private TextMeshProUGUI _weaponNameText;
        private TextMeshProUGUI _weaponMetaText;
        private TextMeshProUGUI _weaponStatusText;
        private TextMeshProUGUI _weaponUnlockText;
        private TextMeshProUGUI _weaponStatsText;
        private TextMeshProUGUI _weaponRoleText;
        private RawImage _previewImage;
        private TextMeshProUGUI _previewPlaceholder;
        private WeaponPreviewRig _previewRig;

        // 构筑与进化
        private readonly List<UpgradeDefinition> _buffCards = new List<UpgradeDefinition>();
        private bool _buffCardsBuilt;
        private Image _cardSubTabImage;
        private TextMeshProUGUI _cardSubTabLabel;
        private Image _recipeSubTabImage;
        private TextMeshProUGUI _recipeSubTabLabel;
        private RectTransform _cardListPage;
        private RectTransform _recipePage;
        private BuffCardView[] _buffCardViews;
        private Button[] _banButtons;
        private TextMeshProUGUI[] _banLabels;
        private Button _cardPrevButton;
        private Button _cardNextButton;
        private TextMeshProUGUI _cardPageText;

        // 敌人与词缀
        private KnowledgeCardView[] _knowledgeCards;
        private Button _knowledgePrevButton;
        private Button _knowledgeNextButton;
        private TextMeshProUGUI _knowledgePageText;

        /// <summary>面板当前是否打开。</summary>
        public bool IsOpen => _root != null && _root.gameObject.activeSelf;

        /// <summary>
        /// 搭建面板并默认隐藏。canvasRoot 为 null 时自建 Canvas 与 EventSystem。
        /// </summary>
        public void Initialize(Transform canvasRoot)
        {
            if (_built) return;
            _built = true;
            EnsureEventSystem();
            Transform root = canvasRoot != null ? canvasRoot : CreateOwnCanvas();
            BuildUi(root);
            SetRootActive(false);
        }

        /// <summary>打开图鉴并刷新当前页签内容。</summary>
        public void Open()
        {
            if (!_built || _root == null) return;
            SetRootActive(true);
            RefreshCurrentPage();
        }

        /// <summary>关闭图鉴并释放武器预览资源。</summary>
        public void Close()
        {
            if (!_built) return;
            DisposePreview();
            SetRootActive(false);
        }

        /// <summary>开关图鉴。</summary>
        public void Toggle()
        {
            if (!_built) return;
            if (IsOpen) Close();
            else Open();
        }

        private void OnDestroy()
        {
            DisposePreview();
        }

        private void SetRootActive(bool active)
        {
            if (_root != null) _root.gameObject.SetActive(active);
        }

        // —— 页签切换 ——

        private void SetTab(int tab)
        {
            if (tab < TabWeapons || tab > TabEnemies) return;
            _tabIndex = tab;
            RefreshCurrentPage();
        }

        private void SetRecipeMode(bool recipe)
        {
            _recipeMode = recipe;
            RefreshSubTabVisuals();
            RefreshBuildPage();
        }

        private void RefreshCurrentPage()
        {
            if (_weaponPage == null) return;

            _weaponPage.gameObject.SetActive(_tabIndex == TabWeapons);
            _buildPage.gameObject.SetActive(_tabIndex == TabBuild);
            _enemyPage.gameObject.SetActive(_tabIndex == TabEnemies);
            RefreshTabVisuals();

            if (_tabIndex == TabWeapons)
            {
                RefreshWeaponButtons();
                RefreshWeaponDetail();
                return;
            }

            DisposePreview();
            if (_tabIndex == TabBuild)
            {
                RefreshSubTabVisuals();
                RefreshBuildPage();
            }
            else if (_tabIndex == TabEnemies)
            {
                RefreshKnowledgePage();
            }
        }

        private void RefreshTabVisuals()
        {
            for (int i = 0; i < _tabImages.Length; i++)
            {
                bool active = i == _tabIndex;
                _tabImages[i].color = active ? Color.Lerp(ButtonColor, GoldColor, 0.32f) : ButtonColor;
                _tabLabels[i].color = active ? GoldColor : TextColor;
            }
        }

        private void RefreshSubTabVisuals()
        {
            _cardSubTabImage.color = !_recipeMode ? Color.Lerp(ButtonColor, GoldColor, 0.32f) : ButtonColor;
            _cardSubTabLabel.color = !_recipeMode ? GoldColor : MutedColor;
            _recipeSubTabImage.color = _recipeMode ? Color.Lerp(ButtonColor, GoldColor, 0.32f) : ButtonColor;
            _recipeSubTabLabel.color = _recipeMode ? GoldColor : MutedColor;
        }

        // —— 页签 1：武器库 ——

        private void SelectWeapon(int index)
        {
            if (index < 0 || index >= WeaponCatalog.All.Count) return;
            _selectedWeaponIndex = index;
            RefreshWeaponButtons();
            RefreshWeaponDetail();
        }

        private void RefreshWeaponButtons()
        {
            if (_weaponButtons == null) return;
            for (int i = 0; i < _weaponButtons.Length; i++)
            {
                WeaponDefinition def = WeaponCatalog.All[i];
                WeaponButtonView view = _weaponButtons[i];
                bool selected = i == _selectedWeaponIndex;
                bool unlocked = UnlockManager.IsWeaponUnlocked(def.Name);
                string category = WeaponTypeInfo.DisplayName(def.WeaponType);

                view.Sub.text = unlocked ? category : category + " · 未解锁";
                view.Title.color = selected ? GoldColor : (unlocked ? TextColor : LockedColor);
                view.Sub.color = unlocked ? (selected ? GoldColor : MutedColor) : LockedColor;
                view.Background.color = selected
                    ? Color.Lerp(ButtonColor, GoldColor, 0.25f)
                    : (unlocked ? ButtonColor : new Color(0.11f, 0.12f, 0.14f, 0.85f));
            }
        }

        private void RefreshWeaponDetail()
        {
            if (WeaponCatalog.All.Count == 0) return;
            if (_selectedWeaponIndex < 0 || _selectedWeaponIndex >= WeaponCatalog.All.Count) _selectedWeaponIndex = 0;

            WeaponDefinition def = WeaponCatalog.Find(WeaponCatalog.All[_selectedWeaponIndex].Name);
            if (def == null) def = WeaponCatalog.All[_selectedWeaponIndex];
            if (def == null) return;

            _weaponNameText.text = def.Title;
            _weaponMetaText.text = $"{WeaponTypeInfo.DisplayName(def.WeaponType)} · {RarityLabel(def.Rarity)}";

            bool unlocked = UnlockManager.IsWeaponUnlocked(def.Name);
            _weaponStatusText.text = unlocked ? "已解锁" : "未解锁";
            _weaponStatusText.color = unlocked ? GreenColor : WarnColor;
            _weaponUnlockText.text = unlocked
                ? "可在局内正常获得并使用。"
                : "解锁条件：" + FindWeaponUnlockDescription(def.Name);

            string splash = def.HasSplash ? $"{def.SplashRadius:0.##} 米 / {def.SplashRatio * 100f:0.##}%" : "无";
            _weaponStatsText.text =
                $"伤害 {def.Damage:0.##} · 射速 {def.FireRate:0.##}/秒 · 射程 {def.Range:0.##} 米 · 散布 {def.SpreadDegrees:0.##}°\n" +
                $"弹丸 {def.PelletCount} · 溅射 {splash} · 穿透 {def.PierceCount}\n" +
                $"近战弧 {def.MeleeArcDegrees:0.##}° · 最大命中 {def.MaxHitTargets}";

            _weaponRoleText.text = $"定位：{WeaponRole(def.WeaponType)}\n{def.Description}";
            RefreshPreview(def.Name);
        }

        private static string FindWeaponUnlockDescription(string weaponName)
        {
            IReadOnlyList<UnlockDefinition> all = UnlockManager.All;
            if (all != null)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    UnlockDefinition unlock = all[i];
                    if (unlock == null || unlock.ContentKey != weaponName) continue;
                    return string.IsNullOrEmpty(unlock.Description) ? "完成对应挑战后解锁。" : unlock.Description;
                }
            }
            return "完成对应挑战后解锁。";
        }

        private static string WeaponRole(WeaponType type)
        {
            switch (type)
            {
                case WeaponType.Rifle: return "中距离持续火力，适合稳定输出与压制。";
                case WeaponType.Pistol: return "灵活精准的单发武器，擅长点射与暴击配合。";
                case WeaponType.Shotgun: return "近距离爆发与清群，贴身战斗优势明显。";
                case WeaponType.Melee: return "高伤害近战挥击，适合贴脸与冲刺配合。";
                case WeaponType.Sniper: return "远距离高单发伤害，擅长穿透与优先击杀。";
                case WeaponType.Explosive: return "范围爆炸输出，适合清理成群敌人。";
                default: return "多用途武器。";
            }
        }

        private void RefreshPreview(string weaponName)
        {
            if (_previewImage == null) return;
            if (_previewRig == null)
            {
                _previewRig = WeaponPreviewRig.AttachToImage(_previewImage, weaponName, PreviewSize);
            }
            else
            {
                _previewRig.Show(weaponName);
            }

            bool hasModel = _previewRig != null && _previewRig.HasModel && _previewRig.Texture != null;
            if (hasModel)
            {
                _previewImage.texture = _previewRig.Texture;
                _previewImage.color = Color.white;
                _previewImage.enabled = true;
            }
            else
            {
                _previewImage.texture = null;
                _previewImage.color = new Color(1f, 1f, 1f, 0f);
            }
            if (_previewPlaceholder != null) _previewPlaceholder.gameObject.SetActive(!hasModel);
        }

        private void DisposePreview()
        {
            WeaponPreviewRig rig = _previewRig;
            _previewRig = null;
            if (rig != null) rig.Dispose();
            if (_previewImage != null)
            {
                _previewImage.texture = null;
                _previewImage.color = new Color(1f, 1f, 1f, 0f);
            }
            if (_previewPlaceholder != null) _previewPlaceholder.gameObject.SetActive(true);
        }

        // —— 页签 2：构筑与进化 ——

        private void EnsureBuffCards()
        {
            if (_buffCardsBuilt) return;
            _buffCardsBuilt = true;
            _buffCards.Clear();

            IReadOnlyList<UpgradeDefinition> all = UpgradeCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                UpgradeDefinition card = all[i];
                if (card == null) continue;
                if (card.IsWeapon || card.IsWeaponUpgrade || card.IsEquipment || card.IsCoreRelic
                    || card.IsOverclock || card.IsAwakening) continue;
                _buffCards.Add(card);
            }
        }

        private void RefreshBuildPage()
        {
            if (_cardListPage == null || _recipePage == null) return;
            _cardListPage.gameObject.SetActive(!_recipeMode);
            _recipePage.gameObject.SetActive(_recipeMode);
            if (!_recipeMode) RefreshBuffCardPage();
        }

        private void RefreshBuffCardPage()
        {
            EnsureBuffCards();
            int count = _buffCards.Count;
            int pageCount = Mathf.Max(1, (count + BuffCardPageSize - 1) / BuffCardPageSize);
            _cardPage = Mathf.Clamp(_cardPage, 0, pageCount - 1);
            _cardPageText.text = $"第 {_cardPage + 1} / {pageCount} 页";
            _cardPrevButton.interactable = _cardPage > 0;
            _cardNextButton.interactable = _cardPage < pageCount - 1;

            int start = _cardPage * BuffCardPageSize;
            for (int i = 0; i < _buffCardViews.Length; i++)
            {
                BuffCardView view = _buffCardViews[i];
                int index = start + i;
                if (index >= count)
                {
                    view.Root.SetActive(false);
                    continue;
                }

                UpgradeDefinition card = _buffCards[index];
                view.Root.SetActive(true);
                bool lockedCursed = card.IsCursed && !UnlockManager.IsCursedCardUnlocked(card.Title);
                if (lockedCursed)
                {
                    view.Background.color = Color.Lerp(CardColor, PurpleColor, 0.08f);
                    view.Title.text = "？？？";
                    view.Title.color = MutedColor;
                    view.Tag.text = "月相 · 未解锁";
                    view.Tag.color = MutedColor;
                    view.Description.text = "未解锁";
                    view.Description.color = MutedColor;
                    if (_banButtons != null && _banButtons[i] != null) _banButtons[i].gameObject.SetActive(false);
                    continue;
                }

                Color accent = CardAccentColor(card);
                view.Background.color = Color.Lerp(CardColor, accent, 0.12f);
                view.Title.text = card.Title;
                view.Title.color = card.IsEvolution ? GoldColor : TextColor;
                view.Tag.text = CardTagText(card);
                view.Tag.color = accent;
                view.Description.text = card.Description;
                view.Description.color = BodyColor;

                // F1 封存：仅普通/专有 Buff 卡可封存（月相与进化卡不走普通池，不需要封存）。
                bool canBan = !card.IsCursed && !card.IsEvolution;
                if (_banButtons != null && _banButtons[i] != null)
                {
                    _banButtons[i].gameObject.SetActive(canBan);
                    if (canBan)
                    {
                        bool banned = UnlockManager.IsBanned(card.Title);
                        _banLabels[i].text = banned ? "解封" : "封存";
                        _banLabels[i].color = banned ? GoldColor : MutedColor;
                        _banButtons[i].interactable = banned || UnlockManager.BannedCount < UnlockManager.MaxBannedCount;
                    }
                }
            }
        }

        private void ToggleBanForView(int viewIndex)
        {
            int index = _cardPage * BuffCardPageSize + viewIndex;
            if (index < 0 || index >= _buffCards.Count) return;
            UpgradeDefinition card = _buffCards[index];
            if (card == null || card.IsCursed || card.IsEvolution) return;
            UnlockManager.ToggleBanned(card.Title);
            RefreshBuffCardPage();
        }

        private void ChangeCardPage(int delta)
        {
            _cardPage += delta;
            RefreshBuffCardPage();
        }

        private static string CardTagText(UpgradeDefinition card)
        {
            string rarity = RarityLabel(card.Rarity);
            if (card.IsEvolution) return $"流派进化 · {rarity}";
            if (card.IsCursed) return $"月相 · {rarity}";
            if (card.Scope == UpgradeScope.Exclusive) return $"{WeaponTypeInfo.DisplayName(card.WeaponType)}专有 · {rarity}";
            return $"通用 · {rarity}";
        }

        private static Color CardAccentColor(UpgradeDefinition card)
        {
            if (card.IsEvolution) return GoldColor;
            if (card.IsCursed) return PurpleColor;
            if (card.Scope == UpgradeScope.Exclusive) return WeaponTypeInfo.Color(card.WeaponType);
            return OrangeColor;
        }

        private static string RarityLabel(UpgradeRarity rarity)
        {
            switch (rarity)
            {
                case UpgradeRarity.Epic: return "史诗";
                case UpgradeRarity.Rare: return "稀有";
                default: return "普通";
            }
        }

        // —— 页签 3：敌人与词缀 ——

        private void RefreshKnowledgePage()
        {
            int total = KnowledgeEntries.Length;
            int pageCount = Mathf.Max(1, (total + KnowledgePageSize - 1) / KnowledgePageSize);
            _knowledgePage = Mathf.Clamp(_knowledgePage, 0, pageCount - 1);
            _knowledgePageText.text = $"第 {_knowledgePage + 1} / {pageCount} 页";
            _knowledgePrevButton.interactable = _knowledgePage > 0;
            _knowledgeNextButton.interactable = _knowledgePage < pageCount - 1;

            int start = _knowledgePage * KnowledgePageSize;
            for (int i = 0; i < _knowledgeCards.Length; i++)
            {
                KnowledgeCardView view = _knowledgeCards[i];
                int index = start + i;
                if (index >= total)
                {
                    view.Root.SetActive(false);
                    continue;
                }

                KnowledgeEntry entry = KnowledgeEntries[index];
                view.Root.SetActive(true);
                view.Accent.color = entry.Accent;
                view.Title.text = entry.Title;
                view.Title.color = entry.Accent;
                view.Body.text = entry.Body;
            }
        }

        private void ChangeKnowledgePage(int delta)
        {
            _knowledgePage += delta;
            RefreshKnowledgePage();
        }

        // —— 界面搭建 ——

        private void BuildUi(Transform canvasRoot)
        {
            Image backdrop = CreateImage(canvasRoot, "CompendiumBackdrop", DimColor);
            _root = backdrop.rectTransform;
            PlaceStretch(_root);
            backdrop.raycastTarget = true;

            Image panel = CreateImage(_root, "CompendiumPanel", PanelColor);
            panel.raycastTarget = true;
            PlaceCenter(panel.rectTransform, Vector2.zero, new Vector2(PanelWidth, PanelHeight));

            TextMeshProUGUI title = CreateText(panel.transform, "战术图鉴", 44f, TextAlignmentOptions.Left);
            PlaceTopLeft(title.rectTransform, 36f, 20f, 500f, 56f);

            Button closeButton = CreateButton(panel.transform, "关闭（J）", 24f, new Vector2(200f, 50f));
            PlaceTopRight(closeButton.GetComponent<RectTransform>(), 36f, 22f, 200f, 50f);
            closeButton.onClick.AddListener(Close);

            _tabImages = new Image[3];
            _tabLabels = new TextMeshProUGUI[3];
            string[] tabTitles = { "武器库", "构筑与进化", "敌人与词缀" };
            for (int i = 0; i < tabTitles.Length; i++)
            {
                int captured = i;
                Button button = CreateButton(panel.transform, tabTitles[i], 24f, new Vector2(180f, 48f));
                PlaceTopLeft(button.GetComponent<RectTransform>(), 36f + i * 194f, 104f, 180f, 48f);
                button.onClick.AddListener(() => SetTab(captured));
                _tabImages[i] = button.GetComponent<Image>();
                _tabLabels[i] = button.GetComponentInChildren<TextMeshProUGUI>();
            }

            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(panel.transform, false);
            RectTransform content = contentGo.GetComponent<RectTransform>();
            content.anchorMin = Vector2.zero;
            content.anchorMax = Vector2.one;
            content.pivot = Center;
            content.offsetMin = new Vector2(36f, 24f);
            content.offsetMax = new Vector2(-36f, -168f);
            content.localScale = Vector3.one;

            BuildWeaponPage(content);
            BuildBuildPage(content);
            BuildEnemyPage(content);

            _tabIndex = TabWeapons;
            RefreshTabVisuals();
            _weaponPage.gameObject.SetActive(true);
            _buildPage.gameObject.SetActive(false);
            _enemyPage.gameObject.SetActive(false);
        }

        private void BuildWeaponPage(Transform content)
        {
            _weaponPage = CreatePage(content, "WeaponPage");
            _weaponButtons = new WeaponButtonView[WeaponCatalog.All.Count];
            for (int i = 0; i < WeaponCatalog.All.Count; i++)
            {
                WeaponDefinition def = WeaponCatalog.All[i];
                int captured = i;
                Button button = CreateButton(_weaponPage, string.Empty, 22f, new Vector2(286f, 78f));
                int col = i % 2;
                int row = i / 2;
                PlaceTopLeft(button.GetComponent<RectTransform>(), col * 300f, row * 88f, 286f, 78f);

                Image background = button.GetComponent<Image>();
                TextMeshProUGUI titleText = CreateText(button.transform, def.Title, 22f, TextAlignmentOptions.Left);
                titleText.enableAutoSizing = true;
                titleText.fontSizeMin = 14f;
                titleText.fontSizeMax = 22f;
                PlaceTopLeft(titleText.rectTransform, 14f, 6f, 258f, 32f);

                TextMeshProUGUI subText = CreateText(button.transform, string.Empty, 16f, TextAlignmentOptions.Left);
                subText.color = MutedColor;
                PlaceTopLeft(subText.rectTransform, 14f, 40f, 258f, 26f);

                button.onClick.AddListener(() => SelectWeapon(captured));
                _weaponButtons[i] = new WeaponButtonView(background, titleText, subText);
            }

            Image detail = CreateImage(_weaponPage, "WeaponDetail", DetailColor);
            detail.raycastTarget = false;
            PlaceTopLeft(detail.rectTransform, 610f, 0f, 818f, 708f);

            Image previewBack = CreateImage(detail.transform, "PreviewBack", new Color(0.06f, 0.07f, 0.09f, 0.92f));
            previewBack.raycastTarget = false;
            PlaceTopLeft(previewBack.rectTransform, 16f, 16f, 300f, 300f);

            _previewImage = CreateRawImage(detail.transform, "Preview");
            PlaceTopLeft(_previewImage.rectTransform, 16f, 16f, 300f, 300f);

            _previewPlaceholder = CreateText(detail.transform, "暂无 3D 预览", 20f, TextAlignmentOptions.Center);
            _previewPlaceholder.color = MutedColor;
            PlaceTopLeft(_previewPlaceholder.rectTransform, 16f, 16f, 300f, 300f);

            _weaponNameText = CreateText(detail.transform, string.Empty, 34f, TextAlignmentOptions.Left);
            _weaponNameText.enableAutoSizing = true;
            _weaponNameText.fontSizeMin = 22f;
            _weaponNameText.fontSizeMax = 34f;
            PlaceTopLeft(_weaponNameText.rectTransform, 336f, 12f, 466f, 48f);

            _weaponMetaText = CreateText(detail.transform, string.Empty, 22f, TextAlignmentOptions.Left);
            _weaponMetaText.color = MutedColor;
            PlaceTopLeft(_weaponMetaText.rectTransform, 336f, 64f, 466f, 32f);

            _weaponStatusText = CreateText(detail.transform, string.Empty, 22f, TextAlignmentOptions.Left);
            PlaceTopLeft(_weaponStatusText.rectTransform, 336f, 102f, 466f, 32f);

            _weaponUnlockText = CreateText(detail.transform, string.Empty, 19f, TextAlignmentOptions.TopLeft);
            _weaponUnlockText.color = MutedColor;
            _weaponUnlockText.enableAutoSizing = true;
            _weaponUnlockText.fontSizeMin = 13f;
            _weaponUnlockText.fontSizeMax = 19f;
            PlaceTopLeft(_weaponUnlockText.rectTransform, 336f, 138f, 466f, 172f);

            _weaponStatsText = CreateText(detail.transform, string.Empty, 21f, TextAlignmentOptions.TopLeft);
            _weaponStatsText.enableAutoSizing = true;
            _weaponStatsText.fontSizeMin = 14f;
            _weaponStatsText.fontSizeMax = 21f;
            PlaceTopLeft(_weaponStatsText.rectTransform, 16f, 332f, 786f, 110f);

            _weaponRoleText = CreateText(detail.transform, string.Empty, 19f, TextAlignmentOptions.TopLeft);
            _weaponRoleText.color = BodyColor;
            _weaponRoleText.enableAutoSizing = true;
            _weaponRoleText.fontSizeMin = 13f;
            _weaponRoleText.fontSizeMax = 19f;
            PlaceTopLeft(_weaponRoleText.rectTransform, 16f, 456f, 786f, 236f);
        }

        private void BuildBuildPage(Transform content)
        {
            _buildPage = CreatePage(content, "BuildPage");

            Button cardTab = CreateButton(_buildPage, "卡牌列表", 22f, new Vector2(170f, 44f));
            PlaceTopLeft(cardTab.GetComponent<RectTransform>(), 0f, 0f, 170f, 44f);
            cardTab.onClick.AddListener(() => SetRecipeMode(false));
            _cardSubTabImage = cardTab.GetComponent<Image>();
            _cardSubTabLabel = cardTab.GetComponentInChildren<TextMeshProUGUI>();

            Button recipeTab = CreateButton(_buildPage, "进化配方", 22f, new Vector2(170f, 44f));
            PlaceTopLeft(recipeTab.GetComponent<RectTransform>(), 180f, 0f, 170f, 44f);
            recipeTab.onClick.AddListener(() => SetRecipeMode(true));
            _recipeSubTabImage = recipeTab.GetComponent<Image>();
            _recipeSubTabLabel = recipeTab.GetComponentInChildren<TextMeshProUGUI>();

            BuildCardListPage();
            BuildRecipePage();
        }

        private void BuildCardListPage()
        {
            _cardListPage = CreatePage(_buildPage, "CardListPage");
            _buffCardViews = new BuffCardView[BuffCardPageSize];
            _banButtons = new Button[BuffCardPageSize];
            _banLabels = new TextMeshProUGUI[BuffCardPageSize];
            for (int i = 0; i < BuffCardPageSize; i++)
            {
                int col = i % 3;
                int row = i / 3;
                Image background = CreateImage(_cardListPage, $"BuffCard{i + 1}", CardColor);
                background.raycastTarget = false;
                PlaceTopLeft(background.rectTransform, col * 482f, 60f + row * 148f, 464f, 136f);

                TextMeshProUGUI title = CreateText(background.transform, string.Empty, 22f, TextAlignmentOptions.Left);
                title.enableAutoSizing = true;
                title.fontSizeMin = 14f;
                title.fontSizeMax = 22f;
                PlaceTopLeft(title.rectTransform, 14f, 8f, 356f, 30f);

                Button banButton = CreateButton(background.transform, "封存", 14f, new Vector2(72f, 26f));
                PlaceTopLeft(banButton.GetComponent<RectTransform>(), 378f, 8f, 72f, 26f);
                int banIndex = i;
                banButton.onClick.AddListener(() => ToggleBanForView(banIndex));
                _banButtons[i] = banButton;
                _banLabels[i] = banButton.GetComponentInChildren<TextMeshProUGUI>();

                TextMeshProUGUI tag = CreateText(background.transform, string.Empty, 15f, TextAlignmentOptions.Left);
                PlaceTopLeft(tag.rectTransform, 14f, 40f, 436f, 22f);

                TextMeshProUGUI desc = CreateText(background.transform, string.Empty, 15f, TextAlignmentOptions.TopLeft);
                desc.color = BodyColor;
                desc.enableAutoSizing = true;
                desc.fontSizeMin = 10f;
                desc.fontSizeMax = 15f;
                PlaceTopLeft(desc.rectTransform, 14f, 66f, 436f, 64f);

                _buffCardViews[i] = new BuffCardView(background.gameObject, background, title, tag, desc);
            }

            _cardPrevButton = CreateButton(_cardListPage, "上一页", 22f, new Vector2(150f, 46f));
            PlaceTopLeft(_cardPrevButton.GetComponent<RectTransform>(), 474f, 656f, 150f, 46f);
            _cardPrevButton.onClick.AddListener(() => ChangeCardPage(-1));

            _cardPageText = CreateText(_cardListPage, "第 1 / 1 页", 22f, TextAlignmentOptions.Center);
            PlaceTopLeft(_cardPageText.rectTransform, 634f, 656f, 160f, 46f);

            _cardNextButton = CreateButton(_cardListPage, "下一页", 22f, new Vector2(150f, 46f));
            PlaceTopLeft(_cardNextButton.GetComponent<RectTransform>(), 804f, 656f, 150f, 46f);
            _cardNextButton.onClick.AddListener(() => ChangeCardPage(1));
        }

        private void BuildRecipePage()
        {
            _recipePage = CreatePage(_buildPage, "RecipePage");
            IReadOnlyList<EvolutionRecipe> recipes = EvolutionCatalog.Recipes;
            for (int i = 0; i < recipes.Count; i++)
            {
                EvolutionRecipe recipe = recipes[i];
                int col = i % 2;
                int row = i / 2;
                Image card = CreateImage(_recipePage, $"Recipe{i + 1}", Color.Lerp(CardColor, GoldColor, 0.08f));
                card.raycastTarget = false;
                PlaceTopLeft(card.rectTransform, col * 723f, 60f + row * 148f, 705f, 136f);

                TextMeshProUGUI title = CreateText(card.transform, string.Empty, 22f, TextAlignmentOptions.Left);
                title.color = GoldColor;
                title.enableAutoSizing = true;
                title.fontSizeMin = 14f;
                title.fontSizeMax = 22f;
                PlaceTopLeft(title.rectTransform, 16f, 8f, 673f, 32f);

                TextMeshProUGUI desc = CreateText(card.transform, string.Empty, 16f, TextAlignmentOptions.TopLeft);
                desc.color = BodyColor;
                desc.enableAutoSizing = true;
                desc.fontSizeMin = 10f;
                desc.fontSizeMax = 16f;
                PlaceTopLeft(desc.rectTransform, 16f, 42f, 673f, 86f);

                if (recipe == null || recipe.Card == null) continue;
                title.text = $"{recipe.Card.Title} = {recipe.MaterialTitleA} ×{recipe.StacksA} + {recipe.MaterialTitleB} ×{recipe.StacksB}";
                desc.text = recipe.Card.Description;
            }
        }

        private void BuildEnemyPage(Transform content)
        {
            _enemyPage = CreatePage(content, "EnemyPage");
            _knowledgeCards = new KnowledgeCardView[KnowledgePageSize];
            for (int i = 0; i < KnowledgePageSize; i++)
            {
                Image background = CreateImage(_enemyPage, $"KnowledgeCard{i + 1}", CardColor);
                background.raycastTarget = false;
                PlaceTopLeft(background.rectTransform, 0f, i * 80f, 1428f, 72f);

                Image accent = CreateImage(background.transform, "Accent", OrangeColor);
                accent.raycastTarget = false;
                PlaceTopLeft(accent.rectTransform, 0f, 0f, 6f, 72f);

                TextMeshProUGUI title = CreateText(background.transform, string.Empty, 21f, TextAlignmentOptions.Left);
                PlaceTopLeft(title.rectTransform, 22f, 4f, 1386f, 28f);

                TextMeshProUGUI body = CreateText(background.transform, string.Empty, 17f, TextAlignmentOptions.Left);
                body.color = BodyColor;
                body.enableAutoSizing = true;
                body.fontSizeMin = 11f;
                body.fontSizeMax = 17f;
                PlaceTopLeft(body.rectTransform, 22f, 34f, 1386f, 32f);

                _knowledgeCards[i] = new KnowledgeCardView(background.gameObject, accent, title, body);
            }

            _knowledgePrevButton = CreateButton(_enemyPage, "上一页", 22f, new Vector2(150f, 46f));
            PlaceTopLeft(_knowledgePrevButton.GetComponent<RectTransform>(), 474f, 656f, 150f, 46f);
            _knowledgePrevButton.onClick.AddListener(() => ChangeKnowledgePage(-1));

            _knowledgePageText = CreateText(_enemyPage, "第 1 / 1 页", 22f, TextAlignmentOptions.Center);
            PlaceTopLeft(_knowledgePageText.rectTransform, 634f, 656f, 160f, 46f);

            _knowledgeNextButton = CreateButton(_enemyPage, "下一页", 22f, new Vector2(150f, 46f));
            PlaceTopLeft(_knowledgeNextButton.GetComponent<RectTransform>(), 804f, 656f, 150f, 46f);
            _knowledgeNextButton.onClick.AddListener(() => ChangeKnowledgePage(1));
        }

        private static RectTransform CreatePage(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            PlaceStretch(rect);
            return rect;
        }

        private static Button CreateButton(Transform parent, string label, float fontSize, Vector2 size)
        {
            Image image = CreateImage(parent, "Button", ButtonColor);
            image.raycastTarget = true;
            image.rectTransform.sizeDelta = size;

            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.35f, 1.35f, 1.35f, 1f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            button.colors = colors;

            if (!string.IsNullOrEmpty(label))
            {
                TextMeshProUGUI text = CreateText(image.transform, label, fontSize, TextAlignmentOptions.Center);
                PlaceStretch(text.rectTransform);
            }
            return button;
        }

        private static void EnsureEventSystem()
        {
            if (FindObjectOfType<EventSystem>() != null) return;
            // 输入用旧版 Input Manager，界面点击也走旧版输入模块。
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        private static Transform CreateOwnCanvas()
        {
            var canvasGo = new GameObject("CompendiumCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32;
            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            return canvasGo.transform;
        }

        private static Vector2 Center => new Vector2(0.5f, 0.5f);

        private static Image CreateImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static RawImage CreateRawImage(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            go.transform.SetParent(parent, false);
            RawImage image = go.GetComponent<RawImage>();
            image.color = new Color(1f, 1f, 1f, 0f);
            image.raycastTarget = false;
            return image;
        }

        private static TextMeshProUGUI CreateText(Transform parent, string text, float size, TextAlignmentOptions alignment)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = alignment;
            tmp.color = TextColor;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void PlaceStretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = Center;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
        }

        private static void PlaceCenter(RectTransform rect, Vector2 anchoredPosition, Vector2 sizeDelta)
        {
            rect.anchorMin = Center;
            rect.anchorMax = Center;
            rect.pivot = Center;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = sizeDelta;
            rect.localScale = Vector3.one;
        }

        private static void PlaceTopLeft(RectTransform rect, float x, float yFromTop, float width, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -yFromTop);
            rect.sizeDelta = new Vector2(width, height);
            rect.localScale = Vector3.one;
        }

        private static void PlaceTopRight(RectTransform rect, float xFromRight, float yFromTop, float width, float height)
        {
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-xFromRight, -yFromTop);
            rect.sizeDelta = new Vector2(width, height);
            rect.localScale = Vector3.one;
        }
    }
}
