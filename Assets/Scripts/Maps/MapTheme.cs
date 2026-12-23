using UnityEngine;
using UnityEngine.Rendering;

namespace RogueTPS.Maps
{
    /// <summary>
    /// 一张地图的场地外观：把 ArenaBuilder 现在的序列化字段和渲染环境（雾、环境光、主光、天空盒）搬成资产。
    /// 主题只做覆盖：数组为空、数量 &lt;= 0、材质 / 天空盒 / Volume 为空、强度 &lt;= 0 的项一律保留场景原值。
    /// 地图 1 不配主题（MapDefinition.theme 为空），完全走场景里的 ArenaBuilder 字段。
    /// </summary>
    [CreateAssetMenu(menuName = "RogueTPS/Map Theme", fileName = "MapTheme")]
    public sealed class MapTheme : ScriptableObject
    {
        [Header("地面")]
        [Tooltip("地面材质。留空保留场景原值。")]
        public Material groundMaterial;

        [Header("围合（雪崖 / 岩壁）")]
        [Tooltip("留空保留场景原值。")]
        public GameObject[] cliffPrefabs;
        [Tooltip("排几排。<= 0 保留场景原值。")]
        public int cliffRows;

        [Header("地标（环形固定摆位）")]
        [Tooltip("留空保留场景原值。")]
        public GameObject[] landmarkPrefabs;

        [Header("中型岩体")]
        [Tooltip("留空保留场景原值。")]
        public GameObject[] bigPropPrefabs;
        [Tooltip("摆几个。<= 0 保留场景原值。")]
        public int bigPropCount;

        [Header("掩体")]
        [Tooltip("留空保留场景原值。")]
        public GameObject[] coverPrefabs;
        [Tooltip("摆几个。<= 0 保留场景原值。")]
        public int coverCount;

        [Header("植被")]
        [Tooltip("留空保留场景原值。")]
        public GameObject[] treePrefabs;
        [Tooltip("摆几个。<= 0 保留场景原值。")]
        public int treeCount;

        [Header("布局")]
        [Tooltip("布局随机种子。0 = 每局随机；美术验收前用固定种子。")]
        public int layoutSeed;

        [Header("天空")]
        [Tooltip("天空盒材质。留空保留场景原值。")]
        public Material skyboxMaterial;

        [Header("雾")]
        [Tooltip("是否应用雾。关掉时雾的其余字段和场景里的 RenderSettings 都不动。")]
        public bool fogEnabled;
        public FogMode fogMode = FogMode.Exponential;
        public Color fogColor = Color.white;
        [Tooltip("指数雾的密度（fogMode 为 Exponential / ExponentialSquared 时用）。")]
        public float fogDensity;
        [Tooltip("线性雾的起止距离（fogMode 为 Linear 时用）。")]
        public float fogStartDistance;
        public float fogEndDistance;

        [Header("环境光")]
        [Tooltip("天空色。只有 ambientIntensity > 0 时才连同强度一起应用。")]
        public Color ambientSkyColor = Color.white;
        [Tooltip("环境光强度。<= 0 保留场景原值。")]
        public float ambientIntensity;

        [Header("主光（平行光）")]
        [Tooltip("主光颜色。只有 sunIntensity > 0 时才连同强度一起应用。")]
        public Color sunColor = Color.white;
        [Tooltip("主光强度。<= 0 保留场景原值。")]
        public float sunIntensity;
        [Tooltip("主光朝向（欧拉角）。零向量保留场景原朝向。")]
        public Vector3 sunEuler;

        [Header("后期")]
        [Tooltip("Global Volume 的 Profile。留空保留场景原值。")]
        public VolumeProfile volumeProfile;
    }
}
