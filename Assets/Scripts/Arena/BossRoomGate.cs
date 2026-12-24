using System.Collections.Generic;
using RogueTPS.Enemies;
using RogueTPS.Game;
using RogueTPS.Maps;
using RogueTPS.Waves;
using UnityEngine;

namespace RogueTPS.Arena
{
    /// <summary>
    /// Boss 房荆棘门：Boss 在场且玩家踏入 Boss 房包围盒时，在每个入口格生成荆棘门堵住退路，
    /// 同时解除 Boss 的活动范围限制，让它开始追进房间；Boss 死亡（或换下一只 Boss）时销毁所有门。
    /// 玩家进房前不生成门，保证能走进去。挂在 Maze 根节点上，由 MazeBuilder 在生成后添加。
    /// </summary>
    public sealed class BossRoomGate : MonoBehaviour
    {
        private const float GateHeight = 2.6f;
        private const float GateFill = 0.94f;
        private const int TopSpikeCount = 5;
        private const int FrontSpikeCount = 3;

        private static readonly Color HedgeColor = new Color(0.07f, 0.14f, 0.08f, 1f);
        private static readonly Color SpikeColor = new Color(0.38f, 0.12f, 0.46f, 1f);

        private readonly List<GameObject> _gates = new List<GameObject>(8);
        private MazeLayout _layout;
        private MazeGrid _grid;
        private EnemyHealth _trackedBoss;
        private Material _hedgeMaterial;
        private Material _spikeMaterial;
        private Mesh _spikeMesh;

        /// <summary>当前是否有门立着。</summary>
        public bool IsGated => _gates.Count > 0;

        /// <summary>当前生成的荆棘门数量。</summary>
        public int GateCount => _gates.Count;

        /// <summary>MazeBuilder 在生成完迷宫后绑定布局与网格。</summary>
        public void Bind(MazeLayout layout, MazeGrid grid)
        {
            _layout = layout;
            _grid = grid;
        }

        private void Update()
        {
            GameDirector game = GameDirector.Instance;
            if (game == null)
            {
                ClearGates();
                _trackedBoss = null;
                return;
            }

            WaveSpawner spawner = game.Spawner;
            EnemyHealth boss = spawner != null ? spawner.Boss : null;
            if (boss == null || !spawner.BossAlive)
            {
                // Boss 死亡或本波没 Boss：门立刻消失，不残留到下一波。
                if (_gates.Count > 0 || _trackedBoss != null)
                {
                    ClearGates();
                    _trackedBoss = null;
                }
                return;
            }

            if (!ReferenceEquals(boss, _trackedBoss))
            {
                // 换了一只新 Boss：上一只留下的门作废，等玩家再次进房再封门。
                ClearGates();
                _trackedBoss = boss;
            }

            MazeGrid grid = _grid != null ? _grid : MazeGrid.Current;
            if (grid == null || !grid.HasBossRoom) return;
            Transform player = game.PlayerTransform;
            if (player == null) return;

            Bounds bounds = grid.BossRoomBounds;
            Vector3 point = new Vector3(player.position.x, bounds.center.y, player.position.z);
            if (!bounds.Contains(point)) return;

            if (_gates.Count == 0) BuildGates(grid);
            ReleaseLeash(boss);
        }

        /// <summary>清掉当前所有荆棘门（Boss 死亡、换 Boss 或组件销毁时）。</summary>
        public void ClearGates()
        {
            for (int i = 0; i < _gates.Count; i++)
            {
                if (_gates[i] != null) Destroy(_gates[i]);
            }
            _gates.Clear();
        }

        private void BuildGates(MazeGrid grid)
        {
            IReadOnlyList<Vector2Int> entrances = grid.BossEntrances;
            if (entrances.Count == 0) return;

            float cellSize = grid.CellSize;
            Vector3 roomCenter = grid.BossRoomCenter;
            for (int i = 0; i < entrances.Count; i++)
            {
                Vector3 position = grid.CellToWorld(entrances[i]);
                Vector3 towardRoom = roomCenter - position;
                towardRoom.y = 0f;
                Quaternion rotation = towardRoom.sqrMagnitude > 0.01f
                    ? Quaternion.LookRotation(towardRoom)
                    : Quaternion.identity;
                GameObject gate = CreateGate(position, rotation, cellSize);
                gate.transform.SetParent(transform, true);
                _gates.Add(gate);
            }
        }

        private GameObject CreateGate(Vector3 position, Quaternion rotation, float cellSize)
        {
            GameObject prefab = _layout != null ? _layout.bossGatePrefab : null;
            if (prefab != null)
            {
                GameObject instance = Instantiate(prefab, position, rotation);
                instance.name = "BossGate";
                instance.layer = 0;
                if (instance.GetComponentInChildren<Collider>() == null)
                {
                    var box = instance.AddComponent<BoxCollider>();
                    box.size = new Vector3(cellSize * GateFill, GateHeight, cellSize * GateFill);
                    box.center = new Vector3(0f, GateHeight * 0.5f, 0f);
                }
                return instance;
            }
            return CreateHedge(position, rotation, cellSize);
        }

        /// <summary>代码兜底：深绿树篱块 + 紫色荆棘芯，顶部与朝房的一面插一圈锥形刺。</summary>
        private GameObject CreateHedge(Vector3 position, Quaternion rotation, float cellSize)
        {
            var root = new GameObject("BossGate");
            root.layer = 0;
            root.transform.SetPositionAndRotation(position, rotation);

            float width = cellSize * GateFill;
            float depth = cellSize * GateFill;
            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(width, GateHeight, depth);
            box.center = new Vector3(0f, GateHeight * 0.5f, 0f);

            Material hedge = HedgeMaterial();
            Material spike = SpikeMaterial();
            CreateBlock(root.transform, "Hedge", new Vector3(0f, GateHeight * 0.5f, 0f),
                new Vector3(width, GateHeight, depth), hedge);
            CreateBlock(root.transform, "ThornCore", new Vector3(0f, GateHeight * 0.36f, 0f),
                new Vector3(width * 0.55f, GateHeight * 0.6f, depth * 1.02f), spike);

            for (int i = 0; i < TopSpikeCount; i++)
            {
                float t = TopSpikeCount == 1 ? 0.5f : (float)i / (TopSpikeCount - 1);
                float x = Mathf.Lerp(-width * 0.38f, width * 0.38f, t);
                float z = (i % 2 == 0 ? 0.28f : -0.28f) * depth;
                CreateSpike(root.transform, new Vector3(x, GateHeight - 0.05f, z), Euler(0f, 0f, i % 2 == 0 ? -14f : 14f), spike);
            }
            for (int i = 0; i < FrontSpikeCount; i++)
            {
                float t = FrontSpikeCount == 1 ? 0.5f : (float)i / (FrontSpikeCount - 1);
                float x = Mathf.Lerp(-width * 0.32f, width * 0.32f, t);
                float y = GateHeight * 0.34f + (i % 2 == 0 ? 0.35f : 0f);
                CreateSpike(root.transform, new Vector3(x, y, depth * 0.5f), Euler(90f, 0f, 0f), spike);
            }
            return root;
        }

        private static Quaternion Euler(float x, float y, float z)
        {
            return Quaternion.Euler(x, y, z);
        }

        private static GameObject CreateBlock(Transform parent, string name, Vector3 localPosition, Vector3 localScale, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Collider collider = go.GetComponent<Collider>();
            if (collider != null) DestroyImmediate(collider);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;
            go.layer = 0;
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null && material != null) renderer.sharedMaterial = material;
            return go;
        }

        private void CreateSpike(Transform parent, Vector3 localPosition, Quaternion localRotation, Material material)
        {
            var go = new GameObject("ThornSpike");
            go.layer = 0;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = Vector3.one;
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = SpikeMesh();
            var renderer = go.AddComponent<MeshRenderer>();
            if (material != null) renderer.sharedMaterial = material;
        }

        private Material HedgeMaterial()
        {
            if (_hedgeMaterial == null) _hedgeMaterial = CreateLitMaterial(HedgeColor);
            return _hedgeMaterial;
        }

        private Material SpikeMaterial()
        {
            if (_spikeMaterial == null) _spikeMaterial = CreateLitMaterial(SpikeColor);
            return _spikeMaterial;
        }

        private static Material CreateLitMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var material = new Material(shader);
            material.hideFlags = HideFlags.HideAndDontSave;
            material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.2f);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0.2f);
            return material;
        }

        /// <summary>
        /// 六棱锥刺：顶点在 +Y。正反两面都生成三角形，避免朝向不对时从背面看不见。
        /// </summary>
        private Mesh SpikeMesh()
        {
            if (_spikeMesh != null) return _spikeMesh;

            const int sides = 6;
            const float radius = 0.16f;
            const float height = 0.95f;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();

            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                float am = (a0 + a1) * 0.5f;
                var apex = new Vector3(0f, height, 0f);
                var v0 = new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                var v1 = new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
                Vector3 normal = new Vector3(Mathf.Cos(am), 0.35f, Mathf.Sin(am)).normalized;

                int start = vertices.Count;
                vertices.Add(apex);
                normals.Add(normal);
                vertices.Add(v0);
                normals.Add(normal);
                vertices.Add(v1);
                normals.Add(normal);
                triangles.Add(start);
                triangles.Add(start + 1);
                triangles.Add(start + 2);
                triangles.Add(start);
                triangles.Add(start + 2);
                triangles.Add(start + 1);
            }

            var mesh = new Mesh { name = "BossGateSpike" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            _spikeMesh = mesh;
            return _spikeMesh;
        }

        private static void ReleaseLeash(EnemyHealth boss)
        {
            if (boss == null) return;
            EnemyController controller = boss.GetComponent<EnemyController>();
            if (controller != null && controller.LeashBounds.HasValue) controller.LeashBounds = null;
        }

        private void OnDestroy()
        {
            _gates.Clear();
            if (_hedgeMaterial != null) DestroyImmediate(_hedgeMaterial);
            if (_spikeMaterial != null) DestroyImmediate(_spikeMaterial);
            if (_spikeMesh != null) DestroyImmediate(_spikeMesh);
        }
    }
}
