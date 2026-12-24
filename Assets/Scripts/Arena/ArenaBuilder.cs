using System.Collections.Generic;
using RogueTPS.Maps;
using UnityEngine;

namespace RogueTPS.Arena
{
    /// <summary>
    /// 运行时生成"冰封科研站"竞技场：雪地、雪崖围合、中心广场、环形地标、散落的岩体 / 掩体 / 雪松。
    /// 地标和掩体按渲染器包围盒落地并登记占用区，避免互相穿插；玩家出生的中心广场保持空旷。
    /// 种子为 0 时每次运行布局都不同。
    /// </summary>
    public sealed class ArenaBuilder : MonoBehaviour
    {
        [Header("尺寸")]
        [SerializeField] private float halfSize = 78f;
        [SerializeField] private float plazaRadius = 16f;

        [Header("地面")]
        [SerializeField] private Material groundMaterial;

        [Header("围合（雪崖）")]
        [SerializeField] private GameObject[] cliffPrefabs;
        [SerializeField] private float cliffOffset = 1.5f;
        [SerializeField] private Vector2 cliffScaleRange = new Vector2(0.55f, 1f);
        [SerializeField] private float cliffOverlap = 0.62f;
        [SerializeField] private float cliffYawJitter = 30f;
        [SerializeField] private int cliffRows = 2;

        [Header("地标（环形固定摆位）")]
        [SerializeField] private GameObject[] landmarkPrefabs;
        [SerializeField] private float landmarkDistance = 46f;

        [Header("中型岩体")]
        [SerializeField] private GameObject[] bigPropPrefabs;
        [SerializeField] private int bigPropCount = 8;

        [Header("掩体")]
        [SerializeField] private GameObject[] coverPrefabs;
        [SerializeField] private int coverCount = 70;

        [Header("植被")]
        [SerializeField] private GameObject[] treePrefabs;
        [SerializeField] private int treeCount = 45;

        [SerializeField] private int seed;

        [Tooltip("场景主光（平行光）。留空时运行时找场景里的平行光。")]
        [SerializeField] private Light sun;

        private readonly List<Bounds> _occupied = new List<Bounds>();

        /// <summary>登记过的保留区（入口周围等）：每次生成场地时先占位，散落物会避开。</summary>
        private readonly List<Bounds> _reserved = new List<Bounds>();
        private Transform _root;
        private Light _resolvedSun;

        // 场景原值快照：主题只做覆盖，重建时先回到场景原值，避免上一张图的主题残留。
        private bool _hasDefaults;
        private Material _defaultGroundMaterial;
        private GameObject[] _defaultCliffPrefabs;
        private int _defaultCliffRows;
        private GameObject[] _defaultLandmarkPrefabs;
        private GameObject[] _defaultBigPropPrefabs;
        private int _defaultBigPropCount;
        private GameObject[] _defaultCoverPrefabs;
        private int _defaultCoverCount;
        private GameObject[] _defaultTreePrefabs;
        private int _defaultTreeCount;
        private int _defaultSeed;

        private bool _mazeMode;
        private MazeLayout _mazeLayout;
        private MazeGrid _mazeGrid;

        /// <summary>当前这一局是否是迷宫地图。</summary>
        public bool IsMaze => _mazeMode;

        public float HalfSize => halfSize;
        public float PlazaRadius => plazaRadius;

        /// <summary>本张地图实际使用的玩家出生点（竞技场取 MapDefinition.playerSpawn，迷宫取出生房格中心）。</summary>
        public Vector3 PlayerSpawn { get; private set; }

        /// <summary>本张地图实际使用的入口位置（竞技场取 MapDefinition.exitPosition，迷宫取 Boss 房里离出生点最远的格子）。</summary>
        public Vector3 ExitPosition { get; private set; }

        /// <summary>Boss 出生点：迷宫 = Boss 房中心；竞技场 = ExitPosition。</summary>
        public Vector3 BossSpawnPosition
        {
            get
            {
                if (_mazeMode && _mazeGrid != null && _mazeGrid.HasBossRoom) return _mazeGrid.BossRoomCenter;
                return ExitPosition;
            }
        }

        /// <summary>当前这一局生成了多少个场景实例（地标 + 岩体 + 掩体 + 植被 + 雪崖）。</summary>
        public int SpawnedCount { get; private set; }

        /// <summary>
        /// 按地图定义生成场地：layout == Maze 时生成迷宫并给出布局决定的出生点 / 入口，否则按主题生成竞技场。
        /// 生成后 PlayerSpawn / ExitPosition 总是本张地图实际使用的位置，GameDirector 统一读这两个属性。
        /// </summary>
        public void Build(MapDefinition map)
        {
            if (map != null && map.layout == MapLayoutKind.Maze)
            {
                MazeGrid.Clear();
                Clear();
                _mazeMode = true;
                _mazeLayout = map.mazeLayout;
                Vector3 spawn;
                Vector3 exit;
                _mazeGrid = MazeBuilder.Build(this, _mazeLayout, map.theme, out spawn, out exit);
                PlayerSpawn = spawn;
                ExitPosition = exit;
                return;
            }

            _mazeMode = false;
            _mazeLayout = null;
            _mazeGrid = null;
            MazeGrid.Clear();
            PlayerSpawn = map != null ? map.playerSpawn : new Vector3(0f, 0.1f, 0f);
            ExitPosition = map != null ? map.exitPosition : Vector3.zero;
            Build(map != null ? map.theme : null);
        }

        /// <summary>
        /// 生成场地。theme 为空时完全走场景上的序列化字段（地图 1）；有主题时先用主题覆盖非空项，
        /// 生成完再把环境（雾 / 环境光 / 主光 / 天空盒 / Volume）应用到 RenderSettings 和场景主光。
        /// 布局用的种子在生成期间改全局随机数，生成完恢复，不影响玩法随机数序列。
        /// </summary>
        public void Build(MapTheme theme = null)
        {
            RestoreSceneDefaults();
            ApplyTheme(theme);

            Clear();

            Random.State saved = Random.state;
            Random.InitState(seed != 0 ? seed : System.Environment.TickCount);
            Generate();
            Random.state = saved;

            ApplyEnvironment(theme);

            // 新建的碰撞体要等下一次物理同步才进入物理世界。玩家在同一个 Awake 里生成，
            // 如果不同步，第一帧可能和还没同步的地面重叠，被挤到地面下方。
            Physics.SyncTransforms();
        }

        /// <summary>清掉上一局生成的场地内容。</summary>
        private void Clear()
        {
            if (_root != null)
            {
                DestroyImmediate(_root.gameObject);
                _root = null;
            }
            Transform mazeRoot = transform.Find("Maze");
            if (mazeRoot != null) DestroyImmediate(mazeRoot.gameObject);
            _occupied.Clear();
            SpawnedCount = 0;
        }

        private void Generate()
        {
            _root = new GameObject("Arena").transform;
            _root.SetParent(transform, false);

            // 保留区先占位：入口周围 5 m 之类的地方不放任何东西。
            _occupied.AddRange(_reserved);

            BuildGround();
            BuildBoundary();
            BuildCliffs();
            BuildLandmarks();
            Scatter(bigPropPrefabs, bigPropCount, 0.3f, 0.85f, plazaRadius + 6f, 3f, 0f);
            Scatter(coverPrefabs, coverCount, 0.15f, 0.9f, plazaRadius + 2f, 1.5f, 30f);
            Scatter(treePrefabs, treeCount, 0.55f, 0.95f, 0f, 1.0f, 0f);
        }

        private void CaptureDefaults()
        {
            if (_hasDefaults) return;
            _hasDefaults = true;

            _defaultGroundMaterial = groundMaterial;
            _defaultCliffPrefabs = cliffPrefabs;
            _defaultCliffRows = cliffRows;
            _defaultLandmarkPrefabs = landmarkPrefabs;
            _defaultBigPropPrefabs = bigPropPrefabs;
            _defaultBigPropCount = bigPropCount;
            _defaultCoverPrefabs = coverPrefabs;
            _defaultCoverCount = coverCount;
            _defaultTreePrefabs = treePrefabs;
            _defaultTreeCount = treeCount;
            _defaultSeed = seed;
        }

        private void RestoreSceneDefaults()
        {
            CaptureDefaults();

            groundMaterial = _defaultGroundMaterial;
            cliffPrefabs = _defaultCliffPrefabs;
            cliffRows = _defaultCliffRows;
            landmarkPrefabs = _defaultLandmarkPrefabs;
            bigPropPrefabs = _defaultBigPropPrefabs;
            bigPropCount = _defaultBigPropCount;
            coverPrefabs = _defaultCoverPrefabs;
            coverCount = _defaultCoverCount;
            treePrefabs = _defaultTreePrefabs;
            treeCount = _defaultTreeCount;
            seed = _defaultSeed;
        }

        /// <summary>把主题里非空的项覆盖到序列化字段；空项保留场景原值。布局种子总是覆盖（0 = 每局随机）。</summary>
        private void ApplyTheme(MapTheme theme)
        {
            if (theme == null) return;

            if (theme.groundMaterial != null) groundMaterial = theme.groundMaterial;
            if (theme.cliffPrefabs != null && theme.cliffPrefabs.Length > 0) cliffPrefabs = theme.cliffPrefabs;
            if (theme.cliffRows > 0) cliffRows = theme.cliffRows;
            if (theme.landmarkPrefabs != null && theme.landmarkPrefabs.Length > 0) landmarkPrefabs = theme.landmarkPrefabs;
            if (theme.bigPropPrefabs != null && theme.bigPropPrefabs.Length > 0) bigPropPrefabs = theme.bigPropPrefabs;
            if (theme.bigPropCount > 0) bigPropCount = theme.bigPropCount;
            if (theme.coverPrefabs != null && theme.coverPrefabs.Length > 0) coverPrefabs = theme.coverPrefabs;
            if (theme.coverCount > 0) coverCount = theme.coverCount;
            if (theme.treePrefabs != null && theme.treePrefabs.Length > 0) treePrefabs = theme.treePrefabs;
            if (theme.treeCount > 0) treeCount = theme.treeCount;
            seed = theme.layoutSeed;
        }

        /// <summary>
        /// 把主题里的环境项应用到 RenderSettings、场景主光和 Global Volume。迷宫生成器也会调用它。
        /// 只有主题明确给了值的项才会动：雾要 fogEnabled，环境光和主光要强度 &gt; 0，天空盒和 Volume 要有资产。
        /// </summary>
        public void ApplyEnvironment(MapTheme theme)
        {
            if (theme == null) return;

            if (theme.skyboxMaterial != null) RenderSettings.skybox = theme.skyboxMaterial;

            if (theme.fogEnabled)
            {
                RenderSettings.fog = true;
                RenderSettings.fogMode = theme.fogMode;
                RenderSettings.fogColor = theme.fogColor;
                if (theme.fogMode == FogMode.Linear)
                {
                    RenderSettings.fogStartDistance = theme.fogStartDistance;
                    RenderSettings.fogEndDistance = theme.fogEndDistance;
                }
                else
                {
                    RenderSettings.fogDensity = theme.fogDensity;
                }
            }

            if (theme.ambientIntensity > 0f)
            {
                RenderSettings.ambientSkyColor = theme.ambientSkyColor;
                RenderSettings.ambientIntensity = theme.ambientIntensity;
            }

            Light light = ResolveSun();
            if (light != null && theme.sunIntensity > 0f)
            {
                light.color = theme.sunColor;
                light.intensity = theme.sunIntensity;
                if (theme.sunEuler != Vector3.zero) light.transform.rotation = Quaternion.Euler(theme.sunEuler);
            }

            if (theme.volumeProfile != null)
            {
                var volume = FindObjectOfType<UnityEngine.Rendering.Volume>();
                if (volume != null) volume.sharedProfile = theme.volumeProfile;
            }

            // 运行时换了天空盒，环境光探针不会自己重算：必须手动刷新，否则阴影还带着旧天空的颜色，
            // 换成明亮的天空后甚至会黑成一片。
            DynamicGI.UpdateEnvironment();
        }

        /// <summary>场景主光：优先用序列化字段，留空时找场景里的平行光。</summary>
        private Light ResolveSun()
        {
            if (sun != null) return sun;
            if (_resolvedSun != null) return _resolvedSun;

            foreach (var candidate in FindObjectsOfType<Light>())
            {
                if (candidate.type != LightType.Directional) continue;
                _resolvedSun = candidate;
                break;
            }
            return _resolvedSun;
        }

        /// <summary>
        /// 登记一块保留区：之后生成的地标 / 岩体 / 掩体 / 植被都不会摆进来（入口周围留空用）。
        /// 同一位置重复登记只保留一份；保留区跨多次生成一直有效。
        /// </summary>
        public void ReserveArea(Vector3 center, float radius)
        {
            if (_mazeMode) return; // 迷宫模式没有散落物，保留区没有意义，也避免入口格被当成占位。
            var bounds = new Bounds(new Vector3(center.x, 0f, center.z), new Vector3(radius * 2f, 6f, radius * 2f));
            for (int i = 0; i < _reserved.Count; i++)
            {
                if (Vector3.Distance(_reserved[i].center, bounds.center) < 0.1f)
                {
                    _reserved[i] = bounds;
                    return;
                }
            }
            _reserved.Add(bounds);
        }

        /// <summary>
        /// 在玩家周围一圈找刷怪点：离玩家 minDistance 到 minDistance + 26 米、没被占用、且在场地内。
        /// 找不到理想位置时也返回一个保底点。
        /// </summary>
        public bool TryGetSpawnPoint(Transform avoid, float minDistance, out Vector3 point)
        {
            Vector3 origin = avoid != null ? avoid.position : Vector3.zero;

            MazeGrid grid = MazeGrid.Current;
            if (grid != null)
            {
                return TryGetMazeSpawnPoint(grid, origin, out point);
            }

            float limit = halfSize - 6f;
            for (int i = 0; i < 40; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float radius = Random.Range(minDistance, minDistance + 26f);
                Vector3 p = origin + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                p.y = 0f;
                if (Mathf.Abs(p.x) > limit || Mathf.Abs(p.z) > limit) continue;
                if (!Physics.CheckSphere(p + Vector3.up * 1.1f, 0.9f, ~0, QueryTriggerInteraction.Ignore))
                {
                    point = p;
                    return true;
                }
            }

            point = new Vector3(0f, 0f, halfSize * 0.6f);
            return false;
        }

        /// <summary>
        /// 迷宫刷怪点：在离玩家所在格切比雪夫距离 [minSpawnCells, maxSpawnCells] 的路面格里随机挑，
        /// 再用球形检测避开房间里的道具；挑不到时放宽到任意路面格（仍避开玩家所在格）。
        /// </summary>
        private bool TryGetMazeSpawnPoint(MazeGrid grid, Vector3 origin, out Vector3 point)
        {
            Vector2Int playerCell = grid.WorldToCell(origin);
            int minCells = _mazeLayout != null ? Mathf.Max(1, _mazeLayout.minSpawnCells) : 3;
            int maxCells = _mazeLayout != null ? Mathf.Max(minCells, _mazeLayout.maxSpawnCells) : 10;
            int span = Mathf.Max(grid.Columns, grid.Rows);

            for (int i = 0; i < 48; i++)
            {
                int min = i < 32 ? minCells : 0;
                int max = i < 32 ? maxCells : span;
                if (!TryGetRandomNonBossCell(grid, playerCell, min, max, out Vector2Int cell)) continue;
                Vector3 candidate = grid.CellToWorld(cell);
                if (Physics.CheckSphere(candidate + Vector3.up * 1.1f, 0.9f, ~0, QueryTriggerInteraction.Ignore)) continue;
                point = candidate;
                return true;
            }

            // 兜底：任意非 Boss 房路面格中心（不再做球形检测，至少保证落在路面上而不是墙里）。
            if (TryGetRandomNonBossCell(grid, playerCell, 0, span, out Vector2Int fallback))
            {
                point = grid.CellToWorld(fallback);
                return false;
            }
            point = grid.NearestWalkable(origin);
            return false;
        }

        /// <summary>
        /// 随机挑一个离 playerCell 距离在 [min, max] 的路面格，并排除 Boss 房：
        /// 普通敌人不能在 Boss 房里刷出，否则玩家进房前就会在门内遇到小怪。
        /// </summary>
        private static bool TryGetRandomNonBossCell(MazeGrid grid, Vector2Int playerCell, int min, int max, out Vector2Int cell)
        {
            for (int attempt = 0; attempt < 24; attempt++)
            {
                if (!grid.TryGetRandomWalkable(playerCell, min, max, playerCell, true, out cell)) break;
                if (grid.IsBossRoom(cell.x, cell.y)) continue;
                return true;
            }
            cell = playerCell;
            return false;
        }

        private void BuildGround()
        {
            // 用有厚度的方块而不是平面：场景重载后的第一帧时间步可能很大，薄平面会被角色控制器穿过去。
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.SetParent(_root, false);
            float size = halfSize * 2f + 24f;
            ground.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(size, 1f, size);
            if (groundMaterial != null) ground.GetComponent<MeshRenderer>().sharedMaterial = groundMaterial;
        }

        private void BuildBoundary()
        {
            const float thickness = 1f;
            const float height = 40f;
            float length = halfSize * 2f + thickness * 2f;
            float offset = halfSize + thickness * 0.5f;
            CreateBoundary(new Vector3(0f, height * 0.5f, offset), new Vector3(length, height, thickness));
            CreateBoundary(new Vector3(0f, height * 0.5f, -offset), new Vector3(length, height, thickness));
            CreateBoundary(new Vector3(offset, height * 0.5f, 0f), new Vector3(thickness, height, length));
            CreateBoundary(new Vector3(-offset, height * 0.5f, 0f), new Vector3(thickness, height, length));
        }

        private void CreateBoundary(Vector3 position, Vector3 size)
        {
            var go = new GameObject("Boundary");
            go.transform.SetParent(_root, false);
            go.transform.position = position;
            go.AddComponent<BoxCollider>().size = size;
        }

        /// <summary>
        /// 沿四条边把雪崖排成不规则的冰脊：每块随机缩放、朝向、倾斜和下沉，互相咬合。
        /// 前排贴着场地边界，后排更大更远并错开半步，用来填前排弧形墙面之间的缺口。
        /// 预制体自带的朝向必须保留（模型是按 Z 轴朝上做的），否则整块冰崖会躺倒。
        /// </summary>
        private void BuildCliffs()
        {
            if (cliffPrefabs == null || cliffPrefabs.Length == 0) return;

            const float tilt = 6f;
            const float sink = 4f;
            const float depthJitter = 4f;
            const float rowSpacing = 12f;
            const float rowScaleStep = 0.35f;
            const float cornerExtend = 10f;

            for (int row = 0; row < cliffRows; row++)
            {
                float innerLine = halfSize + cliffOffset + row * rowSpacing;
                float rowScale = 1f + row * rowScaleStep;
                int index = row;

                for (int side = 0; side < 4; side++)
                {
                    bool alongX = side < 2;
                    float sign = side % 2 == 0 ? 1f : -1f;
                    float baseYaw = alongX ? 0f : 90f;
                    float cursor = -halfSize - cornerExtend - row * 9f;

                    while (cursor < halfSize + cornerExtend)
                    {
                        GameObject prefab = cliffPrefabs[index++ % cliffPrefabs.Length];
                        GameObject go = Instantiate(prefab, _root);

                        float scale = Random.Range(cliffScaleRange.x, cliffScaleRange.y) * rowScale;
                        float flip = Random.value < 0.5f ? 180f : 0f;
                        go.transform.rotation = Quaternion.Euler(
                                Random.Range(-tilt, tilt),
                                baseYaw + flip + Random.Range(-cliffYawJitter, cliffYawJitter),
                                Random.Range(-tilt, tilt)) * go.transform.rotation;
                        // 缩放是在预制体自身尺寸上乘；高度系数加在朝向世界 up 的那条本地轴上
                        Vector3 localUp = go.transform.InverseTransformDirection(Vector3.up);
                        Vector3 scaleVector = Vector3.one * scale;
                        float height = Random.Range(0.8f, 1.25f);
                        if (Mathf.Abs(localUp.x) > Mathf.Abs(localUp.y) && Mathf.Abs(localUp.x) > Mathf.Abs(localUp.z)) scaleVector.x *= height;
                        else if (Mathf.Abs(localUp.y) > Mathf.Abs(localUp.z)) scaleVector.y *= height;
                        else scaleVector.z *= height;
                        go.transform.localScale = Vector3.Scale(go.transform.localScale, scaleVector);
                        go.transform.position = Vector3.zero;

                        Bounds b = Measure(go);
                        float width = alongX ? b.size.x : b.size.z;
                        if (width < 0.5f)
                        {
                            DestroyImmediate(go);
                            break;
                        }

                        float center = cursor + width * 0.5f;
                        float edge = innerLine + Random.Range(0f, depthJitter);
                        float y = -b.min.y - Random.Range(0f, sink);
                        // 沿法线把包围盒内侧边缘对齐到 edge 这条线，冰崖就不会伸进场地
                        if (alongX)
                        {
                            float across = sign > 0f ? edge - b.min.z : -edge - b.max.z;
                            go.transform.position = new Vector3(center - b.center.x, y, across);
                        }
                        else
                        {
                            float across = sign > 0f ? edge - b.min.x : -edge - b.max.x;
                            go.transform.position = new Vector3(across, y, center - b.center.z);
                        }

                        go.name = "Cliff";
                        SpawnedCount++;
                        cursor += width * cliffOverlap;
                    }
                }
            }
        }

        /// <summary>地标按环形等角摆位，各自随机一个 90° 的朝向；占用区登记后散落物会避开它们。</summary>
        private void BuildLandmarks()
        {
            if (landmarkPrefabs == null || landmarkPrefabs.Length == 0) return;

            int count = landmarkPrefabs.Length;
            for (int i = 0; i < count; i++)
            {
                float angle = (Mathf.PI * 2f * i) / count + Random.Range(-0.12f, 0.12f);
                float distance = landmarkDistance + Random.Range(-3f, 3f);
                Vector3 position = new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);
                Place(landmarkPrefabs[i], position, Random.Range(0f, 4f) * 90f, 2.5f);
            }
        }

        private void Scatter(GameObject[] prefabs, int count, float minRadius, float maxRadius, float minCenterDistance, float margin, float yawJitter)
        {
            if (prefabs == null || prefabs.Length == 0) return;

            int placed = 0;
            int attempts = 0;
            while (placed < count && attempts < count * 30)
            {
                attempts++;
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float radius = Random.Range(minRadius, maxRadius) * halfSize;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                if (pos.magnitude < minCenterDistance) continue;
                if (Mathf.Abs(pos.x) > halfSize - 4f || Mathf.Abs(pos.z) > halfSize - 4f) continue;

                GameObject prefab = prefabs[Random.Range(0, prefabs.Length)];
                float yaw = Random.Range(0f, 4f) * 90f + Random.Range(-yawJitter, yawJitter);
                if (Place(prefab, pos, yaw, margin)) placed++;
            }
        }

        /// <summary>在指定位置放一个道具：落地、登记占用区。位置被占或模型没有可见网格时返回 false。</summary>
        private bool Place(GameObject prefab, Vector3 position, float yawDegrees, float margin)
        {
            if (prefab == null) return false;

            GameObject go = Instantiate(prefab, _root);
            go.transform.rotation = Quaternion.Euler(0f, yawDegrees, 0f) * go.transform.rotation;
            go.transform.position = Vector3.zero;

            Bounds b = Measure(go);
            if (b.size.sqrMagnitude < 0.0001f)
            {
                DestroyImmediate(go);
                return false;
            }

            Vector3 target = new Vector3(position.x - b.center.x, -b.min.y, position.z - b.center.z);
            var candidate = new Bounds(b.center + target, b.size);
            if (Mathf.Abs(candidate.center.x) + candidate.extents.x > halfSize - 0.5f ||
                Mathf.Abs(candidate.center.z) + candidate.extents.z > halfSize - 0.5f)
            {
                DestroyImmediate(go);
                return false;
            }

            Bounds grown = candidate;
            grown.Expand(margin * 2f);
            foreach (var other in _occupied)
            {
                if (!other.Intersects(grown)) continue;
                DestroyImmediate(go);
                return false;
            }

            go.transform.position = target;
            // 半埋道具：带地面锚点的预制体把锚点层对齐到地面，低于锚点的部分留在地下。
            var anchor = go.GetComponent<ArenaPropGroundAnchor>();
            if (anchor != null) go.transform.position = new Vector3(target.x, -anchor.groundLevel, target.z);
            go.name = prefab.name;
            _occupied.Add(candidate);
            SpawnedCount++;
            return true;
        }

        private static Bounds Measure(GameObject go)
        {
            var b = new Bounds();
            bool first = true;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.gameObject.activeInHierarchy) continue;
                if (first)
                {
                    b = r.bounds;
                    first = false;
                }
                else
                {
                    b.Encapsulate(r.bounds);
                }
            }
            return b;
        }
    }
}
