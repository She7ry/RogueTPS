using System.Collections.Generic;
using UnityEngine;

namespace RogueTPS.Characters
{
    /// <summary>
    /// 武器改装等级外观（Mk.II～Mk.V）：在 CharacterVisual 当前显示的枪模包围盒上估算挂点，
    /// 用代码 Primitive 搭描具 / 弹匣 / 制退器，并把 Mk.V 的 _BaseColor 往金色偏移。
    /// 纯表现层：不改预制体、不改共享材质，换枪或升级时按 Refresh 重建。
    /// </summary>
    public sealed class WeaponTierVisual : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color GoldColor = new Color(1f, 0.72f, 0.22f, 1f);
        private const float GoldBlend = 0.55f;

        /// <summary>枪模局部最长轴哪端是枪口 / 前端；离线无法核对每把枪的轴向，实际朝向相反时改这里。</summary>
        private const float FrontSign = 1f;

        private readonly List<GoldEntry> _goldEntries = new List<GoldEntry>();
        private Transform _attachmentRoot;
        private Transform _weapon;
        private Material _attachmentMaterial;
        private Mesh _coneMesh;
        private MaterialPropertyBlock _applyBlock;
        private MaterialPropertyBlock _checkBlock;
        private string _weaponName;
        private int _level = -1;
        private bool _built;

        private sealed class GoldEntry
        {
            public Renderer Renderer;
            public int MaterialIndex;
            public Color Color;
        }

        /// <summary>
        /// 按当前武器名与改装等级重建外观；level 取 0～5（0 = 未改装，1 = Mk.I 无外观变化）。
        /// 名字与等级都没变时直接返回，可放心每帧调用。
        /// </summary>
        public void Refresh(string weaponName, int level)
        {
            level = Mathf.Clamp(level, 0, 5);
            if (_built && _weaponName == weaponName && _level == level) return;

            _built = true;
            _weaponName = weaponName;
            _level = level;
            ClearVisuals();

            if (level <= 0 || string.IsNullOrEmpty(weaponName)) return;

            _weapon = FindWeapon(weaponName);
            if (_weapon == null) return;

            if (level >= 5) ApplyGold();
            if (level < 2) return;

            Bounds bounds = ComputeLocalBounds(_weapon);
            float length = Mathf.Max(bounds.size.x, bounds.size.z);
            float height = bounds.size.y;
            float width = Mathf.Max(1e-6f, Mathf.Min(bounds.size.x, bounds.size.z));
            float d = Mathf.Max(length, Mathf.Max(height, width));
            if (d <= 1e-6f || length <= 1e-6f) return;

            bool alongZ = bounds.size.z >= bounds.size.x;
            if (level >= 2) BuildScope(bounds, alongZ, length, height, d);
            if (level >= 3) BuildMagazine(bounds, alongZ, length, height, width, d);
            if (level >= 4) BuildMuzzleBrake(bounds, alongZ, length, width, d);
        }

        private void Update()
        {
            // CharacterVisual 受击白闪结束时会清掉属性块；Mk.V 金色每帧校验一次，缺了就补上。
            if (_level < 5 || _goldEntries.Count == 0) return;
            ApplyGoldBlocks();
        }

        private void OnDestroy()
        {
            if (_attachmentMaterial != null) Destroy(_attachmentMaterial);
            if (_coneMesh != null) Destroy(_coneMesh);
        }

        private void ApplyGold()
        {
            if (_weapon == null) return;
            Renderer[] renderers = _weapon.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;

                Material[] materials = renderer.sharedMaterials;
                for (int index = 0; index < materials.Length; index++)
                {
                    Material material = materials[index];
                    if (material == null || !material.HasProperty(BaseColorId)) continue;

                    Color baseColor = material.GetColor(BaseColorId);
                    Color target = new Color(GoldColor.r, GoldColor.g, GoldColor.b, baseColor.a);
                    _goldEntries.Add(new GoldEntry
                    {
                        Renderer = renderer,
                        MaterialIndex = index,
                        Color = Color.Lerp(baseColor, target, GoldBlend),
                    });
                }
            }
            ApplyGoldBlocks();
        }

        private void ApplyGoldBlocks()
        {
            if (_applyBlock == null) _applyBlock = new MaterialPropertyBlock();
            if (_checkBlock == null) _checkBlock = new MaterialPropertyBlock();

            for (int i = 0; i < _goldEntries.Count; i++)
            {
                GoldEntry entry = _goldEntries[i];
                Renderer renderer = entry.Renderer;
                if (renderer == null) continue;

                renderer.GetPropertyBlock(_checkBlock, entry.MaterialIndex);
                if (_checkBlock.GetColor(BaseColorId) == entry.Color) continue;

                _applyBlock.Clear();
                _applyBlock.SetColor(BaseColorId, entry.Color);
                renderer.SetPropertyBlock(_applyBlock, entry.MaterialIndex);
            }
        }

        private void ClearVisuals()
        {
            // 改装件都在独立容器里：先摘下并隐藏再销毁，下一次量枪模包围盒不会把旧改装件算进去。
            if (_attachmentRoot != null)
            {
                _attachmentRoot.gameObject.SetActive(false);
                _attachmentRoot.SetParent(null, false);
                Destroy(_attachmentRoot.gameObject);
                _attachmentRoot = null;
            }

            if (_goldEntries.Count > 0)
            {
                for (int i = 0; i < _goldEntries.Count; i++)
                {
                    GoldEntry entry = _goldEntries[i];
                    if (entry.Renderer != null) entry.Renderer.SetPropertyBlock(null, entry.MaterialIndex);
                }
                _goldEntries.Clear();
            }
            _weapon = null;
        }

        private Transform FindWeapon(string weaponName)
        {
            IReadOnlyList<string> names = CharacterVisual.WeaponNames;
            bool known = false;
            for (int i = 0; i < names.Count; i++)
            {
                if (names[i] == weaponName)
                {
                    known = true;
                    break;
                }
            }
            if (!known) return null;

            Transform[] transforms = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i].name == weaponName) return transforms[i];
            }
            return null;
        }

        private Transform EnsureAttachmentRoot()
        {
            if (_attachmentRoot != null) return _attachmentRoot;

            var go = new GameObject("TierAttachments");
            go.hideFlags = HideFlags.DontSave;
            go.layer = _weapon.gameObject.layer;
            go.transform.SetParent(_weapon, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            _attachmentRoot = go.transform;
            return _attachmentRoot;
        }

        private Material GetAttachmentMaterial()
        {
            if (_attachmentMaterial != null) return _attachmentMaterial;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) return null;

            var material = new Material(shader)
            {
                name = "WeaponTierAttachment",
                hideFlags = HideFlags.DontSave,
            };
            material.SetColor(BaseColorId, new Color(0.12f, 0.13f, 0.16f, 1f));
            _attachmentMaterial = material;
            return _attachmentMaterial;
        }

        private static Vector3 OnAxis(Bounds bounds, bool alongZ, float along, float up, float lateral)
        {
            return alongZ
                ? new Vector3(bounds.center.x + lateral, up, along)
                : new Vector3(along, up, bounds.center.z + lateral);
        }

        /// <summary>Mk.II 描具：枪身顶部偏前的小圆柱 + 两个加粗环。</summary>
        private void BuildScope(Bounds bounds, bool alongZ, float length, float height, float d)
        {
            float radius = Mathf.Max(height * 0.30f, d * 0.075f);
            float scopeLength = Mathf.Max(length * 0.26f, d * 0.18f);
            float scopeAlong = (alongZ ? bounds.center.z : bounds.center.x) + length * 0.12f * FrontSign;
            float topY = bounds.max.y + radius * 0.75f;
            Vector3 scopePos = OnAxis(bounds, alongZ, scopeAlong, topY, 0f);
            Quaternion axisRotation = alongZ ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.Euler(0f, 0f, 90f);
            Vector3 axis = alongZ ? Vector3.forward : Vector3.right;

            AttachPrimitive(PrimitiveType.Cylinder, "TierScopeBody", scopePos, axisRotation,
                new Vector3(radius * 2f, scopeLength * 0.5f, radius * 2f));

            float ringRadius = radius * 1.28f;
            float ringThickness = scopeLength * 0.16f;
            float ringOffset = scopeLength * 0.30f;
            for (int i = -1; i <= 1; i += 2)
            {
                Vector3 ringPos = scopePos + axis * (ringOffset * i);
                AttachPrimitive(PrimitiveType.Cylinder, "TierScopeRing", ringPos, axisRotation,
                    new Vector3(ringRadius * 2f, ringThickness * 0.5f, ringRadius * 2f));
            }
        }

        /// <summary>Mk.III 加长弹匣：枪身下方偏后的方盒，略向枪口倾斜。</summary>
        private void BuildMagazine(Bounds bounds, bool alongZ, float length, float height, float width, float d)
        {
            float magHeight = Mathf.Max(height * 0.42f, d * 0.16f);
            float magLength = Mathf.Max(length * 0.14f, d * 0.08f);
            float magWidth = Mathf.Max(width * 0.36f, d * 0.07f);
            float along = (alongZ ? bounds.center.z : bounds.center.x) - length * 0.10f * FrontSign;
            float bottomY = bounds.min.y - magHeight * 0.42f;
            Vector3 pos = OnAxis(bounds, alongZ, along, bottomY, 0f);
            Vector3 scale = alongZ
                ? new Vector3(magWidth, magHeight, magLength)
                : new Vector3(magLength, magHeight, magWidth);
            Quaternion tilt = alongZ
                ? Quaternion.Euler(-12f * FrontSign, 0f, 0f)
                : Quaternion.Euler(0f, 0f, 12f * FrontSign);
            AttachPrimitive(PrimitiveType.Cube, "TierMagazine", pos, tilt, scale);
        }

        /// <summary>Mk.IV 枪口制退器：枪口正前方的圆锥。</summary>
        private void BuildMuzzleBrake(Bounds bounds, bool alongZ, float length, float width, float d)
        {
            float diameter = Mathf.Max(width * 0.30f, d * 0.075f);
            float brakeLength = Mathf.Max(length * 0.16f, d * 0.07f);
            float frontEdge = FrontSign >= 0f
                ? (alongZ ? bounds.max.z : bounds.max.x)
                : (alongZ ? bounds.min.z : bounds.min.x);
            float along = frontEdge + brakeLength * 0.5f * FrontSign;
            Vector3 pos = OnAxis(bounds, alongZ, along, bounds.center.y, 0f);
            Quaternion rotation = alongZ
                ? Quaternion.Euler(90f * FrontSign, 0f, 0f)
                : Quaternion.Euler(0f, 0f, -90f * FrontSign);
            AttachCustomMesh("TierMuzzleBrake", GetConeMesh(), pos, rotation, new Vector3(diameter, brakeLength, diameter));
        }

        private void AttachPrimitive(PrimitiveType type, string name, Vector3 localPosition, Quaternion localRotation, Vector3 localScale)
        {
            Transform parent = EnsureAttachmentRoot();
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Collider collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);

            go.hideFlags = HideFlags.DontSave;
            go.layer = _weapon.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = localScale;

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                Material material = GetAttachmentMaterial();
                if (material != null) renderer.sharedMaterial = material;
            }
        }

        private void AttachCustomMesh(string name, Mesh mesh, Vector3 localPosition, Quaternion localRotation, Vector3 localScale)
        {
            Transform parent = EnsureAttachmentRoot();
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.hideFlags = HideFlags.DontSave;
            go.layer = _weapon.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = localScale;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            Material material = GetAttachmentMaterial();
            if (material != null) renderer.sharedMaterial = material;
        }

        private Mesh GetConeMesh()
        {
            if (_coneMesh != null) return _coneMesh;

            const int segments = 16;
            var vertices = new List<Vector3>(segments + 2) { new Vector3(0f, 0.5f, 0f), new Vector3(0f, -0.5f, 0f) };
            for (int i = 0; i < segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                vertices.Add(new Vector3(Mathf.Cos(angle) * 0.5f, -0.5f, Mathf.Sin(angle) * 0.5f));
            }

            var triangles = new List<int>(segments * 6);
            for (int i = 0; i < segments; i++)
            {
                int a = 2 + i;
                int b = 2 + (i + 1) % segments;
                // 侧面朝外；底面朝 -Y。
                triangles.Add(0);
                triangles.Add(b);
                triangles.Add(a);
                triangles.Add(1);
                triangles.Add(a);
                triangles.Add(b);
            }

            var mesh = new Mesh
            {
                name = "WeaponTierCone",
                hideFlags = HideFlags.DontSave,
            };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _coneMesh = mesh;
            return _coneMesh;
        }

        /// <summary>把枪模所有渲染器的网格包围盒变换到枪模局部空间合并（离线量不到 Renderer.bounds 时的稳妥做法）。</summary>
        private static Bounds ComputeLocalBounds(Transform space)
        {
            Renderer[] renderers = space.GetComponentsInChildren<Renderer>(true);
            bool has = false;
            Bounds result = new Bounds();
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;

                Mesh mesh = null;
                if (renderer is SkinnedMeshRenderer skinned) mesh = skinned.sharedMesh;
                if (mesh == null)
                {
                    MeshFilter filter = renderer.GetComponent<MeshFilter>();
                    if (filter != null) mesh = filter.sharedMesh;
                }
                if (mesh == null) continue;

                Bounds meshBounds = mesh.bounds;
                Vector3 min = meshBounds.min;
                Vector3 max = meshBounds.max;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = new Vector3(
                        (corner & 1) == 0 ? min.x : max.x,
                        (corner & 2) == 0 ? min.y : max.y,
                        (corner & 4) == 0 ? min.z : max.z);
                    Vector3 local = space.InverseTransformPoint(renderer.transform.TransformPoint(point));
                    if (!has)
                    {
                        result = new Bounds(local, Vector3.zero);
                        has = true;
                    }
                    else
                    {
                        result.Encapsulate(local);
                    }
                }
            }
            return result;
        }
    }
}
