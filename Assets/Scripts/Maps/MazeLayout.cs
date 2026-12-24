using UnityEngine;

namespace RogueTPS.Maps
{
    /// <summary>
    /// 迷宫的生成参数与林地外观：先按逻辑格生成走廊与房间，再按 corridorWidth 放大成物理格。
    /// 墙格不再使用 Cube 占位，而是由 MazeBuilder 摆自然植被并在整格上生成隐形碰撞墙。
    /// MapDefinition.layout = Maze 时由 MazeBuilder 读取。
    /// </summary>
    [CreateAssetMenu(menuName = "RogueTPS/Maze Layout", fileName = "MazeLayout")]
    public sealed class MazeLayout : ScriptableObject
    {
        [Header("尺寸（逻辑格数为奇数）")]
        [Tooltip("沿世界 X 的逻辑格数，取奇数。")]
        public int columns = 9;
        [Tooltip("沿世界 Z 的逻辑格数，取奇数。")]
        public int rows = 9;
        [Tooltip("每个逻辑格占几个物理格：走廊净宽 = corridorWidth × cellSize。")]
        public int corridorWidth = 2;
        [Tooltip("物理格边长（米）。墙体厚 1 物理格。")]
        public float cellSize = 5.5f;
        [Tooltip("墙体 / 植被的碰撞高度（米），也是隐形碰撞墙的高度。")]
        public float wallHeight = 6f;

        [Header("生成")]
        [Tooltip("布局种子。0 = 每局随机。")]
        public int seed = 4401;
        [Tooltip("打通死胡同的比例：制造环路，敌人能包抄、玩家能绕圈。")]
        [Range(0f, 0.6f)] public float braidRatio = 0.25f;
        [Tooltip("房间总数（含出生房、Boss 房）。")]
        public int roomCount = 6;
        [Tooltip("战斗房间边长下限（逻辑格）。")]
        public int roomMinCells = 2;
        [Tooltip("战斗房间边长上限（逻辑格）。")]
        public int roomMaxCells = 3;
        [Tooltip("出生房边长（逻辑格），摆在迷宫内圈四角之一。")]
        public int startRoomCells = 2;
        [Tooltip("Boss 房边长（逻辑格），摆在离出生房最远处。")]
        public int bossRoomCells = 2;

        [Header("自然墙体（取代 Cube 墙）")]
        [Tooltip("树 / 岩石 / 灌木：墙格随机取用，每格摆 wallPropsPerCell 个。留空时用代码兜底的树。")]
        public GameObject[] wallPrefabs;
        [Tooltip("可选：贴着路面一侧摆的矮灌木 / 发光植物。留空跳过。")]
        public GameObject[] wallEdgePrefabs;
        [Tooltip("每个墙格平均摆几个自然物。")]
        [Range(0.5f, 4f)] public float wallPropsPerCell = 2.2f;
        [Tooltip("自然物的随机缩放范围（x = 最小，y = 最大）。")]
        public Vector2 wallPropScaleRange = new Vector2(0.85f, 1.25f);
        [Tooltip("Boss 房入口的荆棘门预制体；留空时代码搭一个深色树篱块。")]
        public GameObject bossGatePrefab;
        [Tooltip("Boss 房 / 出生房 / 战斗房外沿的装饰（石柱、图腾等）。留空不放。")]
        public GameObject[] roomPropPrefabs;
        [Tooltip("每个房间最多摆几个装饰（只贴外沿，不堵路口）。")]
        public int propsPerRoom = 4;

        [Header("地面材质")]
        [Tooltip("林地地面材质；留空时用 groundColor 建 URP/Lit 占位材质。")]
        public Material groundMaterial;
        [Tooltip("房间地面材质；留空时用 roomFloorColor 建 URP/Lit 占位材质。")]
        public Material roomFloorMaterial;
        [Tooltip("地面材质为空时的占位色。")]
        public Color groundColor = new Color(0.16f, 0.20f, 0.14f, 1f);
        [Tooltip("房间地面材质为空时的占位色。")]
        public Color roomFloorColor = new Color(0.24f, 0.22f, 0.16f, 1f);

        [Header("刷怪")]
        [Tooltip("刷怪点离玩家至少几格（迷宫里太近会凭空出现在背后）。")]
        public int minSpawnCells = 3;
        [Tooltip("刷怪点离玩家最多几格。")]
        public int maxSpawnCells = 12;
    }
}
