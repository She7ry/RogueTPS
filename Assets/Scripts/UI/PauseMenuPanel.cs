using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RogueTPS.UI
{
    /// <summary>
    /// 暂停菜单面板：继续游戏、带着战果撤退回营地、立即再来一局。
    /// 纯代码 UGUI，独立 Canvas（sortingOrder 35）；Esc 键与 timeScale 由 GameDirector 统一管理。
    /// </summary>
    public sealed class PauseMenuPanel : MonoBehaviour
    {
        private const float PanelWidth = 560f;
        private const float PanelHeight = 472f;

        private static readonly Color DimColor = new Color(0.04f, 0.05f, 0.07f, 0.82f);
        private static readonly Color PanelColor = new Color(0.09f, 0.10f, 0.13f, 0.96f);
        private static readonly Color ButtonColor = new Color(0.16f, 0.18f, 0.22f, 0.96f);
        private static readonly Color TextColor = new Color(0.96f, 0.97f, 0.98f);
        private static readonly Color MutedColor = new Color(0.62f, 0.66f, 0.72f);

        /// <summary>点击「继续游戏」时触发。</summary>
        public event Action ResumeRequested;

        /// <summary>点击「带着战果撤退回营地」时触发。</summary>
        public event Action RetreatRequested;

        /// <summary>点击「立即再来一局」时触发。</summary>
        public event Action RestartRequested;

        /// <summary>面板当前是否显示。</summary>
        public bool IsOpen => _root != null && _root.gameObject.activeSelf;

        private RectTransform _root;
        private bool _built;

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

        /// <summary>显示暂停菜单。</summary>
        public void Show()
        {
            if (!_built) return;
            SetOpen(true);
        }

        /// <summary>隐藏暂停菜单。</summary>
        public void Hide()
        {
            if (!_built) return;
            SetOpen(false);
        }

        private void SetOpen(bool open)
        {
            if (_root != null) _root.gameObject.SetActive(open);
        }

        private void BuildUi(Transform canvasRoot)
        {
            // 半透明遮罩铺满屏幕并拦截点击，避免误触到底层界面。
            Image backdrop = CreateImage(canvasRoot, "PauseMenuBackdrop", DimColor);
            _root = backdrop.rectTransform;
            PlaceStretch(_root);
            backdrop.raycastTarget = true;

            Image panel = CreateImage(_root, "PauseMenuPanel", PanelColor);
            panel.raycastTarget = true;
            PlaceCenter(panel.rectTransform, Vector2.zero, new Vector2(PanelWidth, PanelHeight));

            TextMeshProUGUI title = CreateText(panel.transform, "暂停", 52f, TextAlignmentOptions.Center);
            PlaceTopCenter(title.rectTransform, 0f, 28f, 460f, 64f);

            Button resumeButton = BuildButton(panel.transform, "继续游戏", new Vector2(440f, 64f));
            PlaceTopCenter(resumeButton.GetComponent<RectTransform>(), 0f, 130f, 440f, 64f);
            resumeButton.onClick.AddListener(() => ResumeRequested?.Invoke());

            Button retreatButton = BuildButton(panel.transform, "带着战果撤退回营地", new Vector2(440f, 64f));
            PlaceTopCenter(retreatButton.GetComponent<RectTransform>(), 0f, 214f, 440f, 64f);
            retreatButton.onClick.AddListener(() => RetreatRequested?.Invoke());

            Button restartButton = BuildButton(panel.transform, "立即再来一局", new Vector2(440f, 64f));
            PlaceTopCenter(restartButton.GetComponent<RectTransform>(), 0f, 298f, 440f, 64f);
            restartButton.onClick.AddListener(() => RestartRequested?.Invoke());

            TextMeshProUGUI hint = CreateText(panel.transform, "按 Esc 可继续游戏", 20f, TextAlignmentOptions.Center);
            hint.color = MutedColor;
            PlaceTopCenter(hint.rectTransform, 0f, 396f, 440f, 30f);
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
            var canvasGo = new GameObject("PauseMenuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 35;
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
    }
}
