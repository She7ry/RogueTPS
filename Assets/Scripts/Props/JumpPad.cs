using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Inputs;
using RogueTPS.Player;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// E5 弹跳垫：半径 1.2 m 的青色圆盘。玩家站到盘面（水平 ≤ 1.2 m、垂直高度差 ≤ 0.6 m）时
    /// 获得 17 m/s 的向上初速度；0.5 秒冷却防止连触发，无碰撞体不阻挡角色。
    /// </summary>
    public sealed class JumpPad : MonoBehaviour
    {
        private const float TriggerRadius = 1.2f;
        private const float VerticalTolerance = 0.6f;
        private const float ImpulseVelocity = 17f;
        private const float TriggerCooldown = 0.5f;

        private static readonly Color DiscColor = new Color(0.1f, 0.72f, 0.82f, 1f);
        private static readonly Color HighlightColor = new Color(0.55f, 0.96f, 1f, 1f);

        private Transform _ringObject;
        private Transform _arrow;

        /// <summary>累计触发次数（测试观察用）。</summary>
        public int TriggerCount { get; private set; }

        private float _padY;
        private float _cooldown;
        private float _arrowBaseY;

        /// <summary>在指定位置创建弹跳垫（位置通常为地面 y = 0）。</summary>
        public static JumpPad Create(Vector3 position)
        {
            var root = new GameObject("JumpPad");
            root.layer = 0;
            root.transform.position = position;

            JumpPad pad = root.AddComponent<JumpPad>();
            pad._padY = position.y;
            pad.BuildVisual();
            return pad;
        }

        private void Update()
        {
            Animate();

            float dt = Time.deltaTime;
            if (_cooldown > 0f) _cooldown -= dt;
            if (_cooldown > 0f) return;
            if (!GameInput.GameplayEnabled) return;

            GameDirector game = GameDirector.Instance;
            if (game == null) return;

            PlayerHealth health = game.PlayerHealth;
            if (health != null && health.IsDead) return;

            Transform player = game.PlayerTransform;
            PlayerController controller = game.PlayerController;
            if (player == null || controller == null) return;

            Vector3 playerPosition = player.position;
            if (Mathf.Abs(playerPosition.y - _padY) > VerticalTolerance) return;

            float dx = playerPosition.x - transform.position.x;
            float dz = playerPosition.z - transform.position.z;
            if (dx * dx + dz * dz > TriggerRadius * TriggerRadius) return;

            controller.AddVerticalImpulse(ImpulseVelocity);
            TriggerCount++;
            _cooldown = TriggerCooldown;
            ImpactFlash.Spawn(transform.position + Vector3.up * 0.4f, 0.8f);
        }

        private void Animate()
        {
            float time = Time.time;
            if (_ringObject != null)
            {
                float scale = 1f + Mathf.Sin(time * 3f) * 0.04f;
                _ringObject.localScale = new Vector3(scale, 1f, scale);
            }
            if (_arrow != null)
            {
                Vector3 local = _arrow.localPosition;
                local.y = _arrowBaseY + Mathf.Sin(time * 4f) * 0.1f;
                _arrow.localPosition = local;
                _arrow.Rotate(0f, 120f * Time.deltaTime, 0f, Space.World);
            }
        }

        private void BuildVisual()
        {
            CreateDisc("Disc", new Vector3(0f, 0.03f, 0f), new Vector3(2.4f, 0.03f, 2.4f), DiscColor);
            CreateDisc("DiscInner", new Vector3(0f, 0.055f, 0f), new Vector3(1.7f, 0.02f, 1.7f), HighlightColor);

            var ringObject = new GameObject("Ring");
            ringObject.layer = 0;
            ringObject.transform.SetParent(transform, false);
            ringObject.transform.localPosition = new Vector3(0f, 0.09f, 0f);
            _ringObject = ringObject.transform;

            LineRenderer ring = ringObject.AddComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.alignment = LineAlignment.View;
            ring.textureMode = LineTextureMode.Stretch;
            ring.positionCount = 32;
            ring.widthMultiplier = 0.08f;
            ring.startColor = Color.white;
            ring.endColor = Color.white;
            ring.sharedMaterial = FxMaterials.Unlit(HighlightColor);
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.receiveShadows = false;
            for (int i = 0; i < 32; i++)
            {
                float angle = Mathf.PI * 2f * i / 32;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * TriggerRadius, 0f, Mathf.Sin(angle) * TriggerRadius));
            }

            var arrowRoot = new GameObject("Arrow");
            arrowRoot.layer = 0;
            arrowRoot.transform.SetParent(transform, false);
            _arrow = arrowRoot.transform;
            _arrowBaseY = 0.75f;
            _arrow.localPosition = new Vector3(0f, _arrowBaseY, 0f);

            CreateArrowPart("Shaft", new Vector3(0f, 0f, 0f), new Vector3(0.12f, 0.46f, 0.12f), Quaternion.identity);
            CreateArrowPart("HeadLeft", new Vector3(-0.09f, 0.27f, 0f), new Vector3(0.11f, 0.28f, 0.11f), Quaternion.Euler(0f, 0f, 32f));
            CreateArrowPart("HeadRight", new Vector3(0.09f, 0.27f, 0f), new Vector3(0.11f, 0.28f, 0.11f), Quaternion.Euler(0f, 0f, -32f));
        }

        private void CreateDisc(string name, Vector3 localPosition, Vector3 localScale, Color color)
        {
            GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = name;
            disc.layer = 0;
            RemoveCollider(disc);
            disc.transform.SetParent(transform, false);
            disc.transform.localPosition = localPosition;
            disc.transform.localRotation = Quaternion.identity;
            disc.transform.localScale = localScale;

            MeshRenderer renderer = disc.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = FxMaterials.Unlit(color);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private void CreateArrowPart(string name, Vector3 localPosition, Vector3 localScale, Quaternion localRotation)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.layer = 0;
            RemoveCollider(part);
            part.transform.SetParent(_arrow, false);
            part.transform.localPosition = localPosition;
            part.transform.localRotation = localRotation;
            part.transform.localScale = localScale;

            MeshRenderer renderer = part.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = FxMaterials.Unlit(HighlightColor);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private static void RemoveCollider(GameObject go)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider == null) return;
            collider.enabled = false;
            Destroy(collider);
        }
    }
}
