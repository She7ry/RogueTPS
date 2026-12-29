using System.Collections.Generic;
using RogueTPS.Game;
using RogueTPS.Player;
using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// Boss 技能留下的地面区域：寒霜区持续减速，燃烧区周期性伤害。
    /// 多个区域重叠时不叠加：寒霜取最强减速、燃烧共享同一 0.5 秒结算窗口（落石雨重叠区只吃 1 次伤害）。
    /// </summary>
    public sealed class BossGroundZone : MonoBehaviour
    {
        private const float GroundOffset = 0.05f;
        private const float Thickness = 0.04f;
        private const int RenderQueue = 3050;
        private const float BurnTickInterval = 0.5f;

        private static readonly List<BossGroundZone> ActiveZones = new List<BossGroundZone>();
        private static readonly object SharedFrostSource = new object();
        private static float _nextBurnTickTime;

        private float _radius;
        private float _duration;
        private float _elapsed;
        private bool _isFrost;
        private float _slowPercent;
        private float _damagePerSecond;
        private bool _playerInside;
        private Material _material;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveZones.Clear();
            _nextBurnTickTime = 0f;
        }

        /// <summary>生成寒霜减速区：玩家在半径内时移速降低 slowPercent（多区重叠取最强，不叠乘）。</summary>
        public static BossGroundZone SpawnFrost(Vector3 center, float radius, float duration, float slowPercent = 0.3f)
        {
            return Spawn(center, radius, duration, true, slowPercent, 0f, new Color(0.42f, 0.8f, 1f, 0.35f));
        }

        /// <summary>生成燃烧伤害区：每 0.5 秒对半径内玩家造成 damagePerSecond * 0.5 伤害（重叠区同一跳只结算一次）。</summary>
        public static BossGroundZone SpawnBurn(Vector3 center, float radius, float duration, float damagePerSecond = 8f)
        {
            return Spawn(center, radius, duration, false, 0f, damagePerSecond, new Color(1f, 0.42f, 0.18f, 0.35f));
        }

        private static BossGroundZone Spawn(Vector3 center, float radius, float duration, bool frost,
            float slowPercent, float damagePerSecond, Color color)
        {
            float safeRadius = Mathf.Max(0.05f, radius);
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = frost ? "BossFrostZone" : "BossBurnZone";

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }

            go.transform.position = new Vector3(center.x, center.y + GroundOffset, center.z);
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = new Vector3(safeRadius * 2f, Thickness * 0.5f, safeRadius * 2f);

            Material material = CreateTransparentMaterial(color);
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            BossGroundZone zone = go.AddComponent<BossGroundZone>();
            zone._radius = safeRadius;
            zone._duration = Mathf.Max(0.05f, duration);
            zone._isFrost = frost;
            zone._slowPercent = Mathf.Clamp01(slowPercent);
            zone._damagePerSecond = Mathf.Max(0f, damagePerSecond);
            zone._material = material;
            return zone;
        }

        private void OnEnable()
        {
            if (!ActiveZones.Contains(this)) ActiveZones.Add(this);
        }

        private void OnDisable()
        {
            RemoveFromActiveAndRefresh();
        }

        private void OnDestroy()
        {
            RemoveFromActiveAndRefresh();
            if (_material != null) Destroy(_material);
        }

        private void RemoveFromActiveAndRefresh()
        {
            ActiveZones.Remove(this);
            _playerInside = false;
            if (_isFrost) RefreshSharedFrostSlow();
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;
            _elapsed += dt;

            GameDirector game = GameDirector.Instance;
            Transform player = game != null ? game.PlayerTransform : null;
            PlayerHealth health = game != null ? game.PlayerHealth : null;
            bool playerAlive = player != null && health != null && !health.IsDead;
            _playerInside = playerAlive && HorizontalDistance(transform.position, player.position) <= _radius;

            if (_isFrost)
            {
                RefreshSharedFrostSlow();
            }
            else if (playerAlive && _playerInside && Time.time >= _nextBurnTickTime)
            {
                _nextBurnTickTime = Time.time + BurnTickInterval;
                health.TakeDamage(_damagePerSecond * BurnTickInterval);
            }

            if (_elapsed >= _duration)
            {
                Destroy(gameObject);
            }
        }

        /// <summary>所有寒霜区共享一个减速源：取对玩家生效的最强减速，避免重叠时 0.7^n 叠乘。</summary>
        private static void RefreshSharedFrostSlow()
        {
            GameDirector game = GameDirector.Instance;
            PlayerController controller = game != null ? game.PlayerController : null;
            if (controller == null) return;

            float strongest = 0f;
            for (int i = ActiveZones.Count - 1; i >= 0; i--)
            {
                BossGroundZone zone = ActiveZones[i];
                if (zone == null)
                {
                    ActiveZones.RemoveAt(i);
                    continue;
                }
                if (!zone._isFrost || !zone._playerInside) continue;
                if (zone._slowPercent > strongest) strongest = zone._slowPercent;
            }

            if (strongest > 0f) controller.SetExternalSpeedMultiplier(SharedFrostSource, 1f - Mathf.Clamp01(strongest));
            else controller.ClearExternalSpeedMultiplier(SharedFrostSource);
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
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
