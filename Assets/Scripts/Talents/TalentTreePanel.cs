using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RogueTPS.Talents
{
    /// <summary>
    /// 天赋树面板：全部用代码搭出的 UGUI。左/中三列分支（火力 / 生存 / 运气）各 5 个方块节点自上而下连线，
    /// 右侧是选中节点的等级与当前/下一级描述，底部是「重置天赋」与「关闭（Tab）」。
    /// 面板本身不管输入开关与鼠标锁定，由打开它的人（HubDirector）负责。
    /// </summary>
    public sealed class TalentTreePanel : MonoBehaviour
    {
        private const int NodesPerBranch = 5;
        private const float ColumnX = -780f;
        private const float ColumnSpacing = 340f;
        private const float FirstNodeY = 200f;
        private const float NodeSpacing = 118f;
        private const string ResetLabel = "重置天赋";
        private const string ResetConfirmLabel = "再点一次确认重置";

        private static readonly Color DimColor = new Color(0.04f, 0.05f, 0.07f, 0.9f);
        private static readonly Color PanelColor = new Color(0.09f, 0.10f, 0.13f, 0.96f);
        private static readonly Color ButtonColor = new Color(0.16f, 0.18f, 0.22f, 0.96f);
        private static readonly Color NodeLockedColor = new Color(0.18f, 0.19f, 0.22f, 0.6f);
        private static readonly Color TextColor = new Color(0.96f, 0.97f, 0.98f);
        private static readonly Color MutedColor = new Color(0.62f, 0.66f, 0.72f);
        private static readonly Color GoldColor = new Color(1f, 0.84f, 0.35f);
        private static readonly Color WarnColor = new Color(0.95f, 0.45f, 0.40f);
        private static readonly Color[] BranchColors =
        {
            new Color(0.95f, 0.42f, 0.32f), // 火力
            new Color(0.35f, 0.80f, 0.50f), // 生存
            new Color(0.60f, 0.52f, 1f),    // 运气
        };

        /// <summary>一格节点的界面引用。</summary>
        private sealed class NodeView
        {
            public readonly TalentNode Node;
            public readonly Image Background;
            public readonly Outline Outline;
            public readonly Button Button;
            public readonly TextMeshProUGUI Label;
            public readonly TextMeshProUGUI RankText;

            public NodeView(TalentNode node, Image background, Outline outline, Button button,
                TextMeshProUGUI label, TextMeshProUGUI rankText)
            {
                Node = node;
                Background = background;
                Outline = outline;
                Button = button;
                Label = label;
                RankText = rankText;
            }
        }

        /// <summary>最近一次 Initialize 的面板（Hub 可取用；没有则为 null）。</summary>
        public static TalentTreePanel Instance { get; private set; }

        public bool IsOpen => _open;

        private readonly List<NodeView> _nodeViews = new List<NodeView>();
        private RectTransform _root;
        private TextMeshProUGUI _pointsText;
        private TextMeshProUGUI _detailTitle;
        private TextMeshProUGUI _detailRank;
        private TextMeshProUGUI _currentDesc;
        private TextMeshProUGUI _nextDesc;
        private TextMeshProUGUI _requireText;
        private TextMeshProUGUI _resetLabel;
        private TalentNode _selected;
        private bool _built;
        private bool _open;
        private float _resetConfirmUntil;

        /// <summary>
        /// 在指定 Canvas 下搭建面板（canvasRoot 为 null 时自建一个独立 Canvas）。
        /// 搭好后默认收起，后续用 Toggle / Open / Close 控制。
        /// </summary>
        public void Initialize(Transform canvasRoot)
        {
            Instance = this;
            if (_built) return;
            _built = true;
            EnsureEventSystem();
            Transform root = canvasRoot != null ? canvasRoot : CreateOwnCanvas();
            BuildUi(root);
            TalentTree.Changed += Refresh;
            SetOpen(false);
        }

        public void Toggle()
        {
            if (!_built) return;
            SetOpen(!_open);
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

        private void SetOpen(bool open)
        {
            _open = open;
            if (_root != null) _root.gameObject.SetActive(open);
            if (open)
            {
                _resetConfirmUntil = 0f;
                if (_resetLabel != null) _resetLabel.text = ResetLabel;
                Refresh();
            }
        }

        private void OnDestroy()
        {
            TalentTree.Changed -= Refresh;
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            // 重置的二次确认过了 2.5 秒没再点就恢复按钮文字。
            if (_resetConfirmUntil > 0f && Time.unscaledTime >= _resetConfirmUntil)
            {
                _resetConfirmUntil = 0f;
                if (_resetLabel != null) _resetLabel.text = ResetLabel;
            }
        }

        private void OnResetClicked()
        {
            if (Time.unscaledTime < _resetConfirmUntil)
            {
                _resetConfirmUntil = 0f;
                _resetLabel.text = ResetLabel;
                TalentTree.ResetAll();
                return;
            }

            _resetConfirmUntil = Time.unscaledTime + 2.5f;
            _resetLabel.text = ResetConfirmLabel;
        }

        private void Select(TalentNode node)
        {
            if (node == null || _selected == node) return;
            _selected = node;
            RefreshDetail();
        }

        /// <summary>按存档刷新点数、节点外观与右侧详情；TalentTree.Changed 时自动调用。</summary>
        private void Refresh()
        {
            if (!_built || _root == null) return;

            int points = TalentTree.Points;
            _pointsText.text = $"可用点数：{points}";
            _pointsText.color = points > 0 ? GoldColor : MutedColor;

            for (int i = 0; i < _nodeViews.Count; i++) RefreshNode(_nodeViews[i]);
            RefreshDetail();
        }

        private void RefreshNode(NodeView view)
        {
            TalentNode node = view.Node;
            int rank = TalentTree.GetRank(node.Id);
            bool maxed = rank >= node.MaxRank;
            bool canSpend = TalentTree.CanSpend(node.Id);
            Color branch = BranchColor(node.Branch);

            view.RankText.text = $"{rank}/{node.MaxRank}";
            if (maxed)
            {
                // 已满级：类别色底 + 金色描边。
                view.Background.color = Color.Lerp(PanelColor, branch, 0.55f);
                view.Outline.enabled = true;
                view.Label.color = TextColor;
                view.RankText.color = GoldColor;
            }
            else if (canSpend)
            {
                // 可点：类别色亮底。
                view.Background.color = Color.Lerp(PanelColor, branch, 0.36f);
                view.Outline.enabled = false;
                view.Label.color = TextColor;
                view.RankText.color = TextColor;
            }
            else
            {
                // 前置未满足、点数不够或已无更高级：灰色半透明。
                view.Background.color = NodeLockedColor;
                view.Outline.enabled = false;
                Color dim = new Color(MutedColor.r, MutedColor.g, MutedColor.b, 0.72f);
                view.Label.color = dim;
                view.RankText.color = dim;
            }
            view.Button.interactable = canSpend;
        }

        private void RefreshDetail()
        {
            if (_nodeViews.Count == 0) return;
            if (_selected == null) _selected = _nodeViews[0].Node;

            TalentNode node = _selected;
            int rank = TalentTree.GetRank(node.Id);
            bool maxed = rank >= node.MaxRank;

            _detailTitle.text = node.Title;
            _detailTitle.color = BranchColor(node.Branch);
            _detailRank.text = maxed ? $"已满级（{rank}/{node.MaxRank}）" : $"等级 {rank} / {node.MaxRank}";
            _currentDesc.text = node.Description(rank);
            _nextDesc.text = maxed ? "已达到最高等级。" : node.Description(rank + 1);

            if (string.IsNullOrEmpty(node.RequiresId))
            {
                _requireText.text = string.Empty;
                return;
            }

            TalentNode requires = TalentTree.FindNode(node.RequiresId);
            string requiresTitle = requires != null ? requires.Title : node.RequiresId;
            bool met = TalentTree.GetRank(node.RequiresId) > 0;
            _requireText.text = met
                ? $"前置：{requiresTitle}（已满足）"
                : $"前置：{requiresTitle}（未满足）";
            _requireText.color = met ? MutedColor : WarnColor;
        }

        private void BuildUi(Transform canvasRoot)
        {
            var rootGo = new GameObject("TalentTreePanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            rootGo.transform.SetParent(canvasRoot, false);
            _root = rootGo.GetComponent<RectTransform>();
            Place(_root, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);

            Image dim = rootGo.GetComponent<Image>();
            dim.color = DimColor;
            dim.raycastTarget = true;

            TextMeshProUGUI title = CreateText(_root, "天赋树", 52f, TextAlignmentOptions.Left);
            Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(64f, -24f), new Vector2(500f, 68f));

            _pointsText = CreateText(_root, "可用点数：0", 36f, TextAlignmentOptions.Right);
            Place(_pointsText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-64f, -24f), new Vector2(560f, 68f));

            BuildBranches();
            BuildDetailPanel();
            BuildBottomButtons();
        }

        private void BuildBranches()
        {
            for (int branch = 0; branch < TalentTree.BranchCount; branch++)
            {
                var columnGo = new GameObject($"Branch{branch}", typeof(RectTransform));
                columnGo.transform.SetParent(_root, false);
                RectTransform column = columnGo.GetComponent<RectTransform>();
                Place(column, Center, Center, Center, new Vector2(ColumnX + branch * ColumnSpacing, 0f), new Vector2(300f, 640f));

                TextMeshProUGUI header = CreateText(column, TalentTree.BranchTitle(branch), 34f, TextAlignmentOptions.Center);
                header.color = BranchColor(branch);
                Place(header.rectTransform, Center, Center, Center, new Vector2(0f, 284f), new Vector2(300f, 48f));

                for (int i = 0; i < NodesPerBranch; i++)
                {
                    int nodeIndex = branch * NodesPerBranch + i;
                    if (nodeIndex >= TalentTree.Nodes.Count) break;
                    TalentNode node = TalentTree.Nodes[nodeIndex];
                    float y = FirstNodeY - i * NodeSpacing;

                    if (i > 0)
                    {
                        Color linkColor = BranchColor(branch);
                        linkColor.a = 0.4f;
                        Image link = CreateImage(column, "Link", linkColor);
                        link.raycastTarget = false;
                        Place(link.rectTransform, Center, Center, Center, new Vector2(0f, y + NodeSpacing * 0.5f), new Vector2(6f, NodeSpacing));
                    }

                    CreateNode(column, node, y);
                }
            }
        }

        private void CreateNode(Transform parent, TalentNode node, float y)
        {
            var go = new GameObject($"Node_{node.Id}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Outline), typeof(Button));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            Place(rect, Center, Center, Center, new Vector2(0f, y), new Vector2(280f, 88f));

            var background = go.GetComponent<Image>();
            background.color = NodeLockedColor;
            background.raycastTarget = true;

            var outline = go.GetComponent<Outline>();
            outline.effectColor = GoldColor;
            outline.effectDistance = new Vector2(3f, -3f);
            outline.enabled = false;

            var button = go.GetComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                Select(node);
                TalentTree.Spend(node.Id);
            });

            // 鼠标悬停就切到该节点的详情（点击只负责升级，不一定能点）。
            var trigger = go.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => Select(node));
            trigger.triggers.Add(enter);

            TextMeshProUGUI label = CreateText(go.transform, node.Title, 26f, TextAlignmentOptions.Center);
            Place(label.rectTransform, Center, Center, Center, new Vector2(0f, 13f), new Vector2(256f, 40f));

            TextMeshProUGUI rankText = CreateText(go.transform, "", 20f, TextAlignmentOptions.Center);
            rankText.color = MutedColor;
            Place(rankText.rectTransform, Center, Center, Center, new Vector2(0f, -22f), new Vector2(256f, 30f));

            _nodeViews.Add(new NodeView(node, background, outline, button, label, rankText));
        }

        private void BuildDetailPanel()
        {
            Image detail = CreateImage(_root, "Detail", PanelColor);
            Place(detail.rectTransform, Center, Center, Center, new Vector2(500f, -10f), new Vector2(860f, 640f));
            detail.raycastTarget = false;

            _detailTitle = CreateText(detail.transform, "", 40f, TextAlignmentOptions.Left);
            Place(_detailTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(36f, -28f), new Vector2(788f, 56f));

            _detailRank = CreateText(detail.transform, "", 24f, TextAlignmentOptions.Left);
            _detailRank.color = MutedColor;
            Place(_detailRank.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(36f, -86f), new Vector2(788f, 34f));

            Image divider = CreateImage(detail.transform, "Divider", new Color(1f, 1f, 1f, 0.12f));
            divider.raycastTarget = false;
            Place(divider.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(36f, -128f), new Vector2(788f, 2f));

            TextMeshProUGUI currentLabel = CreateText(detail.transform, "当前等级", 22f, TextAlignmentOptions.Left);
            currentLabel.color = MutedColor;
            Place(currentLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(36f, -148f), new Vector2(788f, 32f));

            _currentDesc = CreateText(detail.transform, "", 26f, TextAlignmentOptions.TopLeft);
            Place(_currentDesc.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(36f, -184f), new Vector2(788f, 96f));

            TextMeshProUGUI nextLabel = CreateText(detail.transform, "下一等级", 22f, TextAlignmentOptions.Left);
            nextLabel.color = MutedColor;
            Place(nextLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(36f, -298f), new Vector2(788f, 32f));

            _nextDesc = CreateText(detail.transform, "", 26f, TextAlignmentOptions.TopLeft);
            Place(_nextDesc.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(36f, -334f), new Vector2(788f, 120f));

            _requireText = CreateText(detail.transform, "", 24f, TextAlignmentOptions.TopLeft);
            Place(_requireText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(36f, -490f), new Vector2(788f, 80f));
        }

        private void BuildBottomButtons()
        {
            CreateBottomButton("ResetButton", ResetLabel, -150f, out _resetLabel, OnResetClicked);
            CreateBottomButton("CloseButton", "关闭（Tab）", 150f, out TextMeshProUGUI _, Close);
        }

        private void CreateBottomButton(string name, string text, float x, out TextMeshProUGUI label, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.transform.SetParent(_root, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            Place(rect, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(x, 36f), new Vector2(260f, 64f));

            var image = go.GetComponent<Image>();
            image.color = ButtonColor;

            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);

            label = CreateText(go.transform, text, 28f, TextAlignmentOptions.Center);
            Place(label.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
        }

        private static Color BranchColor(int branch)
        {
            if (branch < 0 || branch >= BranchColors.Length) return TextColor;
            return BranchColors[branch];
        }

        private static void EnsureEventSystem()
        {
            if (FindObjectOfType<EventSystem>() != null) return;
            // 输入用的是旧版 Input Manager，所以界面点击也走旧版输入模块。
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        private static Transform CreateOwnCanvas()
        {
            var canvasGo = new GameObject("TalentCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }
    }
}
