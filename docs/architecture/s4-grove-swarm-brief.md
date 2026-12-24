# 冲刺 4 ·「幽影林苑」宽走廊林地迷宫 + 营地初始地图 + 天赋树 + 构筑与改装 — Swarm 协作简报

> Leader 维护。worker 开工前先读完本文件；与任务描述冲突时以任务描述为准，并在结果里说明。
> 基线提交：`cfb0d97`（冲刺 3 收尾）。第 3 章迷宫旧实现（Cube 墙 + 霓虹描边）是本次要替换的对象。

## 0. 工程事实（已核实，直接用）

- Tuanjie 1.11.3（2022.3.62t20 内核），URP，旧版 Input Manager。工作区 `D:\movit\RogueTPS`，唯一玩法场景 `Assets/Scenes/Arena.scene`（后缀 `.scene`）。
- `Game` 物体上挂 `GameDirector` / `HudController` / `WaveSpawner` / `ArenaBuilder`。`GameDirector.maps = [null(冰封科研站), Map_02_RedRuins, Map_03_ShadowMaze]`。
- 启动顺序：`GameDirector.Awake` → `arena.Build(map)` → `spawner.SetMap(map)` → `SpawnPlayer` → `RestoreFrom(RunState)` → `hud.Bind`。
- 迷宫数据：`MazeGrid.Current`（纯 C# 格子：`IsWalkable/IsRoom/CellToWorld/WorldToCell/NearestWalkable/NextWaypoint/HasClearLine/GetWalkableCells/TryGetRandomWalkable`）。敌人寻路在 `EnemyController.GetPathDirection`（BFS，0.35 s 重算）。刷怪点在 `ArenaBuilder.TryGetMazeSpawnPoint`。
- HUD 全部代码搭建（`HudController.BuildUi`，Canvas 1920×1080）。Tuanjie 1.11.3 下不要用内置精灵（查 `"Knob"` 会报 Error）。
- Player 预制体 `Assets/Game/Prefabs/Player.prefab` 右手 `LowerArm.R` 下挂着 14 把枪模型：`AK, GrenadeLauncher, Knife_1, Knife_2, Pistol, Revolver, Revolver_Small, RocketLauncher, ShortCannon, Shotgun, Shovel, SMG, Sniper, Sniper_2`（`CharacterVisual.WeaponNames` / `ShowOnlyWeapon(name)`）。
- 代码风格：中文 XML 注释、`sealed class`、`private readonly _camelCase`、显式类型、Allman 大括号；注释讲「为什么」。**不要留未使用的 using / 字段**（会出 warning）。
- 字体：TextMeshPro 默认 LiberationSans + NotoSansSC 回退，中文可直接用。

## 1. 离线编译（每个 worker 必做，提交结果前 0 error）

`Assembly-CSharp.csproj` 被 git 忽略、由编辑器再生。**新建的 .cs 文件要手动追加一行**到 `Assembly-CSharp.csproj` 的 `<Compile Include="Assets\Scripts\...cs" />` 列表（只追加，不改别的；文件不存在时不要加）。然后：

```powershell
$dn = "$env:USERPROFILE\.codely-cli\tmp\bin\unity-lsp-dotnet-10\dotnet.exe"
& $dn build Assembly-CSharp.csproj -nologo -v q 2>&1 | Select-String -Pattern 'error CS|warning CS' | Select-Object -First 40
```

- 看到 `0 个错误` 才算编译通过；`warning CS0108/CS0414/CS0169` 这类（隐藏成员、未使用字段）要修掉。
- **不要操作 Tuanjie 编辑器**（`tuanjie …` 命令一律不跑），编辑器由 Leader 统一验证；不 `git commit`；不改他人独占文件。

## 2. 分工与独占文件

| 成员 | 任务 | 独占文件（只能改这些） |
| --- | --- | --- |
| `maze-core` | 宽走廊迷宫、自然墙体、Boss 房与荆棘门、Boss 房刷怪、小地图 Boss 房标记 | `Arena/MazeBuilder.cs`、`Maps/MazeGrid.cs`、`Maps/MazeLayout.cs`、`Arena/ArenaBuilder.cs`、`Waves/WaveSpawner.cs`、`UI/MinimapHud.cs`、`Enemies/EnemyController.cs`、新建 `Arena/BossRoomGate.cs` |
| `progression` | 武器卡概率下调 / Buff 概率上调、武器改装等级、12+ 张新构筑卡、天赋接入、死亡回营地 | `Upgrades/*.cs`、`Player/PlayerWeapon.cs`、`Player/PlayerHealth.cs`、`Maps/RunState.cs`、`Game/GameDirector.cs` |
| `hub` | 初始地图「营地」：场景代码搭建、营门进关、武器架展示、天赋面板开关 | 新建 `Hub/HubDirector.cs`、`Hub/HubBuilder.cs`、`Hub/HubGate.cs`、`Hub/HubArmory.cs` |
| `talent` | 天赋树数据 / 存档 / 应用 + 代码搭建的天赋面板 + 输入键 | 新建 `Talents/TalentTree.cs`、`Talents/TalentTreePanel.cs`；`Inputs/GameInput.cs` |
| `weapon-ui` | 枪械 3D 预览（卡片 / 营地武器架）、改装等级外观、HUD 接入 | 新建 `UI/WeaponPreviewRig.cs`、`Characters/WeaponTierVisual.cs`；`UI/HudController.cs` |
| `leader` | Generator 生成新素材并导入为预制体、新建地图资产与 Hub 场景、编译 / 试玩验证、提交 | `Assets/Art/**`、`Assets/Game/Hub/**`、`Assets/Data/Maps/*`、`Assets/Scenes/*`、其余文件 |

所有路径相对 `Assets/Scripts/`。需要别人文件里的改动 → 发消息给 Leader，不要自己动手。

## 3. 跨成员接口契约（签名固定，先按契约写，Leader 集成）

### 3.1 `RogueTPS.Maps.MazeLayout`（maze-core 定义；Leader 建资产时按这些字段名填）

```csharp
[Header("尺寸（逻辑格数为奇数）")]
public int columns = 9;            // 逻辑格数（沿 X），奇数
public int rows = 9;               // 逻辑格数（沿 Z），奇数
[Tooltip("每个逻辑格占几个物理格：走廊净宽 = corridorWidth × cellSize")]
public int corridorWidth = 2;
[Tooltip("物理格边长（米）。墙体厚 1 格。")]
public float cellSize = 5.5f;
[Tooltip("墙体/植被的碰撞高度（米），也是隐形碰撞墙的高度")]
public float wallHeight = 6f;

[Header("生成")]
public int seed = 4401;            // 0 = 每局随机
[Range(0f, 0.6f)] public float braidRatio = 0.25f;
public int roomCount = 6;          // 含出生房、Boss 房
public int roomMinCells = 2;       // 战斗房间边长（逻辑格）
public int roomMaxCells = 3;
public int startRoomCells = 2;     // 出生房边长（逻辑格）
public int bossRoomCells = 2;      // Boss 房边长（逻辑格）

[Header("自然墙体（取代 Cube 墙）")]
public GameObject[] wallPrefabs;          // 树 / 岩石 / 灌木，随机取，每格摆 wallPropsPerCell 个
public GameObject[] wallEdgePrefabs;      // 可选：贴着路面一侧摆的矮灌木 / 发光植物
[Range(0.5f, 4f)] public float wallPropsPerCell = 2.2f;
public Vector2 wallPropScaleRange = new Vector2(0.85f, 1.25f);
[Tooltip("Boss 房入口的荆棘门预制体；留空时代码搭一个深色树篱块")]
public GameObject bossGatePrefab;
[Tooltip("Boss 房 / 出生房里的装饰（石柱、图腾等）")]
public GameObject[] roomPropPrefabs;
public int propsPerRoom = 4;

[Header("地面材质")]
public Material groundMaterial;          // 林地地面（Leader 提供新材质）
public Material roomFloorMaterial;       // 房间地面（Boss 房 / 出生房）
[Tooltip("地面材质为空时的占位色")]
public Color groundColor = new Color(0.16f, 0.20f, 0.14f, 1f);
public Color roomFloorColor = new Color(0.24f, 0.22f, 0.16f, 1f);

[Header("刷怪")]
public int minSpawnCells = 3;
public int maxSpawnCells = 12;
```

### 3.2 `MazeGrid` 新增（maze-core；保持已有签名不变，小地图 / 寻路只读）

```csharp
public RectInt BossRoom { get; }                 // 物理格范围；没有 Boss 房时 Width = Height = 0
public Vector3 BossRoomCenter { get; }           // Boss 房中心世界坐标（y = 0）
public IReadOnlyList<Vector2Int> BossEntrances { get; }  // Boss 房边界外第一格路面格（门的摆放位置）
public bool HasBossRoom => BossRoom.width > 0 && BossRoom.height > 0;
public bool IsBossRoom(int cx, int cz);
public bool IsBossRoomWorld(Vector3 world);
public Bounds BossRoomBounds { get; }            // 世界包围盒（x/z 按房间格范围，y 0..wallHeight）
```

### 3.3 `ArenaBuilder` 新增（maze-core）

```csharp
public bool IsMaze { get; }                      // 当前是否迷宫模式
public Vector3 BossSpawnPosition { get; }        // Boss 出生点：迷宫 = Boss 房中心；竞技场 = ExitPosition
```

### 3.4 `WaveSpawner`（maze-core）

- Boss 波的 Boss 固定刷在 `game.Arena.BossSpawnPosition`（朝出生房方向），并设置 `EnemyController.LeashBounds = grid.BossRoomBounds`（Boss 在玩家进房前不会离开房间）。
- 普通敌人不在 Boss 房里刷（`TryGetMazeSpawnPoint` 排除 `grid.IsBossRoom`）。
- `EnemyController` 新增 `Bounds? LeashBounds { get; set; }`：设置后每帧 Move 完把位置钳回包围盒（只在水平方向钳）。

### 3.5 `BossRoomGate`（maze-core，新建 `Arena/BossRoomGate.cs`）

MazeBuilder 在迷宫根节点上挂一个。行为：Boss 在场（`GameDirector.Instance.Spawner.BossAlive`）且玩家进入 `BossRoomBounds` → 在每个 `BossEntrances` 格生成荆棘门（预制体或代码树篱，带 BoxCollider，Default 层），同时把 Boss 的 `LeashBounds` 置空（Boss 开始追击）；Boss 死亡 → 销毁所有门。玩家没进房前不生成门（保证进得去）。

### 3.6 迷宫几何规则（maze-core）

- 逻辑迷宫用递归回溯生成在 `columns × rows`（奇数）上；再按 `corridorWidth` 放大到物理格：逻辑格占 `corridorWidth × corridorWidth` 物理格，逻辑墙占 1 物理格厚；外圈永远 1 物理格厚。物理格总数 = `columns * corridorWidth + (columns - 1) + 2`（例：9 × 2 → 28 格 → 154 m）。
- 墙格**不生成任何可见 Cube**。碰撞用合并后的隐形 BoxCollider（沿用现有按行/列合并逻辑，Renderer 关掉或直接 `new GameObject + BoxCollider`），高度 `wallHeight`。
- 每个墙格按 `wallPropsPerCell` 摆自然预制体（随机取 `wallPrefabs`，格内抖动、随机朝向、随机缩放、按渲染包围盒落地）。墙格若相邻路面格，再在朝路面那一侧摆 1 个 `wallEdgePrefabs`（可为空）。预制体自带碰撞体时保留即可（都在墙格内）。
- 房间：出生房（角落，`startRoomCells`）、Boss 房（离出生点 BFS 最远处，`bossRoomCells`，入口光柱放房间最远一格）、其余战斗房间。房间地面用 `roomFloorMaterial` 铺一层薄板；房间装饰只贴房间外沿摆（不堵路口、不压出生格/入口格）。
- 地面：整张迷宫一块厚板，材质 `groundMaterial`（为空用 `groundColor` 建 URP/Lit）。
- 出生点 / 入口：`playerSpawn` = 出生房中心，`exitPosition` = Boss 房内离入口最远的格中心。
- `MazeGrid` 用物理格登记；`StartCell/ExitCell` 为物理格。

### 3.7 `MinimapHud`（maze-core）

- 新增：Boss 房格子用紫红色 `BossRoomColor = (0.62, 0.18, 0.48)` 填色（揭开时显示），迷雾半径改为 3 物理格。
- 其余行为不变。

### 3.8 构筑与改装（progression）

**UpgradeEffect 新增**：`CritDamage, Splash, KillShockwave, LifeSteal, Shield, Thorns, Armor, HuntInstinct, Suppression, PelletPerMultishot, WeaponUpgrade`。

**UpgradeDefinition 新增**：`UpgradeDefinition Requires`（前置卡，null = 无）、`bool IsWeaponUpgrade`、`string UpgradeTargetWeaponName`。`AppliesTo` 不变。

**新卡（标题 / 描述 / 效果 / 数值 / 稀有度 / 上限 / 前置）**：

| 标题 | 描述 | Effect | Value | 稀有度 | MaxStacks | Requires |
| --- | --- | --- | --- | --- | --- | --- |
| 处决 | 暴击伤害 +50% | CritDamage | 0.5 | Rare | 2 | 致命瞄准 |
| 猎杀本能 | 击杀后 3 秒内暴击率 +15%，最多叠 3 层 | HuntInstinct | 0.15 | Rare | 1 | — |
| 疾风装填 | 射速 +25%，散布 −25% | FireRate（新：同时改散布） | 0.25 | Rare | 2 | — |
| 弹幕风暴 | 每层多重射击额外 +1 弹丸（霰弹 +2） | PelletPerMultishot | 1 | Epic | 1 | 多重射击 |
| 压制 | 连续命中同一敌人每次 +8% 伤害，最多 5 层，换目标重置 | Suppression | 0.08 | Epic | 1 | — |
| 高爆弹头 | 命中附带 2.5 m 溅射（35% 伤害） | Splash | 0.35 | Epic | 2 | — |
| 冲击波 | 击杀时对 4 m 内其他敌人造成 30% 武器伤害 | KillShockwave | 0.3 | Epic | 2 | — |
| 震荡弹 | 击退 +80% | Knockback（已有 KnockbackAdd） | 0.8 | Common | 3 | — |
| 嗜血 | 造成伤害的 6% 转化为生命 | LifeSteal | 0.06 | Rare | 3 | — |
| 能量护盾 | 护盾 +40，脱战 4 秒后每秒回复 10 点 | Shield | 40 | Epic | 2 | — |
| 荆棘 | 受伤时对 2.5 m 内最近的敌人造成 15 点伤害 | Thorns | 15 | Rare | 2 | — |
| 不屈 | 受到的伤害 −10% | Armor | 0.10 | Common | 3 | — |
| 枪林弹雨 | 射速 +25%，多重射击 +1 | FireRate + Multishot（组合卡：Value=0.25，另加 Multishot 1） | 0.25 | Epic | 1 | 多重射击 |
| 爆破专家 | 溅射范围 +1.5 m，溅射比例 +20% | Splash | 0.2（半径另 +1.5） | Epic | 1 | 高爆弹头 |
| 猎手终结 | 暴击率 +15%，暴击伤害 +50% | CritChance + CritDamage | 0.15 | Epic | 1 | 致命瞄准 |
| 不朽意志 | 护盾 +40，护盾回复延迟 −1 秒 | Shield | 40 | Epic | 1 | 能量护盾 |
| 狂血 | 吸血 +4%，击杀回血 +4 | LifeSteal + LifeOnKill | 0.04 | Epic | 1 | 嗜血 |

组合卡允许一张卡带多条效果：给 `UpgradeDefinition` 加 `SecondaryEffect/SecondaryValue`（默认 `Damage/0`，0 = 无）即可，`ApplyUpgrade` 两条都应用。

**武器改装卡（WeaponUpgrade）**：每把枪一张（`WeaponCatalog.CreateUpgradeCard(weapon)`），标题 `"{武器名} 改装"`，描述 `"当前武器升 1 级（Mk.II：伤害 +12%、射速 +6%）。每级都叠。最高 Mk.V"`。只在「玩家当前正拿着这把枪 且 等级 < 5」时进候选；换枪后别的枪的改装卡按同样规则出现。等级保存在 `GameDirector.GetWeaponLevel(name)` / `WeaponLevel`，每级给当前武器一层「等级修正」`WeaponModifiers{DamageAdd=0.12, FireRateAdd=0.06}`（`PlayerWeapon.SetLevelModifier(WeaponModifiers)`，数值模型按 基础 × (1+通用) × (1+专有) × (1+等级) 相乘；换枪时换成新枪的等级修正）。

**发牌规则**：`GameDirector.weaponCardChance = 0.3`（序列化）。每次发牌：随机数 < 0.3 → 候选含 **恰好 1 张**武器类卡（改装卡 : 换枪卡 = 3 : 1；改装卡不可用时才给换枪卡），其余为 Buff；否则 3 张全是 Buff。保留现有「全是武器卡重抽」兜底与重掷逻辑。`OfferFilter` 新增 `MaxWeaponCards`（-1 不限）、`WeaponUpgradeOnly`、`CurrentWeaponName`、`WeaponLevel`、`MaxWeaponLevel`。

**数值落点**：
- `WeaponModifiers` 新增 `CritDamageAdd, SplashRadiusAdd, SplashRatioAdd, PelletPerMultishotAdd, SpreadAdd(已有)`；`WeaponStatModel` 对应属性 `CritDamageMultiplier`（基础 2 × (1+加成)）、`SplashRadius/SplashRatio`（基础有溅射则相加，无溅射则用加成）、`PelletPerMultishot`。
- `PlayerWeapon`：暴击用 `Stats.CritDamageMultiplier`；溅射判定改为「基础有溅射 或 Stats.SplashRadius > 0」；吸血 / 冲击波 / 压制在 `FlushDirectEvents` / `HandleKill` / `PerTargetDamageMultiplier` 实现；猎杀本能通过 `ConditionalBuffs.HuntCritBonus` 加到 `EffectiveCritChance`。
- `PlayerHealth`：`Shield/MaxShield/ShieldRegenPerSecond/ShieldRegenDelay/Armor/ThornsDamage`，扣血先扣护盾；护盾归零后延迟再回复；荆棘在 `TakeDamage` 里找 2.5 m 内最近的 `EnemyHealth` 反伤。
- `ConditionalBuffs`：新增 `HuntStacks/HuntTimer/ShockwaveBonus/LifeStealRatio/Suppression` 计数器，并提供 `ExportState(out float[])/ImportState(float[])` 供 RunState 存档；瞬态（猎杀层数、狂热计时、压制计数）换图清零。
- `RunState`：新增 `WeaponLevels (Dictionary<string,int>)`、`ConditionalState (float[])`、`TalentsApplied (bool)`。

**GameDirector（progression）**：
- 新增：`int WeaponLevel`、`const int MaxWeaponLevel = 5`、`int GetWeaponLevel(string)`、`string CurrentWeaponTitle`（如 `突击步枪 Mk.III`，Mk.I 不显示后缀）、`void GrantWeaponLevels(int levels)`（天赋：开局当前武器 +N 级）、`void AddRerolls(int)`、`string RestartHint`（`"按 R 返回营地"` 当 `returnToHubOnDeath` 为 true，否则 `"按 R 重新开始"`）、`[SerializeField] bool returnToHubOnDeath = true`、`[SerializeField] string hubSceneName = "Hub"`。
- `Awake`：`SpawnPlayer` 之后、`RestoreFrom` 之前：`if (run == null || !run.TalentsApplied) { RogueTPS.Talents.ApplyTo(this); if (run != null) run.TalentsApplied = true; }`（`RogueTPS.Talents` 是 talent 成员提供的静态类，签名见 3.10；你只负责调用）。
- `OnPlayerDied`：`RogueTPS.Talents.AwardRun(MapIndex + 1, Wave)`；`Restart()`：`RunState.Reset()` 后，若 `returnToHubOnDeath && Application.CanStreamedLevelBeLoaded(hubSceneName)` → `SceneManager.LoadScene(hubSceneName)`，否则照旧重载当前场景。
- `ApplyUpgrade` 路由新增效果；`CaptureTo/RestoreFrom` 带上武器等级与条件状态。
- `RarityWeights`：`UpgradeCatalog.SetEpicWeightBonus(float bonus)`（天赋用，Epic 权重 +bonus），`ResetRarityBonuses()` 每局开始调用。

### 3.9 HUD（weapon-ui；progression 不碰 HudController）

- `GameDirector.RestartHint` 用于死亡面板文案；`_weaponNameText` 显示 `GameDirector.CurrentWeaponTitle`。
- 卡片：每张卡左侧或顶部嵌一个 3D 预览（`WeaponPreviewRig`），武器卡 / 改装卡显示对应枪模，Buff 卡显示该卡前置武器类别对应的枪（没有则不显示）。
- 改装卡描述由 `UpgradeDefinition.Description` 给出，HUD 不拼字符串。

### 3.10 天赋树（talent）

```csharp
namespace RogueTPS.Talents
{
    public static class TalentTree
    {
        public const int PointsPerBoss = 2;   // 每张地图到达即得分（见 AwardRun）
        public static int Points { get; }              // 可用点数
        public static int GetRank(string nodeId);
        public static bool CanSpend(string nodeId);    // 点数够、未满级、前置满足
        public static bool Spend(string nodeId);       // 扣点 + 存档，返回是否成功
        public static void AwardRun(int mapsReached, int wave); // 结算：mapsReached × 2 + wave / 5 点
        public static void ApplyTo(GameDirector game); // 开局把加成应用到本局（见下表）
        public static IReadOnlyList<TalentNode> Nodes { get; }
        public static event Action Changed;
        public static void ResetAll();                  // 清档（调试）
    }
    public sealed class TalentNode { Id, Branch(0 火力/1 生存/2 运气), Title, Description(int rank → string), MaxRank, RequiresId, MaxHealthAdd, ArmorAdd, MoveSpeedMult, DamageAdd, FireRateAdd, CritChanceAdd, ExtraRerolls, EpicWeightBonus, WeaponLevelBonus, StartingShield, StartWithRareWeapon }
}
```

**15 个节点**（每支 5 个，后置节点 Requires 前一个）：
- 火力：肌肉记忆（伤害 +5%/级，3）、快速扳机（射速 +4%/级，3）、鹰眼（暴击率 +3%/级，2）、武器大师（当前武器改装等级 +1，1）、军械库（开局随机 Rare 武器，1）。
- 生存：强健体魄（生命上限 +15/级，3）、厚甲（受伤 −4%/级，2）、轻步（移速 +3%/级，2）、先发护盾（开局护盾 30，1）、再生（护盾回复 +5/s，1）。
- 运气：天选之人（Epic 权重 +4/级，2）、幸运骰（重掷 +1/级，2）、寻宝者（换枪卡权重 ×1.3，1）、改装匠（改装卡权重 ×1.5，1）、大赢家（每张地图结算额外 +1 点，1）。

存档：`PlayerPrefs` 键 `roguetps.talents.v1`，JSON `{ "points": n, "ranks": { id: rank } }`。

`ApplyTo(game)` 用 `game.PlayerHealth.AddMaxHealth(add, true)`、`game.PlayerController.MoveSpeed *= m`、`game.PlayerWeapon.AddGeneralModifier(new WeaponModifiers{...})`、`game.AddRerolls(n)`、`UpgradeCatalog.SetEpicWeightBonus(b)`、`game.GrantWeaponLevels(n)`、`game.PlayerHealth.AddShield(n)`、开局 Rare 武器：`game.ApplyWeapon(随机 Rare)`（请给 GameDirector 一个公开方法 `ApplyWeapon(WeaponDefinition)`——由 progression 提供；若名字不同以 progression 的实现为准，集成时 Leader 对齐）。

### 3.11 营地（hub）

- 场景 `Assets/Scenes/Hub.scene` 由 Leader 新建并挂 `HubDirector`（序列化：`playerPrefab`、`cameraRig`、`groundMaterial`、`treePrefabs`、`gatePrefab`、`campfirePrefab`、`talentShrinePrefab`、`arenaSceneName="Arena"`）。没有 prefab 的项由 `HubBuilder` 用代码兜底（圆柱 / 方块 + URP/Lit 材质）。
- 布局：直径 ~60 m 的林间空地，四周两圈树（第 2 圈更密更大），中央营火（点光 + 粒子），北侧石门（`HubGate`，触发半径 3 m，提示「按 E 进入幽影林苑」），门旁两侧武器架（`HubArmory`：14 把枪分两排摆在木架上，缓慢自转），南侧天赋祭坛（走近提示「按 Tab 打开天赋树」）。
- `HubDirector.Awake`：搭环境、生成玩家（`playerPrefab`，出生在营火南 6 m，面向门）、`cameraRig.SetTarget`、`PlayerController.SetCamera`、`PlayerWeapon.SetAimCamera`；玩家可移动 / 跳跃，但不开火（`GameInput.GameplayEnabled` 保持 true，`HubDirector` 在 Update 里不屏蔽；枪口开火允许也无妨）。
- `HubDirector.Update`：`GameInput.ReadInteractPressed()` 且距门 ≤ 3 m → `RunState.Reset(); var run = RunState.Create(); run.MapIndex = 0; SceneManager.LoadScene(arenaSceneName)`；`GameInput.ReadTalentPanelPressed()` → `TalentTreePanel.Toggle()`，面板打开时 `GameInput.GameplayEnabled = false`、`Cursor.lockState = None`，关闭时恢复。
- 屏幕提示：`HubDirector` 自己搭一个小 Canvas（左下：「E 进入幽影林苑 · Tab 天赋树」，靠近门 / 祭坛时高亮对应行）。
- `TalentTreePanel.Initialize(Transform canvasRoot)`、`Toggle()`、`bool IsOpen`，面板标题「天赋树」，三分支横排，节点是方块按钮（可点 = 亮、已满 = 金边、前置未满足 = 灰），顶部显示可用点数，底部「重置天赋」按钮 +「关闭（Tab）」。
- 武器架展示用 `WeaponPreviewRig`：`WeaponPreviewRig.Create(Transform parent, Vector3 localPosition, float modelScale, string weaponName)` 返回组件，内部实例化 Player 预制体、只保留该枪模型、其余渲染器关闭，并每帧自转。预览用独立相机 + RenderTexture 的版本给卡片用：`WeaponPreviewRig.AttachToImage(RawImage target, string weaponName, int textureSize = 256)`。

### 3.12 输入（talent）

`GameInput` 新增：`ReadInteractPressed()`（E）、`ReadTalentPanelPressed()`（Tab）、对应 `OverrideInteract/OverrideTalentPanel`，并加进 `ClearOverride()`。

## 4. 全员约束

- 不操作 Tuanjie 编辑器；不 `git commit`；不改他人独占文件；不碰 `Assets/Data`、`Assets/Scenes`、`Assets/Art`。
- 新文件追加到 `Assembly-CSharp.csproj` 后离线编译到 0 error 再交付。
- 完成后在 swarm 任务里 `complete`，结果里写：改了哪些文件、新增的公开成员、离线编译结果、未验证项（需要编辑器才能验证的）。

## 5. 集成修正记录（Leader，最终实现以代码为准）

上面各节是开工时的契约。集成与试玩验证中发现以下几处需要偏离契约，已按下列方式落地：

1. **地图资产**：第 3 章最终资产为 `Map_03_Grove` / `MazeLayout_Grove` / `MapTheme_Grove` / `WaveTable_Grove`（标题「幽影林苑」），`GameDirector.maps[2]` 指向 `Map_03_Grove`；旧的 `*_ShadowMaze` 四个资产已无引用并删除。
2. **天赋应用顺序（3.8）**：`GameDirector.Awake` 改为先 `RestoreFrom(run)`，再在 `!run.TalentsApplied` 时调用 `TalentTree.ApplyTo(this)`。契约里「RestoreFrom 之前」会让存档把天赋加成（血量、武器等级、通用修正）全部覆盖回存档值。换枪 / 改装卡的权重倍数挂在 `GameDirector` 实例上、不进存档，因此每次 `Awake` 都按天赋等级重设一次，保证换图后仍生效。
3. **进关时的 RunState（3.11）**：`HubDirector.EnterArena` 创建的 `RunState` 预填 `MaxHealth / Health / Rerolls`，否则 Arena 里 `RestoreFrom` 会把玩家恢复成 0 血；`WeaponName` 留空，开局枪由默认值与天赋决定。
4. **输入语义（3.12）**：`GameInput.ReadInteractPressed / ReadTalentPanelPressed` 的 Override 路径改为「读后即清」，与真实键盘的按键沿一致，避免按住标志时面板每帧翻转。
5. **武器架预览（3.11）**：`HubDirector` 在搭建武器架前给 `WeaponPreviewRig.PlayerPrefabSource` 赋值；Hub 场景没有 `HudController`，不会有人兜底赋值。
6. **迷宫生成（3.6）**：`MazeBuilder.ExpandToPhysical` 补开了分隔带交叉格，否则房间中心会立着墙柱、玩家出生即穿地；出生格不可走时回退到房间内最近的可走格。
7. **构建顺序**：`EditorBuildSettings` 中 `Hub.scene` 排在第 0 位，打包后的游戏从营地启动，经营门进入关卡。
8. **改装卡描述（3.8）**：实现为不含具体等级的通用文案「当前武器升 1 级：每级伤害 +12%、射速 +6%，可叠加，最高 Mk.V」。契约里固定写「Mk.II」在武器已有等级时会误导。
9. **散布修正（3.8）**：`FireRate` 效果本身不再附带降散布；新增 `UpgradeEffect.Spread`，「疾风装填」以次效果（`Spread −0.25`）携带散布修正。否则「快速扳机」「枪林弹雨」会在描述之外额外获得降散布。
10. **`PlayerHealth.Damaged`（3.8）**：参数是护甲结算、护盾吸收之后实际扣除的生命（护盾全额吸收时为 0），每次受击都会触发；震屏等订阅方不依赖具体数值。
11. **已知限制**：`MazeBuilder` 在常规放置失败后的 Boss 房兜底不校验与出生房的重叠，只有极小的自定义布局（例如 3×3 逻辑格）才可能触发；`MazeLayout_Grove`（9×9）不会走到该分支。
12. **营地的准星、地图选择与调试键（3.11）**：营地自建 Canvas 上补了与竞技场同款的中心准星（面板打开时隐藏）；`M` 打开「选择地图」面板（`HubMapPanel`，列出 `HubDirector.selectableMaps`，顺序与竞技场 `GameDirector.maps` 一致），点击或按数字键选定后以该图新开一局，面板与天赋面板互斥；`N` 仍是进入下一张图（营地排在第 1 张图之前，所以是第 1 张）。`EnterArena(int mapIndex = 0)` 负责按目标地图新开一局。
