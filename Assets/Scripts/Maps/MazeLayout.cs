using UnityEngine;

namespace RogueTPS.Maps
{
    /// <summary>
    /// 迷宫的生成参数与占位外观。MapDefinition.layout = Maze 时由 MazeBuilder 读取。
    /// 尺寸、种子、环路比例和房间数量决定关卡节奏；颜色只用于代码搭的占位材质，美术接入后可以换成 prefab / 材质字段。
    /// </summary>
    [CreateAssetMenu(menuName = "RogueTPS/Maze Layout", fileName = "MazeLayout")]
    public sealed class MazeLayout : ScriptableObject
    {
        [Header("尺寸（格子数取奇数）")]
        [Tooltip("沿世界 X 的格子数。")]
        public int columns = 21;
        [Tooltip("沿世界 Z 的格子数。")]
        public int rows = 21;
        [Tooltip("一格的边长（米）。路面和墙一样宽，6 m 的走廊够 TPS 转身和拉扯。")]
        public float cellSize = 6f;
        [Tooltip("墙体高度（米）。")]
        public float wallHeight = 5f;

        [Header("生成")]
        [Tooltip("布局种子。0 = 每局随机；固定种子方便调试和摆出生点。")]
        public int seed = 3301;
        [Tooltip("打通死胡同的比例：制造环路，敌人能包抄、玩家能绕圈，不会走进死路被堵死。")]
        [Range(0f, 0.6f)] public float braidRatio = 0.2f;
        [Tooltip("在死胡同 / 交叉口挖出几个开阔的战斗房间（含出生房和 Boss 房）。")]
        public int roomCount = 5;
        [Tooltip("房间每边最少几格。")]
        public int roomMinCells = 3;
        [Tooltip("房间每边最多几格。")]
        public int roomMaxCells = 5;

        [Header("占位外观")]
        [Tooltip("墙体基色。")]
        public Color wallColor = new Color(0.11f, 0.13f, 0.19f, 1f);
        [Tooltip("墙顶霓虹描边色（自发光）。")]
        public Color wallTrimColor = new Color(0.10f, 0.89f, 0.76f, 1f);
        [Tooltip("描边自发光倍率。")]
        public float wallTrimEmission = 2.4f;
        [Tooltip("走廊地面色。")]
        public Color floorColor = new Color(0.07f, 0.08f, 0.12f, 1f);
        [Tooltip("房间地面色（比走廊亮一点，暗示这里是战斗区）。")]
        public Color roomFloorColor = new Color(0.13f, 0.10f, 0.22f, 1f);

        [Header("房间道具（掩体 / 炸药桶等，留空不放）")]
        public GameObject[] roomPropPrefabs;
        [Tooltip("每个房间摆几个（只放房间边缘，不堵路口）。")]
        public int propsPerRoom = 3;

        [Header("刷怪")]
        [Tooltip("刷怪点离玩家至少几格（迷宫里太近会凭空出现在背后）。")]
        public int minSpawnCells = 3;
        [Tooltip("刷怪点离玩家最多几格。")]
        public int maxSpawnCells = 10;
    }
}
