using System.Collections.Generic;
using RogueTPS.Arena;
using RogueTPS.Game;
using RogueTPS.Maps;
using RogueTPS.Progression;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// E2 场景经济内容摆放器：在场地生成后创建宝箱、行脚商摊位与铁砧，统一挂到 "EconomyRoot" 根节点下。
    /// 竞技场与迷宫走各自的摆放规则，所有落点都做地面探测与障碍检测，避免压进掩体或墙体。
    /// </summary>
    public static class EconomySceneSpawner
    {
        private const float ChestSpacing = 8f;
        private const float RelaxedChestSpacing = 2.5f;
        private const float ArenaChestMinRadius = 16f;
        private const float ArenaChestClearance = 10f;
        private const float StallFootprintStep = 1.2f;
        private const float StallFootprintRadius = 0.75f;

        private static readonly VendorItemStand.VendorItemKind[] AllVendorKinds =
        {
            VendorItemStand.VendorItemKind.RareEpicBuff,
            VendorItemStand.VendorItemKind.WeaponUpgrade,
            VendorItemStand.VendorItemKind.MedKit,
            VendorItemStand.VendorItemKind.Rerolls,
            VendorItemStand.VendorItemKind.Equipment,
            VendorItemStand.VendorItemKind.ShieldSupply
        };

        /// <summary>本次摆放实际创建的宝箱数量（含免费箱）。</summary>
        public static int SpawnedChests { get; private set; }

        /// <summary>本次摆放实际创建的行脚商商品展台数量。</summary>
        public static int SpawnedVendorItems { get; private set; }

        /// <summary>本次摆放实际创建的铁砧数量。</summary>
        public static int SpawnedAnvils { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            SpawnedChests = 0;
            SpawnedVendorItems = 0;
            SpawnedAnvils = 0;
        }

        /// <summary>
        /// 摆放本张地图的经济交互物。extraFreeChests 为额外免费普通箱数量；extraVendorStands 为额外行脚商摊位数量
        /// （TreasurePath 路线至少额外 1 个），额外摊位的首件商品享 extraVendorFirstDiscount 折扣。
        /// 场景里已有 EconomyRoot 时先销毁旧根节点再重新生成。
        /// </summary>
        public static void Spawn(GameDirector game, int extraFreeChests = 0, int extraVendorStands = 0, float extraVendorFirstDiscount = 0.5f)
        {
            SpawnedChests = 0;
            SpawnedVendorItems = 0;
            SpawnedAnvils = 0;

            if (game == null) game = GameDirector.Instance;
            ArenaBuilder arena = game != null ? game.Arena : null;
            if (arena == null) arena = Object.FindObjectOfType<ArenaBuilder>();
            MazeGrid grid = MazeGrid.Current;

            GameObject existing = GameObject.Find("EconomyRoot");
            if (existing != null) Object.DestroyImmediate(existing);

            GameObject rootObject = new GameObject("EconomyRoot");
            Transform root = rootObject.transform;

            Vector3 center = arena != null ? arena.ExitPosition : Vector3.zero;
            Vector3 playerSpawn = arena != null ? arena.PlayerSpawn : center;
            float halfSize = arena != null ? arena.HalfSize : 78f;
            float maxAbs = halfSize - 4f;

            var stallPositions = new List<Vector3>();
            var anvilPositions = new List<Vector3>();
            var reservedPoints = new List<Vector3>();
            var reservedCells = new List<Vector2Int>();
            var chestPoints = new List<Vector3>();
            var placedChestCells = new List<Vector2Int>();

            int extraStallCount = Mathf.Max(0, extraVendorStands);
            if (RunModifiers.ActiveRoute == RouteModifier.TreasurePath && extraStallCount < 1) extraStallCount = 1;

            // —— 行脚商摊位位置 ——
            Vector3 baseStallPosition;
            if (grid != null)
            {
                Vector3 startWorld = grid.CellToWorld(grid.StartCell);
                var avoid = new List<Vector3> { startWorld };
                float minSpacing = grid.CellSize * 1.1f;
                if (!TryFindPointNear(startWorld, grid.CellSize * 2.5f, 0f, true, avoid, minSpacing, grid, 0f, out baseStallPosition))
                {
                    baseStallPosition = grid.NearestWalkable(startWorld + new Vector3(grid.CellSize, 0f, grid.CellSize));
                }
                reservedCells.Add(grid.WorldToCell(baseStallPosition));
            }
            else
            {
                Vector3 desired = new Vector3(center.x, 0f, center.z + 20f);
                var avoid = new List<Vector3> { playerSpawn };
                if (!TryFindPointNear(desired, 6f, 0f, true, avoid, 6f, null, maxAbs, out baseStallPosition))
                {
                    baseStallPosition = TryGroundPoint(desired, out Vector3 grounded) ? grounded : desired;
                }
            }
            stallPositions.Add(baseStallPosition);
            reservedPoints.Add(baseStallPosition);

            for (int i = 0; i < extraStallCount; i++)
            {
                Vector3 extraPosition;
                if (grid != null)
                {
                    float side = i % 2 == 0 ? 1f : -1f;
                    float distance = (i / 2 + 1) * grid.CellSize * 1.5f;
                    Vector3 desired = baseStallPosition + new Vector3(side * distance, 0f, 0f);
                    var avoid = new List<Vector3>(reservedPoints);
                    avoid.Add(grid.CellToWorld(grid.StartCell));
                    if (!TryFindPointNear(desired, grid.CellSize * 2f, 0f, true, avoid, 4.5f, grid, 0f, out extraPosition))
                    {
                        extraPosition = FindFallbackMazeStallPoint(grid, reservedCells);
                    }
                    reservedCells.Add(grid.WorldToCell(extraPosition));
                }
                else
                {
                    float side = i % 2 == 0 ? 1f : -1f;
                    float distance = (i / 2 + 1) * 7.5f;
                    Vector3 desired = baseStallPosition + new Vector3(side * distance, 0f, 0f);
                    var avoid = new List<Vector3> { playerSpawn };
                    avoid.AddRange(reservedPoints);
                    if (!TryFindPointNear(desired, 6f, 0f, true, avoid, 5.5f, null, maxAbs, out extraPosition))
                    {
                        extraPosition = TryGroundPoint(desired, out Vector3 grounded) ? grounded : desired;
                    }
                }
                stallPositions.Add(extraPosition);
                reservedPoints.Add(extraPosition);
            }

            // —— 主摊位旁铁砧 ——
            Vector3 anvilDesired = baseStallPosition + new Vector3(2.5f, 0f, 0f);
            Vector3 baseAnvilPosition;
            {
                var avoid = new List<Vector3>(reservedPoints);
                if (grid != null)
                {
                    if (!TryFindPointNear(anvilDesired, grid.CellSize * 0.8f, 0.75f, false, avoid, 2.2f, grid, 0f, out baseAnvilPosition))
                    {
                        baseAnvilPosition = grid.NearestWalkable(anvilDesired);
                    }
                }
                else
                {
                    if (!TryFindPointNear(anvilDesired, 2f, 0.75f, false, avoid, 2.2f, null, maxAbs, out baseAnvilPosition))
                    {
                        baseAnvilPosition = TryGroundPoint(anvilDesired, out Vector3 grounded) ? grounded : anvilDesired;
                    }
                }
                anvilPositions.Add(baseAnvilPosition);
                reservedPoints.Add(baseAnvilPosition);
                if (grid != null) reservedCells.Add(grid.WorldToCell(baseAnvilPosition));
            }

            // —— 宝箱：3 普通 + 1 稀有 ——
            for (int i = 0; i < 4; i++)
            {
                bool rare = i == 3;
                Vector3 point;
                bool found;
                if (grid != null)
                {
                    found = TryFindMazeChestPoint(grid, placedChestCells, reservedCells, out Vector2Int cell, out point);
                    if (found) placedChestCells.Add(cell);
                }
                else
                {
                    found = TryFindArenaChestPoint(center, playerSpawn, halfSize, chestPoints, reservedPoints, out point);
                }
                if (!found) continue;

                ChestInteractable chest = ChestInteractable.Create(point, rare);
                chest.transform.SetParent(root, true);
                chestPoints.Add(point);
                SpawnedChests++;
            }

            // —— 额外免费普通箱 ——
            int freeCount = Mathf.Max(0, extraFreeChests);
            for (int i = 0; i < freeCount; i++)
            {
                Vector3 point;
                bool found;
                if (grid != null)
                {
                    found = TryFindMazeFreeChestPoint(grid, placedChestCells, reservedCells, out Vector2Int cell, out point);
                    if (!found) found = TryFindMazeChestPoint(grid, placedChestCells, reservedCells, out cell, out point);
                    if (found) placedChestCells.Add(cell);
                }
                else
                {
                    found = TryFindArenaFreeChestPoint(arena, center, playerSpawn, halfSize, chestPoints, reservedPoints, out point);
                    if (!found) found = TryFindArenaChestPoint(center, playerSpawn, halfSize, chestPoints, reservedPoints, out point);
                }
                if (!found) continue;

                ChestInteractable chest = ChestInteractable.Create(point, false, true);
                chest.transform.SetParent(root, true);
                chestPoints.Add(point);
                SpawnedChests++;
            }

            // —— 摊位与商品展台 ——
            for (int i = 0; i < stallPositions.Count; i++)
            {
                CreateVendorStall(root, game, stallPositions[i], i > 0, extraVendorFirstDiscount);
            }

            // —— 铁砧 ——
            for (int i = 0; i < anvilPositions.Count; i++)
            {
                AnvilInteractable anvil = AnvilInteractable.Create(anvilPositions[i]);
                anvil.transform.SetParent(root, true);
                SpawnedAnvils++;
            }
        }

        private static void CreateVendorStall(Transform root, GameDirector game, Vector3 position, bool applyFirstDiscount, float firstDiscount)
        {
            GameObject stallObject = new GameObject("VendorStall");
            stallObject.transform.SetParent(root, true);
            stallObject.transform.position = position;
            BuildCanopy(stallObject.transform);

            List<VendorItemStand.VendorItemKind> kinds = PickVendorKinds(game, 3);
            for (int i = 0; i < kinds.Count; i++)
            {
                float discount = applyFirstDiscount && i == 0 ? Mathf.Max(0f, firstDiscount) : 1f;
                float offsetX = (i - (kinds.Count - 1) * 0.5f) * 1.15f;
                Vector3 itemPosition = position + new Vector3(offsetX, 0f, 0f);
                VendorItemStand stand = VendorItemStand.Create(
                    itemPosition,
                    kinds[i],
                    VendorItemStand.BasePriceFor(kinds[i]),
                    discount);
                stand.transform.SetParent(root, true);
                SpawnedVendorItems++;
            }
        }

        private static void BuildCanopy(Transform parent)
        {
            Color pillarColor = new Color(0.27f, 0.17f, 0.09f, 1f);
            Color roofColor = new Color(0.20f, 0.12f, 0.06f, 1f);

            PropVisuals.CreateBox(parent, "Pillar", new Vector3(-1.4f, 1.50f, -1.2f), new Vector3(0.18f, 3.0f, 0.18f), pillarColor);
            PropVisuals.CreateBox(parent, "Pillar", new Vector3(1.4f, 1.50f, -1.2f), new Vector3(0.18f, 3.0f, 0.18f), pillarColor);
            PropVisuals.CreateBox(parent, "Pillar", new Vector3(-1.4f, 1.50f, 1.2f), new Vector3(0.18f, 3.0f, 0.18f), pillarColor);
            PropVisuals.CreateBox(parent, "Pillar", new Vector3(1.4f, 1.50f, 1.2f), new Vector3(0.18f, 3.0f, 0.18f), pillarColor);
            PropVisuals.CreateBox(parent, "Roof", new Vector3(0f, 3.08f, 0f), new Vector3(3.4f, 0.16f, 2.8f), roofColor);
        }

        private static List<VendorItemStand.VendorItemKind> PickVendorKinds(GameDirector game, int count)
        {
            var pool = new List<VendorItemStand.VendorItemKind>(AllVendorKinds.Length);
            for (int i = 0; i < AllVendorKinds.Length; i++)
            {
                VendorItemStand.VendorItemKind kind = AllVendorKinds[i];
                if (IsVendorKindAvailable(game, kind)) pool.Add(kind);
            }

            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                VendorItemStand.VendorItemKind swap = pool[i];
                pool[i] = pool[j];
                pool[j] = swap;
            }

            if (pool.Count > count) pool.RemoveRange(count, pool.Count - count);
            return pool;
        }

        private static bool IsVendorKindAvailable(GameDirector game, VendorItemStand.VendorItemKind kind)
        {
            if (kind == VendorItemStand.VendorItemKind.WeaponUpgrade)
            {
                return game != null && game.WeaponLevel < GameDirector.MaxWeaponLevel;
            }
            if (kind == VendorItemStand.VendorItemKind.Equipment)
            {
                return VendorItemStand.HasUnownedEquipment(game);
            }
            return true;
        }

        private static bool TryFindArenaChestPoint(Vector3 center, Vector3 playerSpawn, float halfSize, List<Vector3> chestPoints, List<Vector3> reservedPoints, out Vector3 point)
        {
            float maxRadius = Mathf.Max(ArenaChestMinRadius + 0.5f, halfSize - 10f);
            float boundary = halfSize - 6f;
            for (int attempt = 0; attempt < 200; attempt++)
            {
                float spacing = attempt < 120 ? ChestSpacing : RelaxedChestSpacing;
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float radius = Random.Range(ArenaChestMinRadius, maxRadius);
                Vector3 candidate = new Vector3(center.x + Mathf.Cos(angle) * radius, 0f, center.z + Mathf.Sin(angle) * radius);
                if (Mathf.Abs(candidate.x) > boundary || Mathf.Abs(candidate.z) > boundary) continue;
                if (PlanarDistanceSqr(candidate, playerSpawn) < ArenaChestClearance * ArenaChestClearance) continue;
                if (PlanarDistanceSqr(candidate, center) < ArenaChestClearance * ArenaChestClearance) continue;
                if (!TryGroundPoint(candidate, out Vector3 grounded)) continue;
                if (!IsChestAreaClear(grounded)) continue;
                if (IsTooClose(grounded, reservedPoints, 4f)) continue;
                if (IsTooClose(grounded, chestPoints, spacing)) continue;
                point = grounded;
                return true;
            }
            point = center;
            return false;
        }

        private static bool TryFindArenaFreeChestPoint(ArenaBuilder arena, Vector3 center, Vector3 playerSpawn, float halfSize, List<Vector3> chestPoints, List<Vector3> reservedPoints, out Vector3 point)
        {
            float inner = 3.5f;
            float outer = arena != null ? Mathf.Max(inner + 1f, Mathf.Min(arena.PlazaRadius - 2f, 14f)) : 14f;
            float boundary = halfSize - 6f;
            for (int attempt = 0; attempt < 200; attempt++)
            {
                float spacing = attempt < 120 ? 3f : 1.5f;
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float radius = Random.Range(inner, outer);
                Vector3 candidate = new Vector3(center.x + Mathf.Cos(angle) * radius, 0f, center.z + Mathf.Sin(angle) * radius);
                if (Mathf.Abs(candidate.x) > boundary || Mathf.Abs(candidate.z) > boundary) continue;
                if (PlanarDistanceSqr(candidate, playerSpawn) < 3.5f * 3.5f) continue;
                if (!TryGroundPoint(candidate, out Vector3 grounded)) continue;
                if (!IsChestAreaClear(grounded)) continue;
                if (IsTooClose(grounded, reservedPoints, 3f)) continue;
                if (IsTooClose(grounded, chestPoints, spacing)) continue;
                point = grounded;
                return true;
            }
            point = center;
            return false;
        }

        private static bool TryFindMazeChestPoint(MazeGrid grid, List<Vector2Int> placedCells, List<Vector2Int> reservedCells, out Vector2Int cell, out Vector3 point)
        {
            int span = Mathf.Max(grid.Columns, grid.Rows);
            for (int attempt = 0; attempt < 200; attempt++)
            {
                Vector2Int candidate;
                if (!grid.TryGetRandomWalkable(grid.StartCell, 6, span, grid.ExitCell, true, out candidate))
                {
                    candidate = new Vector2Int(Random.Range(0, grid.Columns), Random.Range(0, grid.Rows));
                }
                if (!grid.IsWalkable(candidate.x, candidate.y)) continue;
                if (grid.IsBossRoom(candidate.x, candidate.y)) continue;
                if (candidate == grid.StartCell || candidate == grid.ExitCell) continue;
                if (Chebyshev(candidate, grid.StartCell) < 6) continue;
                if (Chebyshev(candidate, grid.ExitCell) < 6) continue;
                if (IsCellTooClose(candidate, placedCells, 4)) continue;
                if (IsCellTooClose(candidate, reservedCells, 3)) continue;

                Vector3 world = grid.CellToWorld(candidate);
                if (!TryGroundPoint(world, out Vector3 grounded)) continue;
                if (!IsChestAreaClear(grounded)) continue;
                cell = candidate;
                point = grounded;
                return true;
            }
            cell = grid.StartCell;
            point = grid.CellToWorld(grid.StartCell);
            return false;
        }

        private static bool TryFindMazeFreeChestPoint(MazeGrid grid, List<Vector2Int> placedCells, List<Vector2Int> reservedCells, out Vector2Int cell, out Vector3 point)
        {
            for (int attempt = 0; attempt < 200; attempt++)
            {
                int radius = Random.Range(1, 5);
                int dx = Random.Range(-radius, radius + 1);
                int dz = Random.Range(-radius, radius + 1);
                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != radius) continue;
                int cx = grid.StartCell.x + dx;
                int cz = grid.StartCell.y + dz;
                if (!grid.IsWalkable(cx, cz) || grid.IsBossRoom(cx, cz)) continue;

                Vector2Int candidate = new Vector2Int(cx, cz);
                if (candidate == grid.ExitCell) continue;
                if (IsCellTooClose(candidate, placedCells, 2)) continue;
                if (IsCellTooClose(candidate, reservedCells, 2)) continue;

                Vector3 world = grid.CellToWorld(candidate);
                if (!TryGroundPoint(world, out Vector3 grounded)) continue;
                if (!IsChestAreaClear(grounded)) continue;
                cell = candidate;
                point = grounded;
                return true;
            }
            cell = grid.StartCell;
            point = grid.CellToWorld(grid.StartCell);
            return false;
        }

        private static Vector3 FindFallbackMazeStallPoint(MazeGrid grid, List<Vector2Int> reservedCells)
        {
            Vector3 fallback = grid.NearestWalkable(grid.CellToWorld(grid.StartCell) + new Vector3(grid.CellSize, 0f, grid.CellSize));
            float bestDistance = float.MaxValue;
            for (int cz = 0; cz < grid.Rows; cz++)
            {
                for (int cx = 0; cx < grid.Columns; cx++)
                {
                    if (!grid.IsWalkable(cx, cz) || grid.IsBossRoom(cx, cz)) continue;
                    Vector2Int cell = new Vector2Int(cx, cz);
                    if (cell == grid.StartCell || cell == grid.ExitCell) continue;
                    int startDistance = Chebyshev(cell, grid.StartCell);
                    if (startDistance < 2) continue;
                    if (IsCellTooClose(cell, reservedCells, 2)) continue;
                    Vector3 point = grid.CellToWorld(cell);
                    if (!IsStallAreaClear(point)) continue;
                    if (startDistance < bestDistance)
                    {
                        bestDistance = startDistance;
                        fallback = point;
                    }
                }
            }
            return fallback;
        }

        private static bool TryFindPointNear(Vector3 desired, float searchRadius, float clearance, bool wideFootprint, List<Vector3> avoidPoints, float avoidSpacing, MazeGrid grid, float maxAbs, out Vector3 point)
        {
            for (int attempt = 0; attempt < 200; attempt++)
            {
                Vector3 candidate;
                if (attempt == 0)
                {
                    candidate = desired;
                }
                else
                {
                    Vector2 offset = Random.insideUnitCircle * searchRadius;
                    candidate = new Vector3(desired.x + offset.x, 0f, desired.z + offset.y);
                }

                if (maxAbs > 0f && (Mathf.Abs(candidate.x) > maxAbs || Mathf.Abs(candidate.z) > maxAbs)) continue;
                if (grid != null)
                {
                    Vector2Int cell = grid.WorldToCell(candidate);
                    if (!grid.IsWalkable(cell.x, cell.y) || grid.IsBossRoom(cell.x, cell.y)) continue;
                }

                if (!TryGroundPoint(candidate, out Vector3 grounded)) continue;
                if (wideFootprint)
                {
                    if (!IsStallAreaClear(grounded)) continue;
                }
                else
                {
                    if (!IsChestAreaClear(grounded, clearance)) continue;
                }
                if (IsTooClose(grounded, avoidPoints, avoidSpacing)) continue;

                point = grounded;
                return true;
            }
            point = desired;
            return false;
        }

        private static bool TryGroundPoint(Vector3 candidate, out Vector3 grounded)
        {
            grounded = candidate;
            if (!Physics.Raycast(new Vector3(candidate.x, 5f, candidate.z), Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore))
            {
                return false;
            }
            if (hit.point.y < -0.5f || hit.point.y > 0.35f) return false;
            grounded = hit.point;
            return true;
        }

        private static bool IsChestAreaClear(Vector3 point, float radius)
        {
            return !Physics.CheckSphere(point + Vector3.up * 1.0f, radius, ~0, QueryTriggerInteraction.Ignore);
        }

        private static bool IsChestAreaClear(Vector3 point)
        {
            return IsChestAreaClear(point, 0.8f);
        }

        private static bool IsStallAreaClear(Vector3 point)
        {
            Vector3 center = point + Vector3.up * 1.0f;
            for (int ix = -1; ix <= 1; ix++)
            {
                for (int iz = -1; iz <= 1; iz++)
                {
                    Vector3 sample = center + new Vector3(ix * StallFootprintStep, 0f, iz * StallFootprintStep);
                    if (Physics.CheckSphere(sample, StallFootprintRadius, ~0, QueryTriggerInteraction.Ignore)) return false;
                }
            }
            return true;
        }

        private static bool IsTooClose(Vector3 point, List<Vector3> others, float minDistance)
        {
            if (others == null) return false;
            float sqr = minDistance * minDistance;
            for (int i = 0; i < others.Count; i++)
            {
                if (PlanarDistanceSqr(point, others[i]) < sqr) return true;
            }
            return false;
        }

        private static float PlanarDistanceSqr(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        private static bool IsCellTooClose(Vector2Int cell, List<Vector2Int> others, int minCells)
        {
            for (int i = 0; i < others.Count; i++)
            {
                int dx = Mathf.Abs(others[i].x - cell.x);
                int dz = Mathf.Abs(others[i].y - cell.y);
                if (Mathf.Max(dx, dz) < minCells) return true;
            }
            return false;
        }

        private static int Chebyshev(Vector2Int a, Vector2Int b)
        {
            return Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
        }
    }
}
