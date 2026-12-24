using System;
using System.Collections.Generic;
using RogueTPS.Maps;
using UnityEngine;

namespace RogueTPS.Arena
{
    /// <summary>
    /// 运行时生成迷宫场地（第 3 章「幽影回廊」等）：奇数网格递归回溯生成走廊，按 braidRatio 打通死胡同形成环路，
    /// 挖出出生房、Boss 房和若干战斗房间，再用按行 / 列合并的 Cube 搭墙体、地面、房间地板与墙顶霓虹描边。
    /// 全部几何挂在 ArenaBuilder 下的 "Maze" 根节点；完成后登记 MazeGrid.Current 并应用地图主题的环境。
    /// 生成用独立的 System.Random，不碰 UnityEngine.Random 的全局状态，避免影响玩法随机序列。
    /// </summary>
    public static class MazeBuilder
    {
        private const float WallTrimThickness = 0.16f;
        private const float WallTrimHeight = 0.14f;
        private const float WallTrimOverhang = 0.04f;
        private const float RoomFloorThickness = 0.06f;
        private const float RoomFloorTop = 0.025f;
        private const float PropJitter = 1f;
        private const float PropSpacing = 0.8f;
        private const float PropRoomMargin = 0.4f;
        private const float ClearSpawnRadius = 2.5f;

        /// <summary>矩形房间的格子范围（含端点）。</summary>
        private struct RoomRect
        {
            public readonly int X;
            public readonly int Z;
            public readonly int Width;
            public readonly int Height;

            public RoomRect(int x, int z, int width, int height)
            {
                X = x;
                Z = z;
                Width = width;
                Height = height;
            }

            public int MaxX => X + Width - 1;
            public int MaxZ => Z + Height - 1;

            public bool Contains(int x, int z)
            {
                return x >= X && x <= MaxX && z >= Z && z <= MaxZ;
            }

            public bool Overlaps(RoomRect other)
            {
                return X <= other.MaxX && MaxX >= other.X && Z <= other.MaxZ && MaxZ >= other.Z;
            }
        }

        /// <summary>
        /// 生成整座迷宫并登记为当前迷宫。layout 为空时退回 MazeLayout 的代码默认参数。
        /// playerSpawn 是出生房里的玩家出生点；exitPosition 是 Boss 房里的入口位置（离出生点最远的路面格）。
        /// </summary>
        public static MazeGrid Build(ArenaBuilder arena, MazeLayout layout, MapTheme theme, out Vector3 playerSpawn, out Vector3 exitPosition)
        {
            if (layout == null)
            {
                Debug.LogWarning("[MazeBuilder] 地图缺少 mazeLayout，改用代码默认的迷宫参数。");
                layout = ScriptableObject.CreateInstance<MazeLayout>();
            }

            int columns = Mathf.Max(3, layout.columns);
            int rows = Mathf.Max(3, layout.rows);
            if ((columns & 1) == 0) columns--;
            if ((rows & 1) == 0) rows--;
            float cellSize = Mathf.Max(0.5f, layout.cellSize);
            float wallHeight = Mathf.Max(0.5f, layout.wallHeight);

            System.Random rng = new System.Random(layout.seed != 0 ? layout.seed : Environment.TickCount);
            int count = columns * rows;
            bool[] open = new bool[count];
            bool[] room = new bool[count];

            CarveMaze(open, columns, rows, rng);
            BraidDeadEnds(open, columns, rows, layout.braidRatio, rng);

            // 出生房：放在内圈四角之一，出生格就是房间的角格，玩家背后和侧面都是墙，只需要守一个方向。
            int left = 1;
            int right = columns - 2;
            int bottom = 1;
            int top = rows - 2;
            int cornerX = rng.Next(2) == 0 ? left : right;
            int cornerZ = rng.Next(2) == 0 ? bottom : top;
            Vector2Int startCell = new Vector2Int(cornerX, cornerZ);

            int interiorLimit = Mathf.Max(1, Mathf.Min(columns - 2, rows - 2));
            int roomMin = Mathf.Clamp(layout.roomMinCells, 1, interiorLimit);
            int roomMax = Mathf.Clamp(layout.roomMaxCells, roomMin, interiorLimit);
            int roomTarget = Mathf.Max(2, layout.roomCount);

            var rooms = new List<RoomRect>(roomTarget);
            int startWidth = rng.Next(roomMin, roomMax + 1);
            int startHeight = rng.Next(roomMin, roomMax + 1);
            int startX = cornerX == left ? 1 : columns - 1 - startWidth;
            int startZ = cornerZ == bottom ? 1 : rows - 1 - startHeight;
            startX = Mathf.Clamp(startX, 1, columns - 1 - startWidth);
            startZ = Mathf.Clamp(startZ, 1, rows - 1 - startHeight);
            var startRoom = new RoomRect(startX, startZ, startWidth, startHeight);
            CarveRoom(open, room, columns, startRoom);
            rooms.Add(startRoom);

            // 入口：从出生格出发 BFS 最远的路面格，再把它所在区域挖成 Boss 房（保证入口在一个开阔房间里）。
            Vector2Int exitCell = FindFarthestCell(open, columns, rows, startCell);
            RoomRect bossRoom;
            if (!TryPlaceRoomAround(exitCell, rooms, rng, roomMin, roomMax, columns, rows, out bossRoom))
            {
                // 兜底：用最小尺寸包住出口，即使和已有房间重叠也要保证出口在房间里。
                int width = roomMin;
                int height = roomMin;
                int x0 = Mathf.Clamp(exitCell.x - (width - 1) / 2, 1, columns - 1 - width);
                int z0 = Mathf.Clamp(exitCell.y - (height - 1) / 2, 1, rows - 1 - height);
                bossRoom = new RoomRect(x0, z0, width, height);
            }
            CarveRoom(open, room, columns, bossRoom);
            rooms.Add(bossRoom);

            // 其余房间优先落在死胡同和交叉口上，挑开阔路口当战斗区；先试这些点，放不下再从普通路面格里找。
            if (rooms.Count < roomTarget)
            {
                var preferred = new List<Vector2Int>();
                var fallback = new List<Vector2Int>();
                for (int cz = 1; cz < rows - 1; cz++)
                {
                    for (int cx = 1; cx < columns - 1; cx++)
                    {
                        int index = cx + cz * columns;
                        if (!open[index] || room[index]) continue;
                        int degree = CountOpenNeighbors(open, columns, rows, cx, cz);
                        if (degree == 1 || degree >= 3) preferred.Add(new Vector2Int(cx, cz));
                        else fallback.Add(new Vector2Int(cx, cz));
                    }
                }
                Shuffle(preferred, rng);
                Shuffle(fallback, rng);
                PlaceExtraRooms(preferred, open, room, rooms, roomTarget, rng, roomMin, roomMax, columns, rows);
                PlaceExtraRooms(fallback, open, room, rooms, roomTarget, rng, roomMin, roomMax, columns, rows);
            }

            Vector3 origin = new Vector3(-(columns - 1) * cellSize * 0.5f, 0f, -(rows - 1) * cellSize * 0.5f);
            var grid = new MazeGrid(columns, rows, cellSize, origin, startCell, exitCell);
            for (int cz = 0; cz < rows; cz++)
            {
                for (int cx = 0; cx < columns; cx++)
                {
                    int index = cx + cz * columns;
                    if (!open[index]) continue;
                    grid.SetWalkable(cx, cz, true);
                    if (room[index]) grid.SetRoom(cx, cz);
                }
            }
            grid.Recount();

            var rootGo = new GameObject("Maze");
            rootGo.transform.SetParent(arena.transform, false);
            Transform root = rootGo.transform;

            Material wallMaterial = CreateLitMaterial(layout.wallColor, 0.25f, 0.05f);
            Material floorMaterial = CreateLitMaterial(layout.floorColor, 0.15f, 0f);
            Material roomFloorMaterial = CreateLitMaterial(layout.roomFloorColor, 0.2f, 0f);
            Material trimMaterial = CreateTrimMaterial(layout.wallTrimColor, layout.wallTrimEmission);

            BuildGround(root, columns, rows, cellSize, floorMaterial);
            BuildRoomFloors(root, rooms, cellSize, origin, roomFloorMaterial);
            BuildWalls(root, open, columns, rows, cellSize, origin, wallHeight, wallMaterial);
            BuildWallTrims(root, open, columns, rows, cellSize, origin, wallHeight, trimMaterial);
            BuildRoomProps(root, layout, rooms, open, columns, rows, cellSize, origin, rng, startCell, exitCell);

            arena.ApplyEnvironment(theme);
            Physics.SyncTransforms();
            MazeGrid.Register(grid);

            playerSpawn = grid.CellToWorld(startCell) + Vector3.up * 0.1f;
            exitPosition = grid.CellToWorld(exitCell);
            return grid;
        }

        /// <summary>递归回溯：只在奇数坐标的格子上走，两个奇数格之间的墙格顺手打通。</summary>
        private static void CarveMaze(bool[] open, int columns, int rows, System.Random rng)
        {
            bool[] visited = new bool[columns * rows];
            int[] dirX = { 2, -2, 0, 0 };
            int[] dirZ = { 0, 0, 2, -2 };
            int[] options = new int[4];

            int oddColumns = Mathf.Max(1, (columns - 1) / 2);
            int oddRows = Mathf.Max(1, (rows - 1) / 2);
            int startX = 1 + 2 * rng.Next(oddColumns);
            int startZ = 1 + 2 * rng.Next(oddRows);
            int startIndex = startX + startZ * columns;
            visited[startIndex] = true;
            open[startIndex] = true;

            var stack = new Stack<int>();
            stack.Push(startIndex);
            while (stack.Count > 0)
            {
                int current = stack.Peek();
                int cx = current % columns;
                int cz = current / columns;
                int optionCount = 0;
                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = cx + dirX[dir];
                    int nz = cz + dirZ[dir];
                    if (nx < 1 || nx > columns - 2 || nz < 1 || nz > rows - 2) continue;
                    int neighbor = nx + nz * columns;
                    if (visited[neighbor]) continue;
                    options[optionCount++] = dir;
                }

                if (optionCount == 0)
                {
                    stack.Pop();
                    continue;
                }

                int direction = options[rng.Next(optionCount)];
                int wallX = cx + dirX[direction] / 2;
                int wallZ = cz + dirZ[direction] / 2;
                open[wallX + wallZ * columns] = true;
                int nextX = cx + dirX[direction];
                int nextZ = cz + dirZ[direction];
                int nextIndex = nextX + nextZ * columns;
                open[nextIndex] = true;
                visited[nextIndex] = true;
                stack.Push(nextIndex);
            }
        }

        /// <summary>
        /// 按比例打通死胡同：把死胡同旁边、另一侧也是路面的墙格打掉，形成环路。
        /// 只动内圈格子，外圈永远保持墙，避免打开边界。
        /// </summary>
        private static void BraidDeadEnds(bool[] open, int columns, int rows, float ratio, System.Random rng)
        {
            if (ratio <= 0f) return;

            var deadEnds = new List<int>();
            for (int cz = 1; cz < rows - 1; cz++)
            {
                for (int cx = 1; cx < columns - 1; cx++)
                {
                    int index = cx + cz * columns;
                    if (!open[index]) continue;
                    if (CountOpenNeighbors(open, columns, rows, cx, cz) == 1) deadEnds.Add(index);
                }
            }
            if (deadEnds.Count == 0) return;
            Shuffle(deadEnds, rng);

            int target = Mathf.CeilToInt(deadEnds.Count * Mathf.Clamp01(ratio));
            int[] candidates = new int[4];
            int braided = 0;
            for (int i = 0; i < deadEnds.Count && braided < target; i++)
            {
                int index = deadEnds[i];
                int cx = index % columns;
                int cz = index / columns;
                int candidateCount = 0;
                for (int dir = 0; dir < 4; dir++)
                {
                    int dx = dir == 0 ? 1 : dir == 1 ? -1 : 0;
                    int dz = dir == 2 ? 1 : dir == 3 ? -1 : 0;
                    int wallX = cx + dx;
                    int wallZ = cz + dz;
                    if (wallX < 1 || wallX > columns - 2 || wallZ < 1 || wallZ > rows - 2) continue;
                    int wallIndex = wallX + wallZ * columns;
                    if (open[wallIndex]) continue;
                    int beyondX = cx + dx * 2;
                    int beyondZ = cz + dz * 2;
                    if (beyondX < 1 || beyondX > columns - 2 || beyondZ < 1 || beyondZ > rows - 2) continue;
                    if (!open[beyondX + beyondZ * columns]) continue;
                    candidates[candidateCount++] = wallIndex;
                }
                if (candidateCount == 0) continue;

                int pick = candidates[rng.Next(candidateCount)];
                if (open[pick]) continue;
                open[pick] = true;
                braided++;
            }
        }

        private static int CountOpenNeighbors(bool[] open, int columns, int rows, int cx, int cz)
        {
            int count = 0;
            if (cx > 0 && open[cx - 1 + cz * columns]) count++;
            if (cx < columns - 1 && open[cx + 1 + cz * columns]) count++;
            if (cz > 0 && open[cx + (cz - 1) * columns]) count++;
            if (cz < rows - 1 && open[cx + (cz + 1) * columns]) count++;
            return count;
        }

        private static void CarveRoom(bool[] open, bool[] room, int columns, RoomRect rect)
        {
            for (int z = rect.Z; z <= rect.MaxZ; z++)
            {
                for (int x = rect.X; x <= rect.MaxX; x++)
                {
                    int index = x + z * columns;
                    open[index] = true;
                    room[index] = true;
                }
            }
        }

        /// <summary>从 start 出发 BFS，返回距离最远的路面格（并列时取先遇到的，保证同一种子结果稳定）。</summary>
        private static Vector2Int FindFarthestCell(bool[] open, int columns, int rows, Vector2Int start)
        {
            int total = columns * rows;
            int[] distance = new int[total];
            for (int i = 0; i < total; i++) distance[i] = -1;

            var queue = new Queue<int>();
            int startIndex = start.x + start.y * columns;
            distance[startIndex] = 0;
            queue.Enqueue(startIndex);
            int bestIndex = startIndex;
            int bestDistance = 0;

            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                int cx = current % columns;
                int cz = current / columns;
                int d = distance[current];
                if (d > bestDistance)
                {
                    bestDistance = d;
                    bestIndex = current;
                }
                EnqueueOpen(open, columns, rows, cx + 1, cz, d + 1, distance, queue);
                EnqueueOpen(open, columns, rows, cx - 1, cz, d + 1, distance, queue);
                EnqueueOpen(open, columns, rows, cx, cz + 1, d + 1, distance, queue);
                EnqueueOpen(open, columns, rows, cx, cz - 1, d + 1, distance, queue);
            }
            return new Vector2Int(bestIndex % columns, bestIndex / columns);
        }

        private static void EnqueueOpen(bool[] open, int columns, int rows, int cx, int cz, int nextDistance, int[] distance, Queue<int> queue)
        {
            if (cx < 0 || cx >= columns || cz < 0 || cz >= rows) return;
            int index = cx + cz * columns;
            if (!open[index] || distance[index] >= 0) return;
            distance[index] = nextDistance;
            queue.Enqueue(index);
        }

        /// <summary>尝试在 cell 周围摆一个矩形房间：边长在 [minSide, maxSide]、整体在内圈、不与已有房间重叠。</summary>
        private static bool TryPlaceRoomAround(Vector2Int cell, List<RoomRect> rooms, System.Random rng, int minSide, int maxSide, int columns, int rows, out RoomRect rect)
        {
            for (int attempt = 0; attempt < 24; attempt++)
            {
                int width = rng.Next(minSide, maxSide + 1);
                int height = rng.Next(minSide, maxSide + 1);
                int x0 = Mathf.Clamp(cell.x - rng.Next(0, width), 1, columns - 1 - width);
                int z0 = Mathf.Clamp(cell.y - rng.Next(0, height), 1, rows - 1 - height);
                var candidate = new RoomRect(x0, z0, width, height);
                if (OverlapsAny(candidate, rooms)) continue;
                rect = candidate;
                return true;
            }
            rect = default;
            return false;
        }

        private static void PlaceExtraRooms(List<Vector2Int> cells, bool[] open, bool[] room, List<RoomRect> rooms, int target, System.Random rng, int minSide, int maxSide, int columns, int rows)
        {
            for (int i = 0; i < cells.Count && rooms.Count < target; i++)
            {
                Vector2Int cell = cells[i];
                if (room[cell.x + cell.y * columns]) continue;
                RoomRect rect;
                if (!TryPlaceRoomAround(cell, rooms, rng, minSide, maxSide, columns, rows, out rect)) continue;
                CarveRoom(open, room, columns, rect);
                rooms.Add(rect);
            }
        }

        private static bool OverlapsAny(RoomRect candidate, List<RoomRect> rooms)
        {
            for (int i = 0; i < rooms.Count; i++)
            {
                if (candidate.Overlaps(rooms[i])) return true;
            }
            return false;
        }

        private static void Shuffle<T>(IList<T> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                T swap = list[i];
                list[i] = list[j];
                list[j] = swap;
            }
        }

        private static Vector3 CellCenter(float cx, float cz, float cellSize, Vector3 origin)
        {
            return new Vector3(origin.x + cx * cellSize, 0f, origin.z + cz * cellSize);
        }

        private static void BuildGround(Transform root, int columns, int rows, float cellSize, Material material)
        {
            // 用有厚度的方块而不是平面：场景重载后的第一帧时间步可能很大，薄平面会被角色控制器穿过去。
            CreateBox("Ground", root, new Vector3(0f, -0.5f, 0f), new Vector3(columns * cellSize, 1f, rows * cellSize), material, true);
        }

        private static void BuildRoomFloors(Transform root, List<RoomRect> rooms, float cellSize, Vector3 origin, Material material)
        {
            float y = RoomFloorTop - RoomFloorThickness * 0.5f;
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomRect rect = rooms[i];
                float centerX = origin.x + (rect.X + (rect.Width - 1) * 0.5f) * cellSize;
                float centerZ = origin.z + (rect.Z + (rect.Height - 1) * 0.5f) * cellSize;
                CreateBox("RoomFloor", root, new Vector3(centerX, y, centerZ),
                    new Vector3(rect.Width * cellSize, RoomFloorThickness, rect.Height * cellSize), material, false);
            }
        }

        /// <summary>
        /// 墙格先按行合并成横向长条，剩下的孤立格再按列合并成竖向长条，减少 Cube 与 drawcall。
        /// 每个 Cube 自带 BoxCollider，整张迷宫的碰撞体和视觉一一对应。
        /// </summary>
        private static void BuildWalls(Transform root, bool[] open, int columns, int rows, float cellSize, Vector3 origin, float wallHeight, Material material)
        {
            int count = columns * rows;
            bool[] used = new bool[count];
            float y = wallHeight * 0.5f;

            for (int cz = 0; cz < rows; cz++)
            {
                int cx = 0;
                while (cx < columns)
                {
                    int index = cx + cz * columns;
                    if (open[index] || used[index])
                    {
                        cx++;
                        continue;
                    }
                    int start = cx;
                    while (cx < columns && !open[cx + cz * columns] && !used[cx + cz * columns]) cx++;
                    int length = cx - start;
                    if (length < 2) continue;

                    for (int x = start; x < cx; x++) used[x + cz * columns] = true;
                    Vector3 center = CellCenter(start + (length - 1) * 0.5f, cz, cellSize, origin);
                    center.y = y;
                    CreateBox("Wall", root, center, new Vector3(length * cellSize, wallHeight, cellSize), material, true);
                }
            }

            for (int cx = 0; cx < columns; cx++)
            {
                int cz = 0;
                while (cz < rows)
                {
                    int index = cx + cz * columns;
                    if (open[index] || used[index])
                    {
                        cz++;
                        continue;
                    }
                    int start = cz;
                    while (cz < rows && !open[cx + cz * columns] && !used[cx + cz * columns]) cz++;
                    int length = cz - start;
                    for (int z = start; z < cz; z++) used[cx + z * columns] = true;
                    Vector3 center = CellCenter(cx, start + (length - 1) * 0.5f, cellSize, origin);
                    center.y = y;
                    CreateBox("Wall", root, center, new Vector3(cellSize, wallHeight, length * cellSize), material, true);
                }
            }
        }

        /// <summary>
        /// 墙顶霓虹描边：只在墙格贴着路面的那一侧加细长条，并按连续边合并。
        /// 南北向的边沿 X 合并，东西向的边沿 Z 合并。
        /// </summary>
        private static void BuildWallTrims(Transform root, bool[] open, int columns, int rows, float cellSize, Vector3 origin, float wallHeight, Material material)
        {
            float y = wallHeight + WallTrimHeight * 0.5f - 0.02f;
            // 描边条骑在墙顶外沿并略微探出墙面，站在走廊里能看到一条连续的霓虹线；高度在 5 m 以上不参与碰撞。
            float offset = cellSize * 0.5f + WallTrimOverhang - WallTrimThickness * 0.5f;

            for (int cz = 0; cz < rows; cz++)
            {
                int cx = 0;
                while (cx < columns)
                {
                    if (!HasTrimNeighbor(open, columns, rows, cx, cz, 0, 1))
                    {
                        cx++;
                        continue;
                    }
                    int start = cx;
                    while (cx < columns && HasTrimNeighbor(open, columns, rows, cx, cz, 0, 1)) cx++;
                    int length = cx - start;
                    Vector3 center = CellCenter(start + (length - 1) * 0.5f, cz, cellSize, origin);
                    center.y = y;
                    center.z += offset;
                    CreateBox("WallTrim", root, center, new Vector3(length * cellSize, WallTrimHeight, WallTrimThickness), material, false);
                }

                cx = 0;
                while (cx < columns)
                {
                    if (!HasTrimNeighbor(open, columns, rows, cx, cz, 0, -1))
                    {
                        cx++;
                        continue;
                    }
                    int start = cx;
                    while (cx < columns && HasTrimNeighbor(open, columns, rows, cx, cz, 0, -1)) cx++;
                    int length = cx - start;
                    Vector3 center = CellCenter(start + (length - 1) * 0.5f, cz, cellSize, origin);
                    center.y = y;
                    center.z -= offset;
                    CreateBox("WallTrim", root, center, new Vector3(length * cellSize, WallTrimHeight, WallTrimThickness), material, false);
                }
            }

            for (int cx = 0; cx < columns; cx++)
            {
                int cz = 0;
                while (cz < rows)
                {
                    if (!HasTrimNeighbor(open, columns, rows, cx, cz, 1, 0))
                    {
                        cz++;
                        continue;
                    }
                    int start = cz;
                    while (cz < rows && HasTrimNeighbor(open, columns, rows, cx, cz, 1, 0)) cz++;
                    int length = cz - start;
                    Vector3 center = CellCenter(cx, start + (length - 1) * 0.5f, cellSize, origin);
                    center.y = y;
                    center.x += offset;
                    CreateBox("WallTrim", root, center, new Vector3(WallTrimThickness, WallTrimHeight, length * cellSize), material, false);
                }

                cz = 0;
                while (cz < rows)
                {
                    if (!HasTrimNeighbor(open, columns, rows, cx, cz, -1, 0))
                    {
                        cz++;
                        continue;
                    }
                    int start = cz;
                    while (cz < rows && HasTrimNeighbor(open, columns, rows, cx, cz, -1, 0)) cz++;
                    int length = cz - start;
                    Vector3 center = CellCenter(cx, start + (length - 1) * 0.5f, cellSize, origin);
                    center.y = y;
                    center.x -= offset;
                    CreateBox("WallTrim", root, center, new Vector3(WallTrimThickness, WallTrimHeight, length * cellSize), material, false);
                }
            }
        }

        /// <summary>当前格是墙、且 (dx,dz) 方向的相邻格是路面时为 true（这一侧需要描边）。</summary>
        private static bool HasTrimNeighbor(bool[] open, int columns, int rows, int cx, int cz, int dx, int dz)
        {
            if (open[cx + cz * columns]) return false;
            int nx = cx + dx;
            int nz = cz + dz;
            if (nx < 0 || nx >= columns || nz < 0 || nz >= rows) return false;
            return open[nx + nz * columns];
        }

        /// <summary>
        /// 房间道具：只在房间外圈格子摆，避开与走廊连通的路口格、出生格和入口格；
        /// 用渲染器包围盒限制在房间内，并和已摆道具保持间距。没配预制体时什么都不放。
        /// </summary>
        private static void BuildRoomProps(Transform root, MazeLayout layout, List<RoomRect> rooms, bool[] open, int columns, int rows, float cellSize, Vector3 origin, System.Random rng, Vector2Int startCell, Vector2Int exitCell)
        {
            if (layout.roomPropPrefabs == null || layout.roomPropPrefabs.Length == 0 || layout.propsPerRoom <= 0) return;

            var occupied = new List<Bounds>();
            Vector3 startWorld = new Vector3(origin.x + startCell.x * cellSize, 0f, origin.z + startCell.y * cellSize);
            Vector3 exitWorld = new Vector3(origin.x + exitCell.x * cellSize, 0f, origin.z + exitCell.y * cellSize);

            for (int r = 0; r < rooms.Count; r++)
            {
                RoomRect rect = rooms[r];
                var edgeCells = new List<Vector2Int>();
                for (int cz = rect.Z; cz <= rect.MaxZ; cz++)
                {
                    for (int cx = rect.X; cx <= rect.MaxX; cx++)
                    {
                        bool onEdge = cx == rect.X || cx == rect.MaxX || cz == rect.Z || cz == rect.MaxZ;
                        if (!onEdge) continue;
                        if ((cx == startCell.x && cz == startCell.y) || (cx == exitCell.x && cz == exitCell.y)) continue;
                        if (TouchesOutsideWalkable(open, columns, rows, cx, cz, rect)) continue;
                        edgeCells.Add(new Vector2Int(cx, cz));
                    }
                }
                Shuffle(edgeCells, rng);

                float roomMinX = origin.x + (rect.X - 0.5f) * cellSize;
                float roomMaxX = origin.x + (rect.MaxX + 0.5f) * cellSize;
                float roomMinZ = origin.z + (rect.Z - 0.5f) * cellSize;
                float roomMaxZ = origin.z + (rect.MaxZ + 0.5f) * cellSize;

                int placed = 0;
                for (int i = 0; i < edgeCells.Count && placed < layout.propsPerRoom; i++)
                {
                    Vector2Int cell = edgeCells[i];
                    GameObject prefab = layout.roomPropPrefabs[rng.Next(layout.roomPropPrefabs.Length)];
                    if (prefab == null) continue;

                    GameObject go = UnityEngine.Object.Instantiate(prefab, root);
                    float yaw = rng.Next(4) * 90f + (float)(rng.NextDouble() * 20.0 - 10.0);
                    go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation;
                    go.transform.position = Vector3.zero;

                    Bounds b = Measure(go);
                    if (b.size.sqrMagnitude < 0.0001f)
                    {
                        UnityEngine.Object.DestroyImmediate(go);
                        continue;
                    }

                    Vector3 cellCenter = CellCenter(cell.x, cell.y, cellSize, origin);
                    float jitterX = (float)(rng.NextDouble() * 2.0 - 1.0) * PropJitter;
                    float jitterZ = (float)(rng.NextDouble() * 2.0 - 1.0) * PropJitter;
                    // 贴墙摆放：边缘格的道具推向它面向的那面房间的墙，格心线留给玩家和沿格心走的敌人。
                    // 否则道具会正好落在穿过房间的路径格中心，迎面顶住就走不动（出生房里实测卡住）。
                    float centerX = cellCenter.x + jitterX;
                    float centerZ = cellCenter.z + jitterZ;
                    if (cell.x == rect.X) centerX = roomMinX + PropRoomMargin + b.extents.x;
                    else if (cell.x == rect.MaxX) centerX = roomMaxX - PropRoomMargin - b.extents.x;
                    if (cell.y == rect.Z) centerZ = roomMinZ + PropRoomMargin + b.extents.z;
                    else if (cell.y == rect.MaxZ) centerZ = roomMaxZ - PropRoomMargin - b.extents.z;
                    Vector3 target = new Vector3(centerX - b.center.x, -b.min.y, centerZ - b.center.z);
                    var candidate = new Bounds(b.center + target, b.size);
                    if (candidate.min.x < roomMinX + PropRoomMargin || candidate.max.x > roomMaxX - PropRoomMargin ||
                        candidate.min.z < roomMinZ + PropRoomMargin || candidate.max.z > roomMaxZ - PropRoomMargin ||
                        OverlapsProp(candidate, occupied) ||
                        BoundsWithinRadius(candidate, startWorld, ClearSpawnRadius) ||
                        BoundsWithinRadius(candidate, exitWorld, ClearSpawnRadius))
                    {
                        UnityEngine.Object.DestroyImmediate(go);
                        continue;
                    }

                    go.transform.position = target;
                    go.name = prefab.name;
                    occupied.Add(candidate);
                    placed++;
                }
            }
        }

        private static bool TouchesOutsideWalkable(bool[] open, int columns, int rows, int cx, int cz, RoomRect rect)
        {
            return IsOutsideRoomWalkable(open, columns, rows, cx + 1, cz, rect)
                || IsOutsideRoomWalkable(open, columns, rows, cx - 1, cz, rect)
                || IsOutsideRoomWalkable(open, columns, rows, cx, cz + 1, rect)
                || IsOutsideRoomWalkable(open, columns, rows, cx, cz - 1, rect);
        }

        private static bool IsOutsideRoomWalkable(bool[] open, int columns, int rows, int cx, int cz, RoomRect rect)
        {
            if (cx < 0 || cx >= columns || cz < 0 || cz >= rows) return false;
            if (rect.Contains(cx, cz)) return false;
            return open[cx + cz * columns];
        }

        private static bool OverlapsProp(Bounds candidate, List<Bounds> occupied)
        {
            Bounds grown = candidate;
            grown.Expand(PropSpacing * 2f);
            for (int i = 0; i < occupied.Count; i++)
            {
                if (occupied[i].Intersects(grown)) return true;
            }
            return false;
        }

        private static bool BoundsWithinRadius(Bounds bounds, Vector3 point, float radius)
        {
            float dx = Mathf.Max(Mathf.Max(bounds.min.x - point.x, point.x - bounds.max.x), 0f);
            float dz = Mathf.Max(Mathf.Max(bounds.min.z - point.z, point.z - bounds.max.z), 0f);
            return dx * dx + dz * dz < radius * radius;
        }

        private static Bounds Measure(GameObject go)
        {
            var bounds = new Bounds();
            bool first = true;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.gameObject.activeInHierarchy) continue;
                if (first)
                {
                    bounds = r.bounds;
                    first = false;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }
            return bounds;
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 center, Vector3 size, Material material, bool withCollider)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null && material != null) renderer.sharedMaterial = material;
            if (!withCollider)
            {
                var box = go.GetComponent<Collider>();
                if (box != null)
                {
                    box.enabled = false;
                    UnityEngine.Object.Destroy(box);
                }
            }
            return go;
        }

        private static Material CreateLitMaterial(Color color, float smoothness, float metallic)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var material = new Material(shader);
            material.hideFlags = HideFlags.HideAndDontSave;
            material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            return material;
        }

        private static Material CreateTrimMaterial(Color baseColor, float emissionScale)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var material = new Material(shader);
            material.hideFlags = HideFlags.HideAndDontSave;
            material.SetColor("_BaseColor", baseColor);
            if (material.HasProperty("_Color")) material.SetColor("_Color", baseColor);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.4f);
            Color emission = new Color(baseColor.r * emissionScale, baseColor.g * emissionScale, baseColor.b * emissionScale, 1f);
            if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", emission);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            return material;
        }
    }
}
