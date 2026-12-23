# RogueTPS 冲刺 3 试点「多地图流程（占位版）」验收报告

> 执行会话产出，2026-12-23。按《冲刺 3 试点执行任务》第 1 节顺序执行（Phase A 文档 → Phase B 步骤 S0、S1、S2、S3、S4、S5、S6、S7、S7b、S7c → Phase C 回归）。全程本地提交，**未推送远程**。

## 1. 文档落盘与开工前 HEAD

| 项 | 路径 / 哈希 |
|---|---|
| 开工前 HEAD | `e4db624`（冲刺 1 · 报告），开工前 `git status -sb` 仅 `## master`，无 stash、无远程 |
| 实施方案 | `docs/architecture/sprint3-pilot-map-plan.md`（附件 A 全文 + 第 3 节 R1～R11 合并 + 文末「主理人修订记录」） |
| 设计文档 | `design/gdd/map-progression-and-pilot-map.md`（附件 B 全文 + R10 合并 + 文末「主理人修订记录」） |
| 文档提交 | `e8c0195` |

开工前核对结论：HEAD 与任务书一致、工作区干净、无远程；Bridge（`tuanjie` 1.6.36）可用，编辑器停在 `Assets/Scenes/Arena.scene`，控制台 0 错误。

## 2. 每一步的提交、改动文件与验证

| 步骤 | 提交 | 改动文件 | 该步验证结果 |
|---|---|---|---|
| 文档 | `e8c0195` | `design/gdd/map-progression-and-pilot-map.md`、`docs/architecture/sprint3-pilot-map-plan.md` | 两份文档落盘，R1～R11 / R10 已合并 |
| S0 | `eead50e` | `Waves/WaveRow.cs`、`Waves/WaveSpawner.cs`、`Waves/WaveTable.cs` | 同步 `StartWave(1)` 后 `Pending = 4`、`GetPlannedCount(Swarm) = 4`；第 11 波蜂群 5 = 第 10 波 4 + 1；第 5 波 Boss 640 HP |
| S1 | `f9a86d9` | `Maps/MapDefinition.cs`(+meta)、`Maps/MapTheme.cs`(+meta)、`Maps.meta`、`Game/GameDirector.cs`、`Waves/WaveSpawner.cs` | 场景不配任何地图资产：A1 = `22 / 6 / 0.1 / 1 / 0 / 90 / 1.2 / 2.5`（AK / Rifle）、地图名「冰封科研站」、默认地图实例、第 1 波蜂群 20 HP、HUD 文案与现状一致 |
| S2 | `fd3b073` | `Enemies/EnemyBrainBase.cs`、`Enemies/RangedEnemyBrain.cs`、`Enemies/BomberEnemyBrain.cs`、`Waves/EnemyTypeConfig.cs`、`Waves/WaveSpawner.cs` | 预制体链：蜂群走地图预制体（`Enemy_Hazmat`），远程 / 重装 / Boss 仍走兜底数组；`healthMultiplier 1.25` → 第 1 波蜂群 25 HP；`damageMultiplier 2` → 近战 12（8 × 0.75 × 2）、远程弹丸 12（6 × 2） |
| S3 | `525b1a3` | `Maps/RunState.cs`(+meta)、`Game/GameDirector.cs`、`Player/PlayerWeapon.cs`、`Player/PlayerHealth.cs`、`Upgrades/WeaponStatModel.cs`、`Upgrades/ConditionalBuffs.cs` | 选 2 张卡、换枪、加休眠专有槽、扣血后 Capture → 重载：武器名、有效伤害 / 射速 / 暴击 / 弹丸、生命上限与当前、移速、重掷次数、两个条件加成值、休眠专有槽、`PropStats.KillsSinceLastDrop` 全部一致；击杀狂热计时归零、`timeScale = 1`、`GameplayEnabled = true` |
| S4 | `c52075d` | `Maps/MapExit.cs`(+meta)、`Game/GameDirector.cs`、`UI/HudController.cs`、`Audio/SfxPlayer.cs`、`Scenes/Arena.scene` | 清完第 5 波 → 选卡后入口生成（`MapExit` + 底座 + 8 块石块 + 光柱 + 粒子 + 点光，位置 (0,0,0)、半径 2.5 m）；0.4 s 时仍未激活、阶段仍为 `ExitOpen`；随后进入 `Transition`（`GameplayEnabled = false`、`timeScale = 1`）、淡出遮罩 alpha 0.60 / sortingOrder 20；新场景 `MapIndex = 1`、状态与切换前逐项一致、入口已随场景卸载；死亡后按 R → `MapIndex = 0`、`RunState` 已销毁、数值回到 A1 |
| S5 | `ce386be` | `Arena/ArenaBuilder.cs`、`Game/GameDirector.cs` | 主题覆盖后地面材质换成主题材质、雾色 `#E8B87A` / 密度 0.012、主光 `#FFD9A8` 强度 1.300 × 0.9 = 1.170；`Build` 前后玩法随机数序列不变（v2 = v3）；固定种子两次生成布局一致（`SpawnedCount` 215、第一块崖体坐标相同）；`Build(null)` 恢复场景原值 |
| S6 | `848c060` | `UI/HudController.cs`、`Game/GameDirector.cs` | 顶部第一行「冰封科研站 · 第 1 波」34 pt；进图横幅「第 2 张地图 · 冰封科研站」56 pt；Boss 波横幅「第 5 波 · Boss 来袭 · BOSS」56 pt；入口横幅 56 pt + 第二行「入口已开启 · 走进光柱前往下一张地图」28 pt 琥珀 `#FFB13B`；死亡面板「坚持到第 1 张地图 · 第 1 波 · 按 R 重新开始」34 pt；截图确认排版 |
| S7 | `81c5eca` | `Data/Maps/{Map_02_RedRuins,MapTheme_RedRuins,WaveTable_RedRuins}.asset`(+meta)、`Data.meta`、`Data/Maps.meta`、`Art/M02_RedRuins/Mat_Sand_Placeholder.mat`(+meta)、`Art.meta`、`Art/M02_RedRuins.meta`、`Characters/CharacterVisual.cs`、`Maps/MapDefinition.cs`、`Waves/WaveSpawner.cs`、`Scenes/Arena.scene` | 地图 2：标题「赤砂废墟」、Boss 名「赤砂巨像」、配表 `WaveTable_RedRuins`、地面 `Mat_Sand_Placeholder`、雾色 `#E8B87A`、玩家位置 (0, 0.10, 0)；第 1 波蜂群 30 HP、重装 220 HP；第 5 波 Boss 2600、第 10 波 Boss 3850；进图回血 40 → 70（上限 100）；占位染色生效（材质基色 × `#B3202A`） |
| S7b | `5639db9` | `Enemies/BossSummonOnce.cs`(+meta)、`Characters/CharacterVisual.cs`、`Waves/WaveSpawner.cs` | 地图 1 Boss 不挂组件、增援 0；地图 2 Boss 1320 HP（50.8%）不召唤、1280 HP（49.2%）恰好请求 3 只、第三次受击不再请求；`EnemiesRemaining` 13 → 16 |
| S7c | `eeeb336` | `UI/HudController.cs` | 三选一副标题 26 pt：普通波「冰封科研站 · 第 N 波结算」、Boss 波（地图 1）「冰封科研站 · Boss 已击破 · 选完开启入口」、Boss 波（末位地图）「赤砂废墟 · Boss 已击破」 |

Phase B 全部步骤编译通过后才提交；提交前每次都检查了 `git status --short`，字体资产出现改动时先 `git restore` 剔除。

## 3. 回归验证清单

### 3.1 附件 B 第七节「试点验收断言」（按本冲刺修订）

| 编号 | 结果 | 实测值与备注 |
|---|---|---|
| 1 | 通过 | 第 5 波清空后 `Upgrade → ExitOpen`，`Map == 1`，入口存在且 1.0 s 内不可触发（0.4 s 时 `IsActivated = false`、阶段仍为 `ExitOpen`） |
| 2 | 通过 | 进入入口后 `MapIndex == 1`、`Wave == 0`（Intro 结束后为 1）、`WaveSpawner.Table` 为 `WaveTable_RedRuins`、场地与主题一致、玩家位置 (0.00, 0.10, 0.00) |
| 3 | 通过 | 卡与层数、获得顺序、武器名、通用 / 专有修正（含休眠槽）、生命上限、重掷次数、`PropStats.KillsSinceLastDrop` 切换前后相等；血量 40/100 → 70/100（+ floor(100 × 0.3)），满血 125/125 时封顶不溢出 |
| 4 | 通过（入口路径的修复见第 7 节） | `KillFrenzyTimeLeft == 0`、`Time.timeScale == 1`、`GameInput.GameplayEnabled == true` |
| 5 | 通过 | 地图 2 第 1 波蜂群 30、重装 220；第 5 波 Boss `MaxHealth = 2600` |
| 6 | 通过 | 半血时 `SpawnReinforcements(Swarm, 3)` 恰好一次；清波前 `EnemiesRemaining` 含召唤物（13 → 16） |
| 7 | 通过 | 死亡面板「坚持到第 1 张地图 · 第 1 波 · 按 R 重新开始」；按 R 后 `Map == 1`、`Wave == 0`、保留项回到初始值 |

### 3.2 冲刺 0 / 1 旧项

| 编号 | 结果 | 实测值与备注 |
|---|---|---|
| A1 | 通过 | `22 / 6 / 0.1 / 1 / 0 / 90 / 1.2 / 2.5`，AK、Rifle |
| A2 | 通过 | 火力强化后 27.5，基础仍 22 |
| A3 | 通过 | 换 SMG 后 13.75、射速 13 |
| A4 | 通过 | 两张火力强化后 33 |
| A5 | 通过 | 0.25 / 2 / 4，换霰弹枪后三项不变；再 8 张致命瞄准 → 暴击率 1（钳制），基础暴击率仍 0.1 |
| A6 | 通过 | 手枪专有卡：持 AK 22（`HasExclusiveModifier(Pistol) = true`）；换手枪 50；换回 AK 22；再换手枪 50 |
| A7 | 通过 | 生命 25/100：`IsLowHealthActive = true`、38.50（22 × 1.25 × 1.4）；回满后 `false`、27.50 |
| A8 | 通过 | 击杀后 `IsKillFrenzyActive = true`、射速 8.10、剩余 2.88 s；计时归零后回到 6.00 |
| A9 | 通过 | Shotgun `12 / 4.5 / 5`；Sniper `120 / 0.1 / 4` |
| A10 | 通过 | 重掷成功，剩余 3 → 2，候选 3 张 |
| B2 | 通过 | 敌人 40 → 18、`Damaged` 1 次、`ShotHit` 1 次（22）、击退 2.48；桶 22 → 44 爆炸、`BarrelExplosions` +1；血包不触发 `ShotHit` |
| B5 | 通过 | 第一次 `Register` = true（Alive 3 → 4、剩余 3 → 4）、第二次 = false、击杀后回到 3 |
| B9 | 通过 | 同步 `StartWave(1)` 后 `Pending = 4`、`GetPlannedCount(Swarm) = 4`；第 1 波蜂群 20 HP、22 伤害 1 发击杀；第 5 波 Boss 640 HP |
| C3 | 通过 | 强制 `dropChance = 0`：8 杀掉 1、`PityDrops` 1、`KillsSinceLastDrop` 归零 |
| C4 | 通过 | 血量 50 拾取 → 75、`HealthPickupsCollected` +1；血量 90 拾取 → 100（触顶） |
| C5 | 通过 | 击杀 Boss（640 HP）后 `HealthPickupsDropped` +1 |
| G1 | 通过（按新流程更新预期） | 连续 5 波 `Fighting → Upgrade（3 张候选）`，第 5 波选卡后进入 `ExitOpen`（新流程不再直接回 Intro）；死亡后按 R 重开，数值回到 A1、Buff 0、重掷 3、`RunState` 已销毁 |
| G2 | 通过 | 23 张卡逐张选完，0 失败 |
| S1-18 | 部分符合 | 重建候选源（4 张通用 + 2 张霰弹专有）后：持霰弹枪 281/300、持手枪 0/300；冲刺 1 记录值是 238/300，差异原因见第 4 节第 10 条 |
| S1-19 | 通过 | 多重射击叠满后 0/100；`maxStacks: 1` 的专有卡选 1 次后 0/100 |
| S1-20 | 部分符合 | 重建候选源后专有卡占比 44.56%；冲刺 1 记录值 33.10%，差异原因同 S1-18 |
| S1-21 | 通过 | 正式卡池 300 次全部至少含 1 张非武器卡；`LastOfferRedrawCount` 0～3（上限 3）；纯武器卡池 14 张 → 抽 3 张且不死循环 |
| S1-22 | 通过 | 重掷成功；候选不含上一批、不含当前武器卡；剩余次数 3 → 2 |
| S1-23 | 通过 | 多重射击 2 层、专有卡 1 层；专有卡 `IsActive` 假 → 真 → 假 |
| S1-24 | 通过 | 换枪前生效、剩余 2.88 s；换枪后立即为假、剩余 0；加成值 0.35 不变；再次击杀重新触发 |
| S1-25 | 通过 | 开局「步枪 / 突击步枪」绿徽标 (0.36, 0.84, 0.48)；换霰弹枪「霰弹 / 霰弹枪」橙徽标 (1.00, 0.62, 0.18)；换狙击枪「狙击 / 狙击枪」紫徽标 (0.72, 0.42, 1.00) |

### 3.3 控制台与提交卫生

| 项 | 结果 | 备注 |
|---|---|---|
| 控制台 0 错误 0 警告 | 通过 | 每步验证后与 Phase C 结束时都清空并复查；中途出现过一次粒子报错（见第 4 节第 12 条），修复后复查为 0 |
| 字体资产未进入任何提交 | 通过 | `git log --oneline e4db624..HEAD -- "Assets/Codely/Fonts/NotoSansSC-Regular SDF.asset"` 输出为空；验证过程中该文件被编辑器改动过 2 次，均已 `git restore` |
| 未推送远程 | 通过 | 仓库未配置远程，全程只有本地提交 |

## 4. 与方案的偏差及原因

1. **MapTheme 的数据类提前到 S1 落地。** 附件 A 把 MapTheme 放在 S5，但 S1 的 `MapDefinition.theme` 字段需要这个类型才能编译。S1 只落数据类，ArenaBuilder 的接线（`Build(theme)` / `ApplyTheme` / `ApplyEnvironment`）仍按方案在 S5 完成。
2. **场景多写了一行 `reinforcementAliveBonus: 0`。** 任务只允许改 `GameDirector.maps`，但 Unity 保存场景时会把脚本里已存在、场景里缺失的序列化字段补写出来。该值等于脚本默认值，行为不变。
3. **ArenaBuilder 的主光用运行时查找兜底。** 附件 A 写的是新增 `[SerializeField] private Light sun`；为了不超出"只改 maps"的场景改动范围，字段保留，同时在为空时运行时找场景里的平行光。
4. **MapDefinition 增加了 `enemyTint` 字段。** D2 没有列这个字段，但任务书第 1 节要求占位版用 `CharacterVisual.tint` 换色，染色需要一个来源。默认白色，地图 1 零变化；资产接入后换成专属预制体时应改回白色。
5. **末位地图的 Boss 波副标题不写"选完开启入口"。** 末位地图清完 Boss 不开入口，写上会与实际流程矛盾，因此只显示「<地图名> · Boss 已击破」。
6. **入口光柱在明亮背景上偏白。** 光柱按 D4 用加法混合，材质基色是琥珀 `#FFB13B`（点光颜色与材质 `_BaseColor` 均已核对），但在明亮的雪地 / 天空背景上叠加后接近白色，琥珀色主要体现在光柱上段与点光。占位阶段保留，记录待资产阶段确认。
7. **屏幕边缘入口标记没有做。** 附件 B 2.1 标注为"可裁剪"、任务书 D9 标注为"可选项"，为保证 Phase C 回归与报告按时完成而放弃。
8. **MapTheme 没有 `halfSize` / `plazaRadius`。** 附件 B 1.1 提到这两个字段，附件 A D6 的字段清单里没有，按 D6 执行。
9. **环境光只写颜色和强度，不改 `ambientMode`。** 主题给了 `ambientIntensity > 0` 时才应用 `ambientSkyColor` 与强度，不切换环境光模式；场景当前是 Skybox 模式时该字段不会生效。占位主题没有用到环境光。
10. **S1-18 / S1-20 的候选源是重建的。** 冲刺 1 的测试候选源不在仓库里，无法逐字复现。我按"4 张通用 Common + 2 张霰弹专有 Common"重建，得到 281/300 与 44.56%，与记录的 238/300、33.10% 不同；差异来自同稀有度内专有卡的 ×2 权重（`ExclusiveWeightMultiplier`），原测试的专有卡稀有度或权重口径与我的重建不同。发牌代码本冲刺没有改动。
11. **BossSummonOnce 在致命一击时不召唤。** Boss 被一击打死时不再请求增援（尸体上不刷怪）。D8 只说"血量首次 ≤ 50%"，未规定死亡当帧的行为。
12. **中途出现过一次粒子报错并已修复。** 首次实现把 `velocityOverLifetime` 的三个轴设成了不同曲线模式，控制台报「Particle Velocity curves must all be in the same mode」；改为三个轴都用常量曲线后复查为 0 错误 0 警告。
13. **S4 的验证把场景 maps 临时设为两项（都是代码默认地图）。** 入口要开必须不是末位地图，而地图 2 资产要到 S7 才建。S4 提交时场景里是 `[null, null]`，S7 才把第 2 项换成 `Map_02_RedRuins`。

## 5. 资产接入前主理人需要知道的事项

**MapDefinition 最终字段**（`Assets/Scripts/Maps/MapDefinition.cs`）：`title`、`bossName`、五个造型槽 `swarmPrefab / heavyPrefab / rangedPrefab / bomberPrefab / bossPrefab`、`waveTable`、`waves`（默认 5）、`healthMultiplier`、`damageMultiplier`、`healOnEnter`（进图回血比例）、`bossSummonOnHalfHealth`、`theme`、`playerSpawn`、`exitPosition`、`exitPrefab`、`portalColor`、`enemyTint`；方法 `PrefabFor(EnemyKind)`、静态 `CreateDefaultIceStation()`。

**MapTheme 最终字段**（`Assets/Scripts/Maps/MapTheme.cs`）：`groundMaterial`、`cliffPrefabs` / `cliffRows`、`landmarkPrefabs`、`bigPropPrefabs` / `bigPropCount`、`coverPrefabs` / `coverCount`、`treePrefabs` / `treeCount`、`layoutSeed`、`skyboxMaterial`、`fogEnabled` / `fogMode` / `fogColor` / `fogDensity` / `fogStartDistance` / `fogEndDistance`、`ambientSkyColor` / `ambientIntensity`、`sunColor` / `sunIntensity` / `sunEuler`、`volumeProfile`。数组为空、数量 ≤ 0、材质 / 天空盒 / Volume 为空、强度 ≤ 0 的项一律保留场景原值；`layoutSeed` 总是覆盖（0 = 每局随机）。

**三个地图 2 资产与引用方式**
- `Assets/Data/Maps/Map_02_RedRuins.asset`（MapDefinition）：标题「赤砂废墟」、Boss 名「赤砂巨像」、`waves = 5`、`healOnEnter = 0.3`、`bossSummonOnHalfHealth = true`、`portalColor` 琥珀 `#FFB13B`、`enemyTint` 绯红 `#B3202A`、五个造型槽留空（走刷怪器兜底数组）。
- `Assets/Data/Maps/MapTheme_RedRuins.asset`（MapTheme）：地面占位材质、雾 `#E8B87A` / Exponential / 密度 0.012、主光 `#FFD9A8` / 强度 1.170（场景原值 1.300 × 0.9）、`layoutSeed = 2026`（美术验收后改回 0）；其余留空沿用场景。
- `Assets/Data/Maps/WaveTable_RedRuins.asset`（WaveTable）：10 行（5 正式 + 5 无尽尾段）、5 条 EnemyTypeConfig，`bossEveryWaves = 5`、`endlessSwarmPerWave = 2`、`waveScaleFromWave = 3`、`waveScaleMultiplier = 1.2`、`bossFollowsWaveScale = true`。
- 场景引用：`Assets/Scenes/Arena.scene` 的 `GameDirector.maps = [空, Map_02_RedRuins]`。第 1 项留空表示用代码默认的「冰封科研站」（`Map_01_IceStation` 资产没有建）。地图 2 是末位地图，Boss 波后不开入口，继续第 6 波起的无尽尾段。

**占位材质**：`Assets/Art/M02_RedRuins/Mat_Sand_Placeholder.mat`（URP Lit，基色 `#D9A066`）。

**入口生成代码**：`Assets/Scripts/Maps/MapExit.cs` 的 `MapExit.Create(position, color)`（石环底座 + 加法混合光柱 Ø3 m × 20 m + 40 颗上升粒子 + 点光，1.0 s 升起动画，水平距离 ≤ 2.5 m 触发）；由 `GameDirector.OpenExit()` 调用。地图配了 `exitPrefab` 时改用预制体，`MapExit` 只负责触发。

**生成模型接入时要替换的东西**
- 造型：把生成模型做成预制体后填进 `Map_02_RedRuins` 的五个造型槽（`PrefabFor(kind)` 是唯一登记点，`EnemyTypeConfig.prefab` 已在本冲刺删除）。
- 远程预制体：`RangedEnemyBrain` 的 `muzzleHeight` / `muzzleForward` 按体型设置，弹丸伤害 6 → 8 写在预制体上。
- 自爆预制体：`BomberEnemyBrain` 的爆炸伤害 25 → 30 写在预制体上。
- 占位染色：`enemyTint` 改回白色（换色必须替换预制体材质引用，不能只靠 PropertyBlock）。
- 预制体最低要求（组件、层、CharacterController 参数、材质需含 `_BaseColor`）见 `docs/architecture/sprint3-pilot-map-plan.md` 第七节。
- 本冲刺没有做 S8～S10，也没有做 `EnemyController.flying`；砂眼（悬浮）需要的无重力开关留给资产接入任务。

## 6. 未解决问题与新发现的 bug（只记录，不修）

1. **入口光柱在明亮背景上接近白色。** 加法混合叠加在明亮背景上会冲淡琥珀色（见第 4 节第 6 条）。若要更明确的琥珀色，需要主理人决定是否仍坚持加法混合，或降低光柱强度。
2. **HUD 顶部文字在明亮雪地上可读性一般。** 顶部第一行与横幅是白字无描边，在冰雪地图上对比度偏低；这是原有样式，本冲刺未改。
3. **`LoadNextMapForTest()` 可以带着死亡状态切图。** 测试钩子不检查玩家是否存活，恢复后新场景里玩家是死亡状态；正常流程走不到（入口只在 `ExitOpen` 阶段响应）。
4. **地图 2 的远程与自爆伤害和地图 1 相同。** 占位版共用预制体，`MapDefinition.damageMultiplier = 1` 且 Brain 字段在预制体上，任务书已说明"记录即可"。
5. **场景里的爆炸桶是运行时散布的模型，没有挂 `ExplosiveBarrel` 脚本。** 冲刺 1 报告第 5 节已记录；本冲刺回归 B2 时仍需用 Bridge 现建桶验证。
6. **地图 2 的占位染色偏暗。** 绯红 `#B3202A` 乘到共用预制体的材质基色上，敌人整体偏暗红；资产接入后由专属材质接管。
7. **环境光主题字段在 Skybox 模式下不生效。** `ambientSkyColor` 只在 `ambientIntensity > 0` 时写入，且不切换 `ambientMode`（见第 4 节第 9 条）。

## 7. 报告落盘后的补充（2026-12-23，提交 `e2311a0`）

### 7.1 修复：走进入口后玩法输入没有恢复

- **现象**：玩家走进光柱切到地图 2 后不能移动、不能开枪、不能转镜头。
- **原因**：`EnterExit` 过场期间把 `GameInput.GameplayEnabled` 置为 `false`，而它是静态值、不会随场景重载重置（`GameInput` 的重置只在 `SubsystemRegistration`，一局只跑一次）；新场景的 `GameDirector.Awake` 没有恢复它。按 R 重开不受影响，因为 `Restart()` 显式置回了 `true`。
- **为什么前面的验证没抓到**：S3 的跨图断言是在 `GameplayEnabled` 本来就是 `true` 的情况下做的；S4 / S7 的入口验证只断言了地图序号、状态和主题，没有验证玩家能否操作。
- **修复**：`GameDirector.Awake` 里统一 `GameInput.GameplayEnabled = true`，所有切图路径（入口、调试跳转、按 R）都覆盖。
- **验证**：真实走完地图 1 的 5 波 → 入口 → 地图 2 后，`gameplay = true`、`timeScale = 1`，玩家 0.7 秒内移动 5.76 m；控制台 0 错误。
- **报告更正**：第 3.1 节断言 4 当时的"通过"只覆盖了普通重载路径，入口路径是这次补验并修复的。

### 7.2 新增：M 键直接跳到地图 2（调试用）

- **按键**：`M`（`GameInput.ReadDebugJumpPressed()`；自动化测试走 `OverrideDebugJump`）。
- **行为**：`GameDirector.JumpToMapForDebug(1)` —— 保存本局状态、把地图下标设为 1（地图 2）、重载场景。卡、层数、武器、修正、生命上限与当前血量、重掷次数全部保留，进图按地图 2 的 `healOnEnter` 回血。
- **守卫**：玩家已死亡或正在切图（`Dead` / `Transition`）时不响应；已经在地图 2 时按下等于重开这一张。
- **验证**：地图 1 选一张卡后按 M → `MapIndex = 1`、标题「赤砂废墟」、武器与层数不变、有效伤害不变、`gameplay = true`，玩家 0.7 秒内移动 4.55 m；控制台 0 错误。
- **说明**：这个键在编辑器与打包版本里都生效（没有加 `UNITY_EDITOR` / `DEVELOPMENT_BUILD` 开关）。如果不想让它出现在正式版本里，在 `GameInput.ReadDebugJumpPressed()` 里加一行条件即可。
