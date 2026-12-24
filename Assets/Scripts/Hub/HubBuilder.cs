using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RogueTPS.Hub
{
    /// <summary>
    /// 营地环境搭建：直径 60 m 的林间空地、两圈树、中央营火、北侧石门、南侧天赋祭坛，以及门两侧的武器架。
    /// 场景里没配预制体的项全部用代码兜底（低多边形网格 + URP/Lit 与 URP/Unlit 材质），材质一律 HideAndDontSave。
    /// </summary>
    public static class HubBuilder
    {
        /// <summary>林间空地半径（米），第一圈树贴着这条边。</summary>
        public const float ClearingRadius = 30f;
        /// <summary>玩家出生点：营火正南 6 m，面向北侧的门。</summary>
        public static readonly Vector3 PlayerSpawn = new Vector3(0f, 0.1f, -6f);
        /// <summary>北侧营门中心（门洞中心在地面上的投影点）。</summary>
        public static readonly Vector3 GatePosition = new Vector3(0f, 0f, 18f);
        /// <summary>南侧天赋祭坛中心。</summary>
        public static readonly Vector3 ShrinePosition = new Vector3(0f, 0f, -20f);
        /// <summary>走近祭坛多远算“靠近”（米），用于高亮天赋提示行。</summary>
        public const float ShrineRadius = 3.5f;

        /// <summary>营火点光的基准强度（HubDirector 按它做火焰闪烁）。</summary>
        public const float CampfireIntensity = 5f;
        /// <summary>祭坛点光的基准强度（HubDirector 按它做缓慢呼吸）。</summary>
        public const float ShrineIntensity = 3f;

        private const float GroundSize = 96f;
        private const float BoundaryHalf = 41f;
        private const float BoundaryHeight = 14f;
        private const float FirstRingRadius = 30f;
        private const int FirstRingCount = 22;
        private const float SecondRingRadius = 36.5f;
        private const int SecondRingCount = 36;

        /// <summary>
        /// 按场景里配的预制体（可为空）搭出整座营地。
        /// gate / campfireLight / shrineLight / shrineCrystal 交给 HubDirector 做提示、闪烁和自转。
        /// </summary>
        public static void Build(Transform parent, Material groundMaterial, GameObject[] treePrefabs,
            GameObject gatePrefab, GameObject campfirePrefab, GameObject talentShrinePrefab,
            out HubGate gate, out Light campfireLight, out Light shrineLight, out Transform shrineCrystal)
        {
            var root = new GameObject("HubEnvironment").transform;
            root.SetParent(parent, false);

            BuildGround(root, groundMaterial);
            BuildBoundary(root);
            BuildTrees(root, treePrefabs);
            campfireLight = BuildCampfire(root, campfirePrefab);
            gate = HubGate.Create(gatePrefab, GatePosition, 180f);

            // 武器架摆在门的两侧、稍靠营地中心（南侧）一点，玩家面向门时一眼能看到两排枪。
            HubArmory.Create(root, new Vector3(-5.4f, 0f, GatePosition.z - 1.4f), 180f);
            HubArmory.Create(root, new Vector3(5.4f, 0f, GatePosition.z - 1.4f), 180f);

            shrineLight = BuildShrine(root, talentShrinePrefab, out shrineCrystal);
        }

        // —— 地面与边界 ——

        private static void BuildGround(Transform root, Material groundMaterial)
        {
            // 用有厚度的方块：场景加载后的第一帧时间步可能很大，薄板会被角色控制器穿过去。
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "HubGround";
            ground.transform.SetParent(root, false);
            ground.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(GroundSize, 1f, GroundSize);
            ground.GetComponent<MeshRenderer>().sharedMaterial = groundMaterial != null
                ? groundMaterial
                : CreateLitMaterial(new Color(0.16f, 0.20f, 0.14f, 1f), 0.08f, 0f);
        }

        private static void BuildBoundary(Transform root)
        {
            float length = BoundaryHalf * 2f + 1f;
            float offset = BoundaryHalf + 0.5f;
            float y = BoundaryHeight * 0.5f;
            AddBoundary(root, new Vector3(0f, y, offset), new Vector3(length, BoundaryHeight, 1f));
            AddBoundary(root, new Vector3(0f, y, -offset), new Vector3(length, BoundaryHeight, 1f));
            AddBoundary(root, new Vector3(offset, y, 0f), new Vector3(1f, BoundaryHeight, length));
            AddBoundary(root, new Vector3(-offset, y, 0f), new Vector3(1f, BoundaryHeight, length));
        }

        private static void AddBoundary(Transform root, Vector3 localPosition, Vector3 size)
        {
            var go = new GameObject("HubBoundary");
            go.transform.SetParent(root, false);
            go.transform.localPosition = localPosition;
            go.AddComponent<BoxCollider>().size = size;
        }

        // —— 树 ——

        private static void BuildTrees(Transform root, GameObject[] treePrefabs)
        {
            Transform trees = new GameObject("Trees").transform;
            trees.SetParent(root, false);

            if (treePrefabs != null && treePrefabs.Length > 0)
            {
                PlantRing(trees, treePrefabs, FirstRingRadius, FirstRingCount, 0.9f, 1.15f);
                PlantRing(trees, treePrefabs, SecondRingRadius, SecondRingCount, 1.25f, 1.7f);
                return;
            }

            // 预制体为空时的兜底：圆柱树干 + 三层圆锥树冠，两圈共用同一套材质与网格。
            Material trunk = CreateLitMaterial(new Color(0.24f, 0.16f, 0.10f, 1f), 0.08f, 0f);
            Material leafDark = CreateLitMaterial(new Color(0.09f, 0.22f, 0.13f, 1f), 0.06f, 0f);
            Material leafLight = CreateLitMaterial(new Color(0.13f, 0.28f, 0.15f, 1f), 0.06f, 0f);
            Mesh cone = CreateConeMesh();
            PlantFallbackRing(trees, FirstRingRadius, FirstRingCount, 0.9f, 1.15f, trunk, leafDark, leafLight, cone);
            PlantFallbackRing(trees, SecondRingRadius, SecondRingCount, 1.25f, 1.7f, trunk, leafDark, leafLight, cone);
        }

        private static void PlantRing(Transform parent, GameObject[] prefabs, float radius, int count, float minScale, float maxScale)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = (Mathf.PI * 2f * i) / count + Random.Range(-0.05f, 0.05f);
                float r = radius + Random.Range(-1.1f, 1.1f);
                Vector3 position = new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
                GameObject prefab = prefabs[Random.Range(0, prefabs.Length)];
                GameObject go = Object.Instantiate(prefab, position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), parent);
                go.name = "Tree";
                go.transform.localScale *= Random.Range(minScale, maxScale);
                EnsureTreeCollider(go);
            }
        }

        /// <summary>预制体没带碰撞体时补一个胶囊（按渲染包围盒算），玩家不能穿过树干。</summary>
        private static void EnsureTreeCollider(GameObject tree)
        {
            if (tree.GetComponentInChildren<Collider>() != null) return;

            Renderer[] renderers = tree.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

            Vector3 scale = tree.transform.lossyScale;
            float sx = Mathf.Max(0.01f, Mathf.Abs(scale.x));
            float sy = Mathf.Max(0.01f, Mathf.Abs(scale.y));
            float sz = Mathf.Max(0.01f, Mathf.Abs(scale.z));

            var collider = tree.AddComponent<CapsuleCollider>();
            collider.center = tree.transform.InverseTransformPoint(bounds.center);
            collider.height = bounds.size.y / sy;
            collider.radius = Mathf.Min(bounds.size.x / sx, bounds.size.z / sz) * 0.18f;
        }

        private static void PlantFallbackRing(Transform parent, float radius, int count, float minScale, float maxScale,
            Material trunk, Material leafDark, Material leafLight, Mesh cone)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = (Mathf.PI * 2f * i) / count + Random.Range(-0.05f, 0.05f);
                float r = radius + Random.Range(-1.1f, 1.1f);
                Vector3 position = new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
                Material leaf = Random.value < 0.5f ? leafDark : leafLight;
                CreateFallbackTree(parent, position, Random.Range(minScale, maxScale), trunk, leaf, cone);
            }
        }

        private static void CreateFallbackTree(Transform parent, Vector3 position, float scale, Material trunk, Material leaf, Mesh cone)
        {
            var tree = new GameObject("Tree");
            tree.transform.SetParent(parent, false);
            tree.transform.localPosition = position;
            tree.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            tree.transform.localScale = Vector3.one * scale;

            GameObject trunkGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunkGo.name = "Trunk";
            trunkGo.transform.SetParent(tree.transform, false);
            trunkGo.transform.localPosition = new Vector3(0f, 1.7f, 0f);
            trunkGo.transform.localScale = new Vector3(0.5f, 1.7f, 0.5f);
            trunkGo.GetComponent<MeshRenderer>().sharedMaterial = trunk;

            AddCrown(tree.transform, cone, leaf, new Vector3(0f, 2.9f, 0f), new Vector3(1.9f, 2.4f, 1.9f), 0f);
            AddCrown(tree.transform, cone, leaf, new Vector3(0f, 4.3f, 0f), new Vector3(1.5f, 2.2f, 1.5f), 25f);
            AddCrown(tree.transform, cone, leaf, new Vector3(0f, 5.6f, 0f), new Vector3(1.05f, 1.9f, 1.05f), 50f);
        }

        private static void AddCrown(Transform parent, Mesh cone, Material material, Vector3 localPosition, Vector3 localScale, float yaw)
        {
            var crown = new GameObject("Crown");
            crown.transform.SetParent(parent, false);
            crown.transform.localPosition = localPosition;
            crown.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            crown.transform.localScale = localScale;
            crown.AddComponent<MeshFilter>().sharedMesh = cone;
            crown.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        // —— 营火 ——

        private static Light BuildCampfire(Transform root, GameObject campfirePrefab)
        {
            if (campfirePrefab != null)
            {
                GameObject instance = Object.Instantiate(campfirePrefab, Vector3.zero, Quaternion.identity, root);
                instance.name = "Campfire";
                Light existing = instance.GetComponentInChildren<Light>();
                if (existing != null) return existing;
                return CreatePointLight(instance.transform, new Vector3(0f, 0.9f, 0f), new Color(1f, 0.58f, 0.22f, 1f), CampfireIntensity, 14f);
            }

            var fire = new GameObject("Campfire");
            fire.transform.SetParent(root, false);

            Material stone = CreateLitMaterial(new Color(0.34f, 0.35f, 0.34f, 1f), 0.12f, 0f);
            Material wood = CreateLitMaterial(new Color(0.30f, 0.20f, 0.12f, 1f), 0.06f, 0f);

            // 石圈：10 块矮石围一圈，各自去掉碰撞体，改用根上的一个胶囊挡住玩家踩进火堆。
            const int stoneCount = 10;
            for (int i = 0; i < stoneCount; i++)
            {
                float angle = (Mathf.PI * 2f * i) / stoneCount;
                GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rock.name = "FireRock";
                rock.transform.SetParent(fire.transform, false);
                rock.transform.localPosition = new Vector3(Mathf.Cos(angle) * 0.95f, 0.12f, Mathf.Sin(angle) * 0.95f);
                rock.transform.localRotation = Quaternion.Euler(Random.Range(-8f, 8f),
                    -angle * Mathf.Rad2Deg + Random.Range(-12f, 12f), Random.Range(-8f, 8f));
                rock.transform.localScale = new Vector3(0.42f, 0.26f, 0.34f);
                rock.GetComponent<MeshRenderer>().sharedMaterial = stone;
                Object.Destroy(rock.GetComponent<Collider>());
            }

            // 柴堆：四根斜插的方木，绕 Y 轴错开 45° 交叉。
            for (int i = 0; i < 4; i++)
            {
                GameObject logGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                logGo.name = "FireLog";
                logGo.transform.SetParent(fire.transform, false);
                logGo.transform.localPosition = new Vector3(0f, 0.22f + i * 0.05f, 0f);
                logGo.transform.localRotation = Quaternion.Euler(18f, i * 45f, 0f);
                logGo.transform.localScale = new Vector3(0.16f, 0.16f, 1.15f);
                logGo.GetComponent<MeshRenderer>().sharedMaterial = wood;
                Object.Destroy(logGo.GetComponent<Collider>());
            }

            // 火焰粒子：橙黄色圆点，向上飘并渐隐，纯加法混合（不遮挡背景）。
            var particleGo = new GameObject("FlameParticles");
            particleGo.transform.SetParent(fire.transform, false);
            particleGo.transform.localPosition = new Vector3(0f, 0.3f, 0f);
            var system = particleGo.AddComponent<ParticleSystem>();
            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.62f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.62f, 0.18f, 1f), new Color(1f, 0.84f, 0.36f, 1f));
            main.maxParticles = 60;
            main.gravityModifier = -0.05f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var emission = system.emission;
            emission.rateOverTime = 32f;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.3f;
            shape.radiusThickness = 1f;
            // Circle 形状默认立在 XY 平面，绕 X 轴放平到地面。
            shape.rotation = new Vector3(90f, 0f, 0f);
            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            // 三个轴都用双常量曲线：混用不同模式会报「Particle Velocity curves must all be in the same mode」。
            velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.9f, 1.9f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.35f, 0.12f, 1f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.15f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(fade);

            var particleRenderer = particleGo.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = CreateGlowMaterial(new Color(1f, 0.66f, 0.24f, 1f), 1f, CreateDotTexture(), true, true);
            particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
            particleRenderer.receiveShadows = false;
            system.Play();

            // 挡火堆的胶囊：玩家绕着火堆走，不能直接踩进火里。
            var blocker = new GameObject("CampfireBlocker");
            blocker.transform.SetParent(fire.transform, false);
            blocker.transform.localPosition = new Vector3(0f, 0.7f, 0f);
            var capsule = blocker.AddComponent<CapsuleCollider>();
            capsule.radius = 0.75f;
            capsule.height = 1.4f;

            return CreatePointLight(fire.transform, new Vector3(0f, 0.95f, 0f), new Color(1f, 0.58f, 0.22f, 1f), CampfireIntensity, 14f);
        }

        // —— 天赋祭坛 ——

        private static Light BuildShrine(Transform root, GameObject shrinePrefab, out Transform crystal)
        {
            if (shrinePrefab != null)
            {
                GameObject instance = Object.Instantiate(shrinePrefab, ShrinePosition, Quaternion.identity, root);
                instance.name = "TalentShrine";
                crystal = FindDescendant(instance.transform, "Crystal");
                Light existing = instance.GetComponentInChildren<Light>();
                if (existing != null) return existing;
                return CreatePointLight(instance.transform, new Vector3(0f, 1.6f, 0f), new Color(0.68f, 0.58f, 1f, 1f), ShrineIntensity, 11f);
            }

            var shrine = new GameObject("TalentShrine");
            shrine.transform.SetParent(root, false);
            shrine.transform.localPosition = ShrinePosition;

            Material stone = CreateLitMaterial(new Color(0.34f, 0.36f, 0.38f, 1f), 0.15f, 0f);

            // 石台：矮圆柱（高 0.24 m，角色控制器直接能迈上去），碰撞体用单独的内接方盒，避开圆柱自带的胶囊碰撞。
            GameObject platform = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            platform.name = "ShrinePlatform";
            platform.transform.SetParent(shrine.transform, false);
            platform.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            platform.transform.localScale = new Vector3(2.8f, 0.12f, 2.8f);
            platform.GetComponent<MeshRenderer>().sharedMaterial = stone;
            Object.Destroy(platform.GetComponent<Collider>());

            var stepCollider = new GameObject("ShrineCollider");
            stepCollider.transform.SetParent(shrine.transform, false);
            stepCollider.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            stepCollider.AddComponent<BoxCollider>().size = new Vector3(2.0f, 0.24f, 2.0f);

            // 悬浮水晶：正八面体，自发光淡紫，HubDirector 让它缓慢自转和明暗呼吸。
            var crystalGo = new GameObject("Crystal");
            crystalGo.transform.SetParent(shrine.transform, false);
            crystalGo.transform.localPosition = new Vector3(0f, 1.19f, 0f);
            crystalGo.transform.localScale = new Vector3(0.62f, 1.5f, 0.62f);
            crystalGo.AddComponent<MeshFilter>().sharedMesh = CreateOctahedronMesh();
            var crystalRenderer = crystalGo.AddComponent<MeshRenderer>();
            crystalRenderer.sharedMaterial = CreateEmissiveMaterial(new Color(0.18f, 0.14f, 0.32f, 1f),
                new Color(0.62f, 0.5f, 1f, 1f) * 2.2f, 0.9f);
            crystalRenderer.shadowCastingMode = ShadowCastingMode.Off;
            crystalRenderer.receiveShadows = false;
            crystal = crystalGo.transform;

            return CreatePointLight(shrine.transform, new Vector3(0f, 1.75f, 0f), new Color(0.68f, 0.58f, 1f, 1f), ShrineIntensity, 11f);
        }

        private static Transform FindDescendant(Transform root, string childName)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child.name == childName) return child;
                Transform nested = FindDescendant(child, childName);
                if (nested != null) return nested;
            }
            return null;
        }

        // —— 通用件 ——

        private static Light CreatePointLight(Transform parent, Vector3 localPosition, Color color, float intensity, float range)
        {
            var lightGo = new GameObject("PointLight");
            lightGo.transform.SetParent(parent, false);
            lightGo.transform.localPosition = localPosition;
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            return light;
        }

        /// <summary>代码搭环境用的 URP/Lit 材质（hideFlags = HideAndDontSave，不落盘）。</summary>
        internal static Material CreateLitMaterial(Color color, float smoothness, float metallic)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");

            var material = new Material(shader);
            material.hideFlags = HideFlags.HideAndDontSave;
            material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            return material;
        }

        /// <summary>带自发光（Emission）的 URP/Lit 材质，水晶这类有体积又发光的件用。</summary>
        private static Material CreateEmissiveMaterial(Color baseColor, Color emission, float smoothness)
        {
            Material material = CreateLitMaterial(baseColor, smoothness, 0f);
            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission);
            }
            return material;
        }

        /// <summary>
        /// 自发光叠加材质（门帘与火焰粒子共用）：additive = true 时纯加法（One / One），
        /// 否则「加亮 + 遮挡」（One / OneMinusSrcAlpha）。属性不存在时跳过，交给渲染管线默认值。
        /// </summary>
        internal static Material CreateGlowMaterial(Color emissive, float opacity, Texture texture, bool doubleSided, bool additive)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            var material = new Material(shader);
            material.hideFlags = HideFlags.HideAndDontSave;
            Color tint = new Color(emissive.r, emissive.g, emissive.b, opacity);
            material.SetColor("_BaseColor", tint);
            if (material.HasProperty("_Color")) material.SetColor("_Color", tint);
            if (texture != null)
            {
                if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
                if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
            }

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

        /// <summary>门帘贴图：上下渐隐 + 几道竖纹 + 两侧收边，让加法光幕看起来像流动的光。</summary>
        internal static Texture CreateVeilTexture()
        {
            const int width = 32;
            const int height = 64;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            for (int y = 0; y < height; y++)
            {
                float v = y / (height - 1f);
                // SmoothStep 的 t 是 0~1 的混合系数，不会按 from/to 归一化，所以先把高度映射到 0~1 再算。
                float fadeIn = Mathf.SmoothStep(0f, 1f, v / 0.18f);
                float fadeOut = 1f - Mathf.SmoothStep(0f, 1f, (v - 0.55f) / 0.45f);
                float fade = fadeIn * fadeOut;
                for (int x = 0; x < width; x++)
                {
                    float u = x / (float)width;
                    float streak = 0.72f + 0.28f * Mathf.Sin(u * Mathf.PI * 2f * 4f + 0.7f);
                    float edge = Mathf.Clamp01(Mathf.Min(u, 1f - u) * 10f);
                    float value = Mathf.Clamp01(fade * streak * edge);
                    texture.SetPixel(x, y, new Color(value, value, value, value));
                }
            }
            texture.Apply();
            return texture;
        }

        /// <summary>粒子贴图：中心亮、边缘渐隐的圆点，粒子才不会被画成方块。</summary>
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

        /// <summary>锥体网格：底面半径 1、高 1，底面在 y = 0、尖顶在 y = 1（树冠用）。</summary>
        private static Mesh CreateConeMesh()
        {
            const int segments = 10;
            var vertices = new Vector3[segments + 2];
            var normals = new Vector3[segments + 2];
            var uvs = new Vector2[segments + 2];
            var triangles = new int[segments * 3];

            vertices[0] = new Vector3(0f, 1f, 0f);
            normals[0] = Vector3.up;
            uvs[0] = new Vector2(0.5f, 1f);
            for (int i = 0; i < segments; i++)
            {
                float angle = (float)i / segments * Mathf.PI * 2f;
                var radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                vertices[i + 1] = radial;
                normals[i + 1] = (radial + Vector3.up * 0.5f).normalized;
                uvs[i + 1] = new Vector2((float)i / segments, 0f);
            }
            vertices[segments + 1] = vertices[1];
            normals[segments + 1] = normals[1];
            uvs[segments + 1] = new Vector2(1f, 0f);

            for (int i = 0; i < segments; i++)
            {
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = i + 1;
                triangles[i * 3 + 2] = i + 2;
            }

            return FinishMesh("HubCone", vertices, normals, uvs, triangles);
        }

        /// <summary>正八面体网格：±0.5 各轴，绕序朝外（祭坛水晶用）。</summary>
        private static Mesh CreateOctahedronMesh()
        {
            Vector3[] vertices =
            {
                new Vector3(0f, 0.5f, 0f), new Vector3(0f, -0.5f, 0f),
                new Vector3(0.5f, 0f, 0f), new Vector3(-0.5f, 0f, 0f),
                new Vector3(0f, 0f, 0.5f), new Vector3(0f, 0f, -0.5f)
            };
            int[] triangles =
            {
                0, 4, 2, 0, 2, 5, 0, 5, 3, 0, 3, 4,
                1, 2, 4, 1, 5, 2, 1, 3, 5, 1, 4, 3
            };

            var mesh = new Mesh { name = "HubCrystal", hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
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
