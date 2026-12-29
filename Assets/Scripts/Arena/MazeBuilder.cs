using System;
using System.Collections.Generic;
using RogueTPS.Maps;
using RogueTPS.Props;
using UnityEngine;

namespace RogueTPS.Arena
{
    /// <summary>
    /// 运行时生成林地迷宫（第 3 章「幽影林苑」等）：先用递归回溯在逻辑格上生成走廊，按 braidRatio 打通死胡同形成环路，
    /// 挖出出生房、Boss 房和若干战斗房间，再按 corridorWidth 放大成物理格（走廊净宽 = corridorWidth × cellSize）。
    /// 墙格不生成可见 Cube，只生成按行 / 列合并后的隐形 BoxCollider，并用自然植被铺满整格；
    /// 房间铺薄地板、外沿摆装饰；Boss 房入口挂 BossRoomGate，玩家进房时封门。
    /// 全部几何挂在 ArenaBuilder 下的 "Maze" 根节点；完成后登记 MazeGrid.Current 并应用地图主题的环境。
    /// 生成用独立的 System.Random，不碰 UnityEngine.Random 的全局状态，避免影响玩法随机序列。
    /// </summary>
    public static class MazeBuilder
    {
        private const float RoomFloorThickness = 0.06f;
        private const float RoomFloorTop = 0.025f;
        private const float PropJitter = 1f;
        private const float PropSpacing = 0.8f;
        private const float PropRoomMargin = 0.4f;
        private const float ClearSpawnRadius = 2.5f;
        private const float WallPropJitter = 0.3f;
        private const float WallEdgeOffset = 0.34f;

        /// <summary>矩形房间的格子范围（含端点）；逻辑格和物理格都用它表示。</summary>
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
        /// playerSpawn 是出生房中心；exitPosition 是 Boss 房内离入口最远一格的中心（Boss 房不存在时退到出生点）。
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
            int corridorWidth = Mathf.Max(1, layout.corridorWidth);
            float cellSize = Mathf.Max(0.5f, layout.cellSize);
            float wallHeight = Mathf.Max(0.5f, layout.wallHeight);

            System.Random rng = new System.Random(layout.seed != 0 ? layout.seed : Environment.TickCount);
            int count = columns * rows;
            bool[] open = new bool[count];
            bool[] room = new bool[count];

            CarveMaze(open, columns, rows, rng);
            BraidDeadEnds(open, columns, rows, layout.braidRatio, rng);

            // 出生房：放在内圈四角之一，玩家背后和侧面都是墙，只需要守一个方向。
            int left = 1;
            int right = columns - 2;
            int bottom = 1;
            int top = rows - 2;
            int cornerX = rng.Next(2) == 0 ? left : right;
            int cornerZ = rng.Next(2) == 0 ? bottom : top;
            Vector2Int startLogical = new Vector2Int(cornerX, cornerZ);

            int interiorLimit = Mathf.Max(1, Mathf.Min(columns - 2, rows - 2));
            int roomMin = Mathf.Clamp(layout.roomMinCells, 1, interiorLimit);
            int roomMax = Mathf.Clamp(layout.roomMaxCells, roomMin, interiorLimit);
            int roomTarget = Mathf.Max(2, layout.roomCount);
            int startSide = Mathf.Clamp(layout.startRoomCells, 1, interiorLimit);

            var rooms = new List<RoomRect>(roomTarget);
            int startX = cornerX == left ? 1 : columns - 1 - startSide;
            int startZ = cornerZ == bottom ? 1 : rows - 1 - startSide;
            startX = Mathf.Clamp(startX, 1, columns - 1 - startSide);
            startZ = Mathf.Clamp(startZ, 1, rows - 1 - startSide);
            var startRoom = new RoomRect(startX, startZ, startSide, startSide);
            CarveRoom(open, room, columns, startRoom);
            rooms.Add(startRoom);

            // Boss 房：从出生格出发 BFS 最远的路面格，在它周围挖出 bossRoomCells 大小的房间。
            Vector2Int farCell = FindFarthestCell(open, columns, rows, startLogical);
            int bossSide = Mathf.Clamp(layout.bossRoomCells, 1, interiorLimit);
            RoomRect bossRoom;
            if (!TryPlaceRoomAround(farCell, rooms, rng, bossSide, bossSide, columns, rows, out bossRoom))
            {
                // 兜底：用固定尺寸包住最远格，保证 Boss 房一定存在。
                int x0 = Mathf.Clamp(farCell.x - (bossSide - 1) / 2, 1, columns - 1 - bossSide);
                int z0 = Mathf.Clamp(farCell.y - (bossSide - 1) / 2, 1, rows - 1 - bossSide);
                bossRoom = new RoomRect(x0, z0, bossSide, bossSide);
            }
            CarveRoom(open, room, columns, bossRoom);
            rooms.Add(bossRoom);

            // 其余战斗房间优先落在死胡同和交叉口上，挑开阔路口当战斗区；先试这些点，放不下再从普通路面格里找。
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

            // 逻辑格 → 物理格：逻辑格占 corridorWidth × corridorWidth，逻辑墙厚 1 物理格，外圈再包 1 物理格。
            int physColumns = columns * corridorWidth + (columns - 1) + 2;
            int physRows = rows * corridorWidth + (rows - 1) + 2;
            bool[] physOpen = new bool[physColumns * physRows];
            ExpandToPhysical(open, columns, rows, corridorWidth, physOpen, physColumns, physRows);

            var physRooms = new List<RoomRect>(rooms.Count);
            for (int i = 0; i < rooms.Count; i++) physRooms.Add(ToPhysicalRoom(rooms[i], corridorWidth));

            // E5：在远离出生点的内圈墙格里挖 1 间 2×2 隐藏密室；入口格初始仍不可走，由裂缝墙打爆后开放。
            bool hasSecretRoom = TryFindSecretRoom(physOpen, physColumns, physRows, physRooms,
                out int secretX, out int secretZ, out int secretEntryX, out int secretEntryZ);
            if (hasSecretRoom)
            {
                physOpen[secretX + secretZ * physColumns] = true;
                physOpen[(secretX + 1) + secretZ * physColumns] = true;
                physOpen[secretX + (secretZ + 1) * physColumns] = true;
                physOpen[(secretX + 1) + (secretZ + 1) * physColumns] = true;
            }

            Vector3 origin = new Vector3(-(physColumns - 1) * cellSize * 0.5f, 0f, -(physRows - 1) * cellSize * 0.5f);
            RoomRect startRect = physRooms[0];
            RoomRect bossRect = physRooms[1];
            Vector2Int startCell = new Vector2Int(startRect.X + startRect.Width / 2, startRect.Z + startRect.Height / 2);
            // 兜底：出生格万一落在封闭格（几何规则变动或极端布局），改用出生房里离中心最近的路面格，玩家绝不能出生在墙里。
            if (!physOpen[startCell.x + startCell.y * physColumns])
            {
                startCell = NearestOpenInRect(physOpen, physColumns, physRows, startRect, startCell);
            }
            Vector2Int exitCell = FindBossExitCell(physOpen, physColumns, physRows, bossRect, startCell);
            List<Vector2Int> entrances = CollectBossEntrances(physOpen, physColumns, physRows, bossRect);

            var grid = new MazeGrid(physColumns, physRows, cellSize, origin, startCell, exitCell);
            grid.WallHeight = wallHeight;
            for (int cz = 0; cz < physRows; cz++)
            {
                for (int cx = 0; cx < physColumns; cx++)
                {
                    if (physOpen[cx + cz * physColumns]) grid.SetWalkable(cx, cz, true);
                }
            }
            if (hasSecretRoom) grid.SetWalkable(secretEntryX, secretEntryZ, false);
            for (int i = 0; i < physRooms.Count; i++)
            {
                RoomRect rect = physRooms[i];
                for (int cz = rect.Z; cz <= rect.MaxZ; cz++)
                {
                    for (int cx = rect.X; cx <= rect.MaxX; cx++)
                    {
                        if (physOpen[cx + cz * physColumns]) grid.SetRoom(cx, cz);
                    }
                }
            }
            grid.SetBossRoom(new RectInt(bossRect.X, bossRect.Z, bossRect.Width, bossRect.Height));
            for (int i = 0; i < entrances.Count; i++) grid.AddBossEntrance(entrances[i]);
            grid.Recount();

            var rootGo = new GameObject("Maze");
            rootGo.transform.SetParent(arena.transform, false);
            Transform root = rootGo.transform;

            Material groundMaterial = layout.groundMaterial != null
                ? layout.groundMaterial
                : CreateLitMaterial(layout.groundColor, 0.15f, 0f);
            Material roomFloorMaterial = layout.roomFloorMaterial != null
                ? layout.roomFloorMaterial
                : CreateLitMaterial(layout.roomFloorColor, 0.2f, 0f);

            BuildGround(root, physColumns, physRows, cellSize, groundMaterial);
            BuildRoomFloors(root, physRooms, cellSize, origin, roomFloorMaterial);
            BuildWallColliders(root, physOpen, physColumns, physRows, cellSize, origin, wallHeight);
            BuildWallProps(root, layout, physOpen, physColumns, physRows, cellSize, origin, rng);

            // 出生点取出生格（房间中心格；中心格不可走时已退到最近的路面格），而不是房间的几何中心。
            Vector3 startWorld = grid.CellToWorld(startCell);
            Vector3 exitWorld = grid.CellToWorld(exitCell);
            BuildRoomProps(root, layout, physRooms, physOpen, physColumns, physRows, cellSize, origin, rng, startWorld, exitWorld);

            var gate = rootGo.AddComponent<BossRoomGate>();
            gate.Bind(layout, grid);

            arena.ApplyEnvironment(theme);
            Physics.SyncTransforms();
            MazeGrid.Register(grid);

            if (hasSecretRoom)
            {
                var roomCells = new[]
                {
                    new Vector2Int(secretX, secretZ),
                    new Vector2Int(secretX + 1, secretZ),
                    new Vector2Int(secretX, secretZ + 1),
                    new Vector2Int(secretX + 1, secretZ + 1),
                };
                Vector3 roomCenter = (grid.CellToWorld(secretX, secretZ) + grid.CellToWorld(secretX + 1, secretZ)
                    + grid.CellToWorld(secretX, secretZ + 1) + grid.CellToWorld(secretX + 1, secretZ + 1)) * 0.25f;
                Vector3 entryCenter = grid.CellToWorld(secretEntryX, secretEntryZ);
                ExtraMazeSecrets.Register(new Vector2Int(secretEntryX, secretEntryZ), roomCells, entryCenter, roomCenter, cellSize);
            }

            playerSpawn = startWorld + Vector3.up * 0.1f;
            exitPosition = exitWorld;
            return grid;
        }

        /// <summary>
        /// 找一块 2×2 的全墙格：在内圈（不贴最外圈）、不接触出生房/Boss 房及其相邻格、
        /// 且只有 1 个格与外部已有走廊相邻（作为唯一入口，由裂缝墙封住）；优先离出生点最远的一块。
        /// </summary>
        private static bool TryFindSecretRoom(bool[] open, int columns, int rows, List<RoomRect> physRooms,
            out int roomX, out int roomZ, out int entryX, out int entryZ)
        {
            roomX = roomZ = entryX = entryZ = 0;
            if (physRooms == null || physRooms.Count == 0) return false;
            RoomRect start = physRooms[0];
            RoomRect boss = physRooms.Count > 1 ? physRooms[1] : start;
            int bestScore = -1;
            bool found = false;

            for (int cz = 2; cz <= rows - 4; cz++)
            {
                for (int cx = 2; cx <= columns - 4; cx++)
                {
                    bool blocked = false;
                    for (int dz = 0; dz <= 1 && !blocked; dz++)
                    {
                        for (int dx = 0; dx <= 1; dx++)
                        {
                            int x = cx + dx;
                            int z = cz + dz;
                            if (open[x + z * columns]) { blocked = true; break; }
                            if (NearRoom(x, z, start, 1) || NearRoom(x, z, boss, 1)) { blocked = true; break; }
                        }
                    }
                    if (blocked) continue;

                    int boundaryOpenCount = 0;
                    int candidateEntryX = -1;
                    int candidateEntryZ = -1;
                    for (int dz = 0; dz <= 1; dz++)
                    {
                        for (int dx = 0; dx <= 1; dx++)
                        {
                            int x = cx + dx;
                            int z = cz + dz;
                            if (HasOpenNeighborOutsideBlock(open, columns, rows, x, z, cx, cz))
                            {
                                boundaryOpenCount++;
                                candidateEntryX = x;
                                candidateEntryZ = z;
                            }
                        }
                    }
                    if (boundaryOpenCount != 1) continue;

                    int startCenterX = start.X + start.Width / 2;
                    int startCenterZ = start.Z + start.Height / 2;
                    int score = Mathf.Abs(cx - startCenterX) + Mathf.Abs(cz - startCenterZ);
                    if (score <= bestScore) continue;
                    bestScore = score;
                    roomX = cx;
                    roomZ = cz;
                    entryX = candidateEntryX;
                    entryZ = candidateEntryZ;
                    found = true;
                }
            }
            return found;
        }

        private static bool NearRoom(int x, int z, RoomRect room, int margin)
        {
            return x >= room.X - margin && x <= room.MaxX + margin
                && z >= room.Z - margin && z <= room.MaxZ + margin;
        }

        private static bool HasOpenNeighborOutsideBlock(bool[] open, int columns, int rows, int x, int z, int blockX, int blockZ)
        {
            int[] dx = { 1, -1, 0, 0 };
            int[] dz = { 0, 0, 1, -1 };
            for (int i = 0; i < 4; i++)
            {
                int nx = x + dx[i];
                int nz = z + dz[i];
                if (nx < 0 || nz < 0 || nx >= columns || nz >= rows) continue;
                if (nx >= blockX && nx <= blockX + 1 && nz >= blockZ && nz <= blockZ + 1) continue;
                if (open[nx + nz * columns]) return true;
            }
            return false;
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

        /// <summary>从 start 出发 BFS，返回距离最远的逻辑格（并列时取先遇到的，保证同一种子结果稳定）。</summary>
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

        /// <summary>逻辑格坐标 l 的物理块起点：外圈 1 格 + 前面每个逻辑格占 (corridorWidth + 1) 格。</summary>
        private static int PhysStart(int logical, int corridorWidth)
        {
            return 1 + logical * (corridorWidth + 1);
        }

        /// <summary>把逻辑迷宫放大到物理格：逻辑格占 corridorWidth 见方，相邻两个通着的逻辑格之间的分隔带打通。</summary>
        private static void ExpandToPhysical(bool[] open, int columns, int rows, int corridorWidth, bool[] physOpen, int physColumns, int physRows)
        {
            for (int lz = 0; lz < rows; lz++)
            {
                for (int lx = 0; lx < columns; lx++)
                {
                    if (!open[lx + lz * columns]) continue;
                    int px0 = PhysStart(lx, corridorWidth);
                    int pz0 = PhysStart(lz, corridorWidth);
                    for (int dz = 0; dz < corridorWidth; dz++)
                    {
                        for (int dx = 0; dx < corridorWidth; dx++)
                        {
                            int px = px0 + dx;
                            int pz = pz0 + dz;
                            if (px < physColumns && pz < physRows) physOpen[px + pz * physColumns] = true;
                        }
                    }
                    bool rightOpen = lx + 1 < columns && open[(lx + 1) + lz * columns];
                    bool downOpen = lz + 1 < rows && open[lx + (lz + 1) * columns];
                    if (rightOpen)
                    {
                        int sepX = px0 + corridorWidth;
                        for (int dz = 0; dz < corridorWidth; dz++)
                        {
                            int pz = pz0 + dz;
                            if (sepX < physColumns && pz < physRows) physOpen[sepX + pz * physColumns] = true;
                        }
                    }
                    if (downOpen)
                    {
                        int sepZ = pz0 + corridorWidth;
                        for (int dx = 0; dx < corridorWidth; dx++)
                        {
                            int px = px0 + dx;
                            if (px < physColumns && sepZ < physRows) physOpen[px + sepZ * physColumns] = true;
                        }
                    }

                    // 两条隔墙的交叉格（四个逻辑格共用的那个角）也要跟着打开：房间内部两条隔墙都通时，
                    // 只开各自的那一段会在交叉处留下一根墙柱——出生点正好落在房间正中，会被它顶穿地面。
                    if (rightOpen && downOpen && open[(lx + 1) + (lz + 1) * columns])
                    {
                        int crossX = px0 + corridorWidth;
                        int crossZ = pz0 + corridorWidth;
                        if (crossX < physColumns && crossZ < physRows) physOpen[crossX + crossZ * physColumns] = true;
                    }
                }
            }
        }

        private static RoomRect ToPhysicalRoom(RoomRect logical, int corridorWidth)
        {
            int x = PhysStart(logical.X, corridorWidth);
            int z = PhysStart(logical.Z, corridorWidth);
            int maxX = PhysStart(logical.MaxX, corridorWidth) + corridorWidth - 1;
            int maxZ = PhysStart(logical.MaxZ, corridorWidth) + corridorWidth - 1;
            return new RoomRect(x, z, maxX - x + 1, maxZ - z + 1);
        }

        /// <summary>
        /// Boss 房内离入口最远的物理格：从出生格做整张图的 BFS，在 Boss 房范围内取距离最大的格。
        /// 距离沿真实走廊计算，等价于从玩家走来的入口进房后跑得最远的位置。
        /// </summary>
        private static Vector2Int FindBossExitCell(bool[] physOpen, int physColumns, int physRows, RoomRect boss, Vector2Int startCell)
        {
            int total = physColumns * physRows;
            int[] distance = new int[total];
            for (int i = 0; i < total; i++) distance[i] = -1;

            var queue = new Queue<int>();
            int startIndex = startCell.x + startCell.y * physColumns;
            if (startIndex >= 0 && startIndex < total && physOpen[startIndex])
            {
                distance[startIndex] = 0;
                queue.Enqueue(startIndex);
            }
            int bestX = boss.X + boss.Width / 2;
            int bestZ = boss.Z + boss.Height / 2;
            int bestDistance = -1;
            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                int cx = current % physColumns;
                int cz = current / physColumns;
                int d = distance[current];
                if (boss.Contains(cx, cz) && d > bestDistance)
                {
                    bestDistance = d;
                    bestX = cx;
                    bestZ = cz;
                }
                EnqueueOpen(physOpen, physColumns, physRows, cx + 1, cz, d + 1, distance, queue);
                EnqueueOpen(physOpen, physColumns, physRows, cx - 1, cz, d + 1, distance, queue);
                EnqueueOpen(physOpen, physColumns, physRows, cx, cz + 1, d + 1, distance, queue);
                EnqueueOpen(physOpen, physColumns, physRows, cx, cz - 1, d + 1, distance, queue);
            }
            return new Vector2Int(bestX, bestZ);
        }

        /// <summary>Boss 房边界外第一圈路面格：玩家进房时每个入口格摆一扇荆棘门。</summary>
        private static List<Vector2Int> CollectBossEntrances(bool[] physOpen, int physColumns, int physRows, RoomRect boss)
        {
            var entrances = new List<Vector2Int>(8);
            for (int cz = boss.Z; cz <= boss.MaxZ; cz++)
            {
                for (int cx = boss.X; cx <= boss.MaxX; cx++)
                {
                    TryAddEntrance(physOpen, physColumns, physRows, boss, cx + 1, cz, entrances);
                    TryAddEntrance(physOpen, physColumns, physRows, boss, cx - 1, cz, entrances);
                    TryAddEntrance(physOpen, physColumns, physRows, boss, cx, cz + 1, entrances);
                    TryAddEntrance(physOpen, physColumns, physRows, boss, cx, cz - 1, entrances);
                }
            }
            return entrances;
        }

        private static void TryAddEntrance(bool[] physOpen, int physColumns, int physRows, RoomRect boss, int nx, int nz, List<Vector2Int> entrances)
        {
            if (nx < 0 || nx >= physColumns || nz < 0 || nz >= physRows) return;
            if (boss.Contains(nx, nz)) return;
            if (!physOpen[nx + nz * physColumns]) return;
            var cell = new Vector2Int(nx, nz);
            if (entrances.Contains(cell)) return;
            entrances.Add(cell);
        }

        private static Vector3 CellCenter(float cx, float cz, float cellSize, Vector3 origin)
        {
            return new Vector3(origin.x + cx * cellSize, 0f, origin.z + cz * cellSize);
        }

        private static Vector3 RoomCenterWorld(RoomRect rect, float cellSize, Vector3 origin)
        {
            float cx = rect.X + (rect.Width - 1) * 0.5f;
            float cz = rect.Z + (rect.Height - 1) * 0.5f;
            return new Vector3(origin.x + cx * cellSize, 0f, origin.z + cz * cellSize);
        }

        /// <summary>矩形范围内离 refCell 最近的路面格；整个矩形都是墙时原样返回 refCell。</summary>
        private static Vector2Int NearestOpenInRect(bool[] open, int columns, int rows, RoomRect rect, Vector2Int refCell)
        {
            Vector2Int best = refCell;
            int bestDistance = int.MaxValue;
            for (int cz = rect.Z; cz <= rect.MaxZ; cz++)
            {
                for (int cx = rect.X; cx <= rect.MaxX; cx++)
                {
                    if (cx < 0 || cx >= columns || cz < 0 || cz >= rows) continue;
                    if (!open[cx + cz * columns]) continue;
                    int distance = (cx - refCell.x) * (cx - refCell.x) + (cz - refCell.y) * (cz - refCell.y);
                    if (distance >= bestDistance) continue;
                    bestDistance = distance;
                    best = new Vector2Int(cx, cz);
                }
            }
            return best;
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
                Vector3 center = RoomCenterWorld(rect, cellSize, origin);
                center.y = y;
                CreateBox("RoomFloor", root, center,
                    new Vector3(rect.Width * cellSize, RoomFloorThickness, rect.Height * cellSize), material, false);
            }
        }

        /// <summary>
        /// 墙格只生成碰撞体、不生成可见几何：按行合并成横向长条，剩下的孤立格再按列合并成竖向长条。
        /// 碰撞高度 wallHeight，和自然植被一起把走廊围出来。
        /// </summary>
        private static void BuildWallColliders(Transform root, bool[] open, int columns, int rows, float cellSize, Vector3 origin, float wallHeight)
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
                    CreateInvisibleCollider("WallCollider", root, center, new Vector3(length * cellSize, wallHeight, cellSize));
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
                    CreateInvisibleCollider("WallCollider", root, center, new Vector3(cellSize, wallHeight, length * cellSize));
                }
            }
        }

        /// <summary>
        /// 自然墙体：每个墙格按 wallPropsPerCell 摆墙内自然物（树 / 岩石 / 灌木），格内抖动、随机朝向、随机缩放、按包围盒落地；
        /// 贴着路面的墙格再朝路面一侧摆 1 个矮灌木 / 发光植物。墙预制体为空时用代码兜底的树。
        /// </summary>
        private static void BuildWallProps(Transform root, MazeLayout layout, bool[] open, int columns, int rows, float cellSize, Vector3 origin, System.Random rng)
        {
            GameObject[] wallPrefabs = layout.wallPrefabs;
            bool useFallback = wallPrefabs == null || wallPrefabs.Length == 0;
            GameObject fallbackTree = useFallback ? CreateFallbackTree(root) : null;
            GameObject[] edgePrefabs = layout.wallEdgePrefabs;
            bool hasEdge = edgePrefabs != null && edgePrefabs.Length > 0;

            float amount = Mathf.Max(0f, layout.wallPropsPerCell);
            int baseCount = Mathf.FloorToInt(amount);
            float fraction = amount - baseCount;
            Vector2 scaleRange = layout.wallPropScaleRange;
            if (scaleRange.y < scaleRange.x)
            {
                float swap = scaleRange.x;
                scaleRange.x = scaleRange.y;
                scaleRange.y = swap;
            }
            scaleRange.x = Mathf.Max(0.05f, scaleRange.x);
            scaleRange.y = Mathf.Max(scaleRange.x, scaleRange.y);

            for (int cz = 0; cz < rows; cz++)
            {
                for (int cx = 0; cx < columns; cx++)
                {
                    if (open[cx + cz * columns]) continue;
                    Vector3 cellCenter = CellCenter(cx, cz, cellSize, origin);
                    int propCount = baseCount;
                    if (fraction > 0f && rng.NextDouble() < fraction) propCount++;

                    for (int i = 0; i < propCount; i++)
                    {
                        GameObject prefab = useFallback ? fallbackTree : PickPrefab(wallPrefabs, rng);
                        if (prefab == null) prefab = fallbackTree;
                        if (prefab == null) continue;

                        float jitterX = (float)(rng.NextDouble() * 2.0 - 1.0) * WallPropJitter * cellSize;
                        float jitterZ = (float)(rng.NextDouble() * 2.0 - 1.0) * WallPropJitter * cellSize;
                        Vector3 position = new Vector3(cellCenter.x + jitterX, 0f, cellCenter.z + jitterZ);
                        float scale = Mathf.Lerp(scaleRange.x, scaleRange.y, (float)rng.NextDouble());
                        PlaceGroundedProp(prefab, root, position, scale, (float)(rng.NextDouble() * 360.0));
                    }

                    if (!hasEdge) continue;
                    if (!HasWalkableNeighbor(open, columns, rows, cx, cz, out int dirX, out int dirZ, rng)) continue;
                    GameObject edgePrefab = PickPrefab(edgePrefabs, rng);
                    if (edgePrefab == null) continue;

                    float sideJitter = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.1f * cellSize;
                    Vector3 edgePosition = new Vector3(
                        cellCenter.x + dirX * WallEdgeOffset * cellSize + (dirX == 0 ? sideJitter : 0f),
                        0f,
                        cellCenter.z + dirZ * WallEdgeOffset * cellSize + (dirZ == 0 ? sideJitter : 0f));
                    float edgeScale = Mathf.Lerp(scaleRange.x * 0.82f, scaleRange.y * 0.82f, (float)rng.NextDouble());
                    PlaceGroundedProp(edgePrefab, root, edgePosition, edgeScale, (float)(rng.NextDouble() * 360.0));
                }
            }

            if (fallbackTree != null) UnityEngine.Object.DestroyImmediate(fallbackTree);
        }

        private static GameObject PickPrefab(GameObject[] prefabs, System.Random rng)
        {
            if (prefabs == null || prefabs.Length == 0) return null;
            return prefabs[rng.Next(prefabs.Length)];
        }

        /// <summary>墙格是否贴着路面格；是则随机挑一个方向（dx,dz）朝它摆边缘植物。</summary>
        private static bool HasWalkableNeighbor(bool[] open, int columns, int rows, int cx, int cz, out int dirX, out int dirZ, System.Random rng)
        {
            int mask = 0;
            if (cx > 0 && open[cx - 1 + cz * columns]) mask |= 1;
            if (cx < columns - 1 && open[cx + 1 + cz * columns]) mask |= 2;
            if (cz > 0 && open[cx + (cz - 1) * columns]) mask |= 4;
            if (cz < rows - 1 && open[cx + (cz + 1) * columns]) mask |= 8;
            if (mask == 0)
            {
                dirX = 0;
                dirZ = 0;
                return false;
            }

            int total = 0;
            for (int bit = 0; bit < 4; bit++)
            {
                if ((mask & (1 << bit)) != 0) total++;
            }
            int pick = rng.Next(total);
            int chosen = 0;
            for (int bit = 0; bit < 4; bit++)
            {
                if ((mask & (1 << bit)) == 0) continue;
                if (pick == 0)
                {
                    chosen = bit;
                    break;
                }
                pick--;
            }

            switch (chosen)
            {
                case 0:
                    dirX = -1;
                    dirZ = 0;
                    break;
                case 1:
                    dirX = 1;
                    dirZ = 0;
                    break;
                case 2:
                    dirX = 0;
                    dirZ = -1;
                    break;
                default:
                    dirX = 0;
                    dirZ = 1;
                    break;
            }
            return true;
        }

        /// <summary>实例化一个自然物并按渲染包围盒落地：x/z 对齐 position，底部贴 y = 0。</summary>
        private static bool PlaceGroundedProp(GameObject prefab, Transform root, Vector3 position, float scale, float yaw)
        {
            if (prefab == null) return false;
            GameObject go = UnityEngine.Object.Instantiate(prefab, root);
            if (!go.activeSelf) go.SetActive(true);
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation;
            go.transform.localScale = go.transform.localScale * Mathf.Max(0.05f, scale);

            Bounds b = Measure(go);
            if (b.size.sqrMagnitude < 0.0001f)
            {
                UnityEngine.Object.DestroyImmediate(go);
                return false;
            }

            go.transform.position = new Vector3(position.x - b.center.x, -b.min.y, position.z - b.center.z);
            go.name = prefab.name;
            return true;
        }

        /// <summary>墙预制体为空时的代码兜底：胶囊树干 + 两块旋转立方体树冠拼成的低多边形树。</summary>
        private static GameObject CreateFallbackTree(Transform root)
        {
            Material bark = CreateLitMaterial(new Color(0.20f, 0.14f, 0.09f, 1f), 0.1f, 0f);
            Material leaf = CreateLitMaterial(new Color(0.11f, 0.27f, 0.12f, 1f), 0.12f, 0f);

            var tree = new GameObject("FallbackTree");
            tree.transform.SetParent(root, false);
            tree.SetActive(false);

            GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            RemoveCollider(trunk);
            trunk.name = "Trunk";
            trunk.transform.SetParent(tree.transform, false);
            trunk.transform.localPosition = new Vector3(0f, 0.8f, 0f);
            trunk.transform.localScale = new Vector3(0.42f, 0.85f, 0.42f);
            SetSharedMaterial(trunk, bark);

            GameObject crownLow = GameObject.CreatePrimitive(PrimitiveType.Cube);
            RemoveCollider(crownLow);
            crownLow.name = "CrownLow";
            crownLow.transform.SetParent(tree.transform, false);
            crownLow.transform.localPosition = new Vector3(0f, 2.05f, 0f);
            crownLow.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            crownLow.transform.localScale = new Vector3(1.5f, 1.25f, 1.5f);
            SetSharedMaterial(crownLow, leaf);

            GameObject crownHigh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            RemoveCollider(crownHigh);
            crownHigh.name = "CrownHigh";
            crownHigh.transform.SetParent(tree.transform, false);
            crownHigh.transform.localPosition = new Vector3(0f, 2.95f, 0f);
            crownHigh.transform.localRotation = Quaternion.Euler(0f, 22.5f, 0f);
            crownHigh.transform.localScale = new Vector3(0.95f, 1f, 0.95f);
            SetSharedMaterial(crownHigh, leaf);
            return tree;
        }

        private static void RemoveCollider(GameObject go)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.DestroyImmediate(collider);
        }

        private static void SetSharedMaterial(GameObject go, Material material)
        {
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null && material != null) renderer.sharedMaterial = material;
        }

        /// <summary>
        /// 房间装饰：只在房间物理外沿格摆，避开与走廊连通的路口格、出生点 / 入口周围；
        /// 用渲染器包围盒限制在房间内，并和已摆装饰保持间距。没配预制体时什么都不放。
        /// </summary>
        private static void BuildRoomProps(Transform root, MazeLayout layout, List<RoomRect> rooms, bool[] open, int columns, int rows, float cellSize, Vector3 origin, System.Random rng, Vector3 startWorld, Vector3 exitWorld)
        {
            if (layout.roomPropPrefabs == null || layout.roomPropPrefabs.Length == 0 || layout.propsPerRoom <= 0) return;

            var occupied = new List<Bounds>();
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
            go.layer = 0;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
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

        private static void CreateInvisibleCollider(string name, Transform parent, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            go.layer = 0;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.AddComponent<BoxCollider>().size = size;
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
    }
}
