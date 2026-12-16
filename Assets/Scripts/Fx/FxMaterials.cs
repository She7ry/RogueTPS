using System.Collections.Generic;
using UnityEngine;

namespace RogueTPS.Fx
{
    /// <summary>运行时生成的纯色无光照材质，按颜色缓存。</summary>
    public static class FxMaterials
    {
        private static readonly Dictionary<Color, Material> Cache = new Dictionary<Color, Material>();

        public static Material Unlit(Color color)
        {
            if (Cache.TryGetValue(color, out Material cached) && cached != null) return cached;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var material = new Material(shader);
            material.SetColor("_BaseColor", color);
            material.SetColor("_Color", color);
            material.hideFlags = HideFlags.HideAndDontSave;
            Cache[color] = material;
            return material;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Cache.Clear();
        }
    }
}
