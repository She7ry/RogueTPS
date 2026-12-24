using RogueTPS.Audio;
using UnityEngine;

namespace RogueTPS.Hub
{
    /// <summary>
    /// 营门：营地北侧的发光石门，玩家走近后由 HubDirector 判定按 E 进入幽影林苑。
    /// 没配 gatePrefab 时用代码搭：两根石柱 + 横梁 + 半透明加法门帘 + 点光 + 挡人的门框碰撞。
    /// 门帘（只有代码搭的门有）和点光在 Update 里缓慢呼吸；PlayEnter 只播一次入口音并闪一下。
    /// </summary>
    public sealed class HubGate : MonoBehaviour
    {
        /// <summary>玩家距门心的水平距离不超过这个值（米）才能进门。</summary>
        public const float TriggerRadius = 3f;

        private const string PromptText = "按 E 进入幽影林苑";

        /// <summary>门帘与门灯共用的暖琥珀色，和竞技场入口光柱同一套“入口”语言。</summary>
        private static readonly Color PortalColor = new Color(1f, 0.68f, 0.3f, 1f);
        private const float LightBaseIntensity = 3.2f;
        private const float VeilBaseBrightness = 0.42f;
        private const float FlashDuration = 0.4f;
        private const float FlashLightBoost = 5f;
        private const float FlashBrightnessBoost = 0.7f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private Material _veilMaterial;
        private Light _light;
        private float _flashTimer;
        private bool _played;

        /// <summary>门的世界坐标（门洞中心在地面上的投影点）。</summary>
        public Vector3 WorldPosition => transform.position;

        /// <summary>站在门前时的提示文本。</summary>
        public string Prompt => PromptText;

        /// <summary>
        /// 创建营门：有预制体就实例化，没有就用代码搭一个。
        /// yawDegrees 是门正面朝向（北侧的门朝南对着营地中心，传 180）。
        /// </summary>
        public static HubGate Create(GameObject prefab, Vector3 position, float yawDegrees)
        {
            if (prefab != null)
            {
                GameObject instance = Instantiate(prefab, position, Quaternion.Euler(0f, yawDegrees, 0f));
                instance.name = "HubGate";
                HubGate gate = instance.GetComponent<HubGate>();
                if (gate == null) gate = instance.AddComponent<HubGate>();

                // 素材包的门模型不带门帘和灯：补一盏门前点光，门口才会被照亮、进门时也会闪一下。
                // 门帘贴图依赖门洞尺寸，模型门的门洞不固定，这里不补。
                gate._light = AddGateLight(instance.transform);
                return gate;
            }

            return Build(position, yawDegrees);
        }

        /// <summary>玩家进门时调用：只响一次入口音并让门帘亮一下。</summary>
        public void PlayEnter()
        {
            if (_played) return;
            _played = true;
            _flashTimer = FlashDuration;
            SfxPlayer.PlayPortal();
        }

        private void Update()
        {
            float flash = 0f;
            if (_flashTimer > 0f)
            {
                _flashTimer = Mathf.Max(0f, _flashTimer - Time.deltaTime);
                flash = _flashTimer / FlashDuration;
            }

            float pulse = 0.86f + 0.14f * Mathf.Sin(Time.time * 1.8f);
            if (_veilMaterial != null)
            {
                float k = VeilBaseBrightness * pulse + VeilBaseBrightness * FlashBrightnessBoost * flash;
                Color tint = new Color(PortalColor.r * k, PortalColor.g * k, PortalColor.b * k, 1f);
                _veilMaterial.SetColor(BaseColorId, tint);
                if (_veilMaterial.HasProperty(ColorId)) _veilMaterial.SetColor(ColorId, tint);
            }
            if (_light != null)
            {
                _light.intensity = LightBaseIntensity * pulse + FlashLightBoost * flash;
            }
        }

        /// <summary>代码搭门：两根石柱（各守一侧）、柱础、横梁、半透明加法门帘、点光、挡在门洞里的隐形墙。</summary>
        private static HubGate Build(Vector3 position, float yawDegrees)
        {
            var root = new GameObject("HubGate");
            root.transform.position = position;
            root.transform.rotation = Quaternion.Euler(0f, yawDegrees, 0f);

            Material stone = HubBuilder.CreateLitMaterial(new Color(0.33f, 0.35f, 0.34f), 0.18f, 0f);

            // 石柱：高 4.4 m，内外沿贴在 ±1.6 m，留出 3.2 m 宽的门洞。
            AddStone(root.transform, stone, "PillarLeft", new Vector3(-2.05f, 2.2f, 0f), new Vector3(0.9f, 4.4f, 0.9f));
            AddStone(root.transform, stone, "PillarRight", new Vector3(2.05f, 2.2f, 0f), new Vector3(0.9f, 4.4f, 0.9f));
            AddStone(root.transform, stone, "BaseLeft", new Vector3(-2.05f, 0.2f, 0f), new Vector3(1.3f, 0.4f, 1.3f));
            AddStone(root.transform, stone, "BaseRight", new Vector3(2.05f, 0.2f, 0f), new Vector3(1.3f, 0.4f, 1.3f));
            AddStone(root.transform, stone, "CapLeft", new Vector3(-2.05f, 4.55f, 0f), new Vector3(1.15f, 0.3f, 1.15f));
            AddStone(root.transform, stone, "CapRight", new Vector3(2.05f, 4.55f, 0f), new Vector3(1.15f, 0.3f, 1.15f));
            AddStone(root.transform, stone, "Lintel", new Vector3(0f, 5f, 0f), new Vector3(5.6f, 0.6f, 1.1f));
            AddStone(root.transform, stone, "Crest", new Vector3(0f, 5.45f, 0f), new Vector3(2.2f, 0.3f, 0.8f));

            // 门帘：竖立的 Quad（默认朝 -Z），双面加法材质；门洞两侧都能看到光。
            GameObject veil = GameObject.CreatePrimitive(PrimitiveType.Quad);
            veil.name = "GateVeil";
            veil.transform.SetParent(root.transform, false);
            veil.transform.localPosition = new Vector3(0f, 2.2f, 0f);
            veil.transform.localScale = new Vector3(3.2f, 4.4f, 1f);
            Object.Destroy(veil.GetComponent<Collider>());
            var veilRenderer = veil.GetComponent<MeshRenderer>();
            Material veilMaterial = HubBuilder.CreateGlowMaterial(PortalColor * VeilBaseBrightness, 1f,
                HubBuilder.CreateVeilTexture(), true, true);
            veilRenderer.sharedMaterial = veilMaterial;
            veilRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            veilRenderer.receiveShadows = false;

            // 门洞里的隐形墙：玩家走到门前就停住，按 E 才进门，不会穿门帘跑出去。
            var blocker = new GameObject("GateBlocker");
            blocker.transform.SetParent(root.transform, false);
            blocker.transform.localPosition = new Vector3(0f, 2.2f, 0f);
            blocker.AddComponent<BoxCollider>().size = new Vector3(3.3f, 4.4f, 0.6f);

            HubGate gate = root.AddComponent<HubGate>();
            gate._veilMaterial = veilMaterial;
            gate._light = AddGateLight(root.transform);
            return gate;
        }

        /// <summary>门正面一侧（本地 +Z）挂一盏暖色点光照亮门前地面；呼吸和进门闪光在 Update 里改它的强度。</summary>
        private static Light AddGateLight(Transform parent)
        {
            var lightGo = new GameObject("GateLight");
            lightGo.transform.SetParent(parent, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.6f, 0.9f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = PortalColor;
            light.range = 14f;
            light.intensity = LightBaseIntensity;
            light.shadows = LightShadows.None;
            return light;
        }

        private static void AddStone(Transform parent, Material material, string stoneName, Vector3 localPosition, Vector3 localScale)
        {
            GameObject stone = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stone.name = stoneName;
            stone.transform.SetParent(parent, false);
            stone.transform.localPosition = localPosition;
            stone.transform.localScale = localScale;
            stone.GetComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}
