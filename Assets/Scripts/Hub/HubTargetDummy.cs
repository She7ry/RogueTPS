using System.Collections.Generic;
using RogueTPS.Audio;
using RogueTPS.Combat;
using RogueTPS.Fx;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace RogueTPS.Hub
{
    /// <summary>
    /// 营地靶场训练假人：根物体 1 个非触发胶囊碰撞体（Default 层），永不死亡、不进波次账本。
    /// 用预分配队列 + 增量窗口伤害维护 3 秒统一滚动 DPS 窗口；跳字在 LateUpdate 按帧合并，停火满窗自动回满展示血量。
    /// </summary>
    public sealed class HubTargetDummy : MonoBehaviour, IDamageable, ITrainingDummy
    {
        private const float HitSoundCooldownSeconds = 0.1f;
        private const float DefaultWindowSeconds = 3f;
        private const float DefaultMaxHealthDisplay = 10000f;
        private const float HpBarWidth = 0.9f;
        private const float HpBarY = 2.15f;

        private static Material s_matBone;
        private static Material s_matDark;
        private static Material s_matCrimson;

        [SerializeField] private float dpsWindowSeconds = DefaultWindowSeconds;
        [SerializeField] private float dummyMaxHealthDisplay = DefaultMaxHealthDisplay;
        [SerializeField] private float moveAmplitude;
        [SerializeField] private float moveSpeed = 3f;

        private struct DamageSample
        {
            public float Time;
            public float Amount;
        }

        private readonly Queue<DamageSample> _queue = new Queue<DamageSample>(128);
        private float _windowDamage;
        private Vector3 _origin;
        private float _offset;
        private float _dir = 1f;
        private float _lastHitSoundTime = -999f;

        private float _pendingTextDamage;
        private Vector3 _pendingTextPoint;

        private Transform _hpFill;
        private TextMeshPro _label;

        /// <summary>假人永不死亡。</summary>
        public bool IsDead => false;

        /// <summary>当前滚动窗口内累计承受的真实伤害（纯 O(1) 字段读取，过期清理由 Update/TakeDamage/PruneAt 驱动）。</summary>
        public float WindowDamage => Mathf.Max(0f, _windowDamage);

        /// <summary>窗口平均每秒伤害（固定窗口分母，默认 3.0 秒）。</summary>
        public float CurrentDps => WindowDamage / Mathf.Max(0.01f, dpsWindowSeconds);

        /// <summary>展示血量：显示上限减去窗口伤害，下限钳到 0；窗口过期后自动回满。</summary>
        public float DisplayHealth => Mathf.Max(0f, dummyMaxHealthDisplay - WindowDamage);

        public float MaxHealthDisplay => dummyMaxHealthDisplay;
        public float MoveAmplitude => moveAmplitude;
        public float MoveSpeed => moveSpeed;
        public float WindowSeconds => Mathf.Max(0.01f, dpsWindowSeconds);

        /// <summary>本假人头顶 3D 世界标签（只读暴露，避免测试依赖标签父子路径）。</summary>
        public TextMeshPro DistanceLabel => _label;

        public static Material SharedBone
        {
            get { EnsureSharedMaterials(); return s_matBone; }
        }

        public static Material SharedDark
        {
            get { EnsureSharedMaterials(); return s_matDark; }
        }

        public static Material SharedCrimson
        {
            get { EnsureSharedMaterials(); return s_matCrimson; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSharedMaterialStatics()
        {
            // 域重载（或每次进 Play）后静态字段引用已被清零，需按精确名称与 DontSaveInEditor 标记回收上一域遗留的孤儿共享材质。
            Material[] existing = Resources.FindObjectsOfTypeAll<Material>();
            for (int i = 0; i < existing.Length; i++)
            {
                Material m = existing[i];
                if (m == null || (m.hideFlags & HideFlags.DontSaveInEditor) == 0) continue;
                string matName = m.name;
                if (matName == "Mat_RangeDummy_Bone" || matName == "Mat_RangeDummy_Dark" || matName == "Mat_RangeDummy_Crimson")
                {
                    Object.DestroyImmediate(m);
                }
            }
            s_matBone = null;
            s_matDark = null;
            s_matCrimson = null;
        }

        private static void EnsureSharedMaterials()
        {
            if (s_matBone != null && s_matDark != null && s_matCrimson != null) return;

            if (s_matBone == null)
            {
                s_matBone = HubBuilder.CreateLitMaterial(new Color(0.807f, 0.716f, 0.552f, 1f), 0.2f, 0f);
                s_matBone.name = "Mat_RangeDummy_Bone";
            }
            if (s_matDark == null)
            {
                s_matDark = HubBuilder.CreateLitMaterial(new Color(0.024f, 0.024f, 0.027f, 1f), 0.2f, 0f);
                s_matDark.name = "Mat_RangeDummy_Dark";
            }
            if (s_matCrimson == null)
            {
                s_matCrimson = HubBuilder.CreateLitMaterial(new Color(0.451f, 0.014f, 0.023f, 1f), 0.2f, 0f);
                s_matCrimson.name = "Mat_RangeDummy_Crimson";
            }
        }

        /// <summary>创建训练假人：世界坐标定位、Default 层、仅根 1 个非触发胶囊碰撞体，初始沿世界 +X 匀速 Ping-Pong。</summary>
        public static HubTargetDummy Create(Transform parent, Vector3 worldPosition, float moveAmplitude = 0f, float moveSpeed = 3f)
        {
            EnsureSharedMaterials();

            var root = new GameObject("HubTargetDummy");
            root.layer = 0;
            root.transform.SetParent(parent, false);
            root.transform.position = worldPosition;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.height = 1.8f;
            capsule.radius = 0.35f;
            capsule.center = new Vector3(0f, 0.9f, 0f);
            capsule.isTrigger = false;
            capsule.direction = 1;

            HubTargetDummy dummy = root.AddComponent<HubTargetDummy>();
            dummy.moveAmplitude = Mathf.Max(0f, moveAmplitude);
            dummy.moveSpeed = moveSpeed > 0f ? moveSpeed : 3f;
            dummy._origin = worldPosition;
            dummy._offset = 0f;
            dummy._dir = 1f;
            return dummy;
        }

        private void Awake()
        {
            if (dpsWindowSeconds <= 0f) dpsWindowSeconds = DefaultWindowSeconds;
            if (dummyMaxHealthDisplay <= 0f) dummyMaxHealthDisplay = DefaultMaxHealthDisplay;
            if (moveSpeed <= 0f) moveSpeed = 3f;

            _origin = transform.position;
            _offset = 0f;
            _dir = 1f;
            _pendingTextDamage = 0f;

            EnsureSharedMaterials();
            BuildVisuals();
        }

        /// <summary>创建时设置一次头顶距离标签文本（10m/20m/30m/MOVE，之后不再改 text）。</summary>
        public void SetDistanceLabel(string label)
        {
            if (_label != null) _label.text = label ?? string.Empty;
        }

        /// <summary>
        /// 把世界标签挂到靶场公共容器下（不挂在假人根下），使假人子树严格保持 5 个实体网格渲染器与 3 种 Lit 材质引用，
        /// 标签位置由 LateUpdate 跟随假人平移、朝向相机，视觉跟随效果与无碰撞属性不变。
        /// </summary>
        internal void AttachLabelTo(Transform labelContainer)
        {
            if (_label == null || labelContainer == null) return;
            _label.transform.SetParent(labelContainer, true);
            _label.transform.localScale = Vector3.one;
            _label.transform.position = transform.position + new Vector3(0f, 2.45f, 0f);
        }

        /// <summary>按指定时刻清理过期样本（样本年龄达到窗口宽度即过期，带 1e-4 浮点容差）；幂等，空队列清残差。</summary>
        public void PruneAt(float now)
        {
            float window = Mathf.Max(0.01f, dpsWindowSeconds);
            while (_queue.Count > 0 && now - _queue.Peek().Time >= window - 0.0001f)
            {
                DamageSample s = _queue.Dequeue();
                _windowDamage -= s.Amount;
            }

            if (_queue.Count == 0 || _windowDamage < 0f)
            {
                _windowDamage = 0f;
            }
        }

        /// <summary>承受伤害：即时记样本与窗口伤害、累加待跳字金额（LateUpdate 每帧最多跳 1 字）、0.1s 仅声音节流，原值返回。</summary>
        public float TakeDamage(float amount, Vector3 hitPoint)
        {
            if (amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount)) return 0f;

            PruneAt(Time.time);
            _queue.Enqueue(new DamageSample { Time = Time.time, Amount = amount });
            _windowDamage += amount;

            _pendingTextDamage += amount;
            _pendingTextPoint = hitPoint;

            if (Time.unscaledTime - _lastHitSoundTime >= HitSoundCooldownSeconds)
            {
                SfxPlayer.PlayHit();
                _lastHitSoundTime = Time.unscaledTime;
            }

            return amount;
        }

        private void Update()
        {
            PruneAt(Time.time);

            if (moveAmplitude <= 0f || moveSpeed <= 0f || Time.deltaTime <= 0f) return;

            float remaining = moveSpeed * Time.deltaTime;
            int guard = 0;
            while (remaining > 1e-7f && guard++ < 64)
            {
                float targetOffset = _dir * moveAmplitude;
                float toEnd = Mathf.Abs(targetOffset - _offset);
                if (toEnd <= 0.00001f)
                {
                    _dir = -_dir;
                    continue;
                }

                if (remaining < toEnd)
                {
                    _offset += _dir * remaining;
                    remaining = 0f;
                }
                else
                {
                    _offset = targetOffset;
                    remaining -= toEnd;
                    _dir = -_dir;
                }
            }

            transform.position = _origin + Vector3.right * _offset;
        }

        private void LateUpdate()
        {
            if (_pendingTextDamage > 0f)
            {
                DamageText.Spawn(_pendingTextPoint + Vector3.up * 0.35f, _pendingTextDamage, false);
                _pendingTextDamage = 0f;
            }

            if (_hpFill != null)
            {
                float hpFraction = Mathf.Clamp01(DisplayHealth / Mathf.Max(0.01f, dummyMaxHealthDisplay));
                float fillW = Mathf.Max(0.0001f, HpBarWidth * hpFraction);
                if (Mathf.Abs(_hpFill.localScale.x - fillW) > 1e-6f)
                {
                    _hpFill.localScale = new Vector3(fillW, 0.07f, 0.06f);
                    _hpFill.localPosition = new Vector3(-HpBarWidth * 0.5f + fillW * 0.5f, HpBarY, 0f);
                }
            }

            if (_label != null)
            {
                Vector3 targetLabelPos = transform.position + new Vector3(0f, 2.45f, 0f);
                if ((_label.transform.position - targetLabelPos).sqrMagnitude > 1e-8f)
                {
                    _label.transform.position = targetLabelPos;
                }

                Camera cam = Camera.main;
                if (cam != null)
                {
                    Vector3 toCam = cam.transform.position - _label.transform.position;
                    toCam.y = 0f;
                    if (toCam.sqrMagnitude > 0.0001f)
                    {
                        _label.transform.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up);
                    }
                }
            }
        }

        private void BuildVisuals()
        {
            GameObject body = CreateMeshPart("Body", PrimitiveType.Capsule, SharedBone,
                new Vector3(0f, 0.9f, 0f), new Vector3(0.7f, 0.9f, 0.7f));
            MeshRenderer bodyRenderer = body.GetComponent<MeshRenderer>();
            bodyRenderer.shadowCastingMode = ShadowCastingMode.On;

            CreateMeshPart("TargetBand", PrimitiveType.Cylinder, SharedCrimson,
                new Vector3(0f, 1.0f, 0f), new Vector3(0.72f, 0.08f, 0.72f));
            CreateMeshPart("Base", PrimitiveType.Cylinder, SharedDark,
                new Vector3(0f, 0.05f, 0f), new Vector3(0.8f, 0.05f, 0.8f));
            CreateMeshPart("HpBarBg", PrimitiveType.Cube, SharedDark,
                new Vector3(0f, HpBarY, 0f), new Vector3(HpBarWidth, 0.09f, 0.04f));
            GameObject fill = CreateMeshPart("HpBarFill", PrimitiveType.Cube, SharedCrimson,
                new Vector3(0f, HpBarY, 0f), new Vector3(HpBarWidth, 0.07f, 0.06f));
            _hpFill = fill.transform;

            var labelGo = new GameObject("DummyLabel", typeof(RectTransform), typeof(TextMeshPro));
            labelGo.layer = 0;
            labelGo.transform.SetParent(transform, false);
            labelGo.transform.localPosition = new Vector3(0f, 2.45f, 0f);
            labelGo.transform.localRotation = Quaternion.identity;
            labelGo.transform.localScale = Vector3.one;

            _label = labelGo.GetComponent<TextMeshPro>();
            _label.font = TMP_Settings.defaultFontAsset;
            _label.text = string.Empty;
            _label.fontSize = 5f;
            _label.alignment = TextAlignmentOptions.Center;
            _label.enableWordWrapping = false;
            _label.overflowMode = TextOverflowModes.Overflow;
            _label.color = new Color(0.96f, 0.97f, 0.98f, 1f);
            _label.raycastTarget = false;
            _label.rectTransform.sizeDelta = new Vector2(3f, 1f);

            MeshRenderer labelRenderer = labelGo.GetComponent<MeshRenderer>();
            if (labelRenderer != null)
            {
                labelRenderer.shadowCastingMode = ShadowCastingMode.Off;
                labelRenderer.receiveShadows = false;
            }
        }

        private GameObject CreateMeshPart(string partName, PrimitiveType primitiveType, Material material,
            Vector3 localPosition, Vector3 localScale)
        {
            GameObject go = GameObject.CreatePrimitive(primitiveType);
            go.name = partName;
            go.layer = 0;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;

            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
                Object.Destroy(col);
            }

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }
    }
}
