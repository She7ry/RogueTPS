using System;
using System.Collections.Generic;
using RogueTPS.Inputs;
using RogueTPS.Progression;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RogueTPS.Hub
{
    /// <summary>
    /// 营地契约石碑面板：A 区 12 条惩罚契约可多选叠 Heat，B 区 6 个规则变体试炼单选（与 Heat 互斥）。
    /// 纯代码 UGUI，配色与字号沿用天赋树 / 地图面板；面板只改选择与界面，不处理输入开关或鼠标锁定。
    /// </summary>
    public sealed class HubPactPanel : MonoBehaviour
    {
        private const string TitleText = "契约石碑 · 惩罚契约与试炼规则";
        private const string PactSectionTitle = "挑战契约（可多选叠加）";
        private const string PactLockHint = "试炼规则包下不可叠加契约";
        private const string PackSectionTitle = "规则变体试炼（单选）";
        private const string PackMutualHint = "规则包与 Heat 互斥：选择规则包后契约暂时不生效，切回标准规则后恢复";
        private const string StandardPackLabel = "标准规则 · 仅启用惩罚契约，Heat 加成生效";

        private const float PanelWidth = 1500f;
        private const float PanelHeight = 900f;
        private const float SidePadding = 28f;

        private const float TitleTop = 10f;
        private const float SummaryTop = 60f;
        private const float PactHeaderTop = 98f;
        private const float PactGridTop = 128f;
        private const float PactRowHeight = 58f;
        private const float PactRowGap = 6f;
        private const float PactColumnGap = 12f;

        private const float PackHeaderTop = 516f;
        private const float StandardTop = 548f;
        private const float StandardHeight = 40f;
        private const float PackGridTop = 596f;
        private const float PackRowHeight = 68f;
        private const float PackRowGap = 8f;
        private const float PackColumnGap = 10f;

        private const float FooterHeight = 54f;
        private const float FooterBottom = 18f;
        private const float FooterButtonWidth = 260f;
        private const float FooterButtonGap = 40f;

        private static readonly Color DimColor = new Color(0.04f, 0.05f, 0.07f, 0.9f);
        private static readonly Color PanelColor = new Color(0.09f, 0.10f, 0.13f, 0.96f);
        private static readonly Color ButtonColor = new Color(0.16f, 0.18f, 0.22f, 0.96f);
        private static readonly Color TextColor = new Color(0.96f, 0.97f, 0.98f);
        private static readonly Color MutedColor = new Color(0.62f, 0.66f, 0.72f);
        private static readonly Color GoldColor = new Color(1f, 0.84f, 0.35f);
        private static readonly Color WarnColor = new Color(0.95f, 0.55f, 0.35f, 1f);
        private static readonly Color BorderColor = new Color(0.26f, 0.30f, 0.36f, 0.95f);
        private static readonly Color SelectedFillColor = new Color(0.28f, 0.23f, 0.13f, 0.98f);
        private static readonly Color LockedFillColor = new Color(0.12f, 0.13f, 0.16f, 0.94f);
        private static readonly Color DisabledBorderColor = new Color(0.18f, 0.20f, 0.24f, 0.9f);
        private static readonly Color DisabledSelectedBorderColor = new Color(0.50f, 0.42f, 0.22f, 0.85f);
        private static readonly Color DisabledTextColor = new Color(0.55f, 0.58f, 0.62f, 0.72f);

        private static Vector2 Center => new Vector2(0.5f, 0.5f);

        /// <summary>契约或规则包选择发生变化后触发。</summary>
        public event Action SelectionChanged;

        /// <summary>面板当前是否打开。</summary>
        public bool IsOpen => _open && _root != null && _root.gameObject.activeSelf;

        private sealed class PactView
        {
            public readonly PactDefinition Pact;
            public readonly Button Button;
            public readonly Image Border;
            public readonly Image Fill;
            public readonly TextMeshProUGUI Label;

            public PactView(PactDefinition pact, Button button, Image border, Image fill, TextMeshProUGUI label)
            {
                Pact = pact;
                Button = button;
                Border = border;
                Fill = fill;
                Label = label;
            }
        }

        private sealed class PackView
        {
            public readonly string Id;
            public readonly Button Button;
            public readonly Image Border;
            public readonly Image Fill;
            public readonly TextMeshProUGUI Label;

            public PackView(string id, Button button, Image border, Image fill, TextMeshProUGUI label)
            {
                Id = id;
                Button = button;
                Border = border;
                Fill = fill;
                Label = label;
            }
        }

        private readonly List<PactView> _pactViews = new List<PactView>();
        private readonly List<PackView> _packViews = new List<PackView>();
        private RectTransform _root;
        private TextMeshProUGUI _summaryText;
        private TextMeshProUGUI _pactLockText;
        private bool _built;
        private bool _open;

        /// <summary>
        /// 在指定 Canvas 下搭建面板（canvasRoot 为 null 时自建独立 Canvas，sortingOrder 30）。
        /// 搭好后默认收起，用 Toggle / Open / Close 控制。
        /// </summary>
        public void Initialize(Transform canvasRoot)
        {
            if (_built) return;
            _built = true;
            ChallengePactCatalog.EnsureSelectionLoaded();
            EnsureEventSystem();
            Transform root = canvasRoot != null ? canvasRoot : CreateOwnCanvas();
            BuildUi(root);
            SetOpen(false);
        }

        /// <summary>切换面板开关。</summary>
        public void Toggle()
        {
            if (!_built) return;
            SetOpen(!IsOpen);
        }

        /// <summary>打开面板并刷新显示。</summary>
        public void Open()
        {
            if (!_built) return;
            SetOpen(true);
        }

        /// <summary>收起面板。</summary>
        public void Close()
        {
            if (!_built) return;
            SetOpen(false);
        }

        private void SetOpen(bool open)
        {
            _open = open;
            if (_root != null) _root.gameObject.SetActive(open);
            if (open) Refresh();
        }

        private void Update()
        {
            if (IsOpen && GameInput.ReadPausePressed()) Close();
        }

        private void OnPactClicked(string pactId)
        {
            int tier = ChallengePactCatalog.CyclePactTier(pactId);
            if (tier < 0) return;
            Refresh();
            SelectionChanged?.Invoke();
        }

        private void OnPackClicked(string packId)
        {
            ChallengePactCatalog.SelectPack(packId);
            Refresh();
            SelectionChanged?.Invoke();
        }

        private void OnClearClicked()
        {
            ChallengePactCatalog.ClearSelection();
            Refresh();
            SelectionChanged?.Invoke();
        }

        private void Refresh()
        {
            if (!_built || _root == null) return;

            string rawPackId = ChallengePactCatalog.SelectedPackId;
            ChallengePackDefinition selectedPack = string.IsNullOrEmpty(rawPackId) ? null : ChallengePactCatalog.FindPack(rawPackId);
            string selectedPackId = selectedPack != null ? selectedPack.Id.ToString() : string.Empty;
            bool locked = selectedPack != null;

            if (locked)
            {
                _summaryText.text = "当前试炼：" + selectedPack.Title + " · 结算天赋点加成：+30%";
                _summaryText.color = GoldColor;
            }
            else
            {
                int heat = ChallengePactCatalog.ComputeHeat(ChallengePactCatalog.EffectivePactIds);
                _summaryText.text = "当前 Heat：" + heat + " 点 · 结算天赋点加成：+" + heat * 10
                    + "% · 晶币获取加成：+" + heat * 8 + "%";
                _summaryText.color = heat > 0 ? GoldColor : TextColor;
            }
            if (_pactLockText != null) _pactLockText.gameObject.SetActive(locked);

            IReadOnlyList<string> selectedPactIds = ChallengePactCatalog.SelectedPactIds;
            for (int i = 0; i < _pactViews.Count; i++)
            {
                PactView view = _pactViews[i];
                int tier = ChallengePactCatalog.GetPactTier(selectedPactIds, view.Pact.Id);
                int previewTier = tier > 0 ? tier : 1;
                int tierHeat = view.Pact.HeatPerTier * previewTier;
                string tierDisplay = tier > 0 ? tier + "/" + view.Pact.MaxTier : "未选";
                view.Label.text = view.Pact.Title + "  " + tierDisplay + "  [" + tierHeat + " Heat]\n"
                    + view.Pact.Description;
                view.Button.interactable = !locked;

                if (locked)
                {
                    view.Label.color = DisabledTextColor;
                    view.Border.color = tier > 0 ? DisabledSelectedBorderColor : DisabledBorderColor;
                    view.Fill.color = LockedFillColor;
                }
                else
                {
                    view.Label.color = TextColor;
                    ApplyHighlight(view.Border, view.Fill, tier > 0);
                }
            }

            for (int i = 0; i < _packViews.Count; i++)
            {
                PackView view = _packViews[i];
                bool selected = locked
                    ? string.Equals(view.Id, selectedPackId, StringComparison.Ordinal)
                    : view.Id.Length == 0;
                view.Label.color = TextColor;
                view.Button.interactable = true;
                ApplyHighlight(view.Border, view.Fill, selected);
            }
        }

        private static void ApplyHighlight(Image border, Image fill, bool selected)
        {
            border.color = selected ? GoldColor : BorderColor;
            fill.color = selected ? SelectedFillColor : ButtonColor;
        }

        // —— 界面搭建 ——

        private void BuildUi(Transform canvasRoot)
        {
            Image backdrop = CreateImage(canvasRoot, "PactPanelBackdrop", DimColor);
            Place(backdrop.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            backdrop.raycastTarget = true;
            _root = backdrop.rectTransform;

            Image panel = CreateImage(_root, "PactPanel", PanelColor);
            Place(panel.rectTransform, Center, Center, Center, Vector2.zero, new Vector2(PanelWidth, PanelHeight));
            panel.raycastTarget = true;

            TextMeshProUGUI title = CreateText(panel.transform, TitleText, 36f, TextAlignmentOptions.Center);
            Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -TitleTop), new Vector2(0f, 44f));

            _summaryText = CreateText(panel.transform, string.Empty, 21f, TextAlignmentOptions.Center);
            Place(_summaryText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -SummaryTop), new Vector2(0f, 30f));

            TextMeshProUGUI pactHeader = CreateText(panel.transform, PactSectionTitle, 21f, TextAlignmentOptions.Left);
            pactHeader.color = GoldColor;
            PlaceTopLeft(pactHeader.rectTransform, SidePadding, PactHeaderTop, 300f, 28f);

            _pactLockText = CreateText(panel.transform, PactLockHint, 17f, TextAlignmentOptions.Left);
            _pactLockText.color = WarnColor;
            PlaceTopLeft(_pactLockText.rectTransform, 340f, PactHeaderTop + 2f, 800f, 26f);

            BuildPactButtons(panel.transform);

            TextMeshProUGUI packHeader = CreateText(panel.transform, PackSectionTitle, 21f, TextAlignmentOptions.Left);
            packHeader.color = GoldColor;
            PlaceTopLeft(packHeader.rectTransform, SidePadding, PackHeaderTop, 400f, 28f);

            TextMeshProUGUI packHint = CreateText(panel.transform, PackMutualHint, 16f, TextAlignmentOptions.Left);
            packHint.color = MutedColor;
            PlaceTopLeft(packHint.rectTransform, 340f, PackHeaderTop + 2f, 1050f, 26f);

            BuildPackButtons(panel.transform);
            BuildFooter(panel.transform);
        }

        private void BuildPactButtons(Transform parent)
        {
            float contentWidth = PanelWidth - SidePadding * 2f;
            float columnWidth = (contentWidth - PactColumnGap) * 0.5f;
            IReadOnlyList<PactDefinition> pacts = ChallengePactCatalog.Pacts;

            for (int i = 0; i < pacts.Count; i++)
            {
                PactDefinition pact = pacts[i];
                if (pact == null) continue;

                int column = i % 2;
                int row = i / 2;
                float x = SidePadding + column * (columnWidth + PactColumnGap);
                float top = PactGridTop + row * (PactRowHeight + PactRowGap);

                Button button = CreateSurface(parent, "PactButton_" + pact.Id, x, top, columnWidth, PactRowHeight,
                    17f, 11f, new Vector4(14f, 3f, 12f, 3f), TextAlignmentOptions.TopLeft,
                    out Image border, out Image fill, out TextMeshProUGUI label);
                string pactId = pact.Id;
                button.onClick.AddListener(() => OnPactClicked(pactId));
                _pactViews.Add(new PactView(pact, button, border, fill, label));
            }
        }

        private void BuildPackButtons(Transform parent)
        {
            float contentWidth = PanelWidth - SidePadding * 2f;
            Button standardButton = CreateSurface(parent, "PackStandardButton", SidePadding, StandardTop,
                contentWidth, StandardHeight, 18f, 11f, new Vector4(16f, 4f, 16f, 4f), TextAlignmentOptions.Left,
                out Image standardBorder, out Image standardFill, out TextMeshProUGUI standardLabel);
            standardLabel.text = StandardPackLabel;
            standardButton.onClick.AddListener(() => OnPackClicked(string.Empty));
            _packViews.Add(new PackView(string.Empty, standardButton, standardBorder, standardFill, standardLabel));

            float packWidth = (contentWidth - PackColumnGap * 2f) / 3f;
            IReadOnlyList<ChallengePackDefinition> packs = ChallengePactCatalog.Packs;
            for (int i = 0; i < packs.Count; i++)
            {
                ChallengePackDefinition pack = packs[i];
                if (pack == null) continue;

                int column = i % 3;
                int row = i / 3;
                float x = SidePadding + column * (packWidth + PackColumnGap);
                float top = PackGridTop + row * (PackRowHeight + PackRowGap);

                Button button = CreateSurface(parent, "PackButton_" + pack.Id, x, top, packWidth, PackRowHeight,
                    16f, 9f, new Vector4(12f, 4f, 12f, 4f), TextAlignmentOptions.TopLeft,
                    out Image border, out Image fill, out TextMeshProUGUI label);
                string packId = pack.Id.ToString();
                label.text = pack.Title + "\n" + pack.Description;
                button.onClick.AddListener(() => OnPackClicked(packId));
                _packViews.Add(new PackView(packId, button, border, fill, label));
            }
        }

        private void BuildFooter(Transform parent)
        {
            float totalWidth = FooterButtonWidth * 2f + FooterButtonGap;
            float left = (PanelWidth - totalWidth) * 0.5f;
            float top = PanelHeight - FooterBottom - FooterHeight;
            CreateFooterButton(parent, "ClearSelectionButton", "一键清空", left, top, OnClearClicked);
            CreateFooterButton(parent, "CloseButton", "关闭（Esc）", left + FooterButtonWidth + FooterButtonGap, top, Close);
        }

        private void CreateFooterButton(Transform parent, string name, string text, float x, float top,
            UnityEngine.Events.UnityAction onClick)
        {
            Button button = CreateSurface(parent, name, x, top, FooterButtonWidth, FooterHeight,
                26f, 14f, new Vector4(10f, 4f, 10f, 4f), TextAlignmentOptions.Center,
                out Image _, out Image _, out TextMeshProUGUI label);
            label.text = text;
            button.onClick.AddListener(onClick);
        }

        private static Button CreateSurface(Transform parent, string name, float x, float top, float width, float height,
            float fontSizeMax, float fontSizeMin, Vector4 textMargin, TextAlignmentOptions alignment,
            out Image border, out Image fill, out TextMeshProUGUI label)
        {
            border = CreateImage(parent, name, BorderColor);
            border.raycastTarget = true;
            PlaceTopLeft(border.rectTransform, x, top, width, height);

            Button button = border.gameObject.AddComponent<Button>();
            button.targetGraphic = border;
            button.transition = Selectable.Transition.None;

            fill = CreateImage(border.transform, "Fill", ButtonColor);
            fill.raycastTarget = false;
            Place(fill.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            fill.rectTransform.offsetMin = new Vector2(2f, 2f);
            fill.rectTransform.offsetMax = new Vector2(-2f, -2f);

            label = CreateText(fill.transform, string.Empty, fontSizeMax, alignment);
            label.margin = textMargin;
            label.enableAutoSizing = true;
            label.fontSizeMin = fontSizeMin;
            label.fontSizeMax = fontSizeMax;
            label.enableWordWrapping = true;
            label.overflowMode = TextOverflowModes.Ellipsis;
            Place(label.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            return button;
        }

        private static void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindObjectOfType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        private static Transform CreateOwnCanvas()
        {
            GameObject canvasGo = new GameObject("PactCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30;
            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            return canvasGo.transform;
        }

        private static Image CreateImage(Transform parent, string name, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static TextMeshProUGUI CreateText(Transform parent, string text, float size, TextAlignmentOptions alignment)
        {
            GameObject go = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = alignment;
            tmp.color = TextColor;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void PlaceTopLeft(RectTransform rect, float x, float top, float width, float height)
        {
            Place(rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x, -top), new Vector2(width, height));
        }

        private static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 anchoredPosition, Vector2 sizeDelta)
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
