using System.Collections.Generic;
using RogueTPS.Enemies;
using RogueTPS.Game;
using RogueTPS.Maps;
using RogueTPS.Waves;
using UnityEngine;
using UnityEngine.UI;

namespace RogueTPS.UI
{
    /// <summary>
    /// 屏幕左上角的实时小地图（仅迷宫地图显示）：
    /// 半透明深紫面板 + 青绿霓虹描边；整张迷宫按比例缩放、北朝上固定。
    /// 迷雾只保留玩家揭开过的格子，路面格显示、相邻墙体格随之显示；玩家箭头每帧更新，
    /// 揭开与敌人/入口标记按 10 Hz 节流。第 1、2 章没有 MazeGrid，面板隐藏。
    /// </summary>
    public sealed class MinimapHud : MonoBehaviour
    {
        private const float PanelSize = 300f;
        private const float PanelOffset = 24f;
        /// <summary>边框厚度：一张比面板大 2×BorderThickness 的青绿 Image 垫在面板后面。</summary>
        private const float BorderThickness = 2f;
        private const float CellPadding = 6f;
        private const float UpdateInterval = 0.1f;
        private const int FogRadius = 3;

        internal static readonly Color PanelColor = new Color(0.06f, 0.05f, 0.10f, 1f);
        internal static readonly Color AccentColor = new Color(0.098f, 0.890f, 0.761f, 0.95f); // #19E3C2 青绿霓虹
        internal static readonly Color RevealedFloorColor = new Color(0.22f, 0.18f, 0.38f, 0.92f);
        internal static readonly Color VisitedFloorColor = new Color(0.40f, 0.34f, 0.64f, 1f);
        /// <summary>Boss 房格子揭开后的紫红填色，和普通路面区分。</summary>
        internal static readonly Color BossRoomColor = new Color(0.62f, 0.18f, 0.48f, 1f);
        internal static readonly Color WallColor = new Color(0.10f, 0.62f, 0.58f, 0.95f);
        internal static readonly Color EnemyColor = new Color(1f, 0.24f, 0.22f, 1f);
        internal static readonly Color ExitColor = new Color(1f, 0.694f, 0.231f, 1f);
        internal static readonly Color PlayerColor = new Color(0.10f, 0.95f, 0.82f, 1f);

        private GameObject _panel;
        private GameObject _frame;
        private MinimapCellsGraphic _cells;
        private MinimapMarkersGraphic _markers;
        private MinimapPlayerGraphic _playerArrow;
        private MazeGrid _grid;
        private byte[] _cellState;
        private Vector2Int _lastCell;
        private bool _hasLastCell;
        private int _lastWalkableCount = -1;
        private MapExit _exit;
        private float _timer;
        private bool _panelVisible;

        /// <summary>由 HudController 在 BuildUi 末尾调用一次：搭面板、格子层、标记层和玩家箭头。</summary>
        public void Initialize(Transform canvasRoot)
        {
            if (_panel != null) return;
            if (canvasRoot != null) transform.SetParent(canvasRoot, false);

            RectTransform holder = transform as RectTransform;
            if (holder != null)
            {
                holder.anchorMin = Vector2.zero;
                holder.anchorMax = Vector2.one;
                holder.offsetMin = Vector2.zero;
                holder.offsetMax = Vector2.zero;
                holder.pivot = new Vector2(0.5f, 0.5f);
            }

            // 边框 = 青绿 Image 做父物体，深色面板做它的子物体并内缩 BorderThickness：子物体一定画在父物体之后，
            // 顺序不会反。不用 Outline：Outline 是复制 4 份偏移顶点画出来的，对没有透明边的实心 Image
            // 会把整个面板盖成描边色（实测整块变青绿）。
            _frame = new GameObject("MinimapFrame", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            _frame.transform.SetParent(transform, false);
            RectTransform frameRect = _frame.GetComponent<RectTransform>();
            frameRect.anchorMin = new Vector2(0f, 1f);
            frameRect.anchorMax = new Vector2(0f, 1f);
            frameRect.pivot = new Vector2(0f, 1f);
            frameRect.anchoredPosition = new Vector2(PanelOffset - BorderThickness, -(PanelOffset - BorderThickness));
            frameRect.sizeDelta = new Vector2(PanelSize + BorderThickness * 2f, PanelSize + BorderThickness * 2f);
            frameRect.localScale = Vector3.one;
            Image frameImage = _frame.GetComponent<Image>();
            frameImage.color = AccentColor;
            frameImage.raycastTarget = false;

            _panel = new GameObject("MinimapPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            _panel.transform.SetParent(_frame.transform, false);
            RectTransform panelRect = _panel.GetComponent<RectTransform>();
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.one;
            panelRect.offsetMin = new Vector2(BorderThickness, BorderThickness);
            panelRect.offsetMax = new Vector2(-BorderThickness, -BorderThickness);
            panelRect.localScale = Vector3.one;

            Image background = _panel.GetComponent<Image>();
            background.color = PanelColor;
            background.raycastTarget = false;

            _cells = CreateGraphic<MinimapCellsGraphic>("Cells", _panel.transform);
            _markers = CreateGraphic<MinimapMarkersGraphic>("Markers", _panel.transform);
            _playerArrow = CreateGraphic<MinimapPlayerGraphic>("PlayerArrow", _panel.transform);

            // 先隐藏：第 1、2 章没有迷宫，等 LateUpdate 发现 MazeGrid.Current 再显示。
            _panelVisible = false;
            SetVisible(false);
        }

        private void SetVisible(bool visible)
        {
            if (_panel != null) _panel.SetActive(visible);
            if (_frame != null) _frame.SetActive(visible);
        }

        private void LateUpdate()
        {
            if (_panel == null) return;
            MazeGrid grid = MazeGrid.Current;
            if (grid == null)
            {
                Hide();
                return;
            }

            if (!_panelVisible)
            {
                _panelVisible = true;
                SetVisible(true);
            }
            if (!ReferenceEquals(_grid, grid)) BindGrid(grid);

            _timer -= Time.unscaledDeltaTime;
            if (_timer <= 0f)
            {
                _timer = UpdateInterval;
                UpdateTick(grid);
            }
            UpdateArrow(grid);
        }

        private void Hide()
        {
            if (_panelVisible)
            {
                _panelVisible = false;
                SetVisible(false);
            }
            _grid = null;
            _cellState = null;
            _exit = null;
            _hasLastCell = false;
        }

        /// <summary>迷宫里换了新的一局/新地图：重置迷雾并重新绑定格子层。</summary>
        private void BindGrid(MazeGrid grid)
        {
            _grid = grid;
            _cellState = new byte[grid.Columns * grid.Rows];
            _hasLastCell = false;
            _lastWalkableCount = -1;
            _exit = null;
            _timer = 0f;
            _cells.Bind(grid, _cellState);
            _markers.EnemyPoints.Clear();
            _markers.ShowExit = false;
            _markers.SetVerticesDirty();
        }

        /// <summary>10 Hz：揭开玩家周围格子，刷新敌人红点与入口菱形。</summary>
        private void UpdateTick(MazeGrid grid)
        {
            GameDirector game = GameDirector.Instance;
            Transform player = game != null ? game.PlayerTransform : null;

            if (player != null)
            {
                Vector3 position = player.position;
                // E5 隐藏裂缝墙打爆后 WalkableCount 变化：强制按当前位置重揭一次迷雾（新开的密室立刻出现在小地图）。
                if (grid.WalkableCount != _lastWalkableCount)
                {
                    _lastWalkableCount = grid.WalkableCount;
                    _hasLastCell = false;
                }
                Vector2Int cell = grid.WorldToCell(position);
                if (!grid.IsWalkable(cell.x, cell.y)) cell = grid.WorldToCell(grid.NearestWalkable(position));
                if (!_hasLastCell || cell != _lastCell)
                {
                    _lastCell = cell;
                    _hasLastCell = true;
                    RevealAround(grid, cell);
                }
            }

            _markers.EnemyPoints.Clear();
            if (game != null && game.Spawner != null)
            {
                WaveSpawner spawner = game.Spawner;
                for (int i = 0; i < spawner.Alive; i++)
                {
                    EnemyHealth enemy = spawner.GetAlive(i);
                    if (enemy == null || enemy.IsDead) continue;
                    Vector3 position = enemy.transform.position;
                    Vector2Int cell = grid.WorldToCell(position);

                    // 只画已经揭开的格子里的敌人：未探索区域的红点会直接暴露敌人位置，破坏迷雾探索感。
                    if (!grid.InBounds(cell.x, cell.y)) continue;
                    if (_cellState[cell.x + cell.y * grid.Columns] == 0) continue;
                    _markers.EnemyPoints.Add(WorldToLocal(grid, _markers.rectTransform, position));
                }
            }

            bool showExit = false;
            Vector2 exitPoint = Vector2.zero;
            if (game != null && game.CurrentPhase == GameDirector.Phase.ExitOpen)
            {
                if (_exit == null) _exit = FindObjectOfType<MapExit>();
                if (_exit != null)
                {
                    showExit = true;
                    exitPoint = WorldToLocal(grid, _markers.rectTransform, _exit.transform.position);
                }
            }
            _markers.ShowExit = showExit;
            _markers.ExitPoint = exitPoint;
            _markers.SetVerticesDirty();
        }

        /// <summary>
        /// 揭开以 center 为中心、切比雪夫半径 FogRadius 的路面格；刚揭开记为 1，玩家脚下记为 2（更亮）。
        /// 只有揭开状态真正变化时才标脏格子层，避免每帧重建顶点。
        /// </summary>
        private void RevealAround(MazeGrid grid, Vector2Int center)
        {
            bool changed = false;
            for (int dz = -FogRadius; dz <= FogRadius; dz++)
            {
                for (int dx = -FogRadius; dx <= FogRadius; dx++)
                {
                    int cx = center.x + dx;
                    int cz = center.y + dz;
                    if (!grid.IsWalkable(cx, cz)) continue;
                    int index = cx + cz * grid.Columns;
                    if (_cellState[index] == 0)
                    {
                        _cellState[index] = 1;
                        changed = true;
                    }
                }
            }
            if (grid.IsWalkable(center.x, center.y))
            {
                int index = center.x + center.y * grid.Columns;
                if (_cellState[index] != 2)
                {
                    _cellState[index] = 2;
                    changed = true;
                }
            }
            if (changed) _cells.SetVerticesDirty();
        }

        private void UpdateArrow(MazeGrid grid)
        {
            GameDirector game = GameDirector.Instance;
            Transform player = game != null ? game.PlayerTransform : null;
            if (player == null)
            {
                if (_playerArrow.enabled) _playerArrow.enabled = false;
                return;
            }
            if (!_playerArrow.enabled) _playerArrow.enabled = true;

            Vector2 local = WorldToLocal(grid, _playerArrow.rectTransform, player.position);
            Vector3 forward = player.forward;
            // 地图上 X 向右、Z 向上；玩家朝向角从正北（+Z）顺时针量，Unity 的 Z 旋转逆时针为正，所以取负。
            float angle = -Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            _playerArrow.SetPose(local, angle);
            _playerArrow.SetVerticesDirty();
        }

        /// <summary>一格在面板里占多少像素：整张网格（留 CellPadding 边距）等比缩放、居中。</summary>
        internal static float GridScale(MazeGrid grid, RectTransform rect)
        {
            Rect r = rect.rect;
            float width = Mathf.Max(1f, r.width - CellPadding * 2f);
            float height = Mathf.Max(1f, r.height - CellPadding * 2f);
            return Mathf.Min(width / grid.Columns, height / grid.Rows);
        }

        /// <summary>世界坐标 → 面板局部坐标（左下角为 (0,0)）：世界 X 向右，世界 Z 向上（北朝上固定）。</summary>
        internal static Vector2 WorldToLocal(MazeGrid grid, RectTransform rect, Vector3 world)
        {
            float scale = GridScale(grid, rect);
            Rect r = rect.rect;
            float offsetX = (r.width - grid.Columns * scale) * 0.5f;
            float offsetY = (r.height - grid.Rows * scale) * 0.5f;
            float gx = (world.x - grid.Origin.x) / grid.CellSize + 0.5f;
            float gz = (world.z - grid.Origin.z) / grid.CellSize + 0.5f;
            return new Vector2(offsetX + gx * scale, offsetY + gz * scale);
        }

        internal static void AddQuad(VertexHelper vh, float x0, float y0, float x1, float y1, Color color)
        {
            int start = vh.currentVertCount;
            UIVertex vertex = UIVertex.simpleVert;
            vertex.color = color;

            vertex.position = new Vector3(x0, y0, 0f);
            vh.AddVert(vertex);
            vertex.position = new Vector3(x0, y1, 0f);
            vh.AddVert(vertex);
            vertex.position = new Vector3(x1, y1, 0f);
            vh.AddVert(vertex);
            vertex.position = new Vector3(x1, y0, 0f);
            vh.AddVert(vertex);

            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }

        private static T CreateGraphic<T>(string name, Transform parent) where T : Graphic
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            // 枢轴放左下角：这样 rectTransform.rect 以左下角为原点（0..宽 / 0..高），
            // 和 OnPopulateMesh / WorldToLocal 里按左下角原点算出的格子坐标一致；居中枢轴会把整张图偏移半个面板、画到屏幕外。
            rect.pivot = Vector2.zero;
            T graphic = go.AddComponent<T>();
            graphic.raycastTarget = false;
            return graphic;
        }
    }

    /// <summary>
    /// 格子层：一个 Graphic 生成所有已揭开路面格 + 相邻墙体格，不用每格一个 Image。
    /// 只有 RevealAround 改变状态时才 SetVerticesDirty，平时不重建。墙体格在 8 邻域内
    /// 有已揭开路面格时显示（含对角，轮廓不留缺口）。
    /// </summary>
    internal sealed class MinimapCellsGraphic : MaskableGraphic
    {
        private const float CellGap = 1f;

        private MazeGrid _grid;
        private byte[] _state;

        public void Bind(MazeGrid grid, byte[] state)
        {
            _grid = grid;
            _state = state;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_grid == null || _state == null) return;

            RectTransform rect = rectTransform;
            Rect r = rect.rect;
            float scale = MinimapHud.GridScale(_grid, rect);
            float offsetX = (r.width - _grid.Columns * scale) * 0.5f;
            float offsetY = (r.height - _grid.Rows * scale) * 0.5f;
            float inset = CellGap * 0.5f;

            for (int cz = 0; cz < _grid.Rows; cz++)
            {
                for (int cx = 0; cx < _grid.Columns; cx++)
                {
                    int index = cx + cz * _grid.Columns;
                    byte state = _state[index];
                    float x0 = offsetX + cx * scale + inset;
                    float x1 = offsetX + (cx + 1) * scale - inset;
                    float y0 = offsetY + cz * scale + inset;
                    float y1 = offsetY + (cz + 1) * scale - inset;

                    if (_grid.IsWalkable(cx, cz))
                    {
                        if (state == 0) continue;
                        Color color = _grid.IsBossRoom(cx, cz)
                            ? MinimapHud.BossRoomColor
                            : state >= 2 ? MinimapHud.VisitedFloorColor : MinimapHud.RevealedFloorColor;
                        MinimapHud.AddQuad(vh, x0, y0, x1, y1, color);
                    }
                    else
                    {
                        if (!HasRevealedNeighbor(cx, cz)) continue;
                        MinimapHud.AddQuad(vh, x0, y0, x1, y1, MinimapHud.WallColor);
                    }
                }
            }
        }

        private bool HasRevealedNeighbor(int cx, int cz)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int nx = cx + dx;
                    int nz = cz + dz;
                    if (!_grid.IsWalkable(nx, nz)) continue;
                    if (_state[nx + nz * _grid.Columns] != 0) return true;
                }
            }
            return false;
        }
    }

    /// <summary>标记层：已揭开区域里的敌人红点 + ExitOpen 阶段的入口琥珀菱形，10 Hz 整体重建。</summary>
    internal sealed class MinimapMarkersGraphic : MaskableGraphic
    {
        private const float EnemyHalfSize = 2.5f;
        private const float ExitRadius = 6f;

        public readonly List<Vector2> EnemyPoints = new List<Vector2>(16);
        public bool ShowExit;
        public Vector2 ExitPoint;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();

            for (int i = 0; i < EnemyPoints.Count; i++)
            {
                Vector2 p = EnemyPoints[i];
                MinimapHud.AddQuad(vh, p.x - EnemyHalfSize, p.y - EnemyHalfSize, p.x + EnemyHalfSize, p.y + EnemyHalfSize, MinimapHud.EnemyColor);
            }

            if (!ShowExit) return;

            // 琥珀菱形：上下左右四个尖角，两片三角形。
            int start = vh.currentVertCount;
            UIVertex vertex = UIVertex.simpleVert;
            vertex.color = MinimapHud.ExitColor;
            vertex.position = new Vector3(ExitPoint.x, ExitPoint.y + ExitRadius, 0f);
            vh.AddVert(vertex);
            vertex.position = new Vector3(ExitPoint.x + ExitRadius, ExitPoint.y, 0f);
            vh.AddVert(vertex);
            vertex.position = new Vector3(ExitPoint.x, ExitPoint.y - ExitRadius, 0f);
            vh.AddVert(vertex);
            vertex.position = new Vector3(ExitPoint.x - ExitRadius, ExitPoint.y, 0f);
            vh.AddVert(vertex);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }
    }

    /// <summary>玩家箭头层：青绿箭头绕中心旋转，每帧跟随玩家位置与朝向重建（仅几个顶点）。</summary>
    internal sealed class MinimapPlayerGraphic : MaskableGraphic
    {
        private static readonly Vector2[] ArrowShape =
        {
            new Vector2(0f, 7f),
            new Vector2(-5f, -5f),
            new Vector2(0f, -2.5f),
            new Vector2(5f, -5f),
        };

        private Vector2 _position;
        private float _angle;

        public void SetPose(Vector2 position, float angleDegrees)
        {
            _position = position;
            _angle = angleDegrees;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            float radians = _angle * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);

            int start = vh.currentVertCount;
            UIVertex vertex = UIVertex.simpleVert;
            vertex.color = MinimapHud.PlayerColor;
            for (int i = 0; i < ArrowShape.Length; i++)
            {
                Vector2 p = ArrowShape[i];
                float x = p.x * cos - p.y * sin + _position.x;
                float y = p.x * sin + p.y * cos + _position.y;
                vertex.position = new Vector3(x, y, 0f);
                vh.AddVert(vertex);
            }
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
