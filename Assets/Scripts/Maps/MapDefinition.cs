using RogueTPS.Enemies;
using RogueTPS.Waves;
using UnityEngine;

namespace RogueTPS.Maps
{
    /// <summary>场地的生成方式。</summary>
    public enum MapLayoutKind
    {
        /// <summary>ArenaBuilder 的程序化竞技场（第 1、2 章）。</summary>
        Arena,
        /// <summary>MazeBuilder 的迷宫（第 3 章起）。出生点和入口位置由迷宫布局决定，不用资产上的坐标。</summary>
        Maze,
    }

    /// <summary>
    /// 一张地图的规则与内容：敌人造型、波次配表、倍率、入口位置和场地主题。
    /// 策划改这张资产，美术改它引用的 MapTheme。造型槽留空时退到 WaveSpawner 的兜底数组，
    /// 再空则跳过并告警（沿用现有行为）。
    /// </summary>
    [CreateAssetMenu(menuName = "RogueTPS/Map Definition", fileName = "MapDefinition")]
    public sealed class MapDefinition : ScriptableObject
    {
        /// <summary>没有配置地图资产时显示的地图名（第 1 张地图「冰封科研站」走默认值）。</summary>
        public const string DefaultTitle = "冰封科研站";

        [Header("标识")]
        public string title = DefaultTitle;

        [Tooltip("Boss 波横幅里显示的名字。")]
        public string bossName = "BOSS";

        [Header("敌人造型：按行为类型取预制体，留空走刷怪器的兜底数组")]
        public GameObject swarmPrefab;
        public GameObject heavyPrefab;
        public GameObject rangedPrefab;
        public GameObject bomberPrefab;
        public GameObject bossPrefab;

        [Header("规则")]
        [Tooltip("波次配表。留空时用代码里的默认表。")]
        public WaveTable waveTable;

        [Tooltip("清完第几波开入口（末位地图不开入口，继续无尽尾段）。")]
        [Min(1)] public int waves = 5;

        [Tooltip("本图敌人血量在配表基础上再乘的倍率。")]
        public float healthMultiplier = 1f;

        [Tooltip("本图敌人伤害在配表基础上再乘的倍率。")]
        public float damageMultiplier = 1f;

        [Tooltip("进图时回复生命上限的比例（向下取整，最少 10，封顶上限）。0 = 不回复。")]
        [Range(0f, 1f)] public float healOnEnter = 0f;

        [Tooltip("Boss 血量首次降到一半以下时是否召唤一次蜂群增援。")]
        public bool bossSummonOnHalfHealth;

        [Tooltip("Boss 技能轮盘主题；Auto 按地图下标解析（0 冰封 / 1 赤砂 / 2 幽影）。")]
        public BossSkillProfile bossSkillProfile = BossSkillProfile.Auto;

        [Header("场地")]
        [Tooltip("留空时用场景里 ArenaBuilder 的序列化字段。")]
        public MapTheme theme;

        [Tooltip("场地类型：Arena 走程序化竞技场；Maze 走迷宫生成器，此时 playerSpawn / exitPosition 由布局决定。")]
        public MapLayoutKind layout = MapLayoutKind.Arena;

        [Tooltip("迷宫参数，layout = Maze 时必填。")]
        public MazeLayout mazeLayout;

        [Header("入口 / 出口")]
        public Vector3 playerSpawn = new Vector3(0f, 0.1f, 0f);

        [Tooltip("入口生成位置。默认是场地中心广场。")]
        public Vector3 exitPosition = new Vector3(0f, 0f, 0f);

        [Tooltip("入口预制体。留空时由代码搭一个占位入口。")]
        public GameObject exitPrefab;

        [Tooltip("入口颜色（光柱、粒子、点光）。默认琥珀 #FFB13B。")]
        public Color portalColor = new Color(1f, 0.694f, 0.231f, 1f);

        [Tooltip("占位换色：乘到本图敌人共用预制体的材质基色上。白色 = 不染色；资产接入后换成专属预制体。")]
        public Color enemyTint = Color.white;

        /// <summary>按行为类型取造型预制体；这一类没配时返回 null（调用方退到兜底数组）。</summary>
        public GameObject PrefabFor(EnemyKind kind)
        {
            switch (kind)
            {
                case EnemyKind.Swarm: return swarmPrefab;
                case EnemyKind.Heavy: return heavyPrefab;
                case EnemyKind.Ranged: return rangedPrefab;
                case EnemyKind.Bomber: return bomberPrefab;
                case EnemyKind.Boss: return bossPrefab;
                default: return null;
            }
        }

        /// <summary>
        /// 建一份代码默认的「冰封科研站」（不是磁盘上的资产）：造型槽全空、theme 为空，
        /// 表示沿用刷怪器的兜底数组和 ArenaBuilder 的场景字段——地图 1 零行为变化、零资产依赖。
        /// </summary>
        public static MapDefinition CreateDefaultIceStation()
        {
            var map = CreateInstance<MapDefinition>();
            map.hideFlags = HideFlags.DontSave;
            return map;
        }
    }
}
