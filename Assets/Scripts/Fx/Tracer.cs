using UnityEngine;

namespace RogueTPS.Fx
{
    /// <summary>子弹曳光：一根细长的发光方块，几十毫秒后消失。</summary>
    public sealed class Tracer : MonoBehaviour
    {
        private const float Lifetime = 0.05f;
        private const float Width = 0.035f;
        private static readonly Color TracerColor = new Color(1f, 0.85f, 0.35f);

        private float _age;

        public static void Spawn(Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < 0.05f) return;

            Vector3 forward = delta / length;
            Vector3 up = Mathf.Abs(forward.y) > 0.99f ? Vector3.forward : Vector3.up;

            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Tracer";
            Destroy(go.GetComponent<Collider>());
            go.GetComponent<MeshRenderer>().sharedMaterial = FxMaterials.Unlit(TracerColor);
            go.transform.SetPositionAndRotation(from + delta * 0.5f, Quaternion.LookRotation(forward, up));
            go.transform.localScale = new Vector3(Width, Width, length);
            go.AddComponent<Tracer>();
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= Lifetime) Destroy(gameObject);
        }
    }
}
