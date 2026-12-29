using RogueTPS.Audio;
using RogueTPS.Game;
using RogueTPS.Progression;
using UnityEngine;
using UnityEngine.Rendering;

namespace RogueTPS.Maps
{
    /// <summary>
    /// 地图入口：ExitOpen 阶段在 exitPosition 生成，先从地面升起 1.2 m（0.6 s）并闪一下，
    /// 之后玩家与入口中心的水平距离 ≤ 2.5 m 即请求切图。
    /// 用 Update 距离判定（和 HealthPickup 一样），不依赖触发器；只在 GameDirector 的 ExitOpen 阶段响应。
    /// 没配入口预制体时由 Create 用代码搭一个：砂岩底座环 + 琥珀底座盘 + 双层反向光柱 + 上升粒子 + 点光。
    /// 琥珀只用于入口、Boss 眼和砂眼瞳；光柱、底座盘与粒子不投影、无碰撞。
    /// </summary>
    public sealed class MapExit : MonoBehaviour
    {
        private const float PillarHeight = 20f;
        private const float OuterPillarRadius = 1.2f;
        private const float InnerPillarRadius = 0.8f;
        private const float OuterPillarOpacity = 0.25f;
        private const float InnerPillarOpacity = 0.4f;
        /// <summary>光柱与底座盘的自发光倍率（>1 会触发泛光）。</summary>
        private const float PillarGlow = 1.2f;
        private const float DiscGlow = 1.5f;
        private const float ParticleGlow = 2f;
        private const float PillarSpinDegreesPerSecond = 15f;
        private const float DiscSpinDegreesPerSecond = 12f;
        private const float RiseDistance = 1.2f;
        private const float RingMajorRadius = 1.875f; // 外径 4.0 m、管径 0.25 m
        private const float RingTubeRadius = 0.125f;
        private const float DiscRadius = 1.5f;
        private const float LightHeight = 2.5f;
        private const float LightRange = 12f;
        private const float LightIntensity = 4f;
        private const float FlashDuration = 0.25f;
        private const float FlashLightBoost = 6f;
        private const float FlashDiscBoost = 1.5f;

        [SerializeField] private float triggerRadius = 2.5f;
        [Tooltip("从地面升起 1.2 m 用的时间（秒）。升起期间不能进入。")]
        [SerializeField] private float activateDelay = 0.6f;
        [SerializeField] private Color color = new Color(1f, 0.44f, 0.044f, 1f);

        private Transform _riseRoot;
        private Transform _outerPillar;
        private Transform _innerPillar;
        private Transform _disc;
        private Material _discMaterial;
        private Color _discColor;
        private Light _light;
        private float _timer;
        private float _flashTimer;
        private bool _activated;
        private bool _consumed;

        /// <summary>升起动画是否已经播完（播完之前不能进入）。</summary>
        public bool IsActivated => _activated;

        /// <summary>触发传送的水平半径（米）。</summary>
        public float TriggerRadius => triggerRadius;

        /// <summary>E3：这扇光柱对应的路线修正（常规 / 险径 / 宝藏迷径 / 血战速推）。</summary>
        public RouteModifier TargetRoute { get; private set; } = RouteModifier.Normal;

        /// <summary>路线的中文标题（HUD 提示用）。</summary>
        public string RouteTitle { get; private set; } = "常规推进";

        /// <summary>用代码搭一个入口并返回它的组件。</summary>
        public static MapExit Create(Vector3 position, Color portalColor, RouteModifier route = RouteModifier.Normal, string routeTitle = null)
        {
            var root = new GameObject("MapExit");
            root.transform.position = position;

            // 所有可见件挂在 ExitVisual 下，升起动画只动这一层。
            var rise = new GameObject("ExitVisual").transform;
            rise.SetParent(root.transform, false);
            rise.localPosition = new Vector3(0f, -RiseDistance, 0f);

            Material stone = CreateStoneMaterial();
            Material discMaterial = CreateGlowMaterial(portalColor * DiscGlow, 1f, CreateRadialTexture(), false, false);
            Material outerMaterial = CreateGlowMaterial(portalColor * PillarGlow, OuterPillarOpacity, CreateColumnTexture(), true, false);
            Material innerMaterial = CreateGlowMaterial(portalColor * PillarGlow, InnerPillarOpacity, CreateColumnTexture(), true, false);
            Material particleMaterial = CreateGlowMaterial(portalColor * ParticleGlow, 1f, CreateDotTexture(), false, true);

            // 底座环：砂岩深色 Torus，外径 4.0 m、管径 0.25 m。入口靠距离判定，一律不加碰撞体。
            var ring = new GameObject("ExitRing");
            ring.transform.SetParent(rise, false);
            ring.transform.localPosition = new Vector3(0f, RingTubeRadius, 0f);
            ring.AddComponent<MeshFilter>().sharedMesh = CreateTorusMesh(RingMajorRadius, RingTubeRadius);
            ring.AddComponent<MeshRenderer>().sharedMaterial = stone;

            // 底座盘：Ø3.0 m 的琥珀发光圆盘，径向渐变贴图，缓慢自转。
            var disc = new GameObject("ExitDisc");
            disc.transform.SetParent(rise, false);
            disc.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            disc.AddComponent<MeshFilter>().sharedMesh = CreateDiscMesh(DiscRadius, 48);
            var discRenderer = disc.AddComponent<MeshRenderer>();
            discRenderer.sharedMaterial = discMaterial;
            discRenderer.shadowCastingMode = ShadowCastingMode.Off;
            discRenderer.receiveShadows = false;

            // 光柱：两层叠加混合的 20 m 圆柱，上下渐隐，反向各转 ±15°/s。
            Transform outerPillar = CreatePillar("ExitPillarOuter", rise, OuterPillarRadius, outerMaterial);
            Transform innerPillar = CreatePillar("ExitPillarInner", rise, InnerPillarRadius, innerMaterial);

            // 上升粒子：最多 80 个、每秒 40 个、寿命 3 s，在半径 1.5 m 的柱体内以 2~4 m/s 上升。
            var particleGo = new GameObject("ExitParticles");
            particleGo.transform.SetParent(rise, false);
            particleGo.transform.localPosition = new Vector3(0f, 0.1f, 0f);
            var system = particleGo.AddComponent<ParticleSystem>();
            var main = system.main;
            main.startLifetime = 3f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
            main.startColor = portalColor;
            main.maxParticles = 80;
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var emission = system.emission;
            emission.rateOverTime = 40f;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 1.5f;
            shape.radiusThickness = 1f;
            // Circle 形状默认立在 XY 平面，绕 X 轴放平到地面。
            shape.rotation = new Vector3(90f, 0f, 0f);
            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            // 三个轴都用双常量曲线：混用不同模式会报「Particle Velocity curves must all be in the same mode」。
            velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.y = new ParticleSystem.MinMaxCurve(2f, 4f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var particleRenderer = particleGo.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = particleMaterial;
            particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
            particleRenderer.receiveShadows = false;
            system.Play();

            // 点光：琥珀，范围 12 m，强度 4，不投影，位于 y = 2.5 m。
            var lightGo = new GameObject("ExitLight");
            lightGo.transform.SetParent(rise, false);
            lightGo.transform.localPosition = new Vector3(0f, LightHeight, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = portalColor;
            light.range = LightRange;
            light.intensity = LightIntensity;
            light.shadows = LightShadows.None;

            var exit = root.AddComponent<MapExit>();
            exit.color = portalColor;
            exit.TargetRoute = route;
            exit.RouteTitle = string.IsNullOrEmpty(routeTitle) ? "常规推进" : routeTitle;
            exit._riseRoot = rise;
            exit._outerPillar = outerPillar;
            exit._innerPillar = innerPillar;
            exit._disc = disc.transform;
            exit._discMaterial = discMaterial;
            exit._discColor = new Color(portalColor.r * DiscGlow, portalColor.g * DiscGlow, portalColor.b * DiscGlow, 1f);
            exit._light = light;
            return exit;
        }

        /// <summary>用入口预制体生成时调用：只设定触发参数，外观由预制体负责。</summary>
        public void Configure(Color portalColor, RouteModifier route = RouteModifier.Normal, string routeTitle = null)
        {
            color = portalColor;
            TargetRoute = route;
            RouteTitle = string.IsNullOrEmpty(routeTitle) ? "常规推进" : routeTitle;
        }

        private void Update()
        {
            if (_consumed) return;

            float dt = Time.deltaTime;
            if (_outerPillar != null) _outerPillar.Rotate(Vector3.up, PillarSpinDegreesPerSecond * dt, Space.Self);
            if (_innerPillar != null) _innerPillar.Rotate(Vector3.up, -PillarSpinDegreesPerSecond * dt, Space.Self);
            if (_disc != null) _disc.Rotate(Vector3.up, DiscSpinDegreesPerSecond * dt, Space.Self);

            if (!_activated)
            {
                _timer += dt;
                float t = Mathf.Clamp01(_timer / Mathf.Max(0.01f, activateDelay));
                if (_riseRoot != null)
                {
                    float eased = 1f - (1f - t) * (1f - t);
                    _riseRoot.localPosition = new Vector3(0f, -RiseDistance * (1f - eased), 0f);
                }
                if (t < 1f) return;

                _activated = true;
                _flashTimer = FlashDuration;
                SfxPlayer.PlayPortal();
            }

            if (_flashTimer > 0f)
            {
                _flashTimer -= dt;
                float k = Mathf.Clamp01(_flashTimer / FlashDuration);
                if (_light != null) _light.intensity = LightIntensity + FlashLightBoost * k;
                if (_discMaterial != null)
                {
                    // 只提亮 RGB，不动不透明度：不透明度超过 1 会把背景算成负值。
                    float boost = 1f + FlashDiscBoost * k;
                    _discMaterial.SetColor("_BaseColor", new Color(_discColor.r * boost, _discColor.g * boost, _discColor.b * boost, _discColor.a));
                }
            }

            GameDirector game = GameDirector.Instance;
            if (game == null || game.CurrentPhase != GameDirector.Phase.ExitOpen) return;
            if (game.PlayerTransform == null) return;

            Vector3 to = game.PlayerTransform.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > triggerRadius * triggerRadius) return;

            _consumed = true;
            game.EnterExit(TargetRoute);
        }

        private static Transform CreatePillar(string name, Transform parent, float radius, Material material)
        {
            var pillar = new GameObject(name);
            pillar.transform.SetParent(parent, false);
            pillar.transform.localPosition = Vector3.zero;
            pillar.transform.localScale = new Vector3(radius, PillarHeight, radius);
            pillar.AddComponent<MeshFilter>().sharedMesh = CreateTubeMesh(1f, 1f, 40);
            var renderer = pillar.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return pillar.transform;
        }

        private static Material CreateStoneMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var material = new Material(shader);
            material.hideFlags = HideFlags.HideAndDontSave;
            Color srgb;
            ColorUtility.TryParseHtmlString("#8A5430", out srgb);
            material.SetColor("_BaseColor", srgb.linear);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.2f);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
            return material;
        }

        /// <summary>
        /// 自发光叠加材质（底座盘、光柱与粒子共用）：源色直接相加，同时按不透明度压暗背景（One / OneMinusSrcAlpha）。
        /// 纯加法（One / One）在接近纯白的背景上等于没画，所以底座盘和光柱用「加亮 + 遮挡」；
        /// 粒子用纯加法：它飘在光柱里，遮挡会把光柱压出暗点。贴图的 RGB 决定发光强度、Alpha 决定遮挡强度。
        /// 属性不存在时跳过，交给渲染管线默认值。
        /// </summary>
        private static Material CreateGlowMaterial(Color emissive, float opacity, Texture texture, bool doubleSided, bool additive)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            var material = new Material(shader);
            material.hideFlags = HideFlags.HideAndDontSave;
            var tint = new Color(emissive.r, emissive.g, emissive.b, opacity);
            material.SetColor("_BaseColor", tint);
            if (material.HasProperty("_Color")) material.SetColor("_Color", tint);
            if (texture != null && material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);

            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
            if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
            if (material.HasProperty("_Cull")) material.SetFloat("_Cull", doubleSided ? 0f : 2f);
            BlendMode dst = additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha;
            if (material.HasProperty("_SrcBlend")) material.SetInt("_SrcBlend", (int)BlendMode.One);
            if (material.HasProperty("_DstBlend")) material.SetInt("_DstBlend", (int)dst);
            if (material.HasProperty("_SrcBlendAlpha")) material.SetInt("_SrcBlendAlpha", (int)BlendMode.One);
            if (material.HasProperty("_DstBlendAlpha")) material.SetInt("_DstBlendAlpha", (int)dst);
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = 3000;
            material.SetShaderPassEnabled("ShadowCaster", false);
            return material;
        }

        /// <summary>底座盘贴图：64×64 径向渐变（中心亮、边缘暗），带一点六瓣明暗让自转看得出来。</summary>
        private static Texture CreateRadialTexture()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size - 0.5f;
                    float dy = (y + 0.5f) / size - 0.5f;
                    float radius = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                    float falloff = Mathf.Clamp01(1f - radius);
                    falloff *= falloff;
                    float lobes = 1f + 0.14f * Mathf.Sin(Mathf.Atan2(dy, dx) * 6f);
                    float value = Mathf.Clamp01(falloff * lobes);
                    texture.SetPixel(x, y, new Color(value, value, value, value));
                }
            }
            texture.Apply();
            return texture;
        }

        /// <summary>光柱贴图：沿高度上下渐隐，横向带几道竖纹让反向自转看得出来。</summary>
        private static Texture CreateColumnTexture()
        {
            const int width = 32;
            const int height = 64;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                hideFlags = HideFlags.HideAndDontSave
            };
            for (int y = 0; y < height; y++)
            {
                float v = y / (height - 1f);
                // SmoothStep 的 t 是 0~1 的混合系数，不会按 from/to 归一化，所以先把高度映射到 0~1 再算。
                float fadeIn = Mathf.SmoothStep(0f, 1f, v / 0.12f);
                float fadeOut = 1f - Mathf.SmoothStep(0f, 1f, (v - 0.55f) / 0.45f);
                float fade = fadeIn * fadeOut;
                for (int x = 0; x < width; x++)
                {
                    float u = x / (float)width;
                    float streak = 1f + 0.18f * Mathf.Sin(u * Mathf.PI * 2f * 5f);
                    float value = Mathf.Clamp01(fade * streak);
                    texture.SetPixel(x, y, new Color(value, value, value, value));
                }
            }
            texture.Apply();
            return texture;
        }

        /// <summary>粒子贴图：中心亮、边缘渐隐的圆点。发光强度和遮挡强度都写进贴图，粒子才不会被画成方块。</summary>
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
                    alpha *= alpha;
                    texture.SetPixel(x, y, new Color(alpha, alpha, alpha, alpha));
                }
            }
            texture.Apply();
            return texture;
        }

        /// <summary>圆环网格：躺在 XZ 平面（轴向 Y），法线朝外。</summary>
        private static Mesh CreateTorusMesh(float majorRadius, float tubeRadius)
        {
            const int majorSegments = 48;
            const int tubeSegments = 12;
            int row = tubeSegments + 1;
            var vertices = new Vector3[(majorSegments + 1) * row];
            var normals = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[majorSegments * tubeSegments * 6];

            int v = 0;
            for (int i = 0; i <= majorSegments; i++)
            {
                float u = (float)i / majorSegments;
                float phi = u * Mathf.PI * 2f;
                var radial = new Vector3(Mathf.Cos(phi), 0f, Mathf.Sin(phi));
                Vector3 center = radial * majorRadius;
                for (int j = 0; j <= tubeSegments; j++)
                {
                    float t = (float)j / tubeSegments;
                    float theta = t * Mathf.PI * 2f;
                    Vector3 normal = radial * Mathf.Cos(theta) + Vector3.up * Mathf.Sin(theta);
                    vertices[v] = center + normal * tubeRadius;
                    normals[v] = normal;
                    uvs[v] = new Vector2(u, t);
                    v++;
                }
            }

            int k = 0;
            for (int i = 0; i < majorSegments; i++)
            {
                for (int j = 0; j < tubeSegments; j++)
                {
                    int a = i * row + j;
                    int b = (i + 1) * row + j;
                    int c = (i + 1) * row + j + 1;
                    int d = i * row + j + 1;
                    triangles[k++] = a; triangles[k++] = b; triangles[k++] = c;
                    triangles[k++] = a; triangles[k++] = c; triangles[k++] = d;
                }
            }

            return FinishMesh("ExitRingTorus", vertices, normals, uvs, triangles);
        }

        /// <summary>圆盘网格：朝上的单面圆盘，UV 正好铺满单位圆。</summary>
        private static Mesh CreateDiscMesh(float radius, int segments)
        {
            var vertices = new Vector3[segments + 2];
            var normals = new Vector3[segments + 2];
            var uvs = new Vector2[segments + 2];
            var triangles = new int[segments * 3];

            vertices[0] = Vector3.zero;
            normals[0] = Vector3.up;
            uvs[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i <= segments; i++)
            {
                float angle = (float)i / segments * Mathf.PI * 2f;
                float x = Mathf.Cos(angle);
                float z = Mathf.Sin(angle);
                vertices[i + 1] = new Vector3(x * radius, 0f, z * radius);
                normals[i + 1] = Vector3.up;
                uvs[i + 1] = new Vector2(0.5f + x * 0.5f, 0.5f + z * 0.5f);
            }
            for (int i = 0; i < segments; i++)
            {
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = i + 1;
                triangles[i * 3 + 2] = i + 2;
            }

            return FinishMesh("ExitDisc", vertices, normals, uvs, triangles);
        }

        /// <summary>开口圆筒网格（光柱用）：半径 radius、高 height、底面在 y = 0，UV 的 u 绕一圈、v 沿高度。</summary>
        private static Mesh CreateTubeMesh(float radius, float height, int segments)
        {
            var vertices = new Vector3[(segments + 1) * 2];
            var normals = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float u = (float)i / segments;
                float angle = u * Mathf.PI * 2f;
                var radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                vertices[i * 2] = radial * radius;
                vertices[i * 2 + 1] = radial * radius + Vector3.up * height;
                normals[i * 2] = radial;
                normals[i * 2 + 1] = radial;
                uvs[i * 2] = new Vector2(u, 0f);
                uvs[i * 2 + 1] = new Vector2(u, 1f);
            }

            int k = 0;
            for (int i = 0; i < segments; i++)
            {
                int a = i * 2;
                int b = i * 2 + 1;
                int c = (i + 1) * 2 + 1;
                int d = (i + 1) * 2;
                triangles[k++] = a; triangles[k++] = b; triangles[k++] = c;
                triangles[k++] = a; triangles[k++] = c; triangles[k++] = d;
            }

            return FinishMesh("ExitPillar", vertices, normals, uvs, triangles);
        }

        /// <summary>按给定法线建网格；先用引擎重算法线核对绕序，方向反了就整体翻面。</summary>
        private static Mesh FinishMesh(string name, Vector3[] vertices, Vector3[] normals, Vector2[] uvs, int[] triangles)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();

            float dot = 0f;
            Vector3[] recalculated = mesh.normals;
            for (int i = 0; i < recalculated.Length; i++) dot += Vector3.Dot(recalculated[i], normals[i]);
            if (dot < 0f)
            {
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                {
                    int tmp = triangles[t + 1];
                    triangles[t + 1] = triangles[t + 2];
                    triangles[t + 2] = tmp;
                }
                mesh.triangles = triangles;
            }

            mesh.normals = normals;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
