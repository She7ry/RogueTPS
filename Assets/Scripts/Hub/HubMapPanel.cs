using System;
using RogueTPS.Inputs;
using RogueTPS.Maps;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RogueTPS.Hub
{
    /// <summary>
    /// 营地里的「选择地图」面板：按 M 打开，列出从营地里可以直接进入的地图，点一项或按对应数字键，
    /// 就以那张图新开一局。面板只负责界面和把选择结果通知出去；打开期间关玩法输入、放开鼠标由 HubDirector 做。
    /// 配色、字号和 1920×1080 画布沿用天赋树面板。
    /// </summary>
    public sealed class HubMapPanel : MonoBehaviour
    {
        private const string TitleText = "选择地图";
        private const string HintText = "点击地图或按对应数字键进入 · 再按 M 关闭";
        private const string CloseLabel = "关闭（M）";
        private const float HeaderHeight = 140f;
        private const float BottomHeight = 104f;
        private const float EntryWidth = 660f;
        private const float EntryHeight = 76f;
        private const float EntrySpacing = 12f;

        private static readonly Color DimColor = new Color(0.04f, 0.05f, 0.07f, 0.9f);
        private static readonly Color PanelColor = new Color(0.09f, 0.10f, 0.13f, 0.96f);
        private static readonly Color ButtonColor = new Color(0.16f, 0.18f, 0.22f, 0.96f);
        private static readonly Color TextColor = new Color(0.96f, 0.97f, 0.98f);
        private static readonly Color MutedColor = new Color(0.62f, 0.66f, 0.72f);
        private static readonly Color GoldColor = new Color(1f, 0.84f, 0.35f);

        private static Vector2 Center => new Vector2(0.5f, 0.5f);

        /// <summary>玩家选定了一张地图：参数是它在地图列表里的下标（也就是本局的 MapIndex）。</summary>
        public event Action<int> MapChosen;

        /// <summary>面板当前是否打开。</summary>
        public bool IsOpen => _root != null && _root.gameObject.activeSelf;

        private string[] _titles = new string[0];
        private RectTransform _root;
        private bool _built;

        /// <summary>
        /// 搭建面板并登记可选地图（canvasRoot 为 null 时自建一个独立 Canvas）。maps 里的空项显示为 defaultTitle。
        /// 搭好后默认收起，用 Toggle / Open / Close 控制。
        /// </summary>
        public void Initialize(Transform canvasRoot, MapDefinition[] maps, string defaultTitle)
        {
            if (_built) return;
            _built = true;

            int count = maps != null ? maps.Length : 0;
            _titles = new string[count];
            for (int i = 0; i < count; i++)
            {
                _titles[i] = maps[i] != null ? maps[i].title : defaultTitle;
            }

            Transform root = canvasRoot != null ? canvasRoot : CreateOwnCanvas();
            BuildUi(root);
            SetOpen(false);
        }

        public void Toggle()
        {
            if (!_built) return;
            SetOpen(!IsOpen);
        }

        public void Open()
        {
            if (!_built) return;
            SetOpen(true);
        }

        public void Close()
        {
            if (!_built) return;
            SetOpen(false);
        }

        /// <summary>选定第 index 张地图：收起面板并通知 HubDirector。面板没打开或下标越界时不做任何事。</summary>
        public void Choose(int index)
        {
            if (!IsOpen || index < 0 || index >= _titles.Length) return;
            Close();
            MapChosen?.Invoke(index);
        }

        private void SetOpen(bool open)
        {
            if (_root == null) return;
            _root.gameObject.SetActive(open);
        }

        private void Update()
        {
            if (!IsOpen) return;
            int number = GameInput.ReadNumberKeyPressed();
            if (number > 0) Choose(number - 1);
        }

        // —— 界面搭建 ——

        private void BuildUi(Transform canvasRoot)
        {
            // 半透明遮罩铺满屏幕，点空白处关闭面板。
            Image backdrop = CreateImage(canvasRoot, "MapPanelBackdrop", DimColor);
            Place(backdrop.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            backdrop.raycastTarget = true;
            Button backdropButton = backdrop.gameObject.AddComponent<Button>();
            backdropButton.transition = Selectable.Transition.None;
            backdropButton.onClick.AddListener(Close);
            _root = backdrop.rectTransform;

            float listHeight = _titles.Length * EntryHeight + Mathf.Max(0, _titles.Length - 1) * EntrySpacing;
            Image panel = CreateImage(_root, "MapPanel", PanelColor);
            Place(panel.rectTransform, Center, Center, Center, Vector2.zero, new Vector2(760f, HeaderHeight + listHeight + BottomHeight));
            panel.raycastTarget = true;

            TextMeshProUGUI title = CreateText(panel.transform, TitleText, 44f, TextAlignmentOptions.Center);
            Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(0f, 64f));

            TextMeshProUGUI hint = CreateText(panel.transform, HintText, 24f, TextAlignmentOptions.Center);
            hint.color = MutedColor;
            Place(hint.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -96f), new Vector2(0f, 36f));

            for (int i = 0; i < _titles.Length; i++)
            {
                BuildEntry(panel.transform, i);
            }

            Button closeButton = BuildButton(panel.transform, CloseLabel, new Vector2(240f, 52f));
            RectTransform closeRect = closeButton.GetComponent<RectTransform>();
            Place(closeRect, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(240f, 52f));
            closeButton.onClick.AddListener(Close);
        }

            private void BuildEntry(Transform parent, int index)
        {
            Button button = BuildButton(parent, string.Empty, new Vector2(EntryWidth, EntryHeight));
            RectTransform rect = button.GetComponent<RectTransform>();
            Place(rect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -(HeaderHeight + index * (EntryHeight + EntrySpacing))), new Vector2(EntryWidth, EntryHeight));
            int captured = index;
            button.onClick.AddListener(() => Choose(captured));

            // 左侧金色数字 = 对应的数字键；右侧是「第几张 · 地图名」。
            TextMeshProUGUI numberText = CreateText(rect, (index + 1).ToString(), 34f, TextAlignmentOptions.Center);
            numberText.color = GoldColor;
            Place(numberText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(60f, 0f));

            TextMeshProUGUI nameText = CreateText(rect, "第 " + (index + 1) + " 张 · " + _titles[index], 32f, TextAlignmentOptions.Left);
            Place(nameText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(96f, 0f), new Vector2(EntryWidth - 116f, 0f));
        }

        private static Button BuildButton(Transform parent, string label, Vector2 size)
        {
            Image image = CreateImage(parent, "Button", ButtonColor);
            image.raycastTarget = true;
            Place(image.rectTransform, Center, Center, Center, Vector2.zero, size);

            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.35f, 1.35f, 1.35f, 1f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            button.colors = colors;

            if (!string.IsNullOrEmpty(label))
            {
                TextMeshProUGUI text = CreateText(image.transform, label, 28f, TextAlignmentOptions.Center);
                Place(text.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            }
            return button;
        }

        private static Transform CreateOwnCanvas()
        {
            if (UnityEngine.Object.FindObjectOfType<EventSystem>() == null)
            {
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            }
            var canvasGo = new GameObject("MapCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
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
