using System.Collections.Generic;
using UnityEngine;

namespace RogueTPS.Maps
{
    /// <summary>
    /// 迷宫的运行时格子数据：MazeBuilder 生成后登记到 Current，敌人寻路、刷怪点和小地图都读它。
    /// 格子非墙即路：IsWalkable 为 true 的是路面格。cx 沿世界 X、cz 沿世界 Z；Origin 是 (0,0) 格中心的世界坐标，
    /// 整个迷宫以世界原点为中心摆放。第 1、2 章没有迷宫，Current 为 null，各系统沿用竞技场逻辑。
    /// 纯数据，不继承 MonoBehaviour；场景重载后由新的 MazeBuilder 重新登记。
    /// </summary>
    public sealed class MazeGrid
    {
        private readonly bool[] _walkable;
        private readonly bool[] _room;
        private readonly int[] _parent;
        private readonly int[] _visited;
        private readonly Queue<int> _open = new Queue<int>(256);
        private readonly List<int> _trace = new List<int>(64);
        private readonly List<Vector2Int> _bossEntrances = new List<Vector2Int>(8);
        private int _search;
        private RectInt _bossRoom;

        /// <summary>当前场景的迷宫；没有迷宫的地图为 null。</summary>
        public static MazeGrid Current { get; private set; }

        public int Columns { get; }
        public int Rows { get; }
        /// <summary>一格的边长（米），路面格和墙格一样大。</summary>
        public float CellSize { get; }
        /// <summary>(0,0) 格中心的世界坐标（y = 0）。</summary>
        public Vector3 Origin { get; }
        /// <summary>玩家出生格。</summary>
        public Vector2Int StartCell { get; }
        /// <summary>入口 / Boss 房所在的格子（离出生点最远的路面格）。</summary>
        public Vector2Int ExitCell { get; }
        public int WalkableCount { get; private set; }

        /// <summary>墙体的碰撞高度（米），只用于给 Boss 房包围盒定 y 范围；MazeBuilder 生成时写入。</summary>
        public float WallHeight { get; set; } = 6f;

        /// <summary>Boss 房的物理格范围；没有 Boss 房时 Width = Height = 0。</summary>
        public RectInt BossRoom => _bossRoom;

        /// <summary>Boss 房中心的世界坐标（y = 0）；没有 Boss 房时为原点。</summary>
        public Vector3 BossRoomCenter
        {
            get
            {
                if (!HasBossRoom) return Vector3.zero;
                float cx = _bossRoom.x + (_bossRoom.width - 1) * 0.5f;
                float cz = _bossRoom.y + (_bossRoom.height - 1) * 0.5f;
                return new Vector3(Origin.x + cx * CellSize, 0f, Origin.z + cz * CellSize);
            }
        }

        /// <summary>Boss 房边界外第一格路面格（荆棘门的摆放位置）。</summary>
        public IReadOnlyList<Vector2Int> BossEntrances => _bossEntrances;

        /// <summary>是否登记了 Boss 房。</summary>
        public bool HasBossRoom => _bossRoom.width > 0 && _bossRoom.height > 0;

        /// <summary>Boss 房的世界包围盒：x/z 按房间格范围，y 为 0..WallHeight。</summary>
        public Bounds BossRoomBounds
        {
            get
            {
                if (!HasBossRoom) return new Bounds(Vector3.zero, Vector3.zero);
                float centerX = Origin.x + (_bossRoom.x + (_bossRoom.width - 1) * 0.5f) * CellSize;
                float centerZ = Origin.z + (_bossRoom.y + (_bossRoom.height - 1) * 0.5f) * CellSize;
                Vector3 center = new Vector3(centerX, WallHeight * 0.5f, centerZ);
                Vector3 size = new Vector3(_bossRoom.width * CellSize, WallHeight, _bossRoom.height * CellSize);
                return new Bounds(center, size);
            }
        }

        public MazeGrid(int columns, int rows, float cellSize, Vector3 origin, Vector2Int startCell, Vector2Int exitCell)
        {
            Columns = Mathf.Max(1, columns);
            Rows = Mathf.Max(1, rows);
            CellSize = Mathf.Max(0.5f, cellSize);
            Origin = origin;
            StartCell = startCell;
            ExitCell = exitCell;
            int count = Columns * Rows;
            _walkable = new bool[count];
            _room = new bool[count];
            _parent = new int[count];
            _visited = new int[count];
        }

        /// <summary>登记为当前场景的迷宫。</summary>
        public static void Register(MazeGrid grid)
        {
            Current = grid;
        }

        /// <summary>清掉当前迷宫（场地重建前调用）。</summary>
        public static void Clear()
        {
            Current = null;
        }

        /// <summary>设置一格是否可走。全部设完后调一次 Recount。</summary>
        public void SetWalkable(int cx, int cz, bool walkable)
        {
            if (!InBounds(cx, cz)) return;
            _walkable[Index(cx, cz)] = walkable;
        }

        /// <summary>标记一格属于开阔的战斗房间（小地图和道具摆放用）。</summary>
        public void SetRoom(int cx, int cz)
        {
            if (!InBounds(cx, cz)) return;
            _room[Index(cx, cz)] = true;
        }

        /// <summary>生成完毕后统计路面格数。</summary>
        public void Recount()
        {
            int count = 0;
            for (int i = 0; i < _walkable.Length; i++)
            {
                if (_walkable[i]) count++;
            }
            WalkableCount = count;
        }

        /// <summary>登记 Boss 房的物理格范围（MazeBuilder 生成时调用）。</summary>
        public void SetBossRoom(RectInt rect)
        {
            _bossRoom = rect.width > 0 && rect.height > 0 ? rect : default;
        }

        /// <summary>追加一个 Boss 房入口 / 荆棘门摆放格（边界外第一格路面格）。</summary>
        public void AddBossEntrance(Vector2Int cell)
        {
            if (!_bossEntrances.Contains(cell)) _bossEntrances.Add(cell);
        }

        /// <summary>该物理格是否在 Boss 房里。</summary>
        public bool IsBossRoom(int cx, int cz)
        {
            if (!HasBossRoom) return false;
            return cx >= _bossRoom.xMin && cx < _bossRoom.xMax && cz >= _bossRoom.yMin && cz < _bossRoom.yMax;
        }

        /// <summary>世界坐标所在格是否在 Boss 房里。</summary>
        public bool IsBossRoomWorld(Vector3 world)
        {
            if (!HasBossRoom) return false;
            Vector2Int cell = WorldToCell(world);
            return IsBossRoom(cell.x, cell.y);
        }

        public bool InBounds(int cx, int cz)
        {
            return cx >= 0 && cx < Columns && cz >= 0 && cz < Rows;
        }

        public bool IsWalkable(int cx, int cz)
        {
            return InBounds(cx, cz) && _walkable[Index(cx, cz)];
        }

        public bool IsRoom(int cx, int cz)
        {
            return InBounds(cx, cz) && _room[Index(cx, cz)];
        }

        private int Index(int cx, int cz)
        {
            return cx + cz * Columns;
        }

        public Vector3 CellToWorld(int cx, int cz)
        {
            return new Vector3(Origin.x + cx * CellSize, 0f, Origin.z + cz * CellSize);
        }

        public Vector3 CellToWorld(Vector2Int cell)
        {
            return CellToWorld(cell.x, cell.y);
        }

        /// <summary>世界坐标所在的格子（四舍五入到最近的格中心）；越界时返回越界的下标，用 InBounds 判断。</summary>
        public Vector2Int WorldToCell(Vector3 world)
        {
            int cx = Mathf.RoundToInt((world.x - Origin.x) / CellSize);
            int cz = Mathf.RoundToInt((world.z - Origin.z) / CellSize);
            return new Vector2Int(cx, cz);
        }

        public bool IsWalkableAt(Vector3 world)
        {
            Vector2Int cell = WorldToCell(world);
            return IsWalkable(cell.x, cell.y);
        }

        /// <summary>离 world 最近的路面格中心：先看自己所在的格，再逐圈向外找。</summary>
        public Vector3 NearestWalkable(Vector3 world)
        {
            Vector2Int center = WorldToCell(world);
            if (IsWalkable(center.x, center.y)) return CellToWorld(center);

            for (int radius = 1; radius <= Mathf.Max(Columns, Rows); radius++)
            {
                for (int dz = -radius; dz <= radius; dz++)
                {
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        if (Mathf.Abs(dx) != radius && Mathf.Abs(dz) != radius) continue;
                        if (!IsWalkable(center.x + dx, center.y + dz)) continue;
                        return CellToWorld(center.x + dx, center.y + dz);
                    }
                }
            }
            return CellToWorld(StartCell);
        }

        /// <summary>
        /// 从 from 到 to 的 BFS 路径（四邻接）：把途经格中心写进 waypoints（不含起点格、含终点格）。
        /// 不可达或任一端不在路面格上返回 false，waypoints 清空。waypoints 由调用方持有并复用。
        /// </summary>
        public bool TryGetPath(Vector3 from, Vector3 to, List<Vector3> waypoints)
        {
            waypoints.Clear();
            Vector2Int a = WorldToCell(from);
            Vector2Int b = WorldToCell(to);
            if (!IsWalkable(a.x, a.y) || !IsWalkable(b.x, b.y)) return false;
            int start = Index(a.x, a.y);
            int goal = Index(b.x, b.y);
            if (!Bfs(start, goal)) return false;

            _trace.Clear();
            for (int cur = goal; cur != start; cur = _parent[cur]) _trace.Add(cur);
            for (int i = _trace.Count - 1; i >= 0; i--)
            {
                int cx = _trace[i] % Columns;
                int cz = _trace[i] / Columns;
                waypoints.Add(CellToWorld(cx, cz));
            }
            return true;
        }

        /// <summary>
        /// 追踪目标时下一步该走向的世界坐标：同一格直接给目标；能直线走通也直接给目标；
        /// 否则给 BFS 路径上的下一个格中心。目标格不可达时退回离目标最近的路面格中心。
        /// 敌人每隔零点几秒调一次即可，不必每帧。
        /// </summary>
        public Vector3 NextWaypoint(Vector3 from, Vector3 to)
        {
            Vector2Int a = WorldToCell(from);
            Vector2Int b = WorldToCell(to);
            if (!IsWalkable(b.x, b.y))
            {
                to = NearestWalkable(to);
                b = WorldToCell(to);
            }
            if (!IsWalkable(a.x, a.y))
            {
                from = NearestWalkable(from);
                a = WorldToCell(from);
            }
            if (a == b || HasClearLine(from, to)) return to;

            if (!TryGetPath(from, to, _scratch)) return to;
            return _scratch.Count > 0 ? _scratch[0] : to;
        }

        private readonly List<Vector3> _scratch = new List<Vector3>(64);

        /// <summary>
        /// 两点之间沿路面直线走是否不穿墙：按步长 CellSize / 4 采样，任何采样点落在墙格上就算被挡。
        /// 采样步长小于格子的四分之一，不可能跨过一个整格。
        /// </summary>
        public bool HasClearLine(Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance < 0.01f) return true;
            int steps = Mathf.CeilToInt(distance / (CellSize * 0.25f));
            Vector3 step = delta / steps;
            Vector3 p = from;
            for (int i = 0; i < steps; i++)
            {
                p += step;
                if (!IsWalkableAt(p)) return false;
            }
            return true;
        }

        /// <summary>把所有路面格写进 buffer（追加）。</summary>
        public void GetWalkableCells(List<Vector2Int> buffer)
        {
            for (int cz = 0; cz < Rows; cz++)
            {
                for (int cx = 0; cx < Columns; cx++)
                {
                    if (_walkable[Index(cx, cz)]) buffer.Add(new Vector2Int(cx, cz));
                }
            }
        }

        /// <summary>
        /// 随机挑一个路面格：与 refCell 的切比雪夫距离在 [minCells, maxCells] 之间、不等于 excludeCell、可选地不属于房间。
        /// 最多试 64 次，找不到返回 false。
        /// </summary>
        public bool TryGetRandomWalkable(Vector2Int refCell, int minCells, int maxCells, Vector2Int excludeCell, bool allowRoom, out Vector2Int cell)
        {
            for (int i = 0; i < 64; i++)
            {
                int cx = Random.Range(0, Columns);
                int cz = Random.Range(0, Rows);
                cell = new Vector2Int(cx, cz);
                if (!IsWalkable(cx, cz) || cell == excludeCell) continue;
                if (!allowRoom && IsRoom(cx, cz)) continue;
                int distance = Mathf.Max(Mathf.Abs(cx - refCell.x), Mathf.Abs(cz - refCell.y));
                if (distance < minCells || distance > maxCells) continue;
                return true;
            }
            cell = StartCell;
            return false;
        }

        private bool Bfs(int start, int goal)
        {
            _search++;
            _visited[start] = _search;
            _parent[start] = -1;
            _open.Clear();
            _open.Enqueue(start);

            while (_open.Count > 0)
            {
                int current = _open.Dequeue();
                if (current == goal) return true;
                int cx = current % Columns;
                int cz = current / Columns;
                Visit(cx + 1, cz, current);
                Visit(cx - 1, cz, current);
                Visit(cx, cz + 1, current);
                Visit(cx, cz - 1, current);
            }
            return false;
        }

        private void Visit(int cx, int cz, int from)
        {
            if (!IsWalkable(cx, cz)) return;
            int index = Index(cx, cz);
            if (_visited[index] == _search) return;
            _visited[index] = _search;
            _parent[index] = from;
            _open.Enqueue(index);
        }
    }
}
