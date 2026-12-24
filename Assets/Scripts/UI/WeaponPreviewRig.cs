using System.Collections.Generic;
using RogueTPS.Characters;
using UnityEngine;
using UnityEngine.UI;

namespace RogueTPS.UI
{
    /// <summary>
    /// 枪械 3D 预览：营地武器架与三选一卡片共用「从 Player 预制体抽出单把枪模」的逻辑。
    /// 营地武器架用 <see cref="Create"/>：独立根节点上绕 Y 缓慢自转；
    /// 卡片预览用 <see cref="AttachToImage"/>：独立预览层 + 独立相机 + RenderTexture 交给 RawImage。
    /// </summary>
    public sealed class WeaponPreviewRig : MonoBehaviour
    {
        /// <summary>预览相机专属层名；工程未在 TagManager 命名时自动退回空用户层（从 31 往下找）。</summary>
        public const string PreviewLayerName = "WeaponPreview";
        /// <summary>卡片预览默认 RenderTexture 边长。</summary>
        public const int DefaultTextureSize = 256;

        /// <summary>
        /// 预览用的 Player 预制体（或已生成的玩家实例）。HubDirector 在搭武器架前赋值；
        /// 竞技场由 HudController.Bind 用当前玩家实例兜底。
        /// </summary>
        public static GameObject PlayerPrefabSource;

        private const float SpinDegreesPerSecond = 55f;
        private const float ImageRigOriginY = -5000f;
        private const float ImageSlotSpacing = 120f;
        private const int PreviewLayerFallback = 31;

        private static bool _warnedMissingSource;
        private static int _imageRigCount;

        private Transform _spin;
        private RawImage _targetImage;
        private RenderTexture _texture;
        private Camera _camera;
        private string _weaponName;
        private float _modelScale = 1f;
        private float _spinSpeed = SpinDegreesPerSecond;
        private float _spinPhase;
        private int _previewLayer;
        private bool _imageMode;
        private bool _disposed;

        /// <summary>当前挂着的枪模名；没有模型时为 null。</summary>
        public string WeaponName => _weaponName;

        /// <summary>是否成功挂上了枪模。</summary>
        public bool HasModel => _spin != null;

        /// <summary>卡片预览的 RenderTexture；非图片预览或已释放时为 null。</summary>
        public RenderTexture Texture => _texture;

        /// <summary>
        /// 营地武器架用：实例化预览模板，只保留指定枪模并居中缩放到 modelScale（最大边长，米），每帧绕 Y 自转。
        /// 模板为空时返回 null 并只警告一次。
        /// </summary>
        public static WeaponPreviewRig Create(Transform parent, Vector3 localPosition, float modelScale, string weaponName)
        {
            if (!TryGetSource(out GameObject source)) return null;

            var root = new GameObject($"WeaponPreview_{weaponName}");
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            var rig = root.AddComponent<WeaponPreviewRig>();
            rig._modelScale = modelScale > 0f ? modelScale : 1f;
            rig._spinSpeed = SpinDegreesPerSecond;
            rig._spinPhase = Mathf.Abs(localPosition.x * 37f + localPosition.z * 53f) % 360f;
            if (!rig.RebuildModel(source, weaponName, rig._modelScale))
            {
                Debug.LogWarning($"[WeaponPreviewRig] 预览模板里找不到武器模型 {weaponName}。");
                Destroy(root);
                return null;
            }

            root.SetActive(true);
            return rig;
        }

        /// <summary>
        /// 卡片预览用：建独立层相机渲染枪模到 RenderTexture 并赋给 RawImage。
        /// 返回的组件挂在场景外的隐藏根节点上，可通过 <see cref="Show"/> 换枪模、<see cref="Dispose"/> 释放 RT 与相机。
        /// </summary>
        public static WeaponPreviewRig AttachToImage(RawImage target, string weaponName, int textureSize = DefaultTextureSize)
        {
            if (target == null) return null;
            if (!TryGetSource(out GameObject source))
            {
                ClearTarget(target);
                return null;
            }

            int layer = ResolvePreviewLayer();
            int size = Mathf.Max(32, textureSize);

            // 预览根节点放到场景之外很远的地方并按槽位错开；相机远裁剪面很小，主相机和其它预览互不可见。
            int slot = _imageRigCount++;
            var root = new GameObject($"WeaponPreviewImage_{weaponName}");
            root.SetActive(false);
            root.transform.position = new Vector3((slot % 8) * ImageSlotSpacing, ImageRigOriginY, 0f);

            var rig = root.AddComponent<WeaponPreviewRig>();
            rig._imageMode = true;
            rig._previewLayer = layer;
            rig._targetImage = target;
            rig._spinSpeed = SpinDegreesPerSecond * 0.75f;
            rig._spinPhase = (slot % 6) * 50f;

            // 独立正交相机：只渲染预览层、透明底、小裁剪范围。
            var cameraGo = new GameObject("PreviewCamera", typeof(Camera));
            cameraGo.transform.SetParent(root.transform, false);
            cameraGo.transform.localPosition = new Vector3(1.15f, 0.65f, -1.9f);
            Camera cam = cameraGo.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = 1 << layer;
            cam.orthographic = true;
            cam.orthographicSize = 0.62f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 8f;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.depth = -10;
            cameraGo.transform.LookAt(root.transform.position, Vector3.up);
            rig._camera = cam;

            RenderTexture rt = new RenderTexture(size, size, 16, RenderTextureFormat.ARGB32)
            {
                name = $"WeaponPreview_{weaponName}",
                hideFlags = HideFlags.DontSave,
                antiAliasing = 2,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
            };
            rt.Create();
            rig._texture = rt;
            cam.targetTexture = rt;

            target.texture = rt;
            target.color = Color.white;
            target.enabled = true;

            rig.RebuildModel(source, weaponName, 1f);
            root.SetActive(true);
            return rig;
        }

        /// <summary>切换预览的枪模（卡片重掷 / 换卡时复用同一个相机与 RT）；找不到模型时清空当前模型。</summary>
        public void Show(string weaponName)
        {
            if (_disposed) return;
            if (string.IsNullOrEmpty(weaponName))
            {
                ClearModel();
                return;
            }
            if (_weaponName == weaponName && _spin != null) return;
            if (!TryGetSource(out GameObject source))
            {
                ClearModel();
                return;
            }

            float scale = _imageMode ? 1f : _modelScale;
            RebuildModel(source, weaponName, scale);
        }

        /// <summary>释放 RenderTexture、相机与隐藏根节点；可重复调用。</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _spin = null;

            if (_targetImage != null && _texture != null && ReferenceEquals(_targetImage.texture, _texture))
            {
                ClearTarget(_targetImage);
            }
            _targetImage = null;

            if (_camera != null)
            {
                _camera.targetTexture = null;
                _camera = null;
            }
            if (_texture != null)
            {
                _texture.Release();
                Destroy(_texture);
                _texture = null;
            }
            if (gameObject != null) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_disposed) return;
            _disposed = true;

            if (_targetImage != null && _texture != null && ReferenceEquals(_targetImage.texture, _texture))
            {
                ClearTarget(_targetImage);
            }
            if (_camera != null) _camera.targetTexture = null;
            if (_texture != null)
            {
                _texture.Release();
                Destroy(_texture);
                _texture = null;
            }
        }

        private void Update()
        {
            if (_disposed || _spin == null) return;
            // 用不受 timeScale 影响的时间：选卡时 timeScale = 0，卡片预览也要继续转。
            ApplySpin();
        }

        private void ApplySpin()
        {
            if (_spin == null) return;
            _spin.localRotation = Quaternion.Euler(0f, Time.unscaledTime * _spinSpeed + _spinPhase, 0f);
        }

        private bool RebuildModel(GameObject source, string weaponName, float modelScale)
        {
            ClearModel();

            if (!BuildModel(transform, source, weaponName, modelScale, out Transform spin))
            {
                _weaponName = null;
                return false;
            }

            _spin = spin;
            _weaponName = weaponName;
            if (_imageMode) SetLayerRecursive(transform, _previewLayer);
            ApplySpin();
            return true;
        }

        private void ClearModel()
        {
            if (_spin != null)
            {
                _spin.gameObject.SetActive(false);
                Destroy(_spin.gameObject);
                _spin = null;
            }
            _weaponName = null;
        }

        private static bool BuildModel(Transform root, GameObject source, string weaponName, float modelScale, out Transform spin)
        {
            spin = null;

            // 先挂在失活容器下克隆：预制体上的 PlayerController / PlayerWeapon 等脚本不会跑 Awake；
            // 抽出枪模后整个克隆销毁，角色身体与其余枪模随容器一起丢弃。
            var holder = new GameObject("WeaponPreviewTemplateHolder");
            holder.SetActive(false);
            GameObject clone = Instantiate(source, holder.transform, false);

            Transform weapon = FindWeapon(clone.transform, weaponName);
            if (weapon == null)
            {
                Destroy(holder);
                return false;
            }

            // 其余渲染器（角色身体、其它 13 把枪）全部显式关掉，再随容器销毁。
            Renderer[] allRenderers = clone.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                Renderer renderer = allRenderers[i];
                if (renderer == null) continue;
                renderer.enabled = IsUnder(renderer.transform, weapon);
            }
            weapon.gameObject.SetActive(true);

            // 模板若来自已生成的玩家实例，枪模下可能挂着 WeaponTierVisual 的改装件：先整个摘掉，
            // 既不让它们出现在预览里，也不让它们撑大下面量出的包围盒。
            Transform[] weaponChildren = weapon.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < weaponChildren.Length; i++)
            {
                Transform child = weaponChildren[i];
                if (child == weapon || child.name != "TierAttachments") continue;
                child.gameObject.SetActive(false);
                child.SetParent(null, true);
                Destroy(child.gameObject);
            }

            // 预览模型不需要物理与动画：拆掉碰撞体，避免在营地里挡住玩家。
            Collider[] colliders = weapon.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++) Destroy(colliders[i]);
            Rigidbody[] bodies = weapon.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < bodies.Length; i++) Destroy(bodies[i]);
            Animator[] animators = weapon.GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < animators.Length; i++) Destroy(animators[i]);

            // 枪模原本挂在手骨下，带骨骼姿势与 FBX 缩放：保留世界变换搬进独立根节点，再量包围盒居中缩放。
            var spinGo = new GameObject("Spin");
            spinGo.transform.SetParent(root, false);

            var pivotGo = new GameObject("Pivot");
            pivotGo.transform.SetParent(spinGo.transform, false);
            weapon.SetParent(pivotGo.transform, true);

            Bounds bounds = ComputeBoundsIn(root, weapon);
            float maxDim = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            float scale = maxDim > 1e-6f && modelScale > 0f ? modelScale / maxDim : 1f;
            pivotGo.transform.localScale = Vector3.one * scale;
            pivotGo.transform.localPosition = -bounds.center * scale;

            Destroy(holder);
            spin = spinGo.transform;
            return true;
        }

        private static Transform FindWeapon(Transform root, string weaponName)
        {
            if (root == null || string.IsNullOrEmpty(weaponName)) return null;

            IReadOnlyList<string> known = CharacterVisual.WeaponNames;
            bool isKnown = false;
            for (int i = 0; i < known.Count; i++)
            {
                if (known[i] == weaponName)
                {
                    isKnown = true;
                    break;
                }
            }
            if (!isKnown) return null;

            Transform fallback = null;
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform candidate = transforms[i];
                if (candidate == root || candidate.name != weaponName) continue;
                // 优先取真正带网格的节点，避免落到同名空骨骼。
                if (candidate.GetComponentInChildren<Renderer>(true) != null) return candidate;
                if (fallback == null) fallback = candidate;
            }
            return fallback;
        }

        private static Bounds ComputeBoundsIn(Transform space, Transform subtreeRoot)
        {
            Renderer[] renderers = subtreeRoot.GetComponentsInChildren<Renderer>(true);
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

        private static bool IsUnder(Transform candidate, Transform root)
        {
            Transform current = candidate;
            while (current != null)
            {
                if (current == root) return true;
                current = current.parent;
            }
            return false;
        }

        private static void SetLayerRecursive(Transform root, int layer)
        {
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++) transforms[i].gameObject.layer = layer;
        }

        private static void ClearTarget(RawImage target)
        {
            if (target == null) return;
            target.texture = null;
            target.color = new Color(1f, 1f, 1f, 0f);
        }

        private static bool TryGetSource(out GameObject source)
        {
            source = PlayerPrefabSource;
            if (source != null) return true;
            if (!_warnedMissingSource)
            {
                _warnedMissingSource = true;
                Debug.LogWarning("[WeaponPreviewRig] PlayerPrefabSource 为空：无法创建枪械预览（需在 HubDirector / HudController 里赋值）。");
            }
            return false;
        }

        /// <summary>预览层：优先用 TagManager 里命名的层，否则退回空用户层（31 起），全被占用才用 Default。</summary>
        private static int ResolvePreviewLayer()
        {
            int named = LayerMask.NameToLayer(PreviewLayerName);
            if (named >= 0) return named;

            for (int layer = PreviewLayerFallback; layer >= 8; layer--)
            {
                if (string.IsNullOrEmpty(LayerMask.LayerToName(layer))) return layer;
            }
            return 0;
        }
    }
}
