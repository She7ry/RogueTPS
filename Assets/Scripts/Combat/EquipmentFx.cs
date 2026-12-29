using RogueTPS.Fx;
using UnityEngine;

namespace RogueTPS.Combat
{
    /// <summary>
    /// 主动装备的临时几何特效：光束与范围环。只用代码几何体和现有 Unlit 材质，不依赖新模型资产。
    /// </summary>
    public static class EquipmentFx
    {
        public static readonly Color RailgunColor = new Color(0.65f, 0.88f, 1f, 1f);
        public static readonly Color FrostColor = new Color(0.55f, 0.86f, 1f, 1f);
        public static readonly Color DecoyColor = new Color(0.35f, 0.9f, 0.85f, 1f);
        public static readonly Color SentryColor = new Color(0.55f, 0.78f, 0.42f, 1f);
        public static readonly Color ShieldColor = new Color(0.45f, 0.65f, 1f, 1f);

        /// <summary>从 from 到 to 拉一根粗光束，duration 秒后销毁（电磁轨道炮等）。</summary>
        public static GameObject SpawnBeam(Vector3 from, Vector3 to, float width, Color color, float duration)
        {
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < 0.05f) return null;

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "EquipmentBeam";
            RemoveCollider(go);
            Vector3 forward = delta / length;
            Vector3 up = Mathf.Abs(forward.y) > 0.99f ? Vector3.forward : Vector3.up;
            go.transform.SetPositionAndRotation(from + delta * 0.5f, Quaternion.LookRotation(forward, up));
            go.transform.localScale = new Vector3(width, width, length);
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = FxMaterials.Unlit(color);
            DestroyAfter(go, duration);
            return go;
        }

        /// <summary>水平贴地的范围圆环（用压扁圆柱表示），duration 秒后销毁。</summary>
        public static GameObject SpawnRing(Vector3 center, float radius, Color color, float duration)
        {
            if (radius <= 0f) return null;

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "EquipmentRing";
            RemoveCollider(go);
            go.transform.position = new Vector3(center.x, center.y + 0.06f, center.z);
            go.transform.rotation = Quaternion.identity;
            // Unity 圆柱默认半径 0.5、高 2：压扁成贴地圆盘。
            go.transform.localScale = new Vector3(radius * 2f, 0.05f, radius * 2f);
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = FxMaterials.Unlit(color);
            DestroyAfter(go, duration);
            return go;
        }

        private static void RemoveCollider(GameObject go)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider == null) return;
            collider.enabled = false;
            Object.Destroy(collider);
        }

        private static void DestroyAfter(GameObject go, float duration)
        {
            if (duration <= 0f)
            {
                Object.Destroy(go);
                return;
            }
            Object.Destroy(go, duration);
        }
    }
}
