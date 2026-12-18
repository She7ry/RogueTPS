using System.Collections.Generic;
using RogueTPS.Game;
using RogueTPS.Inputs;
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

        private static readonly Color PanelColor = new Color(0.1f, 0.11f, 0.13f, 0.82f);
        private static readonly Color CardColor = new Color(0.16f, 0.18f, 0.22f, 0.96f);
        private static readonly Color DimColor = new Color(0f, 0f, 0f, 0.55f);
        private static readonly Color HealthColor = new Color(0.36f, 0.84f, 0.48f);
        private static readonly Color TextColor = new Color(0.96f, 0.97f, 0.98f);
        private static readonly Color CommonColor = new Color(0.78f, 0.80f, 0.84f);
        private static readonly Color RareColor = new Color(0.38f, 0.68f, 1f);
        private static readonly Color EpicColor = new Color(0.80f, 0.48f, 1f);

        private GameDirector _game;
        private RectTransform _crosshair;
        private Image _healthFill;
        private TextMeshProUGUI _healthText;
        private TextMeshProUGUI _waveText;
        private TextMeshProUGUI _enemiesText;
        private TextMeshProUGUI _bannerText;
        private float _bannerTimer;
        private GameObject _upgradePanel;
        private TextMeshProUGUI[] _cardTitles;
        private TextMeshProUGUI[] _cardDescriptions;
        private TextMeshProUGUI[] _cardRarities;
        private Image[] _cardImages;
        private Button _rerollButton;
        private TextMeshProUGUI _rerollText;
        private GameObject _gameOverPanel;
        private TextMeshProUGUI _gameOverDetail;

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
            if (_game != null && _game.PlayerHealth != null) _game.PlayerHealth.Changed -= OnHealthChanged;
        }

        public void Bind(GameDirector game)
        {
            EnsureBuilt();
            _game = game;
            if (_game.PlayerHealth == null) return;
            _game.PlayerHealth.Changed += OnHealthChanged;
            OnHealthChanged(_game.PlayerHealth.Health, _game.PlayerHealth.MaxHealth);
        }

        private void Update()
        {
            // 准星固定在屏幕中心；选增益和死亡时不显示。
            _crosshair.gameObject.SetActive(GameInput.GameplayEnabled);

            if (_game == null) return;
            _waveText.text = _game.Wave > 0 ? $"第 {_game.Wave} 波" : "准备";
            _enemiesText.text = $"剩余敌人 {_game.EnemiesRemaining}";

            if (_bannerTimer > 0f)
            {
                _bannerTimer -= Time.unscaledDeltaTime;
                _bannerText.alpha = Mathf.Clamp01(_bannerTimer / 0.5f);
                if (_bannerTimer <= 0f) _bannerText.gameObject.SetActive(false);
            }
        }

        public void OnWaveStarted(int wave)
        {
            _bannerText.text = $"第 {wave} 波来袭";
            _bannerText.alpha = 1f;
            _bannerText.gameObject.SetActive(true);
            _bannerTimer = 2f;
        }

        public void ShowUpgrades(IReadOnlyList<UpgradeDefinition> offer)
        {
            for (int i = 0; i < CardCount; i++)
            {
                bool has = i < offer.Count;
                UpgradeDefinition upgrade = has ? offer[i] : null;
                _cardTitles[i].text = has ? upgrade.Title : "";
                _cardDescriptions[i].text = has ? upgrade.Description : "";
                _cardRarities[i].text = has ? RarityLabel(upgrade) : "";
                _cardRarities[i].color = has ? RarityColor(upgrade.Rarity) : TextColor;
                _cardImages[i].color = has ? CardColorFor(upgrade.Rarity) : CardColor;
            }
            RefreshReroll();
            _upgradePanel.SetActive(true);
        }

        /// <summary>重掷按钮上的剩余次数；次数用完后按钮不可点。</summary>
        private void RefreshReroll()
        {
            int left = _game != null ? _game.RerollsRemaining : 0;
            _rerollText.text = left > 0 ? $"重掷（剩余 {left} 次）" : "重掷（已用完）";
            _rerollButton.interactable = left > 0;
        }

        private static string RarityLabel(UpgradeDefinition upgrade)
        {
            string rarity = upgrade.Rarity == UpgradeRarity.Epic ? "史诗"
                : upgrade.Rarity == UpgradeRarity.Rare ? "稀有"
                : "普通";
            return upgrade.IsWeapon ? $"武器 · {rarity}" : rarity;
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

        /// <summary>卡片底色：按稀有度往底色里掺一点稀有度颜色。</summary>
        private static Color CardColorFor(UpgradeRarity rarity)
        {
            return Color.Lerp(CardColor, RarityColor(rarity), 0.16f);
        }

        public void HideUpgrades()
        {
            _upgradePanel.SetActive(false);
        }

        public void ShowGameOver(int wave)
        {
            _gameOverDetail.text = $"坚持到第 {wave} 波 · 按 R 重新开始";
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
            BuildStatus(root);
            BuildCrosshair(root);
            BuildBanner(root);
            BuildUpgradePanel(root);
            BuildGameOverPanel(root);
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

        private void BuildStatus(Transform root)
        {
            _waveText = CreateText(root, "准备", 40f, TextAlignmentOptions.Center);
            Place(_waveText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(500f, 56f));

            _enemiesText = CreateText(root, "剩余敌人 0", 28f, TextAlignmentOptions.Center);
            Place(_enemiesText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -88f), new Vector2(500f, 40f));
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

            TextMeshProUGUI title = CreateText(_upgradePanel.transform, "选择一项增益", 56f, TextAlignmentOptions.Center);
            Place(title.rectTransform, Center, Center, Center, new Vector2(0f, 250f), new Vector2(900f, 80f));

            TextMeshProUGUI hint = CreateText(_upgradePanel.transform, "点击卡片，或按 1 / 2 / 3", 26f, TextAlignmentOptions.Center);
            Place(hint.rectTransform, Center, Center, Center, new Vector2(0f, -230f), new Vector2(900f, 40f));

            _cardTitles = new TextMeshProUGUI[CardCount];
            _cardDescriptions = new TextMeshProUGUI[CardCount];
            _cardRarities = new TextMeshProUGUI[CardCount];
            _cardImages = new Image[CardCount];
            for (int i = 0; i < CardCount; i++)
            {
                var cardGo = new GameObject($"Card{i + 1}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                cardGo.transform.SetParent(_upgradePanel.transform, false);
                Place(cardGo.GetComponent<RectTransform>(), Center, Center, Center, new Vector2((i - 1) * 440f, 0f), new Vector2(400f, 320f));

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

                _cardRarities[i] = CreateText(cardGo.transform, "", 24f, TextAlignmentOptions.Center);
                Place(_cardRarities[i].rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(360f, 32f));

                _cardTitles[i] = CreateText(cardGo.transform, "", 38f, TextAlignmentOptions.Center);
                Place(_cardTitles[i].rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -52f), new Vector2(360f, 56f));

                _cardDescriptions[i] = CreateText(cardGo.transform, "", 26f, TextAlignmentOptions.Center);
                Place(_cardDescriptions[i].rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -116f), new Vector2(340f, 180f));
            }

            var rerollGo = new GameObject("RerollButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            rerollGo.transform.SetParent(_upgradePanel.transform, false);
            Place(rerollGo.GetComponent<RectTransform>(), Center, Center, Center, new Vector2(0f, -320f), new Vector2(340f, 64f));

            var rerollImage = rerollGo.GetComponent<Image>();
            rerollImage.color = CardColor;
            _rerollButton = rerollGo.GetComponent<Button>();
            _rerollButton.targetGraphic = rerollImage;
            _rerollButton.onClick.AddListener(() =>
            {
                if (_game != null) _game.RerollUpgrades();
            });

            _rerollText = CreateText(rerollGo.transform, "", 28f, TextAlignmentOptions.Center);
            Place(_rerollText.rectTransform, Center, Center, Center, Vector2.zero, new Vector2(320f, 48f));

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
