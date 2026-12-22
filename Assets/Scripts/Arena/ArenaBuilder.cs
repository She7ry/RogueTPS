using System.Collections.Generic;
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

        private readonly List<Bounds> _occupied = new List<Bounds>();
        private Transform _root;

        public float HalfSize => halfSize;
        public float PlazaRadius => plazaRadius;

        /// <summary>当前这一局生成了多少个场景实例（地标 + 岩体 + 掩体 + 植被 + 雪崖）。</summary>
        public int SpawnedCount { get; private set; }

        public void Build()
        {
            Random.InitState(seed != 0 ? seed : System.Environment.TickCount);
            _occupied.Clear();
            SpawnedCount = 0;
            _root = new GameObject("Arena").transform;
            _root.SetParent(transform, false);

            BuildGround();
            BuildBoundary();
            BuildCliffs();
            BuildLandmarks();
            Scatter(bigPropPrefabs, bigPropCount, 0.3f, 0.85f, plazaRadius + 6f, 3f, 0f);
            Scatter(coverPrefabs, coverCount, 0.15f, 0.9f, plazaRadius + 2f, 1.5f, 30f);
            Scatter(treePrefabs, treeCount, 0.55f, 0.95f, 0f, 1.0f, 0f);

            // 新建的碰撞体要等下一次物理同步才进入物理世界。玩家在同一个 Awake 里生成，
            // 如果不同步，第一帧可能和还没同步的地面重叠，被挤到地面下方。
            Physics.SyncTransforms();
        }

        /// <summary>
        /// 在玩家周围一圈找刷怪点：离玩家 minDistance 到 minDistance + 26 米、没被占用、且在场地内。
        /// 找不到理想位置时也返回一个保底点。
        /// </summary>
        public bool TryGetSpawnPoint(Transform avoid, float minDistance, out Vector3 point)
        {
            Vector3 origin = avoid != null ? avoid.position : Vector3.zero;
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
