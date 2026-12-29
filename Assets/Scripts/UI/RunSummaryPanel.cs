using System;
using System.Collections.Generic;
using RogueTPS.Game;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RogueTPS.UI
{
    /// <summary>
    /// F6 局末结算回顾面板：标题、六项统计卡、构筑回顾、卡片 chips、新解锁列表与底部按钮。
    /// 纯代码 UGUI，独立 Canvas（sortingOrder 30）；R / T 键由 GameDirector 读取后触发对应事件。
    /// </summary>
    public sealed class RunSummaryPanel : MonoBehaviour
    {
        private const float PanelWidth = 1440f;
        private const float PanelHeight = 980f;
        private const float ChipRowWidth = 1320f;
        private const float ChipHeight = 42f;
        private const float ChipRowGap = 10f;
        private const float ChipColumnGap = 10f;
        private const float ChipFontSize = 20f;
        private const int StatCount = 6;
        private const int MaxNewUnlockLines = 6;

        private static readonly Color DimColor = new Color(0.04f, 0.05f, 0.07f, 0.9f);
        private static readonly Color PanelColor = new Color(0.09f, 0.10f, 0.13f, 0.96f);
        private static readonly Color CardColor = new Color(0.14f, 0.15f, 0.19f, 0.96f);
        private static readonly Color ButtonColor = new Color(0.16f, 0.18f, 0.22f, 0.96f);
        private static readonly Color TextColor = new Color(0.96f, 0.97f, 0.98f);
        private static readonly Color MutedColor = new Color(0.62f, 0.66f, 0.72f);
        private static readonly Color GoldColor = new Color(1f, 0.84f, 0.35f);
        private static readonly Color UnlockTextColor = new Color(1f, 0.89f, 0.58f);
        private static readonly Color CommonColor = new Color(0.78f, 0.80f, 0.84f);
        private static readonly Color ExclusiveColor = new Color(1f, 0.62f, 0.25f);
        private static readonly Color CursedColor = new Color(0.72f, 0.48f, 1f);
        private static readonly Color EquipmentColor = new Color(0.25f, 0.82f, 0.92f);
        private static readonly Color OverclockColor = new Color(0.45f, 0.75f, 1f);

        /// <summary>点击「返回营地」时触发。</summary>
        public event Action ReturnHubRequested;

        /// <summary>点击「再来一局」时触发。</summary>
        public event Action QuickRestartRequested;

        /// <summary>面板当前是否显示。</summary>
        public bool IsOpen => _root != null && _root.gameObject.activeSelf;

        private RectTransform _root;
        private bool _built;
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _subtitleText;
        private TextMeshProUGUI[] _statValues;
        private TextMeshProUGUI _recapInfoText;
        private RectTransform _chipsRoot;
        private GameObject _newUnlockArea;
        private RectTransform _newUnlockListRoot;
        private readonly List<GameObject> _chipObjects = new List<GameObject>();
        private readonly List<GameObject> _unlockObjects = new List<GameObject>();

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
            SetOpen(false);
        }

        /// <summary>填充数据并显示面板。</summary>
        public void Show(RunSummaryData data)
        {
            if (!_built || data == null) return;
            ApplyData(data);
            SetOpen(true);
        }

        /// <summary>隐藏面板。</summary>
        public void Hide()
        {
            if (!_built) return;
            SetOpen(false);
        }

        private void SetOpen(bool open)
        {
            if (_root != null) _root.gameObject.SetActive(open);
        }

        private void ApplyData(RunSummaryData data)
        {
            _titleText.text = data.Retreated ? "成功撤退" : "旅程终结";
            _titleText.color = data.Retreated ? GoldColor : TextColor;
            _subtitleText.text = $"第 {data.MapIndex + 1} 张地图 · {data.MapTitle} · 第 {data.Wave} 波";

            _statValues[0].text = RunSummaryBuilder.FormatTime(data.TimeSeconds);
            _statValues[1].text = data.Kills.ToString();
            _statValues[2].text = Mathf.RoundToInt(data.TotalDamageDealt).ToString();
            _statValues[3].text = Mathf.RoundToInt(data.BestSingleHit).ToString();
            _statValues[4].text = data.BossesKilled.ToString();
            _statValues[5].text = $"{data.CoinsEarned} · 剩余 {data.CoinsLeft}";

            _recapInfoText.text = BuildRecapInfo(data);
            BuildChips(data.Cards);
            BuildNewUnlocks(data.NewlyUnlocked);
        }

        private static string BuildRecapInfo(RunSummaryData data)
        {
            bool hasWeapon = !string.IsNullOrEmpty(data.WeaponTitle);
            string weapon = hasWeapon ? data.WeaponTitle : "未记录";
            if (hasWeapon && !weapon.Contains("Mk.")) weapon += $" Mk.{RomanLevel(data.WeaponLevel)}";

            List<string> line1 = new List<string>();
            line1.Add($"武器：{weapon}");
            if (!string.IsNullOrEmpty(data.CoreRelicTitle)) line1.Add($"核心异能：{data.CoreRelicTitle}");

            List<string> line2 = new List<string>();
            if (!string.IsNullOrEmpty(data.ArchetypeTitle)) line2.Add($"角色原型：{data.ArchetypeTitle}");
            string rules = BuildRulesText(data);
            if (!string.IsNullOrEmpty(rules)) line2.Add(rules);

            string result = string.Join("  ·  ", line1);
            if (line2.Count > 0) result += "\n" + string.Join("  ·  ", line2);
            return result;
        }

        private static string BuildRulesText(RunSummaryData data)
        {
            bool hasHeat = data.ActiveHeat > 0;
            bool hasPack = !string.IsNullOrEmpty(data.PackTitle);
            if (!hasHeat && !hasPack) return string.Empty;
            if (hasHeat && hasPack) return $"规则：Heat {data.ActiveHeat} · {data.PackTitle}";
            if (hasHeat) return $"规则：Heat {data.ActiveHeat}";
            return $"规则包：{data.PackTitle}";
        }

        private static string RomanLevel(int level)
        {
            switch (level)
            {
                case 1: return "I";
                case 2: return "II";
                case 3: return "III";
                case 4: return "IV";
                case 5: return "V";
                default: return level.ToString();
            }
        }

        private void BuildChips(List<RunSummaryCardEntry> cards)
        {
            ClearObjects(_chipObjects);
            if (cards == null || cards.Count == 0)
            {
                TextMeshProUGUI empty = CreateText(_chipsRoot, "本局未获得卡牌", 22f, TextAlignmentOptions.Left);
                empty.color = MutedColor;
                PlaceTopLeft(empty.rectTransform, 0f, 0f, 1280f, 36f);
                _chipObjects.Add(empty.gameObject);
                return;
            }

            string overflowText = $"等共 {cards.Count} 张";
            float overflowWidth = Mathf.Clamp(EstimateTextWidth(overflowText, ChipFontSize) + 26f, 96f, 300f);

            // 先模拟一遍，判断全部卡片能否放进 3 行；放不下时最后一行要给「等共 M 张」留位置。
            bool overflows = false;
            int simRow = 0;
            float simX = 0f;
            for (int i = 0; i < cards.Count; i++)
            {
                float width = ChipWidthFor(cards[i]);
                if (simX > 0f && simX + width > ChipRowWidth)
                {
                    simRow++;
                    simX = 0f;
                }
                if (simRow >= 3)
                {
                    overflows = true;
                    break;
                }
                simX += width + ChipColumnGap;
            }

            int row = 0;
            float x = 0f;
            int shown = 0;
            for (int i = 0; i < cards.Count; i++)
            {
                RunSummaryCardEntry entry = cards[i];
                if (entry == null) continue;
                float width = ChipWidthFor(entry);
                bool needNewRow = x > 0f && x + width > ChipRowWidth;

                if (overflows)
                {
                    // 放不下时前三行要给「等共 M 张」留位置，不能占满整行。
                    if (needNewRow && row >= 2) break;
                    bool landsOnLastRow = row == 2 || (needNewRow && row == 1);
                    if (landsOnLastRow)
                    {
                        float startX = needNewRow ? 0f : x;
                        if (startX + width + ChipColumnGap + overflowWidth > ChipRowWidth) break;
                    }
                }

                if (needNewRow)
                {
                    row++;
                    x = 0f;
                }
                if (row >= 3) break;

                string label = $"{entry.Title} ×{entry.Stacks}";
                CreateChip(label, KindColor(entry.Kind), row, x, width);
                x += width + ChipColumnGap;
                shown++;
            }

            if (shown < cards.Count)
            {
                if (x > 0f && x + overflowWidth > ChipRowWidth)
                {
                    row++;
                    x = 0f;
                }
                if (row <= 2) CreateChip(overflowText, CommonColor, row, x, overflowWidth);
            }
        }

        private static float ChipWidthFor(RunSummaryCardEntry entry)
        {
            if (entry == null) return 96f;
            string label = $"{entry.Title} ×{entry.Stacks}";
            return Mathf.Clamp(EstimateTextWidth(label, ChipFontSize) + 26f, 96f, 360f);
        }

        private static float EstimateTextWidth(string text, float fontSize)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            float width = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                width += c > 127 ? fontSize : fontSize * 0.58f;
            }
            return width;
        }

        private void CreateChip(string text, Color color, int row, float x, float width)
        {
            var go = new GameObject("Chip", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(_chipsRoot, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            PlaceTopLeft(rect, x, row * (ChipHeight + ChipRowGap), width, ChipHeight);

            // 外层 Image 做彩色边框，内层深色填充，避免 Outline 覆盖色块。
            Image border = go.GetComponent<Image>();
            border.color = color;
            border.raycastTarget = false;

            Image fill = CreateImage(go.transform, "Fill", new Color(0.12f, 0.13f, 0.16f, 0.98f));
            RectTransform fillRect = fill.rectTransform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.pivot = Center;
            fillRect.offsetMin = new Vector2(2f, 2f);
            fillRect.offsetMax = new Vector2(-2f, -2f);
            fillRect.localScale = Vector3.one;

            TextMeshProUGUI label = CreateText(go.transform, text, ChipFontSize, TextAlignmentOptions.Center);
            label.color = color;
            label.enableAutoSizing = true;
            label.fontSizeMin = 12f;
            label.fontSizeMax = ChipFontSize;
            RectTransform labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.pivot = Center;
            labelRect.offsetMin = new Vector2(8f, 0f);
            labelRect.offsetMax = new Vector2(-8f, 0f);
            labelRect.localScale = Vector3.one;

            _chipObjects.Add(go);
        }

        private void BuildNewUnlocks(List<string> items)
        {
            ClearObjects(_unlockObjects);
            bool hasAny = items != null && items.Count > 0;
            if (_newUnlockArea != null) _newUnlockArea.SetActive(hasAny);
            if (!hasAny) return;

            int itemLines = items.Count > MaxNewUnlockLines ? MaxNewUnlockLines - 1 : items.Count;
            int line = 0;
            for (int i = 0; i < itemLines; i++)
            {
                string item = items[i];
                if (string.IsNullOrEmpty(item)) continue;
                AddUnlockLine("· " + item, line);
                line++;
            }
            if (items.Count > MaxNewUnlockLines)
            {
                AddUnlockLine($"等共 {items.Count} 项新解锁", line);
            }
        }

        private void AddUnlockLine(string text, int line)
        {
            TextMeshProUGUI label = CreateText(_newUnlockListRoot, text, 21f, TextAlignmentOptions.Left);
            label.color = UnlockTextColor;
            label.enableAutoSizing = true;
            label.fontSizeMin = 14f;
            label.fontSizeMax = 21f;
            PlaceTopLeft(label.rectTransform, 0f, line * 28f, 1300f, 28f);
            _unlockObjects.Add(label.gameObject);
        }

        private static Color KindColor(string kind)
        {
            switch (kind)
            {
                case "evolution":
                case "awakening":
                    return GoldColor;
                case "exclusive":
                    return ExclusiveColor;
                case "cursed":
                    return CursedColor;
                case "equipment":
                    return EquipmentColor;
                case "overclock":
                    return OverclockColor;
                default:
                    return CommonColor;
            }
        }

        private static void ClearObjects(List<GameObject> objects)
        {
            for (int i = 0; i < objects.Count; i++)
            {
                GameObject go = objects[i];
                if (go == null) continue;
                go.SetActive(false);
                UnityEngine.Object.Destroy(go);
            }
            objects.Clear();
        }

        // —— 界面搭建 ——

        private void BuildUi(Transform canvasRoot)
        {
            Image backdrop = CreateImage(canvasRoot, "RunSummaryBackdrop", DimColor);
            _root = backdrop.rectTransform;
            PlaceStretch(_root);
            backdrop.raycastTarget = true;

            Image panel = CreateImage(_root, "RunSummaryPanel", PanelColor);
            panel.raycastTarget = true;
            PlaceCenter(panel.rectTransform, Vector2.zero, new Vector2(PanelWidth, PanelHeight));

            _titleText = CreateText(panel.transform, "旅程终结", 50f, TextAlignmentOptions.Center);
            PlaceTopCenter(_titleText.rectTransform, 0f, 24f, 1320f, 64f);

            _subtitleText = CreateText(panel.transform, string.Empty, 24f, TextAlignmentOptions.Center);
            _subtitleText.color = MutedColor;
            PlaceTopCenter(_subtitleText.rectTransform, 0f, 94f, 1320f, 34f);

            string[] statLabels = { "本局时长", "击杀敌人", "造成伤害", "最高单次直击", "击败 Boss", "获得晶币" };
            _statValues = new TextMeshProUGUI[StatCount];
            for (int i = 0; i < StatCount; i++)
            {
                int col = i % 3;
                int row = i / 3;
                float x = (col - 1) * 460f;
                float y = 146f + row * 104f;

                Image card = CreateImage(panel.transform, $"StatCard{i + 1}", CardColor);
                card.raycastTarget = false;
                PlaceTopCenter(card.rectTransform, x, y, 440f, 92f);

                TextMeshProUGUI label = CreateText(card.transform, statLabels[i], 19f, TextAlignmentOptions.Left);
                label.color = MutedColor;
                PlaceTopLeft(label.rectTransform, 18f, 8f, 404f, 26f);

                _statValues[i] = CreateText(card.transform, "0", 30f, TextAlignmentOptions.Left);
                PlaceTopLeft(_statValues[i].rectTransform, 18f, 36f, 404f, 46f);
                _statValues[i].enableAutoSizing = true;
                _statValues[i].fontSizeMin = 18f;
                _statValues[i].fontSizeMax = 30f;
            }

            TextMeshProUGUI recapHeader = CreateText(panel.transform, "构筑回顾", 26f, TextAlignmentOptions.Left);
            recapHeader.color = GoldColor;
            PlaceTopCenter(recapHeader.rectTransform, 0f, 362f, 1320f, 34f);

            _recapInfoText = CreateText(panel.transform, string.Empty, 24f, TextAlignmentOptions.TopLeft);
            PlaceTopCenter(_recapInfoText.rectTransform, 0f, 400f, 1320f, 68f);
            _recapInfoText.enableAutoSizing = true;
            _recapInfoText.fontSizeMin = 15f;
            _recapInfoText.fontSizeMax = 24f;

            var chipsGo = new GameObject("ChipsRoot", typeof(RectTransform));
            chipsGo.transform.SetParent(panel.transform, false);
            _chipsRoot = chipsGo.GetComponent<RectTransform>();
            PlaceTopCenter(_chipsRoot, 0f, 480f, 1320f, 150f);

            BuildNewUnlockArea(panel.transform);

            Button hubButton = BuildButton(panel.transform, "返回营地（R）", new Vector2(300f, 56f));
            PlaceTopCenter(hubButton.GetComponent<RectTransform>(), -166f, 902f, 300f, 56f);
            hubButton.onClick.AddListener(() => ReturnHubRequested?.Invoke());

            Button restartButton = BuildButton(panel.transform, "再来一局（T）", new Vector2(300f, 56f));
            PlaceTopCenter(restartButton.GetComponent<RectTransform>(), 166f, 902f, 300f, 56f);
            restartButton.onClick.AddListener(() => QuickRestartRequested?.Invoke());
        }

        private void BuildNewUnlockArea(Transform parent)
        {
            var areaGo = new GameObject("NewUnlockArea", typeof(RectTransform));
            areaGo.transform.SetParent(parent, false);
            RectTransform areaRect = areaGo.GetComponent<RectTransform>();
            PlaceTopCenter(areaRect, 0f, 650f, 1320f, 236f);

            TextMeshProUGUI header = CreateText(areaGo.transform, "本局新解锁", 26f, TextAlignmentOptions.Left);
            header.color = GoldColor;
            PlaceTopLeft(header.rectTransform, 0f, 0f, 1320f, 34f);

            var listGo = new GameObject("List", typeof(RectTransform));
            listGo.transform.SetParent(areaGo.transform, false);
            _newUnlockListRoot = listGo.GetComponent<RectTransform>();
            PlaceTopLeft(_newUnlockListRoot, 0f, 36f, 1320f, 196f);

            _newUnlockArea = areaGo;
        }

        private static Button BuildButton(Transform parent, string label, Vector2 size)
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

            TextMeshProUGUI text = CreateText(image.transform, label, 26f, TextAlignmentOptions.Center);
            PlaceStretch(text.rectTransform);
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
            var canvasGo = new GameObject("RunSummaryCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30;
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

        private static void PlaceTopCenter(RectTransform rect, float x, float yFromTop, float width, float height)
        {
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(x, -yFromTop);
            rect.sizeDelta = new Vector2(width, height);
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
    }
}
