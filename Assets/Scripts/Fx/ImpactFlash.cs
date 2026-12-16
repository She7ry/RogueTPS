using UnityEngine;

namespace RogueTPS.Fx
{
    /// <summary>命中和枪口的小闪光：一个很快缩小的发光球。</summary>
    public sealed class ImpactFlash : MonoBehaviour
    {
        private const float Lifetime = 0.07f;
        private static readonly Color FlashColor = new Color(1f, 0.9f, 0.5f);

        private float _age;
        private float _size;

        public static void Spawn(Vector3 position, float size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "ImpactFlash";
            Destroy(go.GetComponent<Collider>());
            go.GetComponent<MeshRenderer>().sharedMaterial = FxMaterials.Unlit(FlashColor);
            go.transform.position = position;
            go.transform.localScale = Vector3.one * size;
            go.AddComponent<ImpactFlash>()._size = size;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            float t = _age / Lifetime;
            if (t >= 1f)
            {
                Destroy(gameObject);
                return;
            }
            transform.localScale = Vector3.one * (_size * (1f - t * 0.6f));
        }
    }
}
