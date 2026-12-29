using RogueTPS.Arena;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Maps;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// E4 藏宝室裂隙门：紫青色悬浮旋转光环 + 地面光柱，靠近按 E 进入对应挑战房。
    /// 每张地图由 SpawnForMap 生成 1 道，正在战斗（Fighting）时拒绝进入并提示等待波次间隙；
    /// 进入后本门即耗尽（一次性），隐藏外观并注销交互。
    /// </summary>
    public sealed class RiftPortalInteractable : MonoBehaviour, IInteractable
    {
        private const float RingRadius = 1.25f;
        private const float RingHeight = 2.1f;
        private const float RingWidth = 0.16f;
        private const float RingSegments = 32f;
        private const float RingSpinDegrees = 85f;
        private const float RingBobHeight = 0.12f;
        private const float RingBobSpeed = 1.6f;
        private const float BeamRadius = 0.8f;
        private const float BeamHeight = 6f;
        private const float BaseRadius = 2.8f;

        private static readonly Color RingColor = new Color(0.62f, 0.35f, 1f, 1f);
        private static readonly Color BeamColor = new Color(0.22f, 0.88f, 0.95f, 1f);
        private static readonly Color BaseColor = new Color(0.45f, 0.30f, 0.95f, 1f);

        /// <summary>最近一次 SpawnForMap 选定的挑战类型（测试观察用）。</summary>
        public static ChallengeKind LastKindForMap { get; private set; }

        /// <summary>最近一次生成的裂隙门（测试观察用）。</summary>
        public static RiftPortalInteractable LastSpawned { get; private set; }

        private ChallengeKind _kind;
        private Transform _visualRoot;
        private Transform _ring;
        private bool _used;

        public ChallengeKind Kind => _kind;
        public bool Used => _used;

        public bool CanInteract => !_used;

        public string Prompt => _used
            ? string.Empty
            : "按 E 进入藏宝室：" + ChallengeRoomController.GetChallengeName(_kind);

        /// <summary>在当前地图创建一个裂隙门并注册交互。</summary>
        public static RiftPortalInteractable Create(Vector3 position, ChallengeKind kind)
        {
            var go = new GameObject("RiftPortal");
            go.transform.position = position;
            RiftPortalInteractable portal = go.AddComponent<RiftPortalInteractable>();
            portal._kind = kind;
            portal.BuildVisual();
            InteractableManager.Register(portal);
            return portal;
        }

        /// <summary>
        /// 每张地图刷 1 道裂隙门：竞技场放在距中心 &gt;25 m 且 &lt; HalfSize-8 的可站立点，
        /// 迷宫放在出生点附近 2~4 格的非 Boss 房可走格；挑战类型随机选定并记录到 LastKindForMap。
        /// </summary>
        public static void SpawnForMap(GameDirector game, int mapIndex)
        {
            if (game == null) return;
            // 同一场景里只留一道门；跨场景重载时旧门属于旧场景，仍照常生成新门。
            if (LastSpawned != null && LastSpawned.gameObject.scene == game.gameObject.scene) return;

            Vector3 position = ResolveSpawnPosition(game);
            int offset = Mathf.Abs(mapIndex) % 4;
            ChallengeKind kind = (ChallengeKind)((offset + UnityEngine.Random.Range(0, 4)) % 4);
            LastKindForMap = kind;
            LastSpawned = Create(position, kind);
        }

        public void Interact()
        {
            if (_used) return;
            GameDirector game = GameDirector.Instance;
            if (game == null) return;
            if (!game.CanEnterChallengeRoom)
            {
                game.ShowToast("请在波次间隙（整备阶段）进入挑战");
                return;
            }

            _used = true;
            InteractableManager.Unregister(this);
            if (_visualRoot != null) _visualRoot.gameObject.SetActive(false);
            ChallengeRoomController.StartChallenge(game, _kind, transform.position);
        }

        private void Update()
        {
            if (_used || _ring == null) return;
            _ring.Rotate(0f, RingSpinDegrees * Time.deltaTime, 0f, Space.Self);
            Vector3 local = _ring.localPosition;
            local.y = RingHeight + Mathf.Sin(Time.time * RingBobSpeed) * RingBobHeight;
            _ring.localPosition = local;
        }

        private void OnDestroy()
        {
            InteractableManager.Unregister(this);
            if (LastSpawned == this) LastSpawned = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            LastKindForMap = ChallengeKind.TimedHunt;
            LastSpawned = null;
        }

        private void BuildVisual()
        {
            var visual = new GameObject("PortalVisual");
            visual.transform.SetParent(transform, false);
            _visualRoot = visual.transform;

            GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beam.name = "Beam";
            RemoveCollider(beam);
            beam.transform.SetParent(_visualRoot, false);
            beam.transform.localPosition = new Vector3(0f, BeamHeight * 0.5f, 0f);
            beam.transform.localScale = new Vector3(BeamRadius, BeamHeight * 0.5f, BeamRadius);
            SetMaterial(beam, FxMaterials.Unlit(BeamColor));

            GameObject baseDisc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            baseDisc.name = "BaseDisc";
            RemoveCollider(baseDisc);
            baseDisc.transform.SetParent(_visualRoot, false);
            baseDisc.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            baseDisc.transform.localScale = new Vector3(BaseRadius, 0.04f, BaseRadius);
            SetMaterial(baseDisc, FxMaterials.Unlit(BaseColor));

            var ringGo = new GameObject("PortalRing");
            ringGo.transform.SetParent(_visualRoot, false);
            ringGo.transform.localPosition = new Vector3(0f, RingHeight, 0f);
            LineRenderer line = ringGo.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = Mathf.RoundToInt(RingSegments);
            line.startWidth = RingWidth;
            line.endWidth = RingWidth;
            line.sharedMaterial = FxMaterials.Unlit(RingColor);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            int segmentCount = line.positionCount;
            for (int i = 0; i < segmentCount; i++)
            {
                float angle = (i / (float)segmentCount) * Mathf.PI * 2f;
                line.SetPosition(i, new Vector3(Mathf.Cos(angle) * RingRadius, Mathf.Sin(angle) * RingRadius, 0f));
            }
            _ring = ringGo.transform;
        }

        private static void RemoveCollider(GameObject go)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
        }

        private static void SetMaterial(GameObject go, Material material)
        {
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null && material != null) renderer.sharedMaterial = material;
        }

        private static Vector3 ResolveSpawnPosition(GameDirector game)
        {
            MazeGrid grid = MazeGrid.Current;
            if (grid != null && TryFindMazePortalPosition(grid, out Vector3 mazePosition)) return mazePosition;
            return FindArenaPortalPosition(game);
        }

        private static bool TryFindMazePortalPosition(MazeGrid grid, out Vector3 position)
        {
            Vector2Int start = grid.StartCell;
            bool hasFallback = false;
            Vector3 fallback = Vector3.zero;
            for (int attempt = 0; attempt < 48; attempt++)
            {
                if (!grid.TryGetRandomWalkable(start, 2, 4, start, true, out Vector2Int cell)) continue;
                if (grid.IsBossRoom(cell.x, cell.y)) continue;
                if (cell == grid.ExitCell) continue;
                Vector3 candidate = grid.CellToWorld(cell);
                if (!hasFallback)
                {
                    fallback = candidate;
                    hasFallback = true;
                }
                if (Physics.CheckSphere(candidate + Vector3.up * 1.2f, 0.8f, ~0, QueryTriggerInteraction.Ignore)) continue;
                position = candidate;
                return true;
            }

            if (!hasFallback)
            {
                // 兜底：围着出生格按切比雪夫距离 2~4 圈找第一块可走且非 Boss 房的格子。
                for (int radius = 2; radius <= 4 && !hasFallback; radius++)
                {
                    for (int dz = -radius; dz <= radius && !hasFallback; dz++)
                    {
                        for (int dx = -radius; dx <= radius && !hasFallback; dx++)
                        {
                            if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != radius) continue;
                            int cx = start.x + dx;
                            int cz = start.y + dz;
                            if (!grid.IsWalkable(cx, cz) || grid.IsBossRoom(cx, cz)) continue;
                            if (cx == grid.ExitCell.x && cz == grid.ExitCell.y) continue;
                            fallback = grid.CellToWorld(cx, cz);
                            hasFallback = true;
                        }
                    }
                }
            }

            position = hasFallback ? fallback : grid.CellToWorld(start);
            return true;
        }

        private static Vector3 FindArenaPortalPosition(GameDirector game)
        {
            ArenaBuilder arena = game != null ? game.Arena : null;
            float halfSize = arena != null ? arena.HalfSize : 78f;
            float minRadius = 26f;
            float maxRadius = Mathf.Max(minRadius + 1f, halfSize - 9f);
            for (int attempt = 0; attempt < 60; attempt++)
            {
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float radius = UnityEngine.Random.Range(minRadius, maxRadius);
                Vector3 candidate = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                if (!IsStandableArenaPoint(candidate)) continue;
                return candidate;
            }
            return new Vector3(0f, 0f, Mathf.Min(maxRadius, 40f));
        }

        private static bool IsStandableArenaPoint(Vector3 point)
        {
            if (Physics.CheckSphere(point + Vector3.up * 1.1f, 0.9f, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (!Physics.Raycast(point + Vector3.up * 4f, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore)) return false;
            return hit.normal.y > 0.7f && hit.point.y > -1f && hit.point.y < 1.5f;
        }
    }
}
