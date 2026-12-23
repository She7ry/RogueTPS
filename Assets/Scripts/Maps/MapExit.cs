using RogueTPS.Audio;
using RogueTPS.Game;
using UnityEngine;
using UnityEngine.Rendering;

namespace RogueTPS.Maps
{
    /// <summary>
    /// 地图入口：生成后先播 1.0 s 升起动画，之后玩家与入口中心的水平距离 ≤ 2.5 m 即请求切图。
    /// 用 Update 距离判定（和 HealthPickup 一样），不依赖触发器；只在 GameDirector 的 ExitOpen 阶段响应。
    /// 没配入口预制体时由 Create 用代码搭一个占位入口：石环底座 + 加法混合光柱 + 上升粒子 + 点光。
    /// </summary>
    public sealed class MapExit : MonoBehaviour
    {
        private const float PillarHeight = 20f;
        private const float PillarDiameter = 3f;

        [SerializeField] private float triggerRadius = 2.5f;
        [SerializeField] private float activateDelay = 1f;
        [SerializeField] private Color color = new Color(1f, 0.694f, 0.231f, 1f);

        private Transform _pillar;
        private Material _pillarMaterial;
        private float _timer;
        private bool _activated;
        private bool _consumed;

        /// <summary>升起动画是否已经播完（播完之前不能进入）。</summary>
        public bool IsActivated => _activated;

        /// <summary>触发传送的水平半径（米）。</summary>
        public float TriggerRadius => triggerRadius;

        /// <summary>用代码搭一个占位入口并返回它的组件。</summary>
        public static MapExit Create(Vector3 position, Color portalColor)
        {
            var root = new GameObject("MapExit");
            root.transform.position = position;

            Material stone = CreateStoneMaterial();
            Material pillarMaterial = CreateAdditiveMaterial(portalColor, CreateColumnTexture());
            Material particleMaterial = CreateAdditiveMaterial(portalColor, CreateDotTexture());

            // 石环底座：一块圆台 + 一圈石块。入口靠距离判定，碰撞体一律去掉，免得把玩家卡住。
            GameObject baseGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            baseGo.name = "ExitBase";
            baseGo.transform.SetParent(root.transform, false);
            baseGo.transform.localPosition = new Vector3(0f, 0.125f, 0f);
            baseGo.transform.localScale = new Vector3(3.6f, 0.125f, 3.6f);
            baseGo.GetComponent<MeshRenderer>().sharedMaterial = stone;
            RemoveCollider(baseGo);

            for (int i = 0; i < 8; i++)
            {
                float angle = i / 8f * Mathf.PI * 2f;
                GameObject stoneGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                stoneGo.name = "ExitStone" + i;
                stoneGo.transform.SetParent(root.transform, false);
                stoneGo.transform.localPosition = new Vector3(Mathf.Cos(angle) * 1.9f, 0.3f, Mathf.Sin(angle) * 1.9f);
                stoneGo.transform.localRotation = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg, 0f);
                stoneGo.transform.localScale = new Vector3(0.6f, 0.6f, 0.45f);
                stoneGo.GetComponent<MeshRenderer>().sharedMaterial = stone;
                RemoveCollider(stoneGo);
            }

            // 光柱：加法混合、UV 自下而上滚动；升起动画由 Update 驱动。
            GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pillar.name = "ExitPillar";
            pillar.transform.SetParent(root.transform, false);
            pillar.transform.localScale = new Vector3(PillarDiameter, 0f, PillarDiameter);
            pillar.transform.localPosition = Vector3.zero;
            var pillarRenderer = pillar.GetComponent<MeshRenderer>();
            pillarRenderer.sharedMaterial = pillarMaterial;
            pillarRenderer.shadowCastingMode = ShadowCastingMode.Off;
            pillarRenderer.receiveShadows = false;
            RemoveCollider(pillar);

            // 上升粒子：约 40 颗，在光柱范围内随机出生、匀速上升。
            var particleGo = new GameObject("ExitParticles");
            particleGo.transform.SetParent(root.transform, false);
            particleGo.transform.localPosition = new Vector3(0f, 0.3f, 0f);
            var system = particleGo.AddComponent<ParticleSystem>();
            var main = system.main;
            main.startLifetime = 4f;
            main.startSpeed = 0f;
            main.startSize = 0.25f;
            main.startColor = portalColor;
            main.maxParticles = 40;
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var emission = system.emission;
            emission.rateOverTime = 10f;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(2.6f, 0.1f, 2.6f);
            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            // 三个轴都用常量曲线：混用不同模式会报「Particle Velocity curves must all be in the same mode」。
            velocity.x = new ParticleSystem.MinMaxCurve(0f);
            velocity.y = new ParticleSystem.MinMaxCurve(3.8f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f);
            var particleRenderer = particleGo.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = particleMaterial;
            particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
            system.Play();

            var lightGo = new GameObject("ExitLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = portalColor;
            light.range = 14f;
            light.intensity = 4f;

            var exit = root.AddComponent<MapExit>();
            exit.color = portalColor;
            exit._pillar = pillar.transform;
            exit._pillarMaterial = pillarMaterial;
            return exit;
        }

        /// <summary>用入口预制体生成时调用：只设定触发参数，外观由预制体负责。</summary>
        public void Configure(Color portalColor)
        {
            color = portalColor;
        }

        private void Update()
        {
            if (_consumed) return;

            if (_pillarMaterial != null)
            {
                // 光柱贴图自下而上滚动。
                _pillarMaterial.SetTextureOffset("_BaseMap", new Vector2(0f, -Time.time * 0.5f));
            }

            if (!_activated)
            {
                _timer += Time.deltaTime;
                float t = Mathf.Clamp01(_timer / Mathf.Max(0.01f, activateDelay));
                if (_pillar != null)
                {
                    float half = PillarHeight * 0.5f * t;
                    _pillar.localScale = new Vector3(PillarDiameter, half, PillarDiameter);
                    _pillar.localPosition = new Vector3(0f, half, 0f);
                }
                if (t < 1f) return;

                _activated = true;
                SfxPlayer.PlayPortal();
            }

            GameDirector game = GameDirector.Instance;
            if (game == null || game.CurrentPhase != GameDirector.Phase.ExitOpen) return;
            if (game.PlayerTransform == null) return;

            Vector3 to = game.PlayerTransform.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > triggerRadius * triggerRadius) return;

            _consumed = true;
            game.EnterExit();
        }

        private static void RemoveCollider(GameObject go)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
        }

        private static Material CreateStoneMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var material = new Material(shader);
            material.hideFlags = HideFlags.HideAndDontSave;
            material.SetColor("_BaseColor", new Color(0.55f, 0.53f, 0.5f, 1f));
            return material;
        }

        /// <summary>加法混合的无光照材质（光柱与粒子共用）。属性不存在时跳过，交给渲染管线默认值。</summary>
        private static Material CreateAdditiveMaterial(Color tint, Texture texture)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            var material = new Material(shader);
            material.hideFlags = HideFlags.HideAndDontSave;
            material.SetColor("_BaseColor", tint);
            if (material.HasProperty("_Color")) material.SetColor("_Color", tint);
            if (texture != null && material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);

            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 2f);
            if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
            if (material.HasProperty("_SrcBlend")) material.SetInt("_SrcBlend", (int)BlendMode.One);
            if (material.HasProperty("_DstBlend")) material.SetInt("_DstBlend", (int)BlendMode.One);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = 3000;
            material.SetShaderPassEnabled("ShadowCaster", false);
            return material;
        }

        /// <summary>光柱贴图：越往上越淡的一条竖向渐变。</summary>
        private static Texture CreateColumnTexture()
        {
            const int height = 64;
            var texture = new Texture2D(4, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                hideFlags = HideFlags.HideAndDontSave
            };
            for (int y = 0; y < height; y++)
            {
                float alpha = Mathf.Lerp(0.12f, 0.9f, y / (height - 1f));
                for (int x = 0; x < 4; x++) texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
            texture.Apply();
            return texture;
        }

        /// <summary>粒子贴图：中心亮、边缘透明的圆点。</summary>
        private static Texture CreateDotTexture()
        {
            const int size = 16;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size - 0.5f;
                    float dy = (y + 0.5f) / size - 0.5f;
                    float alpha = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) * 2f);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha * alpha));
                }
            }
            texture.Apply();
            return texture;
        }
    }
}
