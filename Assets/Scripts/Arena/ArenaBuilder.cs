using System.Collections.Generic;
using UnityEngine;

namespace RogueTPS.Arena
{
    /// <summary>
    /// 运行时生成竞技场：地面、围墙、掩体和点缀。种子为 0 时每次运行都不同。
    /// 道具预制体的根节点自带 -90° 的 X 轴旋转和缩放，这里只叠加水平朝向，不重置旋转。
    /// </summary>
    public sealed class ArenaBuilder : MonoBehaviour
    {
        [SerializeField] private Material groundMaterial;
        [SerializeField] private GameObject[] wallPrefabs;
        [SerializeField] private GameObject[] coverPrefabs;
        [SerializeField] private GameObject[] structurePrefabs;
        [SerializeField] private GameObject[] treePrefabs;
        [SerializeField] private float halfSize = 26f;
        [SerializeField] private int structureCount = 3;
        [SerializeField] private int coverCount = 16;
        [SerializeField] private int treeCount = 8;
        [SerializeField] private int seed;

        private readonly List<Bounds> _occupied = new List<Bounds>();
        private Transform _root;

        public float HalfSize => halfSize;

        public void Build()
        {
            Random.InitState(seed != 0 ? seed : System.Environment.TickCount);
            _occupied.Clear();
            _root = new GameObject("Arena").transform;
            _root.SetParent(transform, false);

            BuildGround();
            BuildBoundary();
            BuildPerimeter();
            Scatter(structurePrefabs, structureCount, 0.45f, 0.8f, 10f, 1.5f, 0f);
            Scatter(coverPrefabs, coverCount, 0.1f, 0.9f, 4.5f, 1.0f, 30f);
            Scatter(treePrefabs, treeCount, 0.82f, 0.95f, 0f, 1.0f, 0f);

            // 新建的碰撞体要等下一次物理同步才进入物理世界。玩家在同一个 Awake 里生成，
            // 如果不同步，第一帧可能和还没同步的地面重叠，被挤到地面下方。
            Physics.SyncTransforms();
        }

        /// <summary>在离玩家足够远、且没有被占用的位置找一个刷怪点。找不到理想位置时也返回一个保底点。</summary>
        public bool TryGetSpawnPoint(Transform avoid, float minDistance, out Vector3 point)
        {
            for (int i = 0; i < 40; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float radius = Random.Range(0.45f, 0.85f) * halfSize;
                Vector3 p = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                if (avoid != null && Vector3.Distance(p, avoid.position) < minDistance) continue;
                if (!Physics.CheckSphere(p + Vector3.up * 1.1f, 0.7f, ~0, QueryTriggerInteraction.Ignore))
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
            float size = halfSize * 2f + 4f;
            ground.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(size, 1f, size);
            if (groundMaterial != null) ground.GetComponent<MeshRenderer>().sharedMaterial = groundMaterial;
        }

        private void BuildBoundary()
        {
            const float thickness = 1f;
            const float height = 12f;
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

        private void BuildPerimeter()
        {
            if (wallPrefabs == null || wallPrefabs.Length == 0) return;

            int index = 0;
            for (int side = 0; side < 4; side++)
            {
                bool alongX = side < 2;
                float fixedCoord = (side % 2 == 0 ? 1f : -1f) * halfSize;
                float yaw = alongX ? 0f : 90f;
                float cursor = -halfSize;

                while (cursor < halfSize)
                {
                    GameObject prefab = wallPrefabs[index++ % wallPrefabs.Length];
                    GameObject go = Instantiate(prefab, _root);
                    go.name = "Wall";
                    go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation;
                    go.transform.position = Vector3.zero;
                    Bounds b = Measure(go);
                    float width = alongX ? b.size.x : b.size.z;
                    float center = cursor + width * 0.5f;
                    Vector3 pos = alongX
                        ? new Vector3(center, 0f, fixedCoord)
                        : new Vector3(fixedCoord, 0f, center);
                    go.transform.position = new Vector3(pos.x - b.center.x, -b.min.y, pos.z - b.center.z);
                    cursor += width + 0.1f;
                }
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

                GameObject prefab = prefabs[Random.Range(0, prefabs.Length)];
                float yaw = Random.Range(0f, 4f) * 90f + Random.Range(-yawJitter, yawJitter);
                GameObject go = Instantiate(prefab, _root);
                go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation;
                go.transform.position = Vector3.zero;

                Bounds b = Measure(go);
                if (b.size.sqrMagnitude < 0.0001f)
                {
                    DestroyImmediate(go);
                    continue;
                }

                Vector3 target = new Vector3(pos.x - b.center.x, -b.min.y, pos.z - b.center.z);
                var candidate = new Bounds(b.center + target, b.size);
                if (Mathf.Abs(candidate.center.x) + candidate.extents.x > halfSize - 0.5f ||
                    Mathf.Abs(candidate.center.z) + candidate.extents.z > halfSize - 0.5f)
                {
                    DestroyImmediate(go);
                    continue;
                }

                Bounds grown = candidate;
                grown.Expand(margin * 2f);
                bool blocked = false;
                foreach (var other in _occupied)
                {
                    if (!other.Intersects(grown)) continue;
                    blocked = true;
                    break;
                }
                if (blocked)
                {
                    DestroyImmediate(go);
                    continue;
                }

                go.transform.position = target;
                go.name = prefab.name.Replace("quaternius_toon_shooter_game_kit_", "");
                _occupied.Add(candidate);
                placed++;
            }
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
