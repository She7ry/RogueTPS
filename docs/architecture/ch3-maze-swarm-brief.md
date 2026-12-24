# 冲刺 4 · 第三章「幽影回廊」迷宫地图 + 左上角实时小地图 — Swarm 协作简报

> Leader 维护。worker 开工前先读完本文件；与任务描述冲突时以任务描述为准，并在结果里说明。

## 1. 工程现状（已核实）

- Tuanjie 1.11.3（Unity 2022.3 内核），URP，旧版 Input Manager。工作区 `D:\movit\RogueTPS`。
- 唯一玩法场景 `Assets/Scenes/Arena.scene`（后缀是 `.scene`）。`Game` 物体上挂 `GameDirector` / `HudController` / `WaveSpawner` / `ArenaBuilder`。
- 多地图：`GameDirector.maps = [null, Map_02_RedRuins]`。切图 = `RunState.MapIndex + 1` 后重载同一场景；`null` 槽位退回代码默认的「冰封科研站」（第 1 章）。每张地图是一个 `MapDefinition` 资产（`Assets/Data/Maps/`）。
- 启动顺序（`GameDirector.Awake`）：`arena.ReserveArea(exit)` → `arena.Build(map.theme)` → `spawner.SetMap(map)` → `SpawnPlayer(map.playerSpawn)` → `hud.Bind`。
- 场地由 `ArenaBuilder` 程序化生成（地面 / 边界 / 雪崖 / 地标 / 散落物），`TryGetSpawnPoint` 供 `WaveSpawner` 刷怪。
- 敌人：`EnemyController`（CharacterController）直线追击 + `Steer()` 射线避障 + `Separation()`；远程 / 自爆通过 `Motor.GetChaseVelocity(dir)` 移动。**迷宫里直线追击会卡墙，必须接网格寻路。**
- HUD 全部代码搭建（`HudController.BuildUi`），Canvas 1920×1080 `ScaleWithScreenSize`。Tuanjie 1.11.3 下不要用内置精灵（查 `"Knob"` 会报 Error）。
- 调试键：`M` = 跳到地图 2。
- 代码风格：中文 XML 注释、`sealed class`、`private readonly _camelCase`、显式类型、Allman 大括号；注释讲「为什么」。

## 2. 共享接口契约（Leader 已写好并编译通过）

| 文件 | 内容 | 规则 |
| --- | --- | --- |
| `Assets/Scripts/Maps/MazeGrid.cs` | 运行时格子数据：`Columns/Rows/CellSize/Origin/StartCell/ExitCell`、`SetWalkable/SetRoom/Recount`、`IsWalkable/IsRoom`、`CellToWorld/WorldToCell/NearestWalkable`、`TryGetPath`(BFS)/`NextWaypoint/HasClearLine`、`GetWalkableCells/TryGetRandomWalkable`；静态 `MazeGrid.Current`（`Register/Clear`） | 不改已有签名；`maze-core` 可新增成员，`minimap` 只读 |
| `Assets/Scripts/Maps/MazeLayout.cs` | 迷宫参数资产：`columns/rows/cellSize/wallHeight`、`seed/braidRatio/roomCount/roomMinCells/roomMaxCells`、占位颜色 `wallColor/wallTrimColor/wallTrimEmission/floorColor/roomFloorColor`、`roomPropPrefabs/propsPerRoom`、`minSpawnCells/maxSpawnCells` | 只读 |
| `MapDefinition` | 新增 `layout`（`MapLayoutKind.Arena/Maze`，默认 Arena）、`mazeLayout` | 只读 |
| `WaveSpawner` | 新增 `GetAlive(int)`（配合 `Alive` 遍历存活敌人） | 只读 |

## 3. 分工与文件边界

| 成员 | 任务 | 独占文件 |
| --- | --- | --- |
| `maze-core` | 迷宫生成、迷宫刷怪点、敌人网格寻路、调试跳关 | 新建 `Arena/MazeBuilder.cs`；修改 `Arena/ArenaBuilder.cs`、`Game/GameDirector.cs`、`Enemies/EnemyController.cs`、`Inputs/GameInput.cs`；`Maps/MazeGrid.cs` 仅新增成员 |
| `minimap` | 左上角实时小地图（迷雾 + 玩家 / 敌人 / 入口标记） | 新建 `UI/MinimapHud.cs`；修改 `UI/HudController.cs` |
| `leader` | 集成、用编辑器创建第 3 章资产并接线、Unity 验证 | `Assets/Data/Maps/*`、`Assets/Scenes/Arena.scene`、其余文件 |

**全员约束**：不操作 Tuanjie 编辑器（Leader 统一验证）；不 `git commit`；不改他人独占文件；不碰 `Assets/Data` 与 `Arena.scene`。

## 4. 第 3 章设计定案（集成验证后的最终值）

- 主题「幽影回廊」：暗紫雾 + 青绿霓虹描边，与第 1 章冰蓝、第 2 章赤橙区分。占位材质由代码按 `MazeLayout` 颜色创建。
- 网格 **25×25**、格 6 m（150 m 见方）、墙高 5 m；递归回溯 + **15%** 环路 + 5 个开阔房间（出生房 … Boss 房）。实测 327 个路面格，起点到入口 BFS 路径 46 格（约 276 m）。
- 刷怪点离玩家 **4~12 格**（Chebyshev）的路面格；5 波，第 5 波 Boss；第 3 章是末位地图，按既有规则 Boss 后不开入口、进入无尽尾段。
- 小地图：左上角 304 px 青绿边框 + 300 px 深色面板，北朝上，整图缩放；迷雾只显示玩家周围揭开过的格子，墙体随相邻路面揭开而显示；玩家箭头、敌人红点（仅已揭开区域）、入口琥珀菱形；第 1、2 章不显示。
- 调试：`N` = 跳到下一张地图（循环），`M` 保持跳地图 2。

### 集成阶段修掉的问题

1. 房间道具曾摆在穿过房间的路径格正中（出生房里的炸药桶把玩家顶住）→ 改为贴房间外墙摆放，格心线留给通道。
2. 小地图面板用了 UGUI `Outline`，对实心 Image 会整块盖成描边色 → 改为青绿边框 Image 做父物体、深色面板做子物体。
3. 小地图各图层枢轴在中心，网格按左下角原点生成，整体偏移半个面板画到屏幕外 → 图层枢轴改为左下角。
