using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// 地面技能预警：外圈 / 外框固定半透明底色，内部更亮填充随进度从 0 涨到 100%。
    /// 圆形用压扁 Cylinder，长条用压扁 Cube；不参与物理，倒计时结束自动销毁。
    /// </summary>
    public sealed class GroundTelegraph : MonoBehaviour
    {
        private const float GroundY = 0.05f;
        private const float Thickness = 0.04f;
        private const int RenderQueue = 3100;

        private bool _isCircle;
        private float _elapsed;
        private Transform _fill;
        private float _fillScaleY;
        private Material _baseMaterial;
        private Material _fillMaterial;
        private static bool _paused;

        /// <summary>暂停/恢复所有地面预警计时（Boss 被冻结时由 BossSkillController 调用，避免预警先消失而伤害延后）。</summary>
        public static void SetPaused(bool paused)
        {
            _paused = paused;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _paused = false;
        }

        /// <summary>预警总时长（秒）。</summary>
        public float Duration { get; private set; }

        /// <summary>预警进度：0 → 1。</summary>
        public float Progress { get; private set; }

        /// <summary>圆形为半径，长条为长度。</summary>
        public float Radius { get; private set; }

        /// <summary>长条宽度（圆形为 0）。</summary>
        public float Width { get; private set; }

        /// <summary>生成圆形地面预警。</summary>
        public static GroundTelegraph SpawnCircle(Vector3 center, float radius, float duration, Color color)
        {
            var root = new GameObject("GroundTelegraphCircle");
            root.transform.position = new Vector3(center.x, GroundY, center.z);
            GroundTelegraph telegraph = root.AddComponent<GroundTelegraph>();
            telegraph.Duration = Mathf.Max(0.01f, duration);
            telegraph.Progress = 0f;
            telegraph.Radius = Mathf.Max(0.01f, radius);
            telegraph.Width = 0f;
            telegraph._isCircle = true;
            telegraph._fillScaleY = Thickness * 0.5f;
            telegraph.BuildCircle(color);
            return telegraph;
        }

        /// <summary>生成长条地面预警：从 start 沿水平方向 direction 延伸 length 米，宽 width 米。</summary>
        public static GroundTelegraph SpawnLine(Vector3 start, Vector3 direction, float length, float width, float duration, Color color)
        {
            Vector3 flat = direction;
            flat.y = 0f;
            if (flat.sqrMagnitude < 0.0001f) flat = Vector3.forward;
            flat.Normalize();

            var root = new GameObject("GroundTelegraphLine");
            root.transform.position = new Vector3(start.x, GroundY, start.z);
            root.transform.rotation = Quaternion.LookRotation(flat, Vector3.up);
            GroundTelegraph telegraph = root.AddComponent<GroundTelegraph>();
            telegraph.Duration = Mathf.Max(0.01f, duration);
            telegraph.Progress = 0f;
            telegraph.Radius = Mathf.Max(0.01f, length);
            telegraph.Width = Mathf.Max(0.01f, width);
            telegraph._isCircle = false;
            telegraph._fillScaleY = Thickness;
            telegraph.BuildLine(color);
            return telegraph;
        }

        private void BuildCircle(Color color)
        {
            Color baseColor = new Color(color.r, color.g, color.b, color.a * 0.28f);
            Color fillColor = new Color(color.r, color.g, color.b, color.a * 0.72f);
            _baseMaterial = CreateTransparentMaterial(baseColor);
            _fillMaterial = CreateTransparentMaterial(fillColor);

            float diameter = Radius * 2f;
            float scaleY = Thickness * 0.5f;

            GameObject baseObject = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            baseObject.name = "Base";
            baseObject.transform.SetParent(transform, false);
            baseObject.transform.localPosition = Vector3.zero;
            baseObject.transform.localRotation = Quaternion.identity;
            baseObject.transform.localScale = new Vector3(diameter, scaleY, diameter);
            PrepareRenderer(baseObject, _baseMaterial);

            GameObject fillObject = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            fillObject.name = "Fill";
            fillObject.transform.SetParent(transform, false);
            fillObject.transform.localPosition = new Vector3(0f, 0.01f, 0f);
            fillObject.transform.localRotation = Quaternion.identity;
            fillObject.transform.localScale = new Vector3(0.001f, scaleY, 0.001f);
            PrepareRenderer(fillObject, _fillMaterial);
            _fill = fillObject.transform;
        }

        private void BuildLine(Color color)
        {
            Color baseColor = new Color(color.r, color.g, color.b, color.a * 0.28f);
            Color fillColor = new Color(color.r, color.g, color.b, color.a * 0.72f);
            _baseMaterial = CreateTransparentMaterial(baseColor);
            _fillMaterial = CreateTransparentMaterial(fillColor);

            float length = Radius;
            float width = Width;

            GameObject baseObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            baseObject.name = "Base";
            baseObject.transform.SetParent(transform, false);
            baseObject.transform.localPosition = new Vector3(0f, 0f, length * 0.5f);
            baseObject.transform.localRotation = Quaternion.identity;
            baseObject.transform.localScale = new Vector3(width, Thickness, length);
            PrepareRenderer(baseObject, _baseMaterial);

            GameObject fillObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fillObject.name = "Fill";
            fillObject.transform.SetParent(transform, false);
            fillObject.transform.localPosition = new Vector3(0f, 0.01f, 0.0005f);
            fillObject.transform.localRotation = Quaternion.identity;
            fillObject.transform.localScale = new Vector3(width, Thickness, 0.001f);
            PrepareRenderer(fillObject, _fillMaterial);
            _fill = fillObject.transform;
        }

        private void Update()
        {
            if (_paused) return;
            _elapsed += Time.deltaTime;
            Progress = Mathf.Clamp01(_elapsed / Duration);
            if (_fill != null)
            {
                if (_isCircle)
                {
                    float diameter = Mathf.Max(0.001f, Radius * 2f * Progress);
                    _fill.localScale = new Vector3(diameter, _fillScaleY, diameter);
                }
                else
                {
                    float scaledLength = Mathf.Max(0.001f, Radius * Progress);
                    _fill.localScale = new Vector3(Width, _fillScaleY, scaledLength);
                    Vector3 local = _fill.localPosition;
                    local.z = scaledLength * 0.5f;
                    _fill.localPosition = local;
                }
            }

            if (_elapsed >= Duration) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_baseMaterial != null) Destroy(_baseMaterial);
            if (_fillMaterial != null) Destroy(_fillMaterial);
        }

        private static void PrepareRenderer(GameObject go, Material material)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static Material CreateTransparentMaterial(Color color)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");

            var material = new Material(shader);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Surface"))
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            material.renderQueue = RenderQueue;
            return material;
        }
    }
}
