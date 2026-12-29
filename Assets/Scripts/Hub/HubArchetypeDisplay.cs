using System;
using System.Collections.Generic;
using RogueTPS.Fx;
using RogueTPS.Progression;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace RogueTPS.Hub
{
    /// <summary>
    /// 营地角色展示台：在营火周围 8 米方位搭 4 座角色雕像与头顶名牌，
    /// 靠近 2.5 米内按 E 选择角色；选中雕像显示光环并缓慢旋转。
    /// </summary>
    public sealed class HubArchetypeDisplay : MonoBehaviour
    {
        private const float InteractRadius = 2.5f;
        private const float StatueRadius = 8f;
        private const float RotationSpeed = 22f;
        private const int RingSegments = 40;
        private const float MinSpawnDistance = 3f;

        private static readonly float[] SlotAngles = { 45f, 135f, 225f, 315f };

        private sealed class StatueEntry
        {
            public ArchetypeDefinition Definition;
            public Transform VisualRoot;
            public GameObject RingObject;
            public Light Glow;
            public TextMeshPro Label;
            public Vector3 Position;
            public Color LabelColor;
        }

        private readonly List<StatueEntry> _statues = new List<StatueEntry>();
        private Transform _root;
        private Material _pedestalMaterial;
        private bool _built;
        private bool _isNearAny;
        private string _nearestId = string.Empty;
        private string _selectedId = string.Empty;

        /// <summary>选中角色时触发，参数为角色 ID。</summary>
        public event Action<string> ArchetypeChosen;

        /// <summary>上一帧玩家是否处于任意雕像 2.5 米交互范围内。</summary>
        public bool IsNearAny => _isNearAny;

        /// <summary>上一帧交互范围内最近的雕像角色 ID；无则空串。</summary>
        public string NearestArchetypeId => _nearestId;

        /// <summary>当前选中的角色 ID（与 ArchetypeCatalog 持久化同步）。</summary>
        public string SelectedId => ArchetypeCatalog.GetSelectedId();

        /// <summary>在营地根节点下搭建 4 座角色雕像；重复调用会重建。</summary>
        public void Initialize(Transform hubRoot)
        {
            DestroyExisting();

            _root = new GameObject("ArchetypeDisplays").transform;
            if (hubRoot != null)
            {
                _root.SetParent(hubRoot, false);
                _root.position = Vector3.zero;
                _root.rotation = Quaternion.identity;
                _root.localScale = Vector3.one;
            }
            else
            {
                _root.SetParent(transform, false);
            }

            _pedestalMaterial = HubBuilder.CreateLitMaterial(new Color(0.24f, 0.26f, 0.30f, 1f), 0.18f, 0f);

            IReadOnlyList<ArchetypeDefinition> definitions = ArchetypeCatalog.All;
            for (int i = 0; i < definitions.Count; i++)
            {
                ArchetypeDefinition definition = definitions[i];
                if (definition == null) continue;

                float angle = SlotAngles[i % SlotAngles.Length];
                Vector3 position = ResolveStatuePosition(angle);
                StatueEntry entry = BuildStatue(definition, position);
                _statues.Add(entry);
            }

            Physics.SyncTransforms();
            _built = true;
            _isNearAny = false;
            _nearestId = string.Empty;
            RefreshSelection();
        }

        /// <summary>
        /// 每帧由 HubDirector 调用：刷新最近雕像与交互提示状态；interactPressed 为 true 且靠近雕像时选择该角色并返回 true。
        /// </summary>
        public bool Tick(Vector3 playerPosition, bool interactPressed)
        {
            if (!_built || _statues.Count == 0)
            {
                _isNearAny = false;
                _nearestId = string.Empty;
                return false;
            }

            StatueEntry nearest = null;
            float bestSqr = InteractRadius * InteractRadius;
            for (int i = 0; i < _statues.Count; i++)
            {
                StatueEntry entry = _statues[i];
                if (entry == null) continue;

                float dx = entry.Position.x - playerPosition.x;
                float dz = entry.Position.z - playerPosition.z;
                float sqr = dx * dx + dz * dz;
                if (sqr > bestSqr) continue;
                if (nearest != null && sqr >= bestSqr) continue;

                bestSqr = sqr;
                nearest = entry;
            }

            _isNearAny = nearest != null;
            _nearestId = nearest != null && nearest.Definition != null ? nearest.Definition.Id : string.Empty;
            if (!_isNearAny || !interactPressed) return false;

            string id = nearest.Definition.Id;
            if (!UnlockManager.IsArchetypeUnlocked(id)) return false;
            ArchetypeCatalog.SetSelectedId(id);
            RefreshSelection();
            ArchetypeChosen?.Invoke(id);
            return true;
        }

        /// <summary>按当前持久化选择刷新雕像高亮、光环与名牌颜色。</summary>
        public void RefreshSelection()
        {
            _selectedId = ArchetypeCatalog.GetSelectedId();
            for (int i = 0; i < _statues.Count; i++)
            {
                StatueEntry entry = _statues[i];
                if (entry == null || entry.Definition == null) continue;

                bool selected = string.Equals(entry.Definition.Id, _selectedId, StringComparison.Ordinal);
                if (entry.RingObject != null) entry.RingObject.SetActive(selected);
                if (entry.Glow != null) entry.Glow.enabled = selected;
                if (entry.Label != null) entry.Label.color = selected ? Color.white : entry.LabelColor;
            }
        }

        private void LateUpdate()
        {
            if (!_built) return;

            string selected = ArchetypeCatalog.GetSelectedId();
            if (!string.Equals(selected, _selectedId, StringComparison.Ordinal))
            {
                RefreshSelection();
            }

            float dt = Time.deltaTime;
            for (int i = 0; i < _statues.Count; i++)
            {
                StatueEntry entry = _statues[i];
                if (entry == null || entry.Definition == null) continue;

                if (string.Equals(entry.Definition.Id, _selectedId, StringComparison.Ordinal))
                {
                    if (entry.VisualRoot != null) entry.VisualRoot.Rotate(Vector3.up, RotationSpeed * dt, Space.World);
                    if (entry.Glow != null) entry.Glow.intensity = 1.6f + 0.35f * Mathf.Sin(Time.time * 3f);
                }
                Billboard(entry.Label);
            }
        }

        private void OnDestroy()
        {
            DestroyExisting();
        }

        private void DestroyExisting()
        {
            if (_root != null)
            {
                if (Application.isPlaying) Destroy(_root.gameObject);
                else DestroyImmediate(_root.gameObject);
                _root = null;
            }
            if (_pedestalMaterial != null)
            {
                if (Application.isPlaying) Destroy(_pedestalMaterial);
                else DestroyImmediate(_pedestalMaterial);
                _pedestalMaterial = null;
            }
            _statues.Clear();
            _built = false;
        }

        private static Vector3 ResolveStatuePosition(float angleDegrees)
        {
            float[] radii = { StatueRadius, 7.2f, 8.8f, 7.6f, 9f };
            float[] offsets = { 0f, 8f, -8f, 16f, -16f };
            for (int r = 0; r < radii.Length; r++)
            {
                for (int o = 0; o < offsets.Length; o++)
                {
                    float radians = (angleDegrees + offsets[o]) * Mathf.Deg2Rad;
                    var candidate = new Vector3(
                        Mathf.Cos(radians) * radii[r],
                        0f,
                        Mathf.Sin(radians) * radii[r]);
                    if (!IsSpotBlocked(candidate)) return candidate;
                }
            }

            float fallbackRadians = angleDegrees * Mathf.Deg2Rad;
            return new Vector3(
                Mathf.Cos(fallbackRadians) * StatueRadius,
                0f,
                Mathf.Sin(fallbackRadians) * StatueRadius);
        }

        private static bool IsSpotBlocked(Vector3 position)
        {
            if (HorizontalDistance(position, Vector3.zero) < 4f) return true;
            if (HorizontalDistance(position, HubBuilder.PlayerSpawn) < MinSpawnDistance) return true;
            if (HorizontalDistance(position, HubBuilder.ShrinePosition) < 4f) return true;
            if (HorizontalDistance(position, HubBuilder.GatePosition) < 4f) return true;
            return Physics.CheckSphere(position + Vector3.up * 1.1f, 0.7f, ~0, QueryTriggerInteraction.Ignore);
        }

        private StatueEntry BuildStatue(ArchetypeDefinition definition, Vector3 position)
        {
            var root = new GameObject("ArchetypeStatue_" + definition.Id);
            root.transform.position = position;
            Vector3 toCenter = new Vector3(-position.x, 0f, -position.z);
            root.transform.rotation = toCenter.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(toCenter.normalized)
                : Quaternion.identity;
            root.transform.SetParent(_root, true);

            CapsuleCollider collider = root.AddComponent<CapsuleCollider>();
            collider.center = new Vector3(0f, 1.1f, 0f);
            collider.height = 2.2f;
            collider.radius = 0.42f;

            Transform visualRoot = new GameObject("Visual").transform;
            visualRoot.SetParent(root.transform, false);
            visualRoot.localPosition = Vector3.zero;
            visualRoot.localRotation = Quaternion.identity;

            Material mainMaterial = FxMaterials.Unlit(definition.Color);
            CreatePart(visualRoot, "Pedestal", PrimitiveType.Cylinder, _pedestalMaterial,
                new Vector3(0f, 0.15f, 0f), new Vector3(0.95f, 0.15f, 0.95f));
            CreatePart(visualRoot, "LegL", PrimitiveType.Cube, mainMaterial,
                new Vector3(-0.16f, 0.58f, 0f), new Vector3(0.2f, 0.56f, 0.24f));
            CreatePart(visualRoot, "LegR", PrimitiveType.Cube, mainMaterial,
                new Vector3(0.16f, 0.58f, 0f), new Vector3(0.2f, 0.56f, 0.24f));
            CreatePart(visualRoot, "Torso", PrimitiveType.Capsule, mainMaterial,
                new Vector3(0f, 1.28f, 0f), new Vector3(0.62f, 0.52f, 0.62f));
            CreatePart(visualRoot, "ArmL", PrimitiveType.Cube, mainMaterial,
                new Vector3(-0.42f, 1.32f, 0f), new Vector3(0.16f, 0.62f, 0.16f));
            CreatePart(visualRoot, "ArmR", PrimitiveType.Cube, mainMaterial,
                new Vector3(0.42f, 1.32f, 0f), new Vector3(0.16f, 0.62f, 0.16f));
            CreatePart(visualRoot, "Head", PrimitiveType.Sphere, mainMaterial,
                new Vector3(0f, 2.02f, 0f), new Vector3(0.5f, 0.5f, 0.5f));

            GameObject ringObject = BuildSelectionRing(root.transform, definition.Color);
            Light glow = BuildSelectionLight(root.transform, definition.Color);
            TextMeshPro label = BuildLabel(root.transform, definition);

            return new StatueEntry
            {
                Definition = definition,
                VisualRoot = visualRoot,
                RingObject = ringObject,
                Glow = glow,
                Label = label,
                Position = position,
                LabelColor = Color.Lerp(definition.Color, Color.white, 0.35f),
            };
        }

        private static GameObject BuildSelectionRing(Transform parent, Color color)
        {
            var ringGo = new GameObject("SelectionRing");
            ringGo.transform.SetParent(parent, false);
            ringGo.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            ringGo.transform.localRotation = Quaternion.identity;

            LineRenderer ring = ringGo.AddComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.alignment = LineAlignment.View;
            ring.textureMode = LineTextureMode.Stretch;
            ring.positionCount = RingSegments;
            ring.widthMultiplier = 0.09f;
            ring.startColor = Color.white;
            ring.endColor = Color.white;
            ring.sharedMaterial = FxMaterials.Unlit(color);
            ring.shadowCastingMode = ShadowCastingMode.Off;
            ring.receiveShadows = false;

            const float radius = 0.82f;
            for (int i = 0; i < RingSegments; i++)
            {
                float angle = Mathf.PI * 2f * i / RingSegments;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
            }

            ringGo.SetActive(false);
            return ringGo;
        }

        private static Light BuildSelectionLight(Transform parent, Color color)
        {
            var lightGo = new GameObject("SelectionLight");
            lightGo.transform.SetParent(parent, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.4f, 0f);

            Light glow = lightGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = color;
            glow.range = 4.5f;
            glow.intensity = 1.6f;
            glow.shadows = LightShadows.None;
            glow.enabled = false;
            return glow;
        }

        private static TextMeshPro BuildLabel(Transform parent, ArchetypeDefinition definition)
        {
            var labelGo = new GameObject("NameLabel", typeof(RectTransform), typeof(TextMeshPro));
            labelGo.transform.SetParent(parent, false);
            labelGo.transform.localPosition = new Vector3(0f, 2.85f, 0f);
            labelGo.transform.localRotation = Quaternion.identity;
            labelGo.transform.localScale = Vector3.one;

            TextMeshPro label = labelGo.GetComponent<TextMeshPro>();
            label.font = TMP_Settings.defaultFontAsset;
            label.text = definition.Title;
            label.fontSize = 5f;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.color = Color.Lerp(definition.Color, Color.white, 0.35f);
            label.raycastTarget = false;
            label.rectTransform.sizeDelta = new Vector2(4.5f, 1f);

            MeshRenderer renderer = labelGo.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            return label;
        }

        private static GameObject CreatePart(Transform parent, string partName, PrimitiveType type, Material material,
            Vector3 localPosition, Vector3 localScale)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = partName;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                if (Application.isPlaying) Destroy(collider);
                else DestroyImmediate(collider);
            }

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = false;
            }
            return go;
        }

        private static void Billboard(TextMeshPro label)
        {
            if (label == null) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 toCamera = cam.transform.position - label.transform.position;
            toCamera.y = 0f;
            if (toCamera.sqrMagnitude < 0.0001f) return;
            label.transform.rotation = Quaternion.LookRotation(-toCamera.normalized, Vector3.up);
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
