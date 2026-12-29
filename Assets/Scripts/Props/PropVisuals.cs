using RogueTPS.Fx;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// 场景交互道具的代码造型工具：用无光照纯色 primitive 搭出无碰撞的零件。
    /// </summary>
    internal static class PropVisuals
    {
        /// <summary>创建一个无碰撞方块零件并挂到 parent 下。</summary>
        public static GameObject CreateBox(Transform parent, string name, Vector3 localPosition, Vector3 localScale, Color color)
        {
            return CreatePart(PrimitiveType.Cube, parent, name, localPosition, localScale, color);
        }

        /// <summary>创建一个无碰撞球体零件并挂到 parent 下。</summary>
        public static GameObject CreateSphere(Transform parent, string name, Vector3 localPosition, Vector3 localScale, Color color)
        {
            return CreatePart(PrimitiveType.Sphere, parent, name, localPosition, localScale, color);
        }

        private static GameObject CreatePart(PrimitiveType type, Transform parent, string name, Vector3 localPosition, Vector3 localScale, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.layer = 0;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = FxMaterials.Unlit(color);

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                if (Application.isPlaying) Object.Destroy(collider);
                else Object.DestroyImmediate(collider);
            }
            return go;
        }
    }
}
