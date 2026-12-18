using RogueTPS.Enemies;
using RogueTPS.Waves;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RogueTPS.UI
{
    /// <summary>
    /// Boss 血条：独立组件，自己建一个 Canvas，只读 WaveSpawner 上的 Boss 数据。
    /// 不依赖也不修改 HudController；场景里挂在任意对象上即可（spawner 留空会自动找）。
    /// 文字只用 ASCII，避免依赖中文字体资产。
    /// </summary>
    public sealed class BossBar : MonoBehaviour
    {
        private static readonly Color BackgroundColor = new Color(0.08f, 0.08f, 0.1f, 0.85f);
        private static readonly Color FillColor = new Color(0.92f, 0.26f, 0.22f);
        private static readonly Color TextColor = new Color(0.96f, 0.97f, 0.98f);

        [SerializeField] private WaveSpawner spawner;
        [SerializeField] private string title = "BOSS";
        [SerializeField] private Vector2 barSize = new Vector2(720f, 26f);
        [SerializeField] private float topOffset = 150f;
        [SerializeField] private int sortingOrder = 11;

        private Image _fill;
        private TextMeshProUGUI _valueText;
        private GameObject _root;

        /// <summary>血条当前是否显示（Boss 在场且没死）。</summary>
        public bool IsVisible { get; private set; }

        /// <summary>当前显示的血量比例（0~1；Boss 不在场为 0）。</summary>
        public float Fraction { get; private set; }

        /// <summary>当前显示的 Boss（不在场为 null）。</summary>
        public EnemyHealth Boss { get; private set; }

        private void Awake()
        {
            if (spawner == null) spawner = FindObjectOfType<WaveSpawner>();
            Build();
            SetVisible(false);
        }

        private void Update()
        {
            if (spawner == null) spawner = FindObjectOfType<WaveSpawner>();

            Boss = spawner != null ? spawner.Boss : null;
            if (Boss == null)
            {
                Fraction = 0f;
                if (IsVisible) SetVisible(false);
                return;
            }

            float max = Boss.MaxHealth;
            Fraction = max > 0f ? Mathf.Clamp01(Boss.Health / max) : 0f;

            // 没有贴图的 Image 不支持 Filled 填充模式，所以直接改右锚点来缩短血条。
            RectTransform fill = _fill.rectTransform;
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(Fraction, 1f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;
            _valueText.text = $"{Mathf.CeilToInt(Boss.Health)} / {Mathf.CeilToInt(max)}";

            if (!IsVisible) SetVisible(true);
        }

        private void SetVisible(bool visible)
        {
            IsVisible = visible;
            if (_root != null) _root.SetActive(visible);
        }

        private void Build()
        {
            var canvasGo = new GameObject("BossBarCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _root = new GameObject("BossBar", typeof(RectTransform));
            _root.transform.SetParent(canvasGo.transform, false);
            float titleHeight = 36f;
            Place(_root.GetComponent<RectTransform>(),
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -topOffset), new Vector2(barSize.x, barSize.y + titleHeight));

            TextMeshProUGUI titleText = CreateText(_root.transform, title, 30f);
            Place(titleText.rectTransform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(0f, titleHeight));

            Image background = CreateImage(_root.transform, "Background", BackgroundColor);
            Place(background.rectTransform,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                Vector2.zero, new Vector2(0f, barSize.y));

            _fill = CreateImage(background.transform, "Fill", FillColor);
            Place(_fill.rectTransform, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);

            _valueText = CreateText(background.transform, "", 22f);
            Place(_valueText.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        }

        private static Image CreateImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static TextMeshProUGUI CreateText(Transform parent, string text, float size)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = TextColor;
            tmp.raycastTarget = false;
            tmp.enableWordWrapping = false;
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
