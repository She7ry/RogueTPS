using System.Collections.Generic;
using RogueTPS.Arena;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Maps;
using RogueTPS.Player;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// E5 额外世界搭建器：每张地图生成 10 个元素桶（5 冰 + 5 雷），非迷宫图额外生成 2 组弹跳垫 + 高空平台 + 空中补给箱。
    /// 全部挂到名为 ExtraWorld 的根物体下，随场景重载自动销毁。
    /// </summary>
    public sealed class ExtraWorldBuilder : MonoBehaviour
    {
        private const int BarrelTotal = 10;
        private const int IceBarrelCount = 5;
        private const float BarrelClearRadius = 5f;
        private const float BarrelMinSpacing = 2f;
        private const float PadMinCenterOffset = 8f;
        private const float PadBoundaryMargin = 10f;
        private const float PlatformSize = 6f;
        private const float PlatformThickness = 0.4f;
        private const float PlatformTopY = 6f;
        private const float PlatformDistance = 4.5f;
        private const float RewardRadius = 1.5f;
        private const float RewardHealAmount = 25f;
        private const int RewardCoins = 15;

        private static readonly Color PlatformColor = new Color(0.56f, 0.72f, 0.85f, 1f);
        private static readonly Color RewardColor = new Color(1f, 0.82f, 0.32f, 1f);

        private readonly List<RewardSlot> _rewards = new List<RewardSlot>();

        /// <summary>本张地图实际生成的元素桶数量。</summary>
        public static int BarrelCount { get; private set; }

        /// <summary>本张地图实际生成的弹跳垫数量。</summary>
        public static int JumpPadCount { get; private set; }

        /// <summary>本张地图实际生成的高空平台数量。</summary>
        public static int HighPlatformCount { get; private set; }

        /// <summary>本张地图累计被玩家领取的空中补给箱数量。</summary>
        public static int RewardPickupsCollected { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ResetCounts();
        }

        /// <summary>
        /// 在场景生成完毕、玩家生成后调用：重建 ExtraWorld 根并摆放元素桶、弹跳垫、高空平台与补给箱。
        /// 同时清空上一张地图残留的晶币与静态计数。
        /// </summary>
        public static void Build(GameDirector game)
        {
            if (game == null) game = GameDirector.Instance;
            ResetCounts();

            GameObject existing = GameObject.Find("ExtraWorld");
            if (existing != null)
            {
                if (Application.isPlaying) Destroy(existing);
                else DestroyImmediate(existing);
            }

            CoinPickup.ClearAll();
            if (game == null) return;

            var root = new GameObject("ExtraWorld");
            ExtraWorldBuilder builder = root.AddComponent<ExtraWorldBuilder>();
            ArenaBuilder arena = game.Arena;
            MazeGrid grid = MazeGrid.Current;

            BuildBarrels(root.transform, arena, grid);

            bool isMaze = grid != null || (arena != null && arena.IsMaze);
            if (!isMaze) BuildJumpPadsAndPlatforms(builder, root.transform, arena);

            Physics.SyncTransforms();
        }

        private static void ResetCounts()
        {
            BarrelCount = 0;
            JumpPadCount = 0;
            HighPlatformCount = 0;
            RewardPickupsCollected = 0;
        }

        private static void BuildBarrels(Transform root, ArenaBuilder arena, MazeGrid grid)
        {
            var kinds = new List<ElementalBarrelKind>(BarrelTotal);
            for (int i = 0; i < BarrelTotal; i++)
            {
                kinds.Add(i < IceBarrelCount ? ElementalBarrelKind.Ice : ElementalBarrelKind.Thunder);
            }
            for (int i = kinds.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                ElementalBarrelKind temp = kinds[i];
                kinds[i] = kinds[j];
                kinds[j] = temp;
            }

            var placed = new List<Vector3>(BarrelTotal);
            int created = 0;
            for (int i = 0; i < kinds.Count; i++)
            {
                Vector3 point;
                bool found = grid != null
                    ? TryFindMazeBarrelPoint(grid, arena, placed, out point)
                    : TryFindArenaBarrelPoint(arena, placed, out point);
                if (!found) continue;

                ElementalBarrel barrel = ElementalBarrel.Create(point, kinds[i]);
                if (barrel == null) continue;
                barrel.transform.SetParent(root, true);
                placed.Add(point);
                created++;
            }
            BarrelCount = created;
        }

        private static bool TryFindArenaBarrelPoint(ArenaBuilder arena, List<Vector3> placed, out Vector3 point)
        {
            float halfSize = arena != null ? arena.HalfSize : 78f;
            float limit = Mathf.Max(1f, halfSize - 8f);
            Vector3 exit = arena != null ? arena.ExitPosition : Vector3.zero;
            Vector3 spawn = arena != null ? arena.PlayerSpawn : Vector3.zero;

            for (int attempt = 0; attempt < 40; attempt++)
            {
                float x = Random.Range(-limit, limit);
                float z = Random.Range(-limit, limit);
                if (!TryGroundPoint(new Vector3(x, 0f, z), out Vector3 grounded)) continue;
                if (Mathf.Abs(grounded.y) > 0.75f) continue;
                if (!IsBarrelSpotValid(grounded, spawn, exit, placed, false)) continue;
                point = grounded;
                return true;
            }

            for (int ring = 0; ring < 6; ring++)
            {
                float radius = Mathf.Min(limit * 0.92f, 12f + ring * 8f);
                if (radius <= 0.5f) radius = limit * 0.5f;
                for (int a = 0; a < 16; a++)
                {
                    float angle = a * Mathf.PI * 2f / 16f + ring * 0.13f;
                    Vector3 candidate = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                    if (Mathf.Abs(candidate.x) > limit || Mathf.Abs(candidate.z) > limit) continue;
                    if (!TryGroundPoint(candidate, out Vector3 grounded)) continue;
                    if (!IsBarrelSpotValid(grounded, spawn, exit, placed, false)) continue;
                    point = grounded;
                    return true;
                }
            }

            for (int a = 0; a < 24; a++)
            {
                float angle = a * Mathf.PI * 2f / 24f;
                float radius = limit * 0.7f;
                Vector3 candidate = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                if (!IsBarrelSpotValid(candidate, spawn, exit, placed, true)) continue;
                point = candidate;
                return true;
            }

            point = Vector3.zero;
            return false;
        }

        private static bool TryFindMazeBarrelPoint(MazeGrid grid, ArenaBuilder arena, List<Vector3> placed, out Vector3 point)
        {
            Vector3 spawn = arena != null ? arena.PlayerSpawn : grid.CellToWorld(grid.StartCell);
            Vector3 exit = arena != null ? arena.ExitPosition : grid.CellToWorld(grid.ExitCell);

            for (int pass = 0; pass < 3; pass++)
            {
                bool allowRooms = pass >= 1;
                bool ignoreObstacles = pass >= 2;
                for (int attempt = 0; attempt < 40; attempt++)
                {
                    int cx = Random.Range(0, grid.Columns);
                    int cz = Random.Range(0, grid.Rows);
                    if (!IsMazeCellUsable(grid, cx, cz, allowRooms, pass == 1)) continue;

                    Vector3 candidate = grid.CellToWorld(cx, cz);
                    if (!IsBarrelSpotValid(candidate, spawn, exit, placed, ignoreObstacles)) continue;
                    point = candidate;
                    return true;
                }
            }

            var cells = new List<Vector2Int>();
            grid.GetWalkableCells(cells);
            if (cells.Count > 0)
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    bool ignoreObstacles = pass >= 1;
                    int start = Random.Range(0, cells.Count);
                    for (int i = 0; i < cells.Count; i++)
                    {
                        Vector2Int cell = cells[(start + i) % cells.Count];
                        if (!IsMazeCellUsable(grid, cell.x, cell.y, true, pass == 0)) continue;

                        Vector3 candidate = grid.CellToWorld(cell);
                        if (!IsBarrelSpotValid(candidate, spawn, exit, placed, ignoreObstacles)) continue;
                        point = candidate;
                        return true;
                    }
                }
            }

            point = Vector3.zero;
            return false;
        }

        private static bool IsMazeCellUsable(MazeGrid grid, int cx, int cz, bool allowRooms, bool avoidStartRoom)
        {
            if (!grid.IsWalkable(cx, cz)) return false;
            if (grid.IsBossRoom(cx, cz)) return false;
            if (!allowRooms && grid.IsRoom(cx, cz)) return false;
            if (avoidStartRoom)
            {
                int dx = Mathf.Abs(cx - grid.StartCell.x);
                int dz = Mathf.Abs(cz - grid.StartCell.y);
                if (dx <= 2 && dz <= 2) return false;
            }
            return true;
        }

        private static bool IsBarrelSpotValid(Vector3 candidate, Vector3 spawn, Vector3 exit, List<Vector3> placed, bool ignoreObstacles)
        {
            if (HorizontalSqr(candidate, spawn) < BarrelClearRadius * BarrelClearRadius) return false;
            if (HorizontalSqr(candidate, exit) < BarrelClearRadius * BarrelClearRadius) return false;

            float spacingSqr = BarrelMinSpacing * BarrelMinSpacing;
            for (int i = 0; i < placed.Count; i++)
            {
                if (HorizontalSqr(candidate, placed[i]) < spacingSqr) return false;
            }

            if (!ignoreObstacles && Physics.CheckSphere(candidate + Vector3.up * 1f, 0.8f, ~0, QueryTriggerInteraction.Ignore))
            {
                return false;
            }
            return true;
        }

        private static void BuildJumpPadsAndPlatforms(ExtraWorldBuilder builder, Transform root, ArenaBuilder arena)
        {
            float halfSize = arena != null ? arena.HalfSize : 78f;
            float plazaRadius = arena != null ? arena.PlazaRadius : 16f;
            Vector3 spawn = arena != null ? arena.PlayerSpawn : Vector3.zero;
            Vector3 exit = arena != null ? arena.ExitPosition : Vector3.zero;

            var padPoints = new List<Vector3>(2);
            var platformCenters = new List<Vector3>(2);

            for (int i = 0; i < 2; i++)
            {
                if (!TryFindPadAndPlatform(halfSize, plazaRadius, spawn, exit, padPoints, platformCenters,
                        out Vector3 padPoint, out Vector3 platformCenter))
                {
                    continue;
                }

                JumpPad pad = JumpPad.Create(padPoint);
                if (pad != null)
                {
                    pad.transform.SetParent(root, true);
                    padPoints.Add(padPoint);
                    JumpPadCount++;
                }

                if (CreatePlatform(root, platformCenter))
                {
                    platformCenters.Add(platformCenter);
                    HighPlatformCount++;
                    CreateRewardChest(builder, root, platformCenter);
                }
            }
        }

        private static bool TryFindPadAndPlatform(float halfSize, float plazaRadius, Vector3 spawn, Vector3 exit,
            List<Vector3> padPoints, List<Vector3> platformCenters, out Vector3 padPoint, out Vector3 platformCenter)
        {
            float limit = Mathf.Max(2f, halfSize - PadBoundaryMargin);
            float minRadius = plazaRadius + PadMinCenterOffset;

            for (int i = 0; i < 120; i++)
            {
                Vector3 candidate;
                if (i < 80)
                {
                    candidate = new Vector3(Random.Range(-limit, limit), 0f, Random.Range(-limit, limit));
                }
                else
                {
                    float radius = Mathf.Min(limit * 0.9f, minRadius + 4f + (i - 80) * 0.5f);
                    float angle = (i - 80) * 0.85f;
                    candidate = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                    if (Mathf.Abs(candidate.x) > limit || Mathf.Abs(candidate.z) > limit) continue;
                }

                if (HorizontalSqr(candidate, Vector3.zero) < minRadius * minRadius) continue;
                if (HorizontalSqr(candidate, spawn) < 36f || HorizontalSqr(candidate, exit) < 36f) continue;
                if (IsNearAny(candidate, padPoints, 8f) || IsNearAny(candidate, platformCenters, 7f)) continue;
                if (!TryGroundPoint(candidate, out Vector3 grounded)) continue;
                if (Mathf.Abs(grounded.y) > 0.75f) continue;
                if (IsNearAny(grounded, padPoints, 8f) || IsNearAny(grounded, platformCenters, 7f)) continue;
                if (Physics.CheckSphere(grounded + Vector3.up * 1.1f, 0.9f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (!TryFindPlatformCenter(grounded, halfSize, plazaRadius, spawn, exit, padPoints, platformCenters, true, out Vector3 platform)) continue;

                padPoint = grounded;
                platformCenter = platform;
                return true;
            }

            for (int i = 0; i < 24; i++)
            {
                float radius = Mathf.Clamp(minRadius + 2f, 4f, limit * 0.85f);
                float angle = i * Mathf.PI * 2f / 24f + padPoints.Count * 1.1f;
                Vector3 candidate = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                if (Mathf.Abs(candidate.x) > limit || Mathf.Abs(candidate.z) > limit) continue;
                if (IsNearAny(candidate, padPoints, 8f) || IsNearAny(candidate, platformCenters, 7f)) continue;
                if (!TryFindPlatformCenter(candidate, halfSize, plazaRadius, spawn, exit, padPoints, platformCenters, false, out Vector3 platform)) continue;

                padPoint = candidate;
                platformCenter = platform;
                return true;
            }

            padPoint = Vector3.zero;
            platformCenter = Vector3.zero;
            return false;
        }

        private static bool TryFindPlatformCenter(Vector3 pad, float halfSize, float plazaRadius, Vector3 spawn, Vector3 exit,
            List<Vector3> padPoints, List<Vector3> platformCenters, bool checkObstacles, out Vector3 platformCenter)
        {
            float startAngle = Random.Range(0f, Mathf.PI * 2f);
            float minPlatformRadius = plazaRadius + 3.5f;
            for (int i = 0; i < 8; i++)
            {
                float angle = startAngle + i * (Mathf.PI * 2f / 8f);
                Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 center = new Vector3(pad.x + direction.x * PlatformDistance, pad.y, pad.z + direction.z * PlatformDistance);

                if (Mathf.Abs(center.x) > halfSize - 4f || Mathf.Abs(center.z) > halfSize - 4f) continue;
                if (HorizontalSqr(center, Vector3.zero) < minPlatformRadius * minPlatformRadius) continue;
                if (HorizontalSqr(center, spawn) < 25f || HorizontalSqr(center, exit) < 25f) continue;
                if (IsNearAny(center, padPoints, 5f) || IsNearAny(center, platformCenters, 8f)) continue;

                if (checkObstacles)
                {
                    Vector3 slabCenter = new Vector3(center.x, PlatformTopY - PlatformThickness * 0.5f, center.z);
                    Vector3 halfExtents = new Vector3(PlatformSize * 0.45f, 0.2f, PlatformSize * 0.45f);
                    if (Physics.CheckBox(slabCenter, halfExtents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) continue;
                }

                platformCenter = center;
                return true;
            }

            platformCenter = Vector3.zero;
            return false;
        }

        private static bool CreatePlatform(Transform root, Vector3 platformCenter)
        {
            GameObject platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
            platform.name = "HighPlatform";
            platform.layer = 0;
            platform.transform.SetParent(root, true);
            platform.transform.position = new Vector3(platformCenter.x, PlatformTopY - PlatformThickness * 0.5f, platformCenter.z);
            platform.transform.rotation = Quaternion.identity;
            platform.transform.localScale = new Vector3(PlatformSize, PlatformThickness, PlatformSize);

            MeshRenderer renderer = platform.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = FxMaterials.Unlit(PlatformColor);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            return true;
        }

        private static void CreateRewardChest(ExtraWorldBuilder builder, Transform root, Vector3 platformCenter)
        {
            GameObject chest = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chest.name = "SkyRewardChest";
            chest.layer = 0;

            Collider collider = chest.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }

            chest.transform.SetParent(root, true);
            chest.transform.position = new Vector3(platformCenter.x, PlatformTopY + 0.35f, platformCenter.z);
            chest.transform.rotation = Quaternion.identity;
            chest.transform.localScale = new Vector3(0.55f, 0.55f, 0.55f);

            MeshRenderer renderer = chest.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = FxMaterials.Unlit(RewardColor);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            builder.AddReward(chest.transform, platformCenter, PlatformTopY);
        }

        private void AddReward(Transform visual, Vector3 center, float topY)
        {
            _rewards.Add(new RewardSlot
            {
                Visual = visual,
                Center = new Vector3(center.x, 0f, center.z),
                TopY = topY,
            });
        }

        private void Update()
        {
            if (_rewards.Count == 0) return;

            GameDirector game = GameDirector.Instance;
            if (game == null) return;

            Transform player = game.PlayerTransform;
            PlayerHealth health = game.PlayerHealth;
            if (player == null || (health != null && health.IsDead)) return;

            Vector3 playerPosition = player.position;
            for (int i = _rewards.Count - 1; i >= 0; i--)
            {
                RewardSlot slot = _rewards[i];
                if (slot == null || slot.Visual == null)
                {
                    _rewards.RemoveAt(i);
                    continue;
                }

                slot.Visual.Rotate(0f, 90f * Time.deltaTime, 0f, Space.World);
                if (playerPosition.y < slot.TopY - 0.5f || playerPosition.y > slot.TopY + 3f) continue;

                float dx = playerPosition.x - slot.Center.x;
                float dz = playerPosition.z - slot.Center.z;
                if (dx * dx + dz * dz > RewardRadius * RewardRadius) continue;

                CollectReward(slot, game, health);
                _rewards.RemoveAt(i);
            }
        }

        private static void CollectReward(RewardSlot slot, GameDirector game, PlayerHealth health)
        {
            bool fullHealth = health != null && health.Health >= health.MaxHealth - 0.001f;

            UpgradeDefinition card = game.GrantRandomBuffCard();
            if (card != null) game.ShowToast("空中补给：获得 " + card.Title);

            if (card == null || fullHealth)
            {
                if (health != null) health.Heal(RewardHealAmount);
                game.AddCoins(RewardCoins, true);
            }

            RewardPickupsCollected++;
            if (slot.Visual != null) Destroy(slot.Visual.gameObject);
        }

        private static bool TryGroundPoint(Vector3 flat, out Vector3 grounded)
        {
            Vector3 origin = new Vector3(flat.x, 20f, flat.z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 40f, ~0, QueryTriggerInteraction.Ignore))
            {
                grounded = new Vector3(flat.x, hit.point.y, flat.z);
                return true;
            }
            grounded = flat;
            return false;
        }

        private static bool IsNearAny(Vector3 point, List<Vector3> points, float distance)
        {
            float sqr = distance * distance;
            for (int i = 0; i < points.Count; i++)
            {
                if (HorizontalSqr(point, points[i]) < sqr) return true;
            }
            return false;
        }

        private static float HorizontalSqr(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        private sealed class RewardSlot
        {
            public Transform Visual;
            public Vector3 Center;
            public float TopY;
        }
    }
}
