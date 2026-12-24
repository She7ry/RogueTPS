# RogueTPS 玩法扩充总体开发规划（RTPS-DESIGN-004）

> - 文档编号：RTPS-DESIGN-004（接续 RTPS-DESIGN-002 武器与 Buff、RTPS-DESIGN-003 多地图进程）
> - 版本：v1.0（总体规划定稿，单项详细数值与接口在立项冲刺前再按 SOP 做规格细化）
> - 编写日期：2026-12-24
> - 代码基线：HEAD `8a2d67e`（冲刺 4 收尾：武器 UI 与选图面板字形）
> - 存放位置说明：按项目既有惯例放在 `design/gdd/`（纯设计文档目录）。**不要放进 `Assets/Data`**——该目录用于 ScriptableObject 等 Unity 资产，放 `.md` 会进入 Unity 导入与打包管线。
> - 关联文档：
>   - `design/gdd/weapon-class-and-buff-spec.md`（RTPS-DESIGN-002：6 类武器、通用/专有 Buff 四层数值模型）
>   - `design/gdd/map-progression-and-pilot-map.md`（RTPS-DESIGN-003：多地图推进、光柱入口、跨图保留规则）
>   - `docs/architecture/s4-grove-swarm-brief.md`（冲刺 4：营地、天赋树、林地迷宫、改装等级、17 张新构筑卡及集成修正记录）

## 0. 本文档怎么用（进度跟踪约定）

本文件是后续多个冲刺的**总纲与 backlog 母本**，不是一次性任务清单。后续开发遵守以下约定：

1. **状态字段**：每项玩法在详细章节头部和「三、玩法进度总表」里都有 `状态` 一栏，取值固定为：
   `未开始` → `规格细化`（正在写该冲刺 GDD / 接口契约）→ `开发中` → `待验收`（代码完成、离线编译过，待编辑器试玩验证）→ `已完成`（编辑器试玩与验收断言通过）。
2. **立项规则**：每次从路线图中挑一个或几个同梯队模块组成新冲刺时，先读对应条目的「前置依赖」「工程落点」「验收断言」，把该冲刺涉及的契约写进 `docs/architecture/sprintN-*-plan.md`（沿用现有冲刺计划格式），再把总表与条目状态改为 `开发中`。
3. **数值口径**：本文所有数值均为**建议初稿值**，正式写代码前必须在冲刺计划里按第九节「数值与平衡锚点」复核 DPS / TTK，并在验收记录里写明实际采用值。若实现偏离本文契约，在冲刺简报末尾追加「集成修正记录」（沿用冲刺 4 惯例），并回写本文对应条目。
4. **编译与编辑器纪律**：离线编译 0 error 是每次提交/交付的硬门槛；编辑器内验证、资产导入、场景接线由主理人或其指定的 Leader 统一执行（详见第九节 9.3）。

---

## 一、设计目标与核心判断

项目当前**骨架已经完整**：营地 Hub → 选图/进关 → 3 张不同形态地图（开阔竞技场 ×2 + 林地迷宫）→ 每图 5 波 + 光柱切图 → 末位无尽尾段，外加三选一构筑、重掷、武器 Mk 改装、局外天赋树。

现阶段的短板是**“架子大、内容薄、化学反应少”**：玩家每局主要是「边走边左键扫射 → 波末三选一堆数值 → 进光柱」。扩充内容围绕四个目标展开：

1. **构筑有流派质变**：让玩家每局都在追一个明确方向（如暴击处决流、元素反应流、双切枪流、召唤炮台流、近战剑气流、护盾反震流），而不是只堆伤害/射速。
2. **对手值得博弈**：敌人有职能分工与优先击杀目标，精英有词缀，Boss 有可读前摇、地面预警、可走位/冲刺躲避的技能与输出硬直窗口。
3. **操作本身能成长**：冲刺、精瞄、主动技能、武器超频改造，让玩家用手和走位也能拉开强度差距，而不仅是面板数字变大。
4. **长线有目标可追**：局内经济（晶币/宝箱/商人/洗练）与局外横向解锁（新枪、新卡、角色、规则变体）双循环，避免几局点满天赋后失去动力。

**五条总设计原则（所有新玩法都必须遵守）**：

- **先地基后上层**：冲刺（C1）与主动装备槽（B5）是弹幕、Boss 技能、新敌人、身法流的前置，不后置。
- **优先机制与联动，而非纯数值加卡**：新增卡牌尽量带条件、触发或动作变化，并挂到统一事件/钩子上，避免互相直接覆写字段。
- **所有持续/触发伤害随武器成长**：手雷、元素 DoT、反应、反伤、召唤物等一律按「当前武器伤害或 DPS 的百分比」结算，不用固定值（现有「荆棘固定 15 点」是反面教材）。
- **跨图与切场景状态一律走 `RunState`**：本项目切图、回营地、挑战房进出均依赖场景重载 + `RunState` 恢复，新增局内状态不得只存在内存组件字段里。
- **每个模块可独立开关与验收**：概率、开关参数优先做成 `[SerializeField]` 或配置表字段（如 `weaponCardChance` 一样可调），并提供 `ForceOfferForTest` / `GameInput.Override*` 测试通道。

---

## 二、现状体检与代码基线（截至 `8a2d67e`，已逐项核实代码）

### 2.1 当前已实现内容

| 维度 | 现状 |
|---|---|
| 场景与流程 | `Hub.scene`（营地，BuildSettings 第 0 位）↔ `Arena.scene`（唯一战斗场景，内部分别构建 3 张地图）。默认死亡后按 R 回营地（`returnToHubOnDeath = true`）。 |
| 地图 | 地图 1 冰封科研站（竞技场，代码默认 `null` 槽）、地图 2 赤砂废墟（竞技场，`Map_02_RedRuins`）、地图 3 幽影林苑（宽走廊林地迷宫 `Map_03_Grove` + Boss 房荆棘门 `BossRoomGate` + 小地图迷雾标记）。每图 5 波，第 5 波 Boss；非末位图 Boss 后先三选一，再开中心广场光柱（1.0s 升起动画，水平距离 ≤ 2.5 m 触发，`GameDirector.OpenExit/EnterExit`）；末位图 Boss 后进入无尽尾段。营地按 `M` 打开 `HubMapPanel` 可选任一张图作为本局起点。 |
| 玩家操作 | `WASD` 移动（基础 6.5 m/s）、`Space` 单跳（1.5 m 高，重力 -24）、`鼠标左键` 射击（准星固定屏幕中心，子弹从枪口飞向屏幕中心射线命中点，角色朝准星瞄准点转身）。**无冲刺、无右键 ADS、无弹匣换弹、无主动技能**。活着时 `R` 键空闲（仅 Dead 阶段响应重开）。 |
| 武器 | 14 把枪分 6 类（`WeaponType`）：步枪 AK/SMG、手枪 Pistol/Revolver_Small/Revolver、霰弹 Shotgun/ShortCannon、近战 Knife_1/Knife_2/Shovel、狙击 Sniper/Sniper_2、爆炸 GrenadeLauncher/RocketLauncher。支持弹丸数、散布、溅射半径/比例、穿透数、近战命中数、击退。身上有且只有 1 把枪，选武器卡直接 `ApplyBase` 替换。 |
| 构筑卡池 | `UpgradeCatalog.BuildAll()` 当前共 **26 张 Buff 卡 + 14 张武器卡 + 14 张改装卡 = 54 张**。26 张 Buff 卡：9 张冲刺 1 基础/条件卡 + 17 张冲刺 4 新卡（含 `Requires` 前置卡与 `SecondaryEffect/SecondaryValue` 组合卡）。**这 26 张全部是 `Scope = General`（通用卡），专有卡 0 张。** 稀有度 Common/Rare/Epic（权重 60/30/10，Epic 可被天赋加权）。重掷每局默认 3 次（`rerollsPerRun = 3`），**目前只能鼠标点「重掷」按钮**，无键盘快捷键。 |
| 改装与发牌 | 武器改装 Mk.I~V（`MaxWeaponLevel = 5`，每级 `DamageAdd = 0.12`、`FireRateAdd = 0.06` 的 `WeaponModifiers` 乘区，外观有 `WeaponTierVisual` 变化）。`weaponCardChance = 0.3`：30% 概率该批含恰好 1 张武器类卡（其中改装 : 换枪 = 3 : 1），否则 3 张全 Buff；专有卡同稀有度权重 ×2。 |
| 敌人与 Boss | 5 种 `EnemyKind`：Swarm 蜂群、Heavy 重装、Ranged 远程、Bomber 自爆、Boss。3 张地图的波次构成同构（第 1~4 波依次引入蜂群→重装→远程+自爆，第 5 波 Boss + 少量护卫）。近战是贴身距离判定 `PlayerHealth.TakeDamage(attackDamage)`；远程发 `EnemyProjectile`；自爆范围伤害。Boss 仅有近战追击 + 地图 2/3 挂 `BossSummonOnce`（血量首次 ≤ 50% 白闪咆哮并 `SpawnReinforcements(Swarm, 3)`，仅一次），地图 1 Boss 无召唤。`EnemyAffix` 未实现。 |
| 掉落与场景物 | 血包 `HealthPickup`（掉率 0.20，8 杀保底，Boss 必掉，回 25 HP）、爆炸桶 `ExplosiveBarrel`（场景由 `ArenaBuilder` 生成）。无局内货币、无宝箱、无商店、无地上武器掉落。 |
| 局外成长与营地 | 天赋树 `TalentTree`（3 分支 15 节点，共 **26 个 rank**，`Spend` 每升 1 级固定扣 **1 点**，`AwardRun` 仅在一局死亡 `OnPlayerDied` 时调用：`mapsReached × 2（+大赢家） + wave / 5` 点）。`PlayerPrefs` 键 `roguetps.talents.v1` 存 JSON。营地 `HubDirector` 有营门 `HubGate`（按 E 进第 1 图）、`HubArmory` 武器架（14 把枪纯展示自转，**不可交互**）、天赋祭坛（Tab 开 `TalentTreePanel`）、`HubMapPanel`（按 M 选起点图）。 |

### 2.2 六个关键缺口与代码证据

| # | 缺口 | 代码证据与影响 |
|---|---|---|
| 1 | **专有 Buff 框架齐全，但卡池 0 张专有卡** | `WeaponStatModel.AddExclusive/HasExclusive`、`PlayerWeapon.AddExclusiveModifier`（换枪休眠/恢复）、`OfferFilter` 未持该类枪时过滤专有卡、`HudController` 专有标签/类别色/休眠图标（约 L369~414、L593）、`UpgradeCatalog` 专有权重 ×2（L324）全部已实现；但 `UpgradeCatalog.BuildAll()`（L335~400）没有任何 `UpgradeDefinition.Exclusive(...)` 或 `scope: UpgradeScope.Exclusive` 调用。`PlayerWeapon.cs:54` 与 `:146` 仍留有「冲刺 2 的贯穿弹/持续压制卡到来时」注释，说明冲刺 2 的机制专有卡被跳过未入池。爆炸类（2 把发射器）也无专有卡。 |
| 2 | **动作维度单薄，跳跃缺乏玩法回报** | `GameInput` 只有移动/视角/左键火/跳/1-3 选卡/R 重开/M/N 调试跳图/E 交互/数字键/Tab 天赋。无冲刺、无右键输入、无技能键。`PlayerController` 仅单跳（`jumpHeight = 1.5f`），而所有地图地面基本为平地、高处无奖励，跳跃主要用于躲贴身近战。 |
| 3 | **敌人战术分工少，Boss 无主动技能，词缀未做** | 见 2.1「敌人与 Boss」。GDD-002 第七节的「裂地冲撞、召唤蜂群循环、迅捷/装甲/分裂/易爆词缀」均未落地。敌人血量随波次增长（地图 2 重装第 5 波 280、Boss 2600），但行为变化少。 |
| 4 | **构筑缺乏化学反应，双持/双修难以成立** | 26 张 Buff 全通用，多为线性加数值；玩家身上同时只持 1 把枪，换枪即替换旧枪，因此即使底层有“专有换枪休眠”，实战也很难主副手轮换。改装 Mk 等级只加伤害/射速。无超频形态改造、无元素异常、无羁绊/进化配方、无诅咒权衡卡。 |
| 5 | **局内零经济零交互，分支与无尽单调** | `WaveTable.GetRow`（L55~80）超出最后一行后只克隆最后一行并按 `(wave - last.wave) * endlessSwarmPerWave` 给蜂群加数量（默认每波 +2），其他怪数量不变；成长仅靠 `healthPerWave` 线性加血与体型系数。玩家构筑近似乘积增长，无尽很快变成纯割草或极端数值对撞。`HubArmory` 纯模型展示。 |
| 6 | **局外天赋极浅、无解锁目标，且有撤退结算缺口** | 26 rank 共需 26 点，全为数值或单点开初始枪/权重（无新武器/新卡解锁），熟练后约 4～6 局全部点满，之后 `AwardRun` 给的天赋点花不出去。且 `AwardRun` 仅在 `OnPlayerDied` 调用，中途主动退出/关游戏不会结算本局已获得的天赋点。 |

> **平衡提醒（贯穿全文）**：`UpgradeEffect.Thorns` 当前实现为固定数值反伤（卡面「15 点」），后期对 200+ HP 重装、2600 HP Boss 收益趋近于零。后续所有新触发型伤害默认绑定 `PlayerWeapon.EffectiveDamage`（或 `Stats.Damage`）的百分比，或提供独立等级/稀有度缩放乘区；如保留固定基础值，需附带随地图/波次或武器伤害的成长项。

### 2.3 已核实的可复用公开接口速查表（写代码前先看这里）

以下签名均在当前代码中直接核实，优先复用这些钩子，**尽量少改 `PlayerWeapon.Fire` 核心循环**：

| 所属类 | 成员签名 | 用途与注意事项 |
|---|---|---|
| `PlayerWeapon` | `event Action ShotFired` | 每扣一次扳机触发一次（多弹丸也只触发一次）。适合「射击触发」类被动、开火计数。 |
| `PlayerWeapon` | `event Action<IDamageable, float, bool> ShotHit` | **每次开火、每个被直接命中的 `IDamageable` 只触发一次**；参数 = `(目标, 本次开火对该目标的直击合计伤害, 是否发生过暴击)`。溅射目标、打墙、打血包不触发。适合压制、元素附加、命中特效（霰弹多弹丸同帧不会重复叠层！）。 |
| `PlayerWeapon` | `event Action EnemyKilled` / `event Action WeaponSwapped` | 击杀事件（注意：`EnemyKilled` 无参，若需击杀位置/目标位置做范围效果，订阅 `EnemyHealth.Died` 或扩展事件时注明）/ 换枪完成事件（开局 `ApplyBase` 初始化不触发，`ApplyBase(weapon, notifySwap: false)` 可抑制）。 |
| `PlayerWeapon` | `Func<EnemyHealth, float> PerTargetDamageMultiplier` | 按目标伤害倍率钩子（null 或返回 1 表示不改）。**注意是单个委托字段而非多播 event 链**：多个系统都要挂时，务必用一个聚合器方法统一计算各系统倍率乘积赋给它，不要直接互相覆盖赋值！ |
| `PlayerWeapon` | `EffectiveDamage / EffectiveFireRate / EffectiveCritChance / EffectiveCritMultiplier / EffectiveMultishot / EffectivePelletCount / EffectiveRange / EffectiveSpreadDegrees / EffectiveKnockbackImpulse` | 已含通用/专有/等级/条件乘区的实时属性，供技能、手雷、召唤物、进化特效读取缩放基准。 |
| `PlayerWeapon` | `ApplyBase(WeaponDefinition weapon, bool notifySwap = true)` / `AddGeneralModifier(WeaponModifiers)` / `AddExclusiveModifier(WeaponType, WeaponModifiers)` / `SetLevelModifier(WeaponModifiers)` / `ExportModifiers(...)` / `ImportModifiers(...)` | 换枪与四层修正入口（基础 × (1+通用) × (1+专有) × (1+等级) × 条件倍率）。 |
| `EnemyHealth` | `event Action<EnemyHealth> Died` / `event Action<EnemyHealth, float> Damaged` / `TakeDamage(float amount, Vector3 hitPoint)` / `SetMaxHealth(float)` / `Kill()` | `Damaged` 参数为实际本次扣血量（受击前剩余血上限保护见 `EnemyHealth` 实现），`TakeDamage` 返回实际扣掉的生命。`Died` 在 `Destroy(gameObject, 3f)` 前同步触发，死亡特效位置可取 `enemy.transform.position`。 |
| `PlayerHealth` | `Damaged` 事件（参数为护甲与护盾结算后实际扣掉的 HP，护盾全吸收时为 0，每次受击触发）、`AddMaxHealth`、`AddShield`、`MaxHealth/Health/MaxShield/Shield/Armor/ThornsDamage` | 荆棘、护盾联动、背水一战、冲刺无敌帧（可在 `PlayerHealth` 加 `InvulnerableTimer` 短路扣血）挂这里。 |
| `WaveSpawner` | `Pending` / `Alive` / `IsWaveCleared` / `CurrentWave` / `IsBossWave` / `BossAlive` | 清波判定：`IsWaveCleared` 要求 `_running && Pending == 0 && _alive.Count == 0`。**任何召唤怪、分裂子体、增援都必须走 `SpawnReinforcements` 或 `Register` 进入刷怪器账本**，否则会出现波次已判清但场上有活怪、或永远无法清波。 |
| `WaveSpawner` | `SpawnReinforcements(EnemyKind kind, int count)` 返回 `int`、`Register(EnemyHealth enemy, EnemyKind fallbackKind = EnemyKind.Swarm)` 返回 `bool` | 手动召唤、Boss 召唤、词缀「分裂」子体注册通道。 |
| `GameDirector` | `Phase CurrentPhase`（现有枚举值：`Intro / Fighting / Upgrade / Dead / ExitOpen（光柱已开待进入） / Transition（切图淡出中）`；E2-0 拟新增 `Breather`）、`Wave`、`MapIndex`、`MapCount`、`IsLastMap`、`EnemiesRemaining`、`CurrentWeaponName`、`WeaponLevel` | 流程状态查询；所有新输入判断前先检查 `GameInput.GameplayEnabled` 与 `CurrentPhase`。 |
| `GameDirector` | `ChooseUpgrade(int)`、`RerollUpgrades()`、`ForceOfferForTest(IReadOnlyList<UpgradeDefinition>)`、`ApplyWeapon(WeaponDefinition)`、`GrantWeaponLevels(int)`、`AddRerolls(int)`、`GetStacks(UpgradeDefinition)`、`AcquiredBuffs` | 选卡/重掷/指定发牌测试/换枪/改装等级操作。`ForceOfferForTest` 是自动化验证新卡入池与发牌过滤的利器。 |
| `GameDirector` | `CaptureTo(RunState)`（L864）/ `RestoreFrom(RunState)`（L907）、`OpenExit()`（L979）、`EnterExit()`（L1008）、`JumpToMapForDebug(int)`（L1048） | 跨图快照与恢复、光柱开启/进入、调试跳图入口。新增跨图字段必须同步加进 `CaptureTo` 与 `RestoreFrom`。 |
| `RunState` | `Create()` / `Reset()`；字段：`MapIndex, WeaponName, General, Exclusive, BuffOrder, Stacks, MaxHealth, Health, MoveSpeed, Rerolls, LowHealthDamageBonus, KillFrenzyBonus, WeaponLevels, ConditionalState, TalentsApplied, MaxShield, Shield, ShieldRegenPerSecond, ShieldRegenDelay, Armor, ThornsDamage` | `DontDestroyOnLoad` 单例。**关键约束**：`BuffOrder` 与 `Stacks` 用 `UpgradeDefinition` **对象引用**做 key（依赖 `UpgradeCatalog.All` 里的静态单例实例，不随场景销毁）。因此所有新卡（专有卡、进化卡、诅咒卡、角色专属卡）**必须先创建为 `UpgradeCatalog` 静态持有的稳定实例并注册进目录**，绝不能在运行中每次 `new` 临时实例塞进卡池，否则切图后字典引用对不上、层数与 Buff 丢失！ |
| `GameInput` | `GameplayEnabled`、`OverrideEnabled` 与 `Override*` 系列、`ClearOverride()`、`[RuntimeInitializeOnLoadMethod] ResetStatics()` | 旧版 Input Manager。**新增任何按键读取方法时，必须同步添加对应 `OverrideXxx` 属性、在 `ClearOverride()` 里重置、保持「读一次即清」的按键沿语义**（参考 `ReadInteractPressed` 实现），否则自动化测试无法注入输入或会出现按住连触发 bug。 |
| 代码内 UI | `TalentTreePanel`、`HubMapPanel`、`HudController` | HUD 全部纯代码 UGUI（1920×1080 `ScaleWithScreenSize` Canvas）。中文用 TMP LiberationSans + NotoSansSC 回退；**Tuanjie 1.11.3 下禁止 `Resources.GetBuiltinResource` 查 `"Knob"` 等内置精灵（会报错）**；面板开关时处理 `Cursor.lockState`、`GameInput.GameplayEnabled` 与 `timeScale`。 |

---

## 三、玩法进度总表（6 大类，共 28 项）

> 每次立项或完成验收后更新本表「状态」列与详细条目头部状态。成本估算：S = 小（约 1～2 天量级代码），M = 中（约 3～5 天量级），L = 大（需较多新资产/复杂 UI/战斗系统重构）。编号为本规划稳定编号，后续沟通与 commit message 可直接引用（如 `feat(C1): 冲刺闪避`）。

| 编号 | 玩法名称 | 借鉴来源 | 梯队 | 成本 | 前置依赖 | 状态 |
|---|---|---|---|---|---|---|
| A1 | 专有 Buff 卡补齐入池（含爆炸专有扩充） | GDD-002 欠账 + 枪火铭刻 | 第 1 梯队 | S～M | 无 | 未开始 |
| A2 | 重掷键盘快捷键 + 卡池流派软定向 | 射击肉鸽发牌手感 / Dead Cells 软加权 | 第 1 梯队 | S | 无 | 未开始 |
| A3 | 营地武器架交互 + 靶场试枪 | 枪火工坊 / 枪匠试枪场 | 第 1 梯队 | S～M | 无 | 未开始 |
| B1 | 元素异常与双元素反应 | 枪火重生三元素（火/毒/雷改火/冰/雷） | 第 2 梯队 | M | A2（可选同批） | 未开始 |
| B2 | 双武器槽 + 快速切枪 + 双子共鸣 | 枪火双子铭文 / 双武器切换 | 第 3 梯队 | M | A1（专有休眠价值放大） | 未开始 |
| B3 | 双卡进化 / 流派配方合成 | 吸血鬼超武 / Ball x Pit 进化 / Hades 双重祝福 | 第 2 梯队 | M | 前置卡与机制卡已入池（建议 A1 后） | 未开始 |
| B4 | 灵佑式「核心异能」开局三选一 | 枪火重生灵佑 | 第 2 梯队 | S～M | C1（部分灵佑选项用到冲刺时做兼容） | 未开始 |
| B5 | 主动技能 / 装备槽 | RoR2 Equipment / 枪火主动技 | 第 1 梯队 | M | 无（键位按第九节表） | 未开始 |
| B6 | 召唤与炮台流派 | 幸存者召唤流 / 械灵构筑 | 第 3～4 梯队 | M | B5（炮台实现可复用） | 未开始 |
| C1 | 冲刺闪避 + 冲刺构筑流 | RoR2 / Returnal / Roboquest / Deadlink | 第 1 梯队 | S～M | 无 | 未开始 |
| C2 | 右键精瞄（ADS）+ 弱点爆头 | TPS 射击基本功 | 第 3 梯队 | S～M | 无（键位冲突见第九节） | 未开始 |
| C3 | 弹匣与换弹机制（可选深化） | 传统射击弹匣构筑 | 第 4 梯队（评审后定） | M | 无（键位 R 与重开按 Phase 隔离） | 未开始（待评审） |
| C4 | 武器「超频改造」三选一 | 哈迪斯之锤 / DRG: Survivor 超频 | 第 4 梯队 | M～L | Mk 改装系统（已存在） | 未开始 |
| D1 | 精英词缀系统落地（含光环/护盾） | 枪火精英 / RoR2 精英 + GDD-002 第七节 | 第 2 梯队 | M | 无 | 未开始 |
| D2 | 新战术敌人角色（盾卫/狙击红线/冲锋） | 射击肉鸽敌人职能分工 | 第 4 梯队 | M | C1（玩家有冲刺后体验最佳） | 未开始 |
| D3 | Boss 多技能轮盘 + 阶段狂暴 | 哈迪斯 / Returnal / 枪火 Boss | 第 2 梯队 | M～L | **强烈依赖 C1**（弹幕/冲撞需冲刺躲） | 未开始 |
| D4 | 波次目标多样化（占点/生存/斩首） | RoR2 传送门充能 / 战术目标 | 第 4 梯队 | M | D1（斩首波配精英最佳） | 未开始 |
| E1 | 局内货币「晶币」+ 磁吸拾取 | 枪火铜钱 / RoR2 金币 | 第 3 梯队 | S | 无 | 未开始 |
| E2 | 场景宝箱 + 行脚商 + 工匠洗练 | 枪火行脚商/工匠 / RoR2 打印机/拆解器 | 第 3 梯队 | M | E1（晶币）+ 较深的奖励池 | 未开始 |
| E3 | 分支光柱二选一 + 门上奖励预告 | 哈迪斯路线 DAG / 枪火路线 | 第 3 梯队 | M | 无（建议 E1/E2 奖励池就位后做） | 未开始 |
| E4 | 藏宝室特殊挑战房（4 种规则） | 枪火藏宝室 / Dead Cells 限时门/诅咒箱 | 第 3 梯队 | M | E1、B3 或高阶奖励作为房奖 | 未开始 |
| E5 | 环境交互与隐藏要素（元素桶/裂缝墙/弹跳垫） | 场景机关 / 隐藏房探索 | 第 3 梯队 | S～M | B1（冰桶冻结若走元素系统）或独立减速 | 未开始 |
| F1 | 横向解锁池（武器/卡牌/装备成就解锁） | RoR2 挑战解锁 / Dead Cells 图纸 | 第 4 梯队 | M | 有足量可解锁内容池（B/C 扩充后） | 未开始 |
| F2 | 惩罚契约 Heat + 神器/规则变体试炼 | 哈迪斯 Heat / RoR2 神器 / 枪火每日试炼 | 第 4 梯队 | M | 多项基础模块（词条按模块逐步解锁） | 未开始 |
| F3 | 诅咒卡 / 月相卡（高风险高回报） | RoR2 月球物品 / 枪火诅咒秘卷 / Hades 混沌 | 第 4 梯队（F2 后或同批） | S～M | 洗练回收通道（E2）体验更佳 | 未开始 |
| F4 | 多角色 / 战术原型 + 专属觉醒池 | 枪火英雄 / RoR2 幸存者 / Ball x Pit 角色 | 第 4 梯队 | M～L | B5 主动技能、A1/B 扩充卡池 | 未开始 |
| F5 | 无尽回廊深化（词条轮替/多 Boss/里程碑） | RoR2 无尽/模拟器 / 枪火无尽 | 第 4 梯队 | S～M | D1 词缀、D3 多 Boss 技能组 | 未开始 |
| F6 | 局末结算回顾 + 图鉴收藏 + 主动撤退 | RoR2 结算与图鉴 / Hades 图鉴 | 第 4 梯队（建议提前穿插） | S～M | 无（统计字段随模块开发同步埋点） | 未开始 |

---

## 四、竞品机制参考库（外部搜集结果与出处）

以下机制摘自各标杆游戏的公开资料与 wiki，作为各项设计的参照原型（具体数值不照搬，按本项目的 TTK 与操作节奏重新标定）：

| 对标游戏 | 已核实的核心机制摘要 | 来源 |
|---|---|---|
| **枪火重生 Gunfire Reborn** | ① 灵佑：开局/轮回三选一核心机制（如「以暴制暴」暴击倍率 +1x 且 50% 概率暴击、「江湖把戏」用武器技能叠幸运一击、「战斗法师」按暴击倍率加技能伤害）；② 秘卷分普通/稀有/传说/诅咒；③ 武器铭刻（金/蓝/绿/双子），**双子铭文让两把武器共享词条**，工匠可强化、换双子、洗练词条；④ 三元素（火/毒/雷）各自异常 + 两两组合（火毒爆炸、火雷傀儡控场、毒雷瘴气范围百分比掉血）；⑤ 藏宝室隐藏/分支房（妖气惊变挑战、钱龙秘藏等）；⑥ 行脚商（买秘卷补给、队友复活）、工匠（强化/铭刻）、奇货商（精魄换强化品）、灵佑使；⑦ 每日试炼规则包（如「经济压力」持币扣血上限但购物反给钱、「祸福难料」3 传说+3 诅咒秘卷、「元素世界」每区禁一种元素、「狭路相逢」1 血怪潮+禁回血+暴击叠移速、「爆炸狂欢」爆炸叠弹道）；⑧ 角色主/副技能 + 清房金爵「觉醒三选一」。 | [萌娘百科](https://moegirl.icu/%E6%9E%AA%E7%81%AB%E9%87%8D%E7%94%9F)、[入坑指南](https://api.xiaoheihe.cn/maxnews/app/share/detail/2780176)、[系统玩法介绍](https://www.163.com/dy/article/FM86UTIE0526RUDF.html)、[官方更新公告](https://gfrm.yijoys.com/cn/news/news_748.shtm)、[DLC 灵界来客评测](https://www.ucg.cn/newsinfo/4292579.html) |
| **雨中冒险 2 Risk of Rain 2**（TPS 肉鸽直接标杆） | ① 主动装备 Equipment（冷却触发）+ 精英装备（装备槽内常驻被动生效）；燃料电池加充能、溺亡者手势减 CD 并自动释放；② 物品分白/绿/红/黄（Boss 专属掉落）/蓝（月球）/紫（虚空）等阶；③ 月球物品高风险高回报（塑形玻璃伤害翻倍生命减半、纯净减 CD 但触发负运气、石流肩甲生命翻倍移速减半）；④ 虚空物品腐化替换特定基础物品；⑤ 3D 打印机（吃同色碎片或同稀有度物品换指定物品）+ 拆解器 Scrapper（把废卡拆成同色碎片，优先被打印机消耗）+ 多商店终端（3 件商品看到内容后付费挑 1 件）；⑥ 传送门充能阵地战（圈内充能、圈外变慢）；⑦ 20 个神器 Artifacts 改变全局规则，部分由挑战解锁；⑧ 金币局内消费、月球币跨局保留、难度随时间推进。 | [Interactables Guide](https://www.gamebrief.net/blog/risk-of-rain-2-interactables-guide-2026)、[Items & Artifacts Guide](https://www.gamebrief.net/blog/risk-of-rain-2-items-artifacts-guide-2026)、[Lunar Items List](https://deltiasgaming.com/risk-of-rain-2-ror2-all-blue-items-list-and-how-they-work)、[Scrapping Guide](https://scrapping-in-risk-of-rain-2)（实操要点：先拆解后打印） |
| **哈迪斯 Hades 1/2** | ① 门图标预告奖励的部分信息 DAG 分支路线（看图标选下一间房，主动塑造本局走向）；② 双重祝福 Duo Boons（需两位神系都投资才进池，跨系质变）+ 传奇祝福（奖励单系专精）；③ 代达罗斯之锤 Hammer：稀有攻击动作机制改造，常带正面+负面取舍（如伤害 +50% 但攻速变慢、攻击改为突进斩/旋斩）；④ 混沌之门（进门先承受诅咒，撑过去换稀有奖励）；⑤ 惩罚契约 Heat：自选难度词条攒 Heat 换悬赏奖励，含 Damage Control（敌人每层免伤护盾，克制多段小伤）、Approval Process（祝福少一个选项，三选一变二选一）、Routine Inspection（封印部分镜子天赋）、Heightened Security（陷阱伤害强化）；⑥ 信物 Keepsake（开局佩戴定向影响构筑）。 | [Hades Patterns](https://saschb2b.github.io/game-mechanics/games/hades/patterns)、[Boons & Hammers](https://saschb2b.github.io/game-mechanics/games/hades/boons-and-gods)、[Heat Guide](https://hadeswiki.com/posts/hades-heat-guide) |
| **死亡细胞 Dead Cells** | ① 三色卷轴（暴虐/战术/生存）：伤害共享指数曲线（每 +5 属性约翻倍 DPS），生命独立二次曲线各自有平台期，鼓励单色专精；双色卷轴偏向玩家最低属性（软限制纯单系）；双色武器吃两色中最高者，无色武器永远吃最高属性；② 限时门 / 无伤门：限时到达或本图零伤开额外奖励；③ 诅咒宝箱：开箱带诅咒计数，杀满 N 只怪解咒，期间受伤受重罚；④ 变异 Mutation 最多装备 3 个，每过图可重选；⑤ 细胞/图纸解锁装备进池。 | [Dead Cells Stats Wiki](https://deadcells.wiki.gg/wiki/Stats)、[Game Design Lab Scaling](https://teemo.dev/game-design/dead-cells/systems/scrolls-gear-and-scaling-reference)、[官方 Patch Notes](https://dead-cells.com/patchnotes/5) |
| **深岩银河：幸存者 DRG: Survivor** | 武器超频 Overclock：武器升级（常见在 6 / 12 / 18 级里程碑）解锁「超频二选一」，大幅改变武器功能或附加元素/召唤机制（如炮台加履带跟随玩家、改变弹道模式），同时常附带代价（降低装填速度、降低瞄准速度或射速权衡）。 | [Overclocks Guide](https://commonsensegamer.com/deep-rock-galactic-survivor-how-to-unlock-all-overclocks-hcfe)、[DRG:S Beginner Guide](https://fantasywarden.com/games/deep-rock-galactic-survivor-beginners-guide) |
| **Returnal / Roboquest / Deadlink** | Returnal：第三人称弹幕（环形、螺旋、追踪弹，配合冲刺穿弹与跳跃读招）、武器熟练度解锁词缀槽、故障/寄生虫风险交换、肾上腺素连杀节奏；Roboquest：冲刺+二段跳高机动、武器模组改装、分支节点地图、30~45 分钟一局节奏；Deadlink：肩冲撞入敌群兼做装填/进攻（移动与输出合成循环）。 | [SteamVault Roguelite Shooters 2026](https://steamvault.dev/best/best-roguelite-shooters)、[ChoostGames GFR-likes](https://choostgames.com/blog/games-like-gunfire-reborn)、[GameVault Roguelites](https://gamevault.com/blog/best-roguelite-games-steam) |
| **Ball x Pit（2025–2026 融合进化代表）** | 融合与进化（Fusion & Evolution）：A+B 满足条件合成全新形态（95+ 配方），部分高级进化有多条配方路径，部分进化会锁定其他进化路线制造决策张力；角色直接改写槽位与规则（如球槽翻倍但无被动槽、仅 2 球槽但更多被动槽）。 | [Ball x Pit Evolutions Guide](https://ballxpit.space/evolutions)、[NexaCurrent Build Picks](https://nexacurrent.com/gaming/steam-2026-12-18-build-variety-replayability-c952c398.html) |

---

## 五、分梯队落地路线图

> 不一次性全做。按依赖关系分四个梯队推进，每一梯队结束都是可独立打包试玩的完整版本。单个冲刺建议采用「1 个核心大模块 + 2～3 个 S 级小模块」的搭配，控制联调面。

### 第 1 梯队：补地基与现成果实（建议冲刺 5）

- **包含**：A1（专有卡补齐入池）＋ A2（重掷快捷键与软定向）＋ C1（冲刺闪避）＋ B5（主动技能槽，首批 4 个装备）＋ A3（营地武器架交互与靶场）。
- **理由**：专有卡底层全做好，纯捡现成；冲刺 + 主动技能是后续一切弹幕 Boss、冲锋怪、身法流的前置条件；靶场盘活营地与 14 把枪资产。
- **建议子步骤**：① 契约与键位冻结（第九节）→ ② C1 冲刺 + B5 装备槽并行 → ③ A1 专有卡效果与入池 → ④ A2 与 A3 收尾 → ⑤ 集成试玩与 DPS/TTK 校验。

### 第 2 梯队：构筑质变与战斗对手（建议冲刺 6，可拆 6A / 6B）

- **6A（对手侧）**：D1（精英词缀 6 种）＋ D3（Boss 技能轮盘与三图专属 Boss、狂暴阶段）。
- **6B（构筑侧）**：B1（元素异常与三系反应）＋ B3（双卡进化，首批 8 个配方）＋ B4（灵佑式核心异能，首批 6～8 个）。
- **理由**：先有值得躲的对手，再给玩家值得追的构筑目标。拆成 6A、6B 可避免单次 Swarm 协作文件冲突过大（6A 主碰 `Enemies/`、`Waves/`，6B 主碰 `Upgrades/`、`Player/`、`Combat/`）。

### 第 3 梯队：局内经济与关卡变化（建议冲刺 7）

- **包含**：E1（晶币与磁吸掉落）＋ E2（宝箱/行脚商/工匠洗练）＋ E3（双光柱分支路线）＋ E4（藏宝室特殊挑战房，先做限时猎杀/诅咒宝箱/无伤房 3 种规则型）＋ E5（元素桶、隐藏裂缝墙、弹跳垫）＋ B2（双武器槽与双子共鸣）。
- **顺带建议**：C2（右键精瞄 ADS + 爆头，与 B2 一起调 `PlayerWeapon` 瞄准与切枪逻辑，合并改一次最省事）；B6（召唤流派，若第 1 梯队 B5 已做好炮台，可同批加入浮游炮与召唤强化卡）。

### 第 4 梯队：长线耐玩与模式扩充（建议冲刺 8 起持续排期）

- **包含**：F1（横向解锁池）＋ F2（惩罚契约 Heat + 神器/规则变体）＋ F3（月相诅咒卡，与 F2 祸福同箱/契约配套极佳）＋ F4（多角色战术原型，先出 2 个试水温）＋ C4（武器超频改造，先做主力 6 把枪）＋ D2（新战术敌人 3 种）＋ D4（波次目标多样化）＋ F5（无尽回廊深化）＋ F6（局末结算、图鉴、主动撤退；**埋点与结算建议提前穿插在 6～7 梯队顺手加字段**）。
- **单独评审项**：C3（弹匣与换弹）。做与不做是手感路线选择，做完冲刺和主动技能后再试玩评估。

### 梯队依赖关系速览

```
C1 冲刺 ───────┬──► D3 Boss 弹幕/冲撞/跃击 ──► D4 波次目标、F5 无尽 Boss 轮换
               ├──► D2 盾卫/狙击红线/冲锋兵
               └──► B4 灵佑（疾风步等冲刺联动选项）

B5 主动装备槽 ──► B6 召唤与炮台流 ──┐
A1 专有卡入池 ──┼──► B2 双武器槽与双子共鸣 ──► F4 多角色（主副技能/双枪差异）
                └──► B3 双卡进化（依赖前置卡与机制卡池够深）

E1 晶币掉落 ──► E2 宝箱/行脚商/工匠洗练 ──► F3 诅咒卡（洗练提供后悔药）/ E4 诅咒宝箱
A1+B1+B3 扩充奖励池 ──► F1 横向解锁池（有足够新卡/新枪可解锁）──► F2 契约与试炼（长线目标）
```

---

## 六、28 项玩法详细开发规格草案

> 每条包含：元信息、规则与建议数值、工程落点、验收断言。验收断言供离线/编辑器自动化测试与人工试玩双重核对。

### A 类：立即可捡的现成果实

#### A1. 专有 Buff 卡补齐入池（含爆炸专有扩充）
- **状态**：未开始 | **成本**：S～M | **梯队**：第 1 梯队 | **前置**：无
- **借鉴**：GDD-002 第四/七节欠账、枪火武器专属铭刻。
- **规则与数值草案**：
  - **第一批：落地 GDD-002 已定稿但漏进池的 5 张专有卡 + 1 张通用卡**（标题避开与现有通用卡重名）：
    1. 「步枪聚焦」（原名持续压制，避免与现有通用卡「压制」重名）｜步枪专有 · Rare · 唯一：`ShotHit` 连续命中同一敌人叠 1 层（每层 +6% 对该敌伤害，最多 5 层 = +30%），1.5 s 未命中该敌或换目标清零；同一帧多弹丸已由 `ShotHit` 合并只叠 1 层。用 `PerTargetDamageMultiplier` 聚合实现。
    2. 「快速拔枪」｜手枪专有 · Rare · 唯一：击杀后 2.0 s 内下一枪的第 1 个弹丸必定暴击（标记只能存 1 次；监听 `EnemyKilled` + `ShotFired`，订阅 `WeaponSwapped` 清标记）。
    3. 「双管齐发」｜霰弹专有 · Rare · 上限 2：每张弹丸 +2、散布 +1.0°（与多重射击独立相加，沿用 GDD 弹丸上限：霰弹 18、短管炮 16）。
    4. 「横扫千军」｜近战专有 · Rare · 唯一：挥击弧 120°→160°，单次挥击命中上限 +2（走近战范围判定参数）。
    5. 「贯穿弹」｜狙击专有 · Epic · 唯一：穿透 +1，穿透每链伤害衰减系数从 0.75 提升到 0.85（即「衰减 25%→15%」；注意 GDD 写「25%→15%」指衰减比例，当前代码常量为 `PierceDamageRetention = 0.75f`，落地时改为按 `WeaponStatModel` 的保留率字段计算而非硬编码常量）。与溅射互斥规则沿用 GDD。
    6. 「血猎悬赏」｜通用 · Rare · 唯一：每波开始额外刷 2 只「悬赏蜂群」（移速 ×1.1、头顶金色标记、`dropChance` 运行时覆盖为 1，击杀必掉血包）。经 `WaveSpawner.SpawnReinforcements(Swarm, 2)` 后在生成回调里标记悬赏怪，计入 `Pending/Alive` 自然纳入清波条件。
  - **第二批：补爆炸专有（当前爆炸 2 把枪 0 专有）**：
    - 「温压弹头」｜爆炸专有 · Rare · 上限 2：溅射半径 +1.5 m、溅射比例 +15%，直击伤害 +10%（加法叠）。
    - 「子母弹头」｜爆炸专有 · Epic · 唯一：溅射/爆炸发生时向外分裂 3 颗子弹，每颗造成 35% 武器单发伤害（小范围 1.5 m 溅射 30%，防单目标重复吃满，子弹不再递归分裂——加深度上限 `depth < 1`）。
    - 「爆燃冲击」｜爆炸专有 · Rare · 唯一：爆炸击退 +80%，被爆炸命中的敌人 3 s 内移速 -20%（软控）。
  - **第三批：其余 4 类各补 1～2 张专属机制卡**，使专有池总量达 **18～22 张**，保证持任意枪时专有候选 ≥ 3 张（发牌过滤后仍有选择空间）：
    - 手枪：「致命连点」（手枪专有 · Epic · 唯一：连续命中同一目标时射速每层 +8% 最多 4 层，打空或换目标清零——与步枪聚焦区分：加的是射速）。
    - 霰弹：「近身威慑」（霰弹专有 · Rare · 上限 2：10 m 内命中目标移速 -25% 持续 1.5s，且霰弹击退 +25%）。
    - 近战：「收刀回气」（近战专有 · Rare · 上限 2：近战击杀立即回复 6 HP，每次挥击最多触发一次，比「以战养战」更绑定近战动作）。
    - 狙击：「屏息定点」（狙击专有 · Rare · 唯一：静止站立 0.6s 后，狙击伤害 +35% 且散布为 0，移动即失效）。
- **工程落点**：`UpgradeCatalog.BuildAll()` 添加 `UpgradeDefinition.Exclusive(...)`；新增少量 `UpgradeEffect` 枚举值（如 `RapidDraw, DoubleBarrel, WideSweep, PiercePlus, BountyHunt, Thermobaric, ClusterBomb, BlastSlow, PistolTempo, CloseDeterrent, MeleeRecover, SteadyAim`）或扩展 `WeaponModifiers` 参数；结算集中在 `PlayerWeapon`（订阅 `ShotHit/ShotFired/EnemyKilled/WeaponSwapped`，修正 `PierceCount/穿透保留率` 等属性而非散落 if）与 `GameDirector.ApplyUpgrade` 路由、`WaveSpawner`（悬赏标记）。`R1` 过滤 `OfferFilter`（L69 已判断 `AppliesTo(CurrentWeaponType)`）与 HUD 标签休眠已现成，只需验证。
- **验收断言**：
  1. 手持步枪时，候选池包含步枪专有且不含霰弹/狙击专有；换霰弹后已叠的步枪专有层数保留且 `IsActive == false`，换回步枪后恢复生效。
  2. 「血猎悬赏」生效后每波多刷恰好 2 只悬赏怪，且未杀光悬赏怪时 `IsWaveCleared == false`。
  3. 「子母弹头」子弹不二次递归分裂，单次爆炸对同一目标最多结算 1 次子母溅射。

#### A2. 重掷键盘快捷键 + 卡池流派软定向
- **状态**：未开始 | **成本**：S | **梯队**：第 1 梯队 | **前置**：无
- **规则草案**：
  - 三选一面板打开期间按 **`Q`**（备选 `4`，默认 Q）触发 `GameDirector.RerollUpgrades()`；重掷按钮文案改为 `重掷 (Q) · 剩余 {N} 次` / `重掷（已用完）`。
  - **流派软定向（可开关，默认开，`[SerializeField] bool softArchetypeWeighting = true`）**：给 `UpgradeDefinition` 加 `string Tag`（可选值如 `crit, splash, multishot, melee, close, survive, sustain, summon`）。发牌计算候选权重时：若该卡 Tag 非空且玩家已持有 **≥2 层**同 Tag 卡，则该卡权重 ×1.5（参数可调 1.3～2.0）。专有卡原有 ×2 在此基础上相乘。
- **工程落点**：`GameInput` 加 `ReadRerollPressed()`（对应 `KeyCode.Q`，支持 `OverrideReroll` 并加入 `ClearOverride`）；`GameDirector.Update` 的 `Phase.Upgrade` 分支处理；`UpgradeCatalog.PickWeightedIndex` 当前是“先抽稀有度、再按卡权重抽卡”两段式——软定向权重乘在第二段同稀有度内蓄水池循环里，**第一段稀有度总权重不变**，避免软定向意外抬高 Epic 出现率。`OfferFilter` 不用改。
- **验收断言**：
  1. `OverrideEnabled = true` 时设 `OverrideReroll = true`，下一次 Update 后 `RerollsRemaining` 减 1、候选刷新且该标志被自动清回 false（不会连扣两次）。
  2. 软定向开启时，同稀有度内高 Tag 命中卡的理论权重为普通卡 1.5 倍，而不同稀有度间的相对出率不变。

#### A3. 营地武器架交互 + 靶场试枪
- **状态**：未开始 | **成本**：S～M | **梯队**：第 1 梯队 | **前置**：无
- **借鉴**：枪火工坊 / 射击游戏靶场。
- **规则草案**：
  - **武器架可拿枪**：`HubArmory` 的 14 把展示枪记录各自 `weaponName` 与世界坐标。玩家水平距离某把枪 ≤ 2.2 m 时，屏幕提示「按 E 拾取试玩：{武器中文名}（{类别}）」。按 E 切换玩家当前手持武器（`PlayerWeapon.ApplyBase` + `GameDirector` 无需参与，因 Hub 场景无 `GameDirector` 或未被战斗使用——直接操作 Player 上的 `PlayerWeapon`），原枪留回架上（架上展示模型不用消失，或拿起时隐藏该模型、放下/切走后恢复）。走出 Hub 进关时：`HubDirector.EnterArena` 当前写死 `run.WeaponName` 为空（用默认枪），**改为把玩家在营地最后手持的武器名写进 `run.WeaponName`**——这样玩家在营地武器架挑好枪，进关就带这把枪出门（默认枪仍可由默认配置决定，避免空手）。如果担心“开局就能白拿 Epic 火箭筒”过强，可加开关 `allowCarryHubWeaponIntoArena`（默认 true 方便爽玩与测试，正式平衡时可改为“营地试枪仅体验，出门重置为初始枪”——**建议默认：营地试枪自由，但进关时若未通过解锁仅携带默认初始枪；或者在 Hub 靶场区自由切枪、石门进关按已解锁规则结算**。最稳妥初版：进关带营地当前手持枪，配合 F1 解锁池上线后再加过滤）。
  - **靶场区**：在营地空地一侧（如东侧或西侧，距营火 ≥ 14 m 不挡路）摆 3 个固定假人（距离玩家站位约 10 m / 20 m / 30 m）+ 1 个沿轨道往返移动假人（速度 3 m/s，行程 ±6 m）。假人使用胶囊/靶心圆盘模型（代码 Primitive + 材质即可，不用新 FBX），头顶 2 m 显示血条占位与实时伤害数字（复用 `DamageText`）。假人血量设 10000，被打后 3 s 未受击自动回满；旁边立一块小标牌/屏幕角落文本显示「最近命中：{伤害} · 暴击 {是/否}｜近 3 秒 DPS：{值}」。
- **工程落点**：`HubArmory` 保存 `(weaponName, transform)` 列表；`HubDirector.Update` 检测最近枪距离并处理 `E`；新建 `HubTargetDummy`（**直接实现 `Combat.IDamageable`，不挂 `EnemyHealth`**：后者带死亡音效、`PlayDeath` 与延时 `Destroy`，且会被误当作敌人统计；假人内部累加伤害并触发回调给靶场统计板）；`WeaponPreviewRig` 继续负责架上的静态自转预览（玩家手上持枪走 `Player` 预制体 `LowerArm.R` 下的 14 把枪模型，`CharacterVisual.ShowOnlyWeapon(name)` 已是现成机制——Hub 拿枪只需 `PlayerWeapon.ApplyBase(weaponDef)` 并同步 `CharacterVisual` 武器显隐！先检查 `PlayerWeapon.ApplyBase` 是否已驱动 `CharacterVisual`，若没有则在 Hub 拿枪处调 `visual.ShowOnlyWeapon`）。`RunState.WeaponName` 与 `GameDirector.RestoreFrom` 衔接。
- **验收断言**：
  1. 靠近武器架第 3 把枪按 E 后，玩家手持模型切换为对应武器，`PlayerWeapon.Damage` 等于该武器基础伤害；换拿另一把后前一把恢复基础值不串修正。
  2. 连续射击靶场假人 3 s，靶场 DPS 统计值与实际打出的总伤害/时间误差 ≤ 10%；假人 3 s 后回满血且不消失、不触发清波逻辑。
  3. 营地默认按 E 进营门、按 M 开选图面板、按 Tab 开天赋互不干扰。

---

### B 类：局内构筑的“化学反应”

#### B1. 元素异常与双元素反应
- **状态**：未开始 | **成本**：M | **梯队**：第 2 梯队 | **前置**：无（建议 A2 标签系统就绪后联动加权）
- **借鉴**：枪火重生火/毒/雷异常与两两反应（本项目映射为火/冰/雷三系）。
- **规则草案**：
  - **三系异常**（新增元素卡，通用 · Rare）：
    - 「烈焰弹头」（火）：子弹直击附加灼烧，持续 3 s，每秒受 **40% 当前武器单发伤害**的伤害（DoT 可触发受击闪白弱化版或橙色伤害数字，不触发暴击防无限滚雪球；重复附加刷新时长并叠 1 层，最多 3 层）。
    - 「寒霜弹头」（冰）：命中附加寒霜层数 1 层，每层减速 12%（最多 3 层 = 36%），持续 3 s；叠满 3 层时触发**冻结 1.2 s** 并清空寒霜层（Boss 与精英冻结时长 ×0.35，即 0.42 s，精英/ Boss 带「冻结抗性」防永冻）。
    - 「雷霆弹头」（雷）：命中时 25% 概率触发连锁闪电，从目标跳向 6 m 内最多 2 个其他敌人，首目标不受额外链伤（首目标吃直击）、被跳到目标各受 **60% 武器单发伤害**，闪电链绘制短暂发光线（复用 `Tracer` 改色与宽度，0.12 s 消失）。
    - 同一颗子弹可同时携带多种元素（多张元素卡各加各的触发判定）；元素 DoT 本身**不再触发元素附加**（防自激死循环）。
  - **两两反应**（目标身上已有元素状态 A 时，再施加元素 B 触发；触发后**消耗两种元素层数**，每次触发有 0.2 s 内置冷却防多段瞬爆）：
    - **火 + 雷 = 「超载」**：4 m 半径爆炸，对范围内所有敌人造成 **200% 武器单发伤害**（含原目标，橙黄爆闪特效）。
    - **火 + 冰 = 「碎冰」**：立即结算目标剩余灼烧伤害，并额外爆发 **180% 武器单发伤害**（白色碎裂闪光）。
    - **雷 + 冰 = 「超导」**：目标护甲降低（受击伤害 +25%，持续 4 s，可刷新）并麻痹（移速与攻击间隔 -30%，持续 1.5 s），同时电弧跳向周围 2 个敌人各 50% 伤害。
  - **配套强化卡（通用，扩构筑）**：「元素增幅」（Rare，上限 3）：所有元素异常与反应伤害 +35%；「连锁引雷」（Epic，唯一，前置「雷霆弹头」）：雷电链跳跃数 +2、距离 +3 m；「反应炉心」（Epic，唯一，前置任意两张不同元素卡 `Requires` 暂只支持单卡——改用 `Tag` 或自定义多前置字段 `RequiresAnyTwo`）：反应范围 +30%、反应伤害 +40%。
- **工程落点**：
  - 新建 `Enemies/ElementalStatus.cs` 挂在敌人上（懒加载 `GetComponent ?? AddComponent`），维护火层数与计时、冰层数与计时、冻结剩余时间、超导减甲剩余时间；在 `Update` 走 `Time.deltaTime` 跳 DoT（DoT 直接扣 `health.TakeDamage` 会触发 `SfxPlayer.PlayHit` 每次跳伤害都响，建议给 `EnemyHealth` 加一个可选静默参数重载或新增 `ApplyDotDamage(float amount)`，不播放每次受击音效、不发死亡误报，死亡仍走统一 `Die()`）。
  - 触发入口：在 `PlayerWeapon` 开火的直击结算处（或订阅 `ShotHit`，但 `ShotHit` 只给 `IDamageable` 与合计伤害，可取 `target as EnemyHealth`）调用 `ElementalStatus.OnWeaponHit(EnemyHealth target, PlayerWeapon weapon, ElementFlags flags)`。用 `ShotHit` 天然实现“霰弹 8 弹丸同帧只判定一次元素”，概率按整枪触发（避免 8 弹丸变相 100% 触发率破坏平衡）。
  - 敌人减速/冻结表现：通过 `EnemyController` 增加一个 `externalSpeedMultiplier` 字段（被 `GetChaseVelocity`/移动分支统一乘上，并在冻结时跳过移动与攻击计时），元素脚本每帧写入或状态变化时刷新；雷电用 `Physics.OverlapSphere` 找最近且未在本链访问集合里的 `EnemyHealth`。
- **验收断言**：
  1. 单次霰弹开火（8 弹丸全中同一目标）只判定一次元素附加（雷按 1 次概率、冰只加 1 层）。
  2. 火附着目标被雷命中触发「超载」时，两种元素被清空，4 m 内其他敌人也受到超载伤害，且超载伤害本身不再附加火或雷。
  3. Boss 被连续冻结触发时单次冻结时长 ≤ 普通怪的 40%，不会被永冻到无法行动。

#### B2. 双武器槽 + 快速切枪 + 双子共鸣
- **状态**：未开始 | **成本**：M | **梯队**：第 3 梯队（建议与 C2 同批） | **前置**：A1（专有休眠让双枪有意义）
- **借鉴**：枪火双武器 + 双子铭文。
- **规则草案**：
  - 两个武器槽：**主手（槽 0）/ 副手（槽 1）**，初始只有主手有枪。拿到武器卡（`WeaponCatalog` 换枪卡）时：若副槽为空 → 新枪进副槽并保留主手（若玩家当前主手血量/构筑更偏副手可手动切），HUD 武器区显示 `主手 AK Mk.II ｜ 副手 Shotgun Mk.I`；若两槽已满 → 新枪替换**当前手持**那一槽（旧枪丢弃）。
  - 非选卡、非面板打开状态，滚动**鼠标滚轮**（或按 `C` 键）切换手持武器；切枪时间 **0.2 s**（期间不能开火，切完恢复），切换触发 `WeaponSwapped`（沿用 S2：瞬态状态清零、专有 Buff 切到对应类别槽）。
  - 两把枪各自记录改装等级（`WeaponLevels` 字典已按枪名存，天然支持！）；选「XX 改装」卡时仍升当前手持枪（或提示可选择升哪把，初版升当前手持即可）。
  - **双子共鸣卡**（通用 · Epic · 唯一，新增）：两把武器共享两者中**较高的暴击率**；且每次切换武器后，切出武器获得 4 s 的「共鸣强化」（伤害 +35%、射速 +20%）。描述注明「需持有两把武器时完全生效」：若副武器槽为空（仅持 1 把枪），本卡不提供切枪加成，避免单枪无成本白嫖增益。
- **工程落点**：`PlayerWeapon` 当前只持有一份 `_fireWeapon` 与通用修正、专有字典。把每把枪“非共有的状态”（`WeaponDefinition` 基础值、等级修正 `WeaponModifiers`、专有修正其实在 `WeaponStatModel` 按类别存天然跨枪共享！）拆出来：检查 `WeaponStatModel` 后确认——`General` 与 `Exclusive` 存在模型内跨枪共享，`LevelModifier` 用 `SetLevelModifier` 单份存储。**因此只需在切枪时重新调用 `ApplyBase(weaponDef, notifySwap: true)` + `SetLevelModifier(该枪等级的修正)` 并刷新 `CharacterVisual.ShowOnlyWeapon`**，改动比预想小很多！仅需保存 `string[] _slotWeaponNames`、`_activeSlot`，改 `GameDirector.ApplyWeapon` / `CurrentWeaponName` / `CurrentWeaponTitle` / `WeaponLevel` 指向当前槽，并改 `CaptureTo/RestoreFrom` 保存两把枪名与激活槽索引。HUD `HudController` 左下武器区改为双行显示主副枪与当前高亮。
- **验收断言**：
  1. 主手步枪有 2 层步枪专有，副槽入手枪后切到手枪：步枪专有休眠、手枪专有激活；再切回步枪专有恢复。
  2. 主手 Mk.III、副手 Mk.I，来回切枪后各自改装等级不变；切图重载后两把枪名、各自 Mk 等级与当前手持槽完全恢复。
  3. 选卡面板打开时滚动滚轮不会切枪（`Phase != Fighting` 或 `!GameplayEnabled` 时屏蔽）。

#### B3. 双卡进化 / 流派配方合成
- **状态**：未开始 | **成本**：M | **梯队**：第 2 梯队 | **前置**：前置卡已在池（A1 后更佳）
- **借鉴**：吸血鬼超武、Ball x Pit 进化、哈迪斯双重祝福。
- **规则草案**：
  - 新建配方表 `EvolutionCatalog`（纯 C# 静态表，每条 = `id, title, description, requirements: (cardA, stacksA, cardB, stacksB), resultCard`）。
  - **注入规则**：每次普通三选一 `OfferUpgrades` 生成候选前，检查当前未获得过的进化配方中是否满足材料条件：若有可进化项，则该批 **3 张卡位中固定拿出 1 个位置放进化卡**（优先级高于随机武器卡，但仍只占 1 格，其余 2 格照常随机，保留选择与“先拿进化还是先拿基础”的小决策）。若多个配方同时满足，按玩家最接近成型的流派（材料总层数高者优先）轮换或随机选 1 个，Boss 波奖励则优先出进化。
  - **进化效果保留材料层数**（不删除原有卡，进化卡本身是独立的史诗之上金色 `UpgradeRarity` 或直接给 `UpgradeDefinition` 加 `bool IsEvolution` 用金色描边 `#FFD24A`）。
  - **首批 8 个配方**（数值均为建议初稿）：
    1. 【霰裂星雨】材料：`多重射击 ×2 + 高爆弹头 ×1`｜效果：每次开火的每颗直击弹丸命中点产生 1.2 m 小溅射，造成本次直击伤害 25% 的溅射（同一目标单次开火最多受 1 次星雨溅射，防霰弹多弹丸自爆叠加）。
    2. 【弱点崩解】材料：`致命瞄准 ×2 + 处决 ×1`｜效果：发生暴击时（`ShotHit` 的 bool 参数为 true）在目标位置炸开 3 枚破片，每枚对 3.5 m 内随机/最近其他敌人造成 60% 单发伤害（若范围内无其他敌人则额外对原目标补 1 枚，上限 1 次）。
    3. 【血潮震荡】材料：`嗜血 ×1 + 冲击波 ×2`｜效果：「冲击波」范围从 4 m 扩大到 7 m；且冲击波每命中 1 个敌人回复 1.5 HP（单次击杀触发回血上限 12 HP）。
    4. 【金属风暴】材料：`压制 ×1 + 弹幕风暴 ×1`｜效果：「压制」最大层数从 5 提升到 12，且压制每有 1 层额外提供 +4% 射速（满层 +48% 射速，订阅同一计数器）。
    5. 【反震力场】材料：`能量护盾 ×1 + 荆棘 ×1`｜效果：当护盾值 > 0 时，「荆棘」触发范围从 2.5 m 扩到 6 m、伤害改为 `EffectiveDamage × 2.5` 并对 6 m 内**所有**敌人同时结算（不再只打最近 1 只；护盾归零时退回原普通荆棘）。
    6. 【狂战士之血】材料：`背水一战 ×1 + 狂血 ×1`｜效果：背水一战的低血触发阈值从 35% 提升到 50%（与现有背水层数加算共存），且生命比例低于阈值时每秒回复 2% 最大生命（不受重伤限制）。
    7. 【风暴之眼】材料：`快速扳机 ×4 + 击杀狂热 ×2`｜效果：击杀狂热的持续时间从 3 s 延长到 6 s；狂热持续期间移速 +15%、每次击杀额外延长 0.5 s（上限不超 6 s 封顶）。
    8. 【爆裂护盾】材料：`急救包 ×2 + 不屈 ×2`｜效果：每次获得/回复护盾时（或战斗开始时若满血溢出治疗转为护盾——简化版：每当生命被治疗且生命已满，溢出治疗量按 100% 转化为护盾，超上限部分丢弃），护盾被打破的瞬间释放一次 6 m 冰爆冲击波造成 250% 伤害并减速周围敌人 2 s（CD 5 s）。
- **工程落点**：新建 `Upgrades/EvolutionCatalog.cs`；`UpgradeDefinition` 加 `bool IsEvolution`；`GameDirector` 在 `OfferUpgrades` 内部对候选注入进化卡（注意 `RerollUpgrades` 重掷时也允许重新判定进化注入——建议规则：**重掷可以把不需要的进化卡换成普通三选一，但若配方仍满足，重掷后的 3 张里仍保底含 1 张可进化项**，或者设定“进化注入只在普通发牌，重掷池排除已跳过的进化”，选前者更直观，避免玩家刷掉进化找核心卡），加防呆：`CurrentOffer` 中同一批最多 1 张进化卡。所有进化卡的运行时状态存 `ConditionalBuffs`（其已有 `ExportState/ImportState(float[])`，扩展数组长度或改具名字段快照），并在 `CaptureTo/RestoreFrom` 保留（`_stacks` 与 `_buffOrder` 已存 `UpgradeDefinition`，只要进化卡也放进 `UpgradeCatalog` 静态表且加入 `All`——或单独的静态注册表但确保 `RunState` 用引用能恢复 `_stacks`；检查 `RestoreFrom` 是否用 `UpgradeCatalog.All` 重建引用，若是，必须把进化卡也放进 `All` 但在普通随机发牌时通过 `IsEvolution` 排除随机抽取，只允许进化逻辑发）。
- **验收断言**：
  1. 凑齐材料后下一次 `OfferUpgrades` 的 3 张候选中必有且仅有 1 张对应进化卡；不满足材料的玩家永不在随机池抽到进化卡。
  2. 选择进化卡后原有材料卡的 `GetStacks` 不变，进化卡自身可跨图保留并在 `UpgradeCatalog` 静态实例上找回层数。

#### B4. 灵佑式「核心异能」开局三选一
- **状态**：未开始 | **成本**：S～M | **梯队**：第 2 梯队 | **前置**：C1（若首批含冲刺联动灵佑）
- **借鉴**：枪火重生灵佑。
- **规则草案**：
  - 触发时机：新开一局从营地进 `Arena`（或 `HubDirector.EnterArena` 后首图 `Intro` 开始前）弹出一次专属三选一，标题「选择核心异能（本局限选一次）」，选完关闭并进入第 1 波 `Intro`。普通切图不再弹。若通过 `JumpToMapForDebug` 调试跳图，不强制补弹（方便测试）；按 R 重开重置。
  - 复用现有三选一面板样式（金紫配色边框区分于普通卡），**不进 `UpgradeCatalog.All` 的普通随机池**，单独 `CoreRelicCatalog` 静态列表（若选择后写入 `Stacks`/`BuffOrder` 走 UI 展示，则需注册进目录稳定实例；更干净做法是 `RunState` 单独存 `string CoreRelicId`，`GameDirector` 在 `Awake/RestoreFrom` 后调用 `ApplyCoreRelic(id)`，HUD 右上角显示一个灵佑徽章）。**推荐后者（独立 ID 字段）**，不污染卡层数字典与换枪休眠逻辑。
  - **首批 8 个灵佑**（数值建议初稿）：
    1. 「弹幕主宰」：所有枪械弹丸数 +1（霰弹 +2），单发基础伤害 -12%。
    2. 「利刃宗师」：枪械伤害 -65%，但近战伤害 +120%、挥击弧角 +80°，且近战挥击额外发出一道 12 m 射程的穿透剑气（剑气造成近战挥击 70% 的伤害，近战判定本身不重复对同一目标打两次）。**让近战爱好者拿到此灵佑即可整局走纯近战。**
    3. 「过载核心」：连续按住开火超过 1.5 s 后，射速随持续开火时间每秒 +15%（最高 +75%），停火超过 1.0 s 后加成清零。
    4. 「磁能护盾」：生命上限 -25（不低于 50），护盾上限 +80、护盾回复不再要求脱战（每秒回复 8 点，即使战斗中只要 4 s 未受击亦同常规延迟，但回复速度高）。
    5. 「赏金猎人」：每张地图随机标记 5 只非 Boss 怪为「悬赏目标」（头顶金色倒三角），击杀悬赏目标额外掉落 15 晶币（若 E1 晶币尚未上线则改为必掉血包 + 额外 20% 伤害加成——初版若无 E1 可把此灵佑换为「处刑时刻」：对生命低于 20% 的非 Boss 敌人伤害 +50%、Boss 低于 15% 时伤害 +25%）。**建议初版先上不依赖晶币的 8 个，E1 上线后再换赏金版。**
    6. 「疾风步」：冲刺充能恢复时间 -35%，冲刺结束后 1.5 s 内射击无额外散布且射速 +25%（未实装 C1 时该灵佑暂从池里隐藏）。
    7. 「玻璃圣典」：技能/主动装备冷却 -30%（若 B5 未就绪则同样隐藏），且每 5 s 未开火后第一枪伤害 +100%。
    8. 「孤狼」：身上每张专有 Buff（含休眠中的不算，只算当前生效的）提供全武器伤害 +4%，每张普通通用 Buff 仅提供 +1.5%（在现有所有通用/专有修正之外最后乘算，引导玩家凑本类专有卡，与 A1 强联动）。
- **工程落点**：`RunState` 加 `public string CoreRelicId;`；`GameDirector` 在 `Awake` 流程中：判断是否为全新开局（`RunState` 刚由 `HubDirector` 创建且 `CoreRelicId == null` 且 `MapIndex == 起点` 等标记——为避免营地 M 选第 2/3 图开局漏弹，可用 `RunState` 加 `public bool CoreRelicOffered;` 标志），在 `Phase.Intro` 前插入一个子状态或复用 `Phase.Upgrade` 加一个 `_isCoreRelicOffer` 布尔分支：`ChooseUpgrade` 时若 `_isCoreRelicOffer` 则走 `ApplyCoreRelic` 而非普通 `ApplyUpgrade`（`timeScale` 处理与普通三选一致）。`CoreRelicCatalog` 纯代码配数值与描述。各灵佑效果通过 `WeaponModifiers`（弹幕/伤害）、`ConditionalBuffs`（过载/孤狼倍率）、或对应组件参数（冲刺 CD、护盾回复、近战剑气发射）落地。
- **验收断言**：
  1. 新开局弹出灵佑三选一时游戏时间暂停且角色不能移动开火；选择后只生效一次，`CoreRelicOffered` 为 true，切图重载后 `CoreRelicId` 保留且不重复弹窗。
  2. 「孤狼」在持有 2 个生效专有与 3 个通用 Buff 时伤害额外乘区 = `1 + 2×0.04 + 3×0.015 = 1.125`，专有换枪休眠后该加成立即按生效数量重算。

#### B5. 主动技能 / 装备槽
- **状态**：未开始 | **成本**：M | **梯队**：第 1 梯队 | **前置**：无
- **借鉴**：RoR2 Equipment（含燃料电池、溺亡者手势）+ 枪火主动技。
- **规则草案**：
  - 玩家新增 1 个**主动装备槽**，固定键位 **`F`** 释放（HUD 左下武器区旁显示装备名与冷却填充遮罩/秒数）。初始默认携带「集束手雷」（保证开局第 1 波就有主动手段，不用等掉落）。
  - 装备定义 `EquipmentDefinition`（纯 C# 数据类 + `EquipmentCatalog` 静态表：Id, Title, Description, Cooldown, Execute 委托）。
  - 获取与升星：重复获得同一装备时「升星」（最多 3 星：每星冷却 -15%，最高 -30%），玩家同时只能持有 1 个主动装备，选择新装备卡时立即替换旧装备（装备卡描述统一写明「获得/替换主动装备：{名称}」，与新卡选择习惯一致，即选即换不做二次确认）。
  - 获取途径：三选一加一类新卡「装备卡」（不计入 `weaponCardChance` 的武器卡名额！新增 `IsEquipmentCard` 标记单独限流——每次发牌最多 1 张装备卡，基础出现权重较低或做成第 4 种特殊卡位：普通三选一保持 3 格，其中约 **18% 概率**有 1 格是装备相关卡，无装备时给新装备、已有装备时给新装备替换或当前装备升星/装备强化被动卡）。另外精英怪（D1 上线后）与宝箱（E2 上线后）也可掉装备。
  - **首批 6 个主动装备**（所有伤害均以 `PlayerWeapon.EffectiveDamage` 为基数）：
    1. **集束手雷**（初始，CD 8 s）：向准星点投掷手雷（抛物线或直线飞行至瞄准点/碰墙即炸），造成 4.5 m 范围 300% 伤害，并在爆炸点向外射出 5 颗子弹各造成 80% 伤害。
    2. **电磁轨道炮**（CD 14 s）：沿相机准星方向瞬发一道 45 m 穿透光束，对路径所有敌人造成 600% 伤害（可穿透盾卫正面盾），命中点有 0.25 s 蓝白粗光束特效（复用 `Tracer`）。
    3. **寒冰新星**（CD 10 s）：以自身为中心释放半径 8 m 冰环，造成 150% 伤害并冻结非 Boss 敌人 2 s（Boss 减速 40% 持续 2 s）。
    4. **诱饵投影**（CD 16 s）：在玩家前方 5 m（不可走点自动前推/最近可走点）放置一个全息分身（HP = 玩家最大生命 50%，持续 6 s），持续期间 10 m 内非 Boss 近战敌人优先追击分身（远程怪 50% 概率转火分身；Boss 不被嘲讽只受影响 30% 或免疫嘲讽避免逃课）。分身被打爆或到时自动消失（不计 `WaveSpawner` 敌人账本！）。
    5. **哨戒炮台**（CD 20 s，持续 12 s）：在玩家身旁可站立地面部署一座自动机枪塔，射程 25 m，每 0.35 s 向最近敌人发射一发子弹（每发 60% 武器伤害，炮台同时最多存在 2 座，超过替换最早一座；炮台是无敌装置到时间自毁，简化 AI）。
    6. **能量护盾脉冲**（CD 18 s）：立即获得 45 点护盾（可超出上限的部分最多 +45，10 s 后回收超出部分或简化为直接加护盾值不超 `MaxShield * 2`），并击退周围 5 m 内敌人。
  - **配套被动强化卡**（进通用 Buff 池）：「超频电容」（Rare，上限 2）：主动装备冷却 -20%（乘法叠乘，总缩减上限 50%）；「备用电池」（Epic，上限 1）：主动装备最大充能层数 +1（有充能即可连续放两次，每层独立转 CD）；「自动释放协议」（Epic，上限 1，需前置已有装备——仅在已持装备时入池）：装备冷却一好就自动释放，但装备造成的伤害与护盾量 -20%（对标 RoR2 溺亡者手势）。
- **工程落点**：新建 `Player/PlayerEquipment.cs`（挂 Player 预制体或由 `PlayerWeapon`/`GameDirector` `AddComponent` 兜底，处理 `F` 键读取、CD 与充能计时、装备实例化调用）；`RunState` 加 `EquipmentId, EquipmentStars, EquipmentCooldownRemaining`（切图保留剩余 CD，防止切图刷雷）；`GameInput` 加 `ReadEquipmentPressed()`（`KeyCode.F`）及对应 Override；`UpgradeDefinition` 加 `IsEquipment` / `Equipment` 引用字段（若用 `UpgradeCatalog` 静态持有装备卡实例以兼容 `Stacks` 字典，升星走层数 `GetStacks` 即可！**把“获得装备卡”设计为 `Stacks` 里记该装备卡的层数：1 层 = 获得/持有该装备，2 层 = 2 星，3 层 = 3 星，MaxStacks = 3**，这样跨图 `CaptureTo/RestoreFrom` 完全不用新写字典逻辑！而“当前手持装备 ID”单独存一个字段以便替换装备时清掉旧装备卡层数）。**推荐此方案**：`ApplyUpgrade` 遇到装备卡时：若当前已有别的装备，清除旧装备卡层数再 `Stacks[新装备卡] = 1`，否则层数 +1；被动卡「超频电容」「备用电池」「自动释放协议」是正常通用 Buff 走常规 `Stacks`。
- **验收断言**：
  1. 按 F（或 `OverrideEquipment = true`）释放手雷后装备进入 CD，CD 未结束时再按不触发；切图后剩余 CD 保留不会重置成可用。
  2. 哨戒炮台持续时间结束后自动销毁；炮台击杀的敌人正常计入 `WaveSpawner` 清波（走 `EnemyHealth.TakeDamage`）且不掉落不了血包以外的异常物。
  3. 持有装备 A 时选择装备 B 卡后，旧装备卡层数清零、当前装备变 B 且层数为 1；再选一次 B 卡层数变 2（2 星，CD 缩短）。

#### B6. 召唤与炮台流派
- **状态**：未开始 | **成本**：M | **梯队**：第 3～4 梯队（可与 B5 同批） | **前置**：B5（共用炮台/召唤基类）
- **规则草案**：
  - 「浮游无人机」（通用 · Epic · 上限 3）：召唤 1 架环绕玩家飞行的机械浮游炮（与玩家水平距离 1.8 m、高 2.0 m，绕玩家以不同相位公转），每 0.7 s 自动朝玩家准星附近最近的敌人（20 m 内）或准星瞄准点发射 1 枚能量弹（造成 70% 武器单发伤害，可暴击率减半或不可暴——定为可触发玩家暴击率的 50% 暴击率，吃通用伤害加成但不吃多重射击弹丸数）。
  - 「自动机炮部署」（通用 · Epic · 上限 2）：每波战斗开始（`Phase.Intro → Fighting` 时）在玩家周围 4～8 m 的可走地面自动部署 1 座机枪塔（持续 20 s，每 0.3 s 一发子弹造成 50% 单发伤害，射程 22 m）。
  - 「械灵强化」（通用 · Rare · 上限 3）：所有召唤物与主动装备的攻击伤害 +30%，攻击速度 +15%。
  - 「械灵共鸣」（通用 · Epic · 唯一，前置 `Requires` 浮游无人机或自动机炮任一——现有 `Requires` 只支持单卡，做「浮游无人机」前置）：你的召唤物击杀敌人时，有 50% 概率触发你的「以战养战」回血（若无以战养战则回 1 HP），并减少主动装备冷却 0.5 s。
- **工程落点**：新建 `Player/SummonManager.cs` 管理浮游炮与临时炮台的列表、公转与射击计时；统一做一个轻量 `AutoTurretBrain`（浮游炮跟随、机炮定点，只是更新位置方式不同），索敌直接遍历 `WaveSpawner` 的存活敌人列表（`GetAlive(int)` 遍历接口在迷宫简报里已核实存在）或 `FindObjectsOfType<EnemyHealth>()` 缓存 0.3 s 一次避免每帧 Find；子弹用射线瞬发（`Physics.Raycast` 或按最近方向直接 `TakeDamage` + `Tracer` 画弹道，不必模拟慢速子弹碰撞，省事且命中可靠）；召唤物伤害走玩家伤害倍率缩放。
- **验收断言**：
  1. 浮游炮叠加 3 层时场上有恰好 3 架无人机环绕且不重叠炸位置，切图后无人机数量与层数一致（重载后由 `SummonManager` 按层数重建）。
  2. 召唤物伤害数值随玩家「火力强化」层数同步提升；无人机击杀敌人能正常触发 `EnemyHealth.Died` 与清波计数。

---

### C 类：战斗操作与武器手感深度

#### C1. 冲刺闪避 + 冲刺构筑流
- **状态**：未开始 | **成本**：S～M | **梯队**：第 1 梯队 | **前置**：无
- **借鉴**：RoR2 / Returnal 冲刺穿弹、Roboquest 冲刺、Deadlink 肩撞循环。
- **规则草案**：
  - 按 **`Shift`** 触发冲刺：方向 = 当前 WASD 输入的世界方向（无输入时取相机水平前方）；距离 **7 m**，持续 **0.18 s**（冲刺速度 ≈ 38.9 m/s，用 `CharacterController.Move` 分帧推进并撞墙即停），**前 0.12 s 获得无敌帧**（免疫敌人近战、弹丸、自爆伤害；可在无敌结束后保留 0.06 s 缓冲总计 0.18 s 全冲刺免伤，初版建议 **整个 0.18 s 冲刺过程免伤**，手感最爽快直观）。
  - **2 次充能**（初始满充能），消耗 1 层后每 **3.0 s** 恢复 1 层（只有充能 < 上限时才走恢复计时）。跳跃中可以冲刺（空中冲刺后水平速度结束不残留惯性超速，恢复正常速度，竖直速度保留）。
  - HUD：左下角生命/护盾附近或准星正下方 28 px 处画 2 个小菱形/方块充能格，亮 = 可用、暗 = 充能中并显示秒数；冲刺时镜头 FOV 短暂 +4° 或轻微后拉增强速度感（可开关）。
  - **配套身法构筑卡**（进通用池）：
    - 「残影冲击」（Rare，上限 2）：冲刺结束位置释放一道半径 4 m 冲击波，对周围敌人造成 150% 武器单发伤害并击退 4 m。
    - 「火油轨迹」（Epic，上限 1）：冲刺路径每隔 1 m 留下一团火焰，持续 3 s，每秒对站在上面的敌人造成 50% 武器伤害（火团是临时触发区域，不挡路）。
    - 「灵动扳机」（Rare，上限 2）：冲刺后 2 s 内射速 +30%，期间前 3 发子弹暴击率 +40%（同名叠层加射速不加层数上限，2 层共 +60%）。
    - 「以战续行」（Epic，上限 1）：冲刺结束后的 1.0 s 窗口内击杀敌人，立即恢复 1 点冲刺充能（每次冲刺最多触发 1 次）。
    - 「轻盈二段跳」（Rare，上限 1）：解锁空中额外跳跃 1 次（二段跳高度同普通跳 1.5 m，配合后续跑酷房）。
- **工程落点**：`GameInput` 加 `ReadDashPressed()`（`KeyCode.LeftShift` / `RightShift` 或仅 LeftShift，建议两者都认 `KeyCode.LeftShift` 为主 + Override `OverrideDash`）；`PlayerController` 加冲刺状态字段、公开 `bool IsDashing`、`event Action DashStarted / DashEnded`，冲刺期间在 `Update` 移动计算开头分支处理水平位移（跳过常规 wish 速度与重力累加，保留落地贴地 -2f 垂直速度），`PlayerHealth` 加 `public bool Invulnerable`（由 `PlayerController.IsDashing` 或显式无敌计时器设置，`TakeDamage` 开头判 `if (Invulnerable || IsDead) return 0f;`，同时确保护盾/护甲/荆棘都不误触发——无敌期间不挨打所以荆棘也不反伤，合理）。火油轨迹用 `Physics.OverlapSphere` 周期 0.25 s 结算一次（避免 `OnTriggerStay` 物理帧与 timeScale 问题）。二段跳在 `PlayerController` 加 `_jumpsRemaining`（落地重置为 `1 + extraJumpCount`）。
- **验收断言**：
  1. 冲刺位移在平地约为 7 m（±0.8 m，含 CharacterController 步进容差），撞墙时被墙阻挡不穿模；冲刺前 2 次连续按均成功，第 3 次无充能无效；3.0 s 后恢复 1 层。
  2. 冲刺过程中让自爆怪在身旁爆炸或弹丸命中，`PlayerHealth.Health` 与 `Shield` 均不减少；冲刺结束后恢复可受伤。
  3. `Time.timeScale == 0`（选卡）时冲刺充能与计时停止（统一用 `Time.deltaTime` 自然停止）。

#### C2. 右键精瞄（ADS）+ 弱点爆头
- **状态**：未开始 | **成本**：S～M | **梯队**：第 3 梯队（建议与 B2 同批改 `PlayerWeapon`） | **前置**：无（键位与切枪表对齐）
- **规则草案**：
  - 按住**鼠标右键**：镜头进入精瞄（FOV 从默认缩到 `defaultFov × 0.7`、相机位置轻微拉近或向肩上方偏移），武器散布 ×0.45、有效射程/伤害不衰减，玩家移动速度 ×0.75；松开恢复。近战类（`WeaponType.Melee`）持有时右键**不加伤害也不减移速**（避免近战右键毫无意义的负面感；描述注明“枪械精瞄，近战保持腰射”）。
  - **弱点爆头**：给所有有骨骼人形/怪物的 `CharacterVisual` 头部骨骼（或按 `MaxHealth` 模型的包围盒顶部 22% 高度生成一个球形子碰撞体 `HeadHitbox`，层与父物体相同可被 `PlayerWeapon` 射线打到）挂一个标识组件；`PlayerWeapon` 射线命中时若命中碰撞体属于头部，本次该弹丸伤害额外 ×1.5（弱点倍率，独立于暴击，若同时暴击则乘算——狙击爆头暴击一下伤害很可观）。
- **工程落点**：`GameInput` 加 `ReadAimHeld()`（`GetMouseButton(1)`，含 Override 支持按住态 `OverrideAimHeld`——注意 ADS 是**按住型**输入，所以 Override 字段也用持续 bool，不像 `ReadFirePressed` 读一次清）；`TpsCameraRig` 加公开 `SetAimDownSights(bool active, float blendSpeed)` 在 `LateUpdate` 插值 FOV 与局部偏移；`PlayerController` 移动速度乘 `IsAiming ? 0.75f : 1f`；`PlayerWeapon` 计算 `_fireSpread` 与射程判断处乘 ADS 系数；`PlayerWeapon` 射线循环里判断 `hit.collider.GetComponentInParent<HeadWeakpoint>() != null`。近战与溅射不做弱点倍率（保持近战稳定）。
- **验收断言**：
  1. 非近战持枪右键按住时散布约降为原 45%、移速为原 75%、镜头 FOV 在 0.25 s 内平滑过渡；松开后 0.25 s 内恢复。
  2. 命中头部碰撞体未暴击时伤害 = 单弹基础伤害 × 各修正 × 1.5；范围溅射不误吃 1.5 倍。

#### C3. 弹匣与换弹机制（可选深化，需评审后立项）
- **状态**：未开始（待评审） | **成本**：M | **梯队**：第 4 梯队 | **前置**：主理人评审决定采用“全局弹匣”还是“仅特定卡/模式启用”
- **评审要点（先记录利弊，不盲目上马）**：
  - **利**：增加射击节奏感（弹匣管理、切枪取消换弹、最后一发构筑、主动换弹流）；让「疾风装填」卡名真正名副其实（顺带把它的名字或描述一起校准，若不做换弹则建议把「疾风装填」改名为「疾风连射」避免误导）。
  - **弊**：改变当前“无限弹药随时扫射”的轻松割草手感，近战无弹匣概念需豁免，14 把枪要逐把配弹匣容量与换弹秒数，HUD 要加弹药计数。
- **若立项的规则草案**：
  - `WeaponDefinition` 加 `MagazineSize`（0 = 无限，近战默认 0）与 `ReloadTime`（秒）：建议 AK 30 发/1.4 s、SMG 40 发/1.3 s、手枪 12 发/1.0 s、左轮 6 发/1.6 s、小左轮 8 发/1.4 s、霰弹 8 发/1.8 s、短管炮 6 发/1.7 s、狙击 5 发/2.0 s、重狙 4 发/2.2 s、榴弹 6 发/1.9 s、火箭筒 4 发/2.2 s。
  - 非选卡非死亡且未换弹时按 **`R`** 手动换弹，弹匣打空自动换弹；**切枪立即中断换弹**（鼓励双武器流 B2 切枪规避换弹真空期）；换弹剩余时间 > 0 时不扣弹、不能开火。
  - 配套卡：「快速弹匣」（Rare，上限 3，换弹时间 -20%/张）、「扩容弹仓」（Common，上限 3，弹匣容量 +25%/张向上取整）、「末弹重击」（Epic，唯一，弹匣最后一发伤害 +150% 且爆炸范围 3 m）、「战术换弹」（Rare，上限 2，换弹完成瞬间起 2.5 s 内射速 +25%）、「换弹雷暴」（Epic，唯一，每次完成换弹对周围 6 m 释放一次电击造成 150% 伤害——注意手动提前换弹也触发但限制每分钟或给 CD 0.8 s 防空弹刷雷：设定**仅当换弹前弹匣内剩余子弹 ≤ 50% 时才触发雷暴**，防快速切弹刷雷）。
- **工程落点**：`GameInput` 加 `ReadReloadPressed()`（`KeyCode.R`；`GameDirector` 现有的 R 重开逻辑只在 `Phase == Dead` 时响应，互不冲突，写测试验证同按 R 不死人不重开）；`PlayerWeapon` 加当前弹药 `_ammoInMag`、换弹计时器、`ReloadStarted / ReloadFinished` 事件；`RunState` 加 `AmmoInMag` 与换弹剩余时间；HUD 右下显示弹药数 `24 / 30`。
- **验收断言**：
  1. 活着且非选卡阶段按 R 只换弹不触发 `Restart()`；死亡面板打开按 R 只重开不报错。
  2. 换弹途中切枪立即取消换弹且新枪弹药独立满匣（若切回原枪仍维持切走时的弹匣余量）。

#### C4. 武器「超频改造」三选一
- **状态**：未开始 | **成本**：M～L | **梯队**：第 4 梯队 | **前置**：现有 Mk 改装系统
- **借鉴**：哈迪斯代达罗斯之锤、DRG: Survivor 超频 Overclock。
- **规则草案**：
  - 触发：当玩家当前手持枪通过改装卡升到 **Mk.III** 与 **Mk.V**（或在任意 Mk 等级拿到新增的稀有三选一卡「枪匠超频」）时，紧接下一次奖励或立即追加一次**专属「超频二选一 / 三选一」面板**（不与普通三选一混抽，用专门标题「武器超频改造 · 当前武器名」）。为避免突然弹两次面板打断节奏，建议：**升到 Mk.III / Mk.V 后的下一次普通三选一时，3 张卡里固定 1 张变为该枪的超频改造选项**（最多同时存在 3 个已选超频槽/把枪，槽满后不再出该枪超频卡）。每把枪每局最多选 **2 个超频**（防无限叠加行为冲突），换枪后超频绑定在该枪身上（写进 `RunState` 的 `Dictionary<string, List<string>>` 或按枪名字符串列表存档），**换回这把枪时超频依然生效**（和专有 Buff 休眠精神一致，但超频机制只在持该枪时生效，天然不存在跨类失效问题）。
  - **首批 8 个超频示例（覆盖 6 类，先做主力枪）**：
    1. AK「三连爆发」：按住扳机改为一次发射 3 发短促点射（点射内间隔 0.06 s，轮间冷却按原射速 ×0.85），每发伤害 +20%。
    2. AK「电弧跳弹」：子弹直击命中后向 7 m 内另一个敌人弹跳 1 次，弹跳造成该发伤害 65%（弹跳弹带亮蓝尾迹，弹跳不触发超频二次弹跳）。
    3. 霰弹枪「独头重炮」：8 颗弹丸合并为 1 颗重型穿甲弹，单发伤害 = 原总弹丸伤害 × 0.75（相当于贴脸总伤略降，换来 110 m 远射程与 3 个额外穿透、散布降至 0.2°）——把霰弹变中远距穿甲炮！
    4. 霰弹枪「龙息弹」：所有弹丸附带火属性灼烧（若 B1 已上线直接挂灼烧，未上线则内置持续 3 s 每秒 30% 灼烧），散布 +25%，命中点在地面留下 2.5 s 火焰区（每秒 40% 伤害，同一区域不叠加）。
    5. 近战刀/铲「回旋飞刃」：普攻改为向前掷出一柄回旋飞刃（最远距离 = 当前近战射程 × 2.2），到达最远点或命中 3 个敌人后飞回玩家手中（飞向玩家当前位置，玩家移动也能接到），去程与回程各可命中敌人 1 次（单次飞出对同一敌人去回最多各 1 次伤害），每把飞刃伤害为原近战挥击的 75%。掷出后手上模型短暂隐藏或缩小表现（可留空手柄或直接手上模型保留不影响手感，建议保留以免穿帮）。
    6. 近战「旋风横扫」：挥击弧直接扩大到 360°（全周攻击），挥击伤害 +15%，但挥击距离 -10%。
    7. 狙击「磁轨贯穿」：穿透数 +2，且穿透伤害**不再衰减**（所有穿透目标吃全额伤害），但射速 -20%。
    8. 发射器「子母地毯」：母弹爆炸后不再向外直线飞子弹，而是在半径 6 m 内随机抛物线落下 6 枚小炸弹（延迟 0.35 s 落地起爆，各 1.8 m 小范围造成母弹 45% 伤害）——与 A1 普通专有「子母弹头」不冲突，若同时存在则小炸弹数量减半叠加或同名取高（设定同名规则：有超频时替代普通子母，避免满屏卡死）。
- **工程落点**：`WeaponModifiers` 不适合表达“形态变化”，在 `PlayerWeapon` 增加按武器名/超频 ID 的布尔与参数字典（`HashSet<string> _activeOverclocks` 或按当前枪查 `RunState`/`GameDirector.GetWeaponOverclocks(weaponName)`），在 `Fire()` 开头判断超频模式分流（如独头弹走单弹丸高穿透分支、回旋镖生成 `BoomerangProjectile` GameObject 飞行物组件、跳弹在直击结算后追加一次最近目标检索）。`RunState` 加 `public List<string> OverclockKeys`（编码 `"weaponName:overclockId"` 列表最简洁，场景重载不会丢）。`GameDirector` 记录 `WeaponOverclocks` 字典并加进 `CaptureTo/RestoreFrom`。
- **验收断言**：
  1. 「独头重炮」选中后，霰弹单次开火弹丸数为 1、穿透数增加、单发伤害为合并前总伤的 75%，且能穿透 3 个以上目标；换枪再换回霰弹超频仍生效。
  2. 「回旋飞刃」飞出和飞回同一敌人各只造成 1 次伤害，且飞刃始终能飞回玩家当前位置销毁，不残留在场上。

---

### D 类：敌人、精英词缀与 Boss 战升级

#### D1. 精英词缀系统落地（含光环/护盾）
- **状态**：未开始 | **成本**：M | **梯队**：第 2 梯队（建议冲刺 6A） | **前置**：无
- **借鉴**：枪火精英怪、RoR2 精英怪与护盾层、GDD-002 第七节草案。
- **规则草案**：
  - **出场规则**：第 1 张地图普通难度暂不刷精英（让玩家熟悉基础），第 2 张地图第 2 波起每波刷 **1 只**精英，第 3 张地图每波刷 **2 只**，无尽尾段每波刷 **3 只**（`WaveTable` 或地图配置字段 `eliteCountPerWave`，可在波次行 `WaveRow` 加 `eliteCount` 覆盖）。精英从非 Boss 的怪种（Heavy / Swarm / Ranged / Bomber 均可，优先 Heavy 与 Swarm）中挑选生成后附加词缀；BOSS 不挂普通词缀。
  - **精英通用属性**：体型 ×1.15、最大生命 ×2.5、头顶显示词缀名（用一个简单的世界空间文本或屏幕投影小标签，初版可不做头顶 TMP 以免字体批次重，改用**头顶悬浮发光小水晶/圆环颜色区分词缀 + 击杀横幅/首次出现横幅提示**；最好做一个小型世界空间血条+词缀色条，看工作量取舍），身体下方一个半径贴合的词缀色光环圈（贴地薄圆柱或 `LineRenderer` 圆环，简洁醒目，不同词缀不同颜色）。
  - **6 个词缀**（GDD 原 4 个 + 新增 2 个）：
    1. **迅捷**（青色光环）：移速 +45%，攻击间隔 ×0.8，额外血量倍率 ×1.4（叠加精英基础血量 ×2.5 后，总生命为普通同种怪的 **×3.5**；其余未特别注明血量倍率的词缀总生命均为普通同种怪的 **×2.5**）。
    2. **装甲**（银灰光环）：每次受击减免固定 4 点（减免后伤害不低于原伤害的 50%），克制小弹丸、被高伤狙击/爆炸克制。钩子挂在 `EnemyHealth` 伤害前置（`EnemyHealth` 加 `Func<float, float> DamageModifier` 委托，聚合在 `TakeDamage` 开头调用——同样注意不要多处直接赋值覆盖，由 `EnemyAffix` 统一组装）。
    3. **分裂**（紫色光环）：死亡时在原地分裂 2 只子体（沿用原怪种外观，体型 ×0.6、血量 = 精英死前最大生命 25%、移速 +10%、**不带词缀**、不掉血包）。子体**必须调用 `WaveSpawner.Register(childHealth, originalKind)` 注册进存活账本**（GDD 特别提醒），保证 `Pending + Alive` 包含它们。
    4. **易爆**（橙红光环）：死亡后 0.5 s 原地爆炸（死时立刻在地面显示一个 0.5 s 红色警示圈），半径 3 m，对玩家造成 20 伤害、对其他敌人造成 60 伤害（玩家与敌人都伤，可利用来炸怪群）。注意自爆怪本身死时已有爆炸，词缀与自爆叠加时各算各的但共用视觉提示。
    5. **屏障**（亮蓝光光环）：额外获得一层 **80 点能量护盾**（独立护盾值，显示在怪血条上方蓝条或直接加在总血条前段，受到玩家伤害先扣护盾，护盾未破时免疫击退与部分硬直），若 5 s 未受击则护盾以每秒 20 点重新回复。
    6. **战旗光环**（金黄大光环，半径 10 m）：自身威胁不高，但周围 10 m 内其他非精英敌人移速 +25%、攻击频率 +20%（用与 `ElementalStatus` 一致的 `EnemyController` 外部速度/冷却倍率通道，离开时移除）；本身优先击杀价值高。
  - **精英奖励**：精英必掉 1 个「高纯度血包」（拾取回复 20 HP，独立掉落物，**不占用也不推进 `PropStats` 的普通血包保底计数**，避免与普通掉率叠加导致治疗膨胀），且击杀精英时立即减少当前主动装备 **2 s 冷却**。若 E1 晶币已上线，精英额外掉落面值合计 **12～20 的晶币**。
- **工程落点**：新建 `Enemies/EnemyAffix.cs`（枚举 `AffixType { Swift, Armored, Splitting, Volatile, Barrier, Banner }`，挂载组件负责词缀参数应用、订阅 `Died` 处理分裂与爆炸、每帧更新屏障充能与光环范围加速、死亡时清理对其他敌人的加速影响并关闭光环渲染器）；`WaveSpawner` 在 `SpawnOne`（或生成 `EnemyHealth` 的统一出口）按当前地图与波次随机挑若干生成实例附加 `EnemyAffix`（重随避免同波两只都是战旗光环导致全场加速过猛，同种光环上限 1）；`EnemyHealth` 与 `EnemyController` 各加一个聚合倍率字段。
- **验收断言**：
  1. 「分裂」精英死后生成的 2 只子体在 `WaveSpawner` 存活列表中，未杀完子体时 `IsWaveCleared == false`；子体死亡不再分裂、不掉血包。
  2. 「装甲」对基础 3 点的小弹丸每次至少造成 `max(3 - 4, 3×0.5) = 1.5` 伤害，不会出现打不动的 0 伤免疫。
  3. 「战旗光环」精英死亡后，原先被加速的周围小怪在 0.5 s 内恢复原移速。

#### D2. 新战术敌人角色（盾卫/狙击红线/冲锋）
- **状态**：未开始 | **成本**：M | **梯队**：第 4 梯队（可与 D1 部分机制同批试点） | **前置**：C1（玩家有冲刺后应对手感最佳）
- **规则草案**：
  1. **盾卫兵（Shieldbearer）**：归入新 `EnemyKind.Shielder`（或复用 Heavy 模型挂盾组件减少枚举改动——建议独立 Kind 方便 `WaveRow` 配置数量，但注意 `WaveRow` 字段是 `swarm/heavy/ranged/bomber` 固定列！**加新 `EnemyKind` 需要同步扩展 `WaveRow` 列与 `WaveTable.GetRow` 的 Clone/无尽逻辑，工作量中等；轻量做法是用“给某波生成的 Heavy/Ranged 附加行为组件”的方式派生，不改 `WaveRow` 列结构**。推荐后者：`WaveRow` 加可选 `shielderCount` 或在 `EnemyKind` 扩展后把 `WaveRow` 改为可扩展列表——评估后选最稳方案）。行为：移速 2.8 m/s，正面持一面宽 1.6 m 高 2.0 m 的金属/能量大盾（正面 120° 扇形内受到的非穿透子弹伤害减免 80%，且击退减免 90%）；从背后 240° 攻击全额伤害；爆炸溅射无视盾的 50% 减免（即溅射只减 40%），近战攻击盾有 50% 减伤但可击退。破盾值：正面累计承受 300 点伤害后盾碎掉（碎盾时硬直 1 s 并永久失去减伤，变成普通近战兵）——**正面刚也能打碎、绕后打更快、爆炸/穿透也能克制**，三条路都通。
  2. **激光狙击兵（SniperUnit）**：体型细高，悬浮或站立慢走（移速 2.0 m/s），保持与玩家 22～45 m 距离（太近会后退拉开）。攻击循环：锁定玩家当前位置 → 进入 **1.4 s 红线瞄准期**（从枪口向玩家拉一条红色细 `LineRenderer`，前 1.0 s 线较细且跟着玩家轻微跟瞄、最后 0.4 s 锁定不再跟玩家变粗变亮）→ 发射一道瞬时激光（造成 28 点伤害，命中线做白红闪光）→ 冷却 2.5 s。玩家看到线变粗只要在 0.4 s 内横移或冲刺离开弹道即可稳定躲开，新手也能读懂。
  3. **冲锋破城兵（Charger）**：移速 3.0 m/s，靠近玩家 8～16 m 且与玩家之间无障碍射线遮挡时触发冲锋：**前摇 0.8 s**（原地俯身发抖 + 地面拉出一条宽 2 m、长 13 m 的半透红条）→ **直线冲锋**（14 m/s 沿锁定方向冲，不再拐弯）→ 撞到玩家（造成 24 伤害 + 击退 6 m，命中后自身停下进入 1.0 s 硬直）或撞到墙/冲满距离后**撞晕 1.8 s**（头顶冒星星/旋转黄圈，期间受伤 +25%）。若 3 只以上成群同时冲会交叉混乱——限制同一 3 s 窗口内最多 1 只普通冲锋兵进入前摇（令牌机制，简单可控）。
- **工程落点**：新建 3 个 `EnemyBrainBase` 子类（或独立行为组件配合 `EnemyController` 外部移动覆写接口——`EnemyController.GetPathDirection` 负责 BFS 寻路，直线冲锋与后退保持距离需要让 `EnemyController` 支持“外部速度覆写模式”，参考现有 Ranged/Bomber 是怎么通过 `Motor.GetChaseVelocity(dir)` 工作的，直接沿用该模式新增 Brain 最贴现有架构）；盾卫减伤用 `EnemyHealth` 的 `DamageModifier` 钩子（结合攻击来源方向判断：给 `EnemyHealth.TakeDamage` 传 `hitPoint` 参数已经存在！计算 `(hitPoint - enemy.position)` 与 `enemy.forward` 的水平夹角是否在正面 ±60° 内即可判断打盾，但射线打在身上不同位置时 `hitPoint` 在表面，建议用 `PlayerWeapon` 传入开火方向更准——简单近似：`transform.position - player.transform.position` 与 `enemy.forward` 夹角判断玩家在正面还是背面，足够稳定且不受着弹点偏移影响）。`WaveRow` 新增字段若加，注意改 `WaveTable.GetRow` 的 `Clone` 与无尽尾段数量缩放。
- **验收断言**：
  1. 盾卫兵正面受到 100 伤害非穿透直击只扣 20 血；从背后攻击扣满 100；正面累计破盾阈值后盾消失不再减伤。
  2. 激光狙击兵在 0.4 s 锁死阶段红线方向不再随玩家移动改变；玩家锁死后横向跑出激光宽度则不受伤。
  3. 冲锋兵前摇期间移速为 0 且红条朝向不追踪玩家；冲锋途中撞墙立即停止并进入眩晕状态。

#### D3. Boss 多技能轮盘 + 阶段狂暴
- **状态**：未开始 | **成本**：M～L | **梯队**：第 2 梯队（冲刺 6A） | **前置**：**C1 冲刺**（没有冲刺则弹幕/冲撞难度过硬）
- **规则草案**：
  - 通用 `BossSkillController`（挂 Boss 根节点）：接管 Boss 的战斗循环——平时 `EnemyController` 近战追击；技能选择器每过一个 `skillInterval`（默认 **5.0 s**，狂暴后 **3.8 s**）且场上无正在进行的技能时，按冷却就绪情况与权重挑 1 个技能进入「前摇 → 执行 → 收招」流程。技能期间可保持慢速移动或原地不动（按技能配置），释放时 Boss 头部/身体发光提示。
  - **通用预警组件 `GroundTelegraph`**（程序化生半透红盘/红条 + 倒计时填充动画：外圈红框固定，内部红色从 0 填到 100% 表示即将爆炸，读盘极其直观——比单纯静态红圈好用得多！代码用 `PrimitiveType.Cylinder` 压扁 y=0.05，材质用 URP Unlit 或 Sprites/Default 半透明红，禁用阴影，注意透明队列 `renderQueue` 高于地面）。
  - **通用技能池（5 个）**：
    1. **裂地冲撞**（沿用 GDD 数值）：冷却 9 s；前摇 0.8 s 显示 12 m × 2.5 m 红色长条；随后 14 m/s 沿锁定方向冲锋最多 12 m；路径水平距离 ≤ 2.0 m 的玩家受 25 伤害并击退 4 m（同一冲撞对同一玩家只命中 1 次）；到终点或撞墙后**原地硬直 1.5 s**（头顶眩晕圈，输出窗口）。
    2. **环形弹幕**（Returnal 风格）：前摇 0.7 s（Boss 举臂/吸气发光）→ 原地发射 **2 圈 × 16 颗**环形弹丸（第二圈延迟 0.35 s 发射，第一圈与第二圈角度错开半个间距让缝隙对齐可读），弹速 **11 m/s**（慢速可读弹，便于走位与冲刺穿弹，不同于普通远程快弹），每颗弹造成 12 伤害，射程 30 m 自毁。狂暴后变 **3 圈 × 18 颗**。
    3. **扇形螺旋弹幕**：前摇 0.7 s → 朝玩家方向 ±60° 扇形连续发射 4 轮 × 7 颗扇形弹（每轮间隔 0.25 s，每轮扇形整体旋转 12°），弹速 13 m/s、单颗 10 伤害。
    4. **震地跃击**：锁定玩家当前位置为落点（前摇 0.6 s 显示落点半径 5 m 红色预警圈 + Boss 起跳抛物线 0.6 s 飞到落点，飞行途中玩家已看到落点圈不会提前移动圈位置——锁点不追踪），落地瞬间对半径 5 m 内玩家造成 25 伤害，并在 0.35 s 后向外扩散一圈地面冲击环（冲击环半径从 4 m 扩大到 14 m，环厚度 1 m，玩家**跳跃**或**冲刺无敌帧**可躲避，命中造成 15 伤害）。落地后硬直 1.0 s。
    5. **落石 / 冰锥雨**：在玩家周围 12 m 内标记 5 个半径 3 m 的红色预警圈（前摇读条 1.3 s，优先覆盖玩家当前位置 1 个 + 周围随机 4 个），1.3 s 后落石/冰锥砸下，每个圈造成 22 伤害（圈间重叠伤害同一波最多吃 1 次防瞬秒），留下持续 3 s 的小减速区（冰主题减速 30%，其他主题改为焦土持续伤害每秒 8 点或不留区）。
  - **三图 Boss 技能组与专属表现**（Boss 模型沿用现有 3 图各自的模型，地图 3 Boss 用现有 Boss 模型换幽影紫绿发光材质色即可；若地图 3 未单独配 Boss 模型则回退现有模型变色）：
    - **地图 1（冰封科研站）· 寒霜指挥官**：技能组 = 扇形冰弹（用扇形螺旋弹幕外观调冰蓝）＋ 环形冰弹 ＋ 震地跃击（冰环冲击）。狂暴（≤40% HP）追加冰锥雨。血量沿用冰封图现有 Boss 曲线（地图 1 第 5 波 640 HP 偏低导致技能还没放两轮就死了！**建议地图 1 Boss 血量在 Boss 技能上线后上调至 1200～1500 HP 区间**，使 Boss 战时长落在 GDD 建议的 12～20 s 内；按玩家此时约 2～3 张卡的中档单体 DPS 160～200、开火占比 70% 计算，1400 ÷ (180×0.75) ≈ 10.4 s 纯输出，加走位时间约 15～20 s，合适）。
    - **地图 2（赤砂废墟）· 赤砂巨像**：技能组 = 裂地冲撞 ＋ 落石雨（5 个 3 m 圈）＋ 震地跃击。保留 `BossSummonOnce` 但加强为半血召唤「2 只自爆怪 + 2 只蜂群」（`SpawnReinforcements` 调两次对应 Kind），狂暴（≤40% HP）后冲撞冷却缩短到 6.5 s。血量沿用 2600 HP。
    - **地图 3（幽影林苑）· 幽影古王**：技能组 = 裂地冲撞（暗紫色影冲）＋ 三向/环形混合弹幕 ＋ 落石雨（改荆棘地刺外观，绿紫圈）。血量按地图 3 配置（若沿用地图 3 `Boss healthScale 40` 在地图 3 波次的血量为基准则保持，实测按 Mk 等级与 15 张卡左右的 DPS 校准 TTK 至 20～30 s）。
  - **Boss 弹幕弹丸**：复用 `EnemyProjectile` 或新建轻量 `BossBullet`（球形发光小弹，直径 0.45 m 比远程兵子弹更大更显眼，直线飞行不追踪，碰到场景障碍或玩家胶囊销毁，伤害走 `PlayerHealth.TakeDamage`；支持被玩家冲刺无敌帧无视、跳跃躲避低空弹——弹丸中心高度设在 y = 0.9 m，玩家跳起来脚底离地 > 1.1 m 即可跳过一部分低弹道，让跳跃也有用武之地）。
- **工程落点**：新建 `Enemies/BossSkillController.cs`、`Enemies/GroundTelegraph.cs`、`Enemies/BossBullet.cs`（或参数化 `EnemyProjectile`）；`WaveSpawner` 生成 Boss 时按 `MapDefinition` 新增字段 `bossSkillProfile`（ScriptableObject 或枚举 `BossProfile { Frost, Sand, Grove }`）挂载并配置技能列表，地图 1 也挂上（地图 1 `bossSummonOnHalfHealth` 保持 false）；`BossSkillController` 与 `BossSummonOnce` 不冲突；Boss 进入技能前摇时暂停 `EnemyController` 的主动攻击冷却（防冲锋途中顺手触发近战隔空扣血——近战判定在 `EnemyController` 距离内触发，冲锋速度 14 m/s 一帧越过玩家很安全，但仍建议在 Boss 技能执行期间屏蔽普通近战平 A，由技能自身伤害逻辑负责）。
- **验收断言**：
  1. Boss 每个技能在造成伤害前都有 ≥ 0.6 s 可见预警，且预警区域与实际判伤区域形状/半径一致（误差 ≤ 0.3 m）。
  2. 裂地冲撞一次过程对站立不动的玩家最多造成 1 次伤害（不会每帧重复扣血瞬杀）；冲撞结束后存在 ≥ 1.0 s 的硬直窗口。
  3. 玩家在冲刺无敌帧内穿过 Boss 弹幕与冲击环不掉血；跳跃可越过指定高度的低位弹丸。
  4. Boss 技能击杀与玩家同帧死亡时沿用 GDD-003 规则：**死亡优先，不开入口、不弹卡**。

#### D4. 波次目标多样化
- **状态**：未开始 | **成本**：M | **梯队**：第 4 梯队 | **前置**：D1（斩首波配精英效果最佳）
- **规则草案**：
  - 将非 Boss 波（第 1～4 波）中的**第 2 或第 3 波**以 50% 概率变为特殊波（第 1 张地图只在第 3 波概率出，给新玩家缓冲），波次开始横幅写明类型与目标，顶部第二行常驻显示进度替代或并列「剩余敌人 N」：
    1. **充能占领波（HoldZone）**：场地中心（迷宫则在当前战斗房间中心或路径中点大房间）升起一个半径 **7 m** 的蓝色充能光柱圈，充能进度 0→100%：玩家在圈内（水平距离 ≤ 7 m 且高度差 < 3 m）时每秒充能 **5%**（20 s 站满充满；站圈外每秒只 +0.5% 几乎停滞或停滞不变——用**站外停滞不扣进度**最宽容），场上持续刷怪（刷怪总数设上限如 30 只，死了补刷直到进度满或杀够保底数），**充能到 100% 时立即清空剩余小怪（或让它们原地自毁不掉落）并判本波胜利**——给玩家“清怪减压”还是“硬刚站圈”的选择。
    2. **限时生存波（SurviveTime）**：目标存活 **40 s**，期间按每 8 s 一波的节奏持续增援怪物（每批 6～10 只），倒计时归零立即胜利（残余怪同上限消散）。顶部显示「生存剩余 28 s」。
    3. **斩首猎杀波（EliminateTargets）**：场上刷 **2 只指定的精英头目**（带固定词缀组合 + 独立红色标记图标指向屏幕边缘，距离标记复用光柱的屏幕边缘菱形组件）+ 每 12 s 补一批少量蜂群，**只要击杀这 2 只头目本波立即胜利**，剩余小怪消散。顶部显示「猎杀目标剩余 2」。
- **工程落点**：新建 `Waves/WaveObjective.cs`（枚举 `Kind { KillAll, HoldZone, SurviveTime, EliminateTargets }`，挂在 `Game` 物体或 `WaveSpawner` 上，持有目标进度、目标引用列表、刷怪增援计时；由 `GameDirector` 决定何时本波完成——`GameDirector.Update` 中 `Phase.Fighting` 分支当前判断 `IsWaveCleared`，改为 `WaveObjective.IsComplete`（`KillAll` 时内部等于 `IsWaveCleared`），完成时先清理残余普通怪（`WaveSpawner` 加一个 `ClearRemainingEnemies()` 公开方法，销毁残余怪但不触发它们死亡掉落和 `Died` 奖励——或者调用 `gameObject.SetActive(false)` 并清空 `_alive` 列表，避免自爆怪死时自爆伤玩家！这点很关键：**强制清场不能直接调 `EnemyHealth.Kill()`** 因为 Bomber 的 `Kill` 可能触发自爆，要直接销毁 GameObject 并清刷怪器内部 `_alive` 与队列）；HUD 第二行文本由 `GameDirector`/`HudController` 按目标类型生成文案。
- **验收断言**：
  1. 占领波充能满 100% 或生存波倒计时归零后立刻进入正常清波结算（`Phase.Upgrade` 或下波 Intro），场上残余怪被安全移除（自爆怪不会爆炸伤玩家、不掉落战利品堆积）。
  2. 斩首波只杀小怪不杀头目永远不会提前胜利；两只头目都死后本波立即结束。

---

### E 类：关卡结构、地图事件与局内经济

#### E1. 局内货币「晶币」+ 磁吸拾取
- **状态**：未开始 | **成本**：S | **梯队**：第 3 梯队 | **前置**：无
- **规则草案**：
  - 杀怪掉落「晶币」实体（非每种怪必掉一堆导致满地物体：小怪（Swarm）有 60% 概率掉 1 枚面值 2 的晶币（期望 1.2 币/只），Heavy/Ranged/Bomber 掉 1 枚面值 5 的晶币，精英（D1）掉 2 枚面值 8 的晶币，Boss 直接掉落 3 枚面值 20 的大晶币（共 60）+ 直接自动入账 20 或全走拾取）。为控制场上 GameObject 数量，同时存在的晶币超过 **80 枚**时，新掉落的晶币直接合并到离掉落点最近的已有晶币上（面值相加、模型放大一点）——**合并机制简单又防止后期满地几百个物体拖帧**。
  - **磁吸**：玩家水平距离 ≤ **4.5 m** 时晶币开始飞向玩家（加速曲线 0.15 s 飞到），接触水平距离 ≤ 0.8 m 入账（跨图按规则不带走地上未捡晶币？GDD-003 规定“地上血包跨图消失防囤积”，晶币同理：进光柱时场上未捡的晶币**自动按 50% 折算直接入账**还是直接消失？建议**自动全收进钱包**！光柱在中心广场，玩家进光柱前地上的币自动飞进兜里，体验极佳、不用跑图捡币——明确写“进入下一图光柱时自动吸取全场剩余晶币入账”，爽快且无挫败）。
  - 钱包存 `GameDirector.Coins`（`RunState.Coins` 跨图保留），**死亡清零**（新开局 `RunState.Create` 时 0）；HUD 右上角（避开波次与选图面板区域）显示琥珀色菱形小图标 + 「晶币 N」。
- **工程落点**：新建 `Props/CoinPickup.cs`（缓存晶币静态列表 `List<CoinPickup>` 便于磁吸与离场自动收集遍历，避免每次 Find；模型用压扁八面体/两个方锥拼或直接缩放旋转 45° 的 Cube 加琥珀发光材质，无碰撞体省物理开销）；`EnemyHealth` 或 `HealthPickupDropper` 同位置挂 `CoinDropper` 订阅 `Died` 生成（`RunState` 存 `Coins`）。
- **验收断言**：
  1. 击杀普通怪掉币后，玩家靠近到 4.5 m 内晶币自动飞向玩家并增加 `Coins`，远离超过 5 m 不吸；同屏超过 80 枚时新币合并使总数不继续增长。
  2. 切图进入光柱瞬间场上所有未捡晶币面值全额加到 `Coins` 并随 `RunState` 带到下一张地图；死亡重开后 `Coins == 0`。

#### E2. 场景宝箱 + 行脚商 + 铁砧改装台（含前置子项 E2-0 波间整备）
- **状态**：未开始 | **成本**：M | **梯队**：第 3 梯队 | **前置**：E1（晶币）；内部前置 **E2-0 波间整备阶段**（必须先做，否则普通波之间没有自由活动时间开箱逛店）；建议 A1/B 奖励池扩充后体验最佳
- **借鉴**：枪火行脚商/工匠、RoR2 宝箱/多商店终端/打印机与拆解器。

- **规则草案 — E2-0 波间整备阶段（前置流程改造）**：
  - **要解决的问题**：现有流程非 Boss 波清完立刻弹三选一（`timeScale = 0`），选完卡后自动进 `Intro`（1.5 s）开下一波，波与波之间**没有自由活动时间**去跑图找宝箱、逛商店或进挑战房。
  - **新流程**：普通非 Boss 波三选一选完后，进入新增阶段 `GameDirector.Phase.Breather`（波间整备），持续 **15 s 倒计时**（切图加载、`timeScale` 规则与普通战斗一致为 1）。屏幕顶部第二行显示：「整备中 · {剩余} s 后下一波开始 · 按 G 立即开战」。HUD 在地图对应位置给出未开宝箱/商人摊位的边缘小图标引导。
  - **提前开战**：玩家在整备期间任意位置按 **`G`**（或走进中心广场提前亮起的“开战火盆/光桩”），立即结束 `Breather` 进入正常 `Intro` → 开始下一波。
  - **边界规则**：
    - **Boss 波后不进 `Breather`**：非末位图 Boss 后维持原流程（三选一 → 光柱入口阶段，玩家不走进光柱就不推进，本就有无限自由活动时间）；末位无尽图 Boss 后维持直接进下一波（或也走 10 s `Breather`，立项时统一：无尽普通波走 `Breather`，Boss 波后进 12 s `Breather` 方便补给）。
    - **挑战房往返**：从藏宝室挑战房（E4）返回主场地时，若当前处于 `Breather`，将剩余整备倒计时重置为 **10 s**，保证玩家打完挑战出来有缓冲时间回位置/按 G。
    - 自动化测试中可用 `GameInput.OverrideInteract` 同模式新增 `OverrideEarlyStart`（G 键）或直接把整备时长字段设小。
  - **工程落点（E2-0）**：`GameDirector.Phase` 枚举新增 `Breather`；在 `ChooseUpgrade` 完成后的分支中区分「普通非 Boss 波」→ 切 `Breather` 并设 `_phaseTimer = breatherDuration`（默认 15 s，序列化可调），而 Boss 波分支照旧；`GameDirector.Update` 的 `switch (CurrentPhase)` 增加 `case Phase.Breather` 处理倒计时、到 0 或按 G 调原有 `StartNextWave`/进入 `Intro` 逻辑；`HudController` 顶部第二行与阶段横幅适配 `Breather` 文案；`GameInput` 加 `ReadEarlyStartPressed()`（`KeyCode.G`，含 `OverrideEarlyStart` 并加入 `ClearOverride`）。

- **规则草案 — 宝箱、行脚商与改装台本体**：
  - **宝箱（场地探索驱动）**：每张非迷宫图开场时在偏离中心广场半径 16 m 外的掩体/地标周边可站立点随机生成 **3 个普通箱 + 1 个稀有箱**（距出生点与中心光柱均 ≥ 10 m，彼此间距 ≥ 8 m）。迷宫图（`Map_03_Grove`）在各个非 Boss、非出生战斗房间里各摆 1 个（最多 4 个）。开箱不要求先清怪（波中冒险去开也行，波间整备时安心去开更划算）。走近箱子水平距离 ≤ 2.5 m 显示提示「按 E 开启{普通/稀有}宝箱（{价格} 晶币）」：
    - **普通补给箱**（25 晶币）：开启后**直接发放**随机奖励（不弹三选一面板，用横幅「获得补给：{内容}」提示）：**70% 随机 Buff 卡 1 张**（走正常 `ApplyUpgrade` 入 `Stacks`）、**20% 立即回复 25 HP**（满血时也按溢出转护盾或直接照常回血不浪费改：满血时改为发一张随机 Buff，避免满血开出血包零收益）、**10% 重掷次数 +1**。开启后箱体发光熄灭、变为已开启状态，不可重复开。
    - **稀有秘宝箱**（60 晶币）：开启后弹出一次**限定 Rare/Epic 稀有度池的三选一**（使用 `GameDirector` 的临时稀有度覆盖标记发牌，重掷若走这里发牌也保持 Rare/Epic 过滤；若候选不足 3 张 Rare/Epic 则用剩余 Rare 补齐），或在该批中保底含 1 张当前手持枪的改装卡。每箱限开一次。
  - **行脚商摊位（展示台方案，不做大面板 UI）**：在中心广场外圈固定位置（建议 `(0, 0, 20)` 附近，水平距离光柱中心 20 m 不挡路）每图搭建一个木棚招牌 + **3 个独立商品展示台**。每个展示台上用颜色与造型图标展示商品（Buff 卷轴色块 / 改装扳手与枪模 / 医疗瓶 / 重掷骰子块 / 装备核心块），走近某一台 ≤ 2.2 m 提示「按 E 购买：{商品名}（{价格} 晶币）」。商品池每次随机抽 **3 个互不相同的项**摆上，每图只刷一次，买下后该展示台变空（写「已售罄」灰色底座），不可无限刷：
    1. 随机 Rare/Epic Buff 1 张（45 晶币）
    2. 当前手持武器 Mk 改装 +1 级（仅当前枪未满 Mk.V 时进商品池，65 晶币）
    3. 大医疗包（立即回复 40% 最大生命；满血时改为回复护盾等量值或不可购买提示「生命已满」，定为**满血不可买并提示「生命已满」**，防止误花钱）
    4. 重掷次数 +2（35 晶币）
    5. 随机未持有主动装备（B5 上线后开放进商品池，50 晶币）
    6. 护盾补给（立即补满当前护盾并额外获得 +20 临时护盾或 +15 护盾上限——定案：**立即回复 50 点护盾**，无护盾上限时不超 `MaxShield`，若玩家 `MaxShield == 0` 则先给 `MaxShield` 加 20 再补满，保证对未点护盾卡的玩家也有用，30 晶币）
  - **铁砧改装台 + 锁定重掷（本版洗练/构筑修正定案）**：现有 `WeaponModifiers` 修正为只加不减结构，删卡退层需要全量重算 `Stacks` 修正（工程复杂、易和天赋/灵佑修正串账），因此**初版不实现删卡洗练**，改用零回滚风险的组合：
    1. **铁砧改装台**：在摊位旁放 1 座铁砧模型台，走近按 E 花费 **45 晶币**直接给当前手持武器 **Mk +1 级**（已达 Mk.V 时不可购买并提示「已达最高改装 Mk.V」）。给玩家一条花晶币稳定升枪的保底途径。
    2. **锁定重掷（Lock Reroll）**：三选一面板每张卡左上角加一个「锁定」小切换框（鼠标可点；键盘快捷键 **`4 / 5 / 6`** 分别切换第 1/2/3 张卡的锁定态，卡片显示金边锁定标）。按重掷按钮或 `Q` 时：被锁定的卡位**保持原卡不变**，只重新抽取未锁定的卡位；**每次重掷无论锁几张仍只消耗 1 次 `RerollsRemaining`**。重掷前 `OfferFilter.Exclude` 仅排除未锁新抽卡之间的重复（锁定卡与已抽走卡自然去重）。
    - *未来可选升级（不属本版范围）*：若后续确实需要「删除不想要 Buff 重抽」，再把 `ApplyUpgrade` 拆为「记录 `Stacks`」与「应用修正」两层并实现按剩余 `Stacks` 全量重算通用/专有修正（严格区分一次性回血等不可重放效果），单独立项验证。

- **工程落点（宝箱/商人/铁砧/交互框架）**：
  - 新建 `Props/ChestInteractable.cs`、`Props/VendorItemStand.cs`、`Props/AnvilInteractable.cs`。
  - 定义统一接口 `IInteractable`（成员：`string Prompt { get; }`、`bool CanInteract { get; }`、`void Interact()`）。所有场景交互物实现该接口；新建一个轻量管理器（或直接在 `GameDirector.Update` 非 `Upgrade/Dead` 阶段且 `GameInput.GameplayEnabled == true` 时）每帧用缓存的交互物列表查玩家周围 ≤ 3 m 最近的一个 `IInteractable`，把它的 `Prompt` 交给 `HudController` 显示底部居中交互提示条，当帧调用一次 `ReadInteractPressed()` 则执行其 `Interact()`。`GameDirector` 与 `HubDirector` 分处不同场景不会同时读 `E`（`ReadInteractPressed` 是读后即清语义，注意别在同一场景写两个 Update 都去读导致先读的把按键吃掉）。
  - 锁定重掷：`GameDirector` 加 `_lockedOfferSlots`（如 `bool[3]` 或 `HashSet<int>`，`OfferUpgrades` 新一批正常生成时清空锁定位，切图清空），`RerollUpgrades()` 把锁定槽位的原 `UpgradeDefinition` 放入 `exclude` 与新 `offer` 对应位置，剩余槽位用 `PickRandom(remainingCount, filterWithLockedExcluded, ...)` 补抽后填回未锁槽位。`HudController` 在卡片角标画锁定小方框并按 `4/5/6` 切换（`GameInput` 已有 `ReadNumberKeyPressed()` 可读数字键，三选一面板打开时用它读 4/5/6 即 `返回值 4/5/6` 映射索引 `3/4/5`——注意当前只有 3 张卡对应数字键 `4/5/6`，需在 `ReadNumberKeyPressed` 已有的 `Alpha1~Alpha9` 循环里直接支持返回 4/5/6，该方法已支持 `Alpha1..Alpha9` 循环返回 1～9，直接可用！加 Override 支持或仅鼠标点击锁定位即可，加 `OverrideNumberKey` 更便于测试）。
- **验收断言**：
  1. （E2-0）非 Boss 波选完卡后进入 `Phase.Breather`，15 s 倒计时内未按 G 时不开始下一波；按 G（或设 `OverrideEarlyStart`）立即进入 `Intro` 开始下一波；非末位 Boss 波后仍走原光柱阶段不进入 `Breather`。
  2. 晶币不足时按 E 不开箱不扣币并显示「晶币不足」提示；开启后箱子不可再次开启，奖励正确入 `Stacks` 或恢复生命；满血买医疗台提示「生命已满」不扣币。
  3. 锁定重掷：3 张卡中锁定第 1 张，按 `Q` 重掷后第 1 张保持原卡实例不变（不增加 `Stacks` 层数）、其余 2 张重新抽取且 `RerollsRemaining` 恰好减 1；新一批三选一时锁定位自动清空。

#### E3. 分支光柱二选一 + 门上奖励预告
- **状态**：未开始 | **成本**：M | **梯队**：第 3 梯队 | **前置**：E1/E2 奖励池就位后收益最大（机制本身无硬依赖）
- **规则草案**：
  - 第 1、2 张图 Boss 后（三选一结束、进入入口阶段 `OpenExit` 时），中心广场**生成 2 扇相距 10 m 的光柱**（如 (-6, 0, 0) 与 (+6, 0, 0)，仍在半径 16 m 无遮挡广场内；玩家刚选完卡若恰站 (0,0,0) 距两柱各 6 m > 2.5 m 触发半径，不会误进——若靠近边缘先保 1.0 s 升起动画现有规则即可），两柱各配一个悬浮标签与世界空间提示牌：
    - **左侧光柱（常规蓝，或对应下一图主题色）**：「常规推进 → {下一张地图名}」：正常切换地图，无额外词缀。
    - **右侧光柱（挑战金/紫）**：从 3 种「岔路契约」中按地图随机出 1 种标明，例如：
      - 「险径 · 精英潮」（紫红）：下一图每波额外多刷 1 只精英（若 D1 未上线则下一图每波额外多刷 30% 敌人 + 敌人伤害 +15%）；**奖励：进入下一图立即赠送 1 次「高稀有三选一」（Rare/Epic 池）并附赠 40 晶币**。
      - 「宝藏迷径」（金色）：下一图波次数量不变但**场地额外生成 3 个免费普通宝箱 + 1 个行脚商展示台（首件半价）**，不过下一图**敌人数量 +25%**。打完该图 Boss 后正常回到主线（仍是原下一张地图，路径选择影响的是“下一图本身的规则与奖励”，而非跳到第 4 张图——**这是轻量版分支的核心智慧：不需要新地图资产，改变的是下一张图的生成参数与奖励包**！）。
      - 「血战速推」（橙红）：下一图每波刷怪间隔加快 30%、敌人移速 +15%，但**所有 Buff 卡出率稀有度权重 Rare +10、Epic +8**（高稀有词条加成），通关 Boss 额外送一次三选一。
  - 屏幕边缘方向标记在入口阶段**同时标记两扇光柱**（各带颜色与距离，复用现有菱形标记逻辑生成两个实例，标签分别写「常规」「险径 · 精英潮」等），顶部第二行提示「选择一扇光柱进入下一程（靠近光柱查看详情）」。当玩家走到距任一扇光柱 8 m 以内时，屏幕中央下方弹出该路线的详细说明浮窗（奖励与代价各一行），玩家确认要进再往里走（≤ 2.5 m 触发）。
- **工程落点**：`GameDirector` 增加 `RouteModifier`（枚举 `Normal, EliteGauntlet, TreasurePath, BloodRush`）字段与 `NextMapRouteModifier` 存 `RunState`；`OpenExit()` 改为生成 2 个 `MapExit`（`MapExit` 组件加 `targetRouteModifier` 字段，`MapExit` 触发进入时不再直接读单一入口，而是通知 `GameDirector.EnterExit(routeModifier)`）；`GameDirector` 场景重载 `Awake` 读到 `ActiveRouteModifier` 后调整本图的 `WaveTable` 倍率/敌人修正（用一个 `RuntimeWaveModifier` 乘区，不直接改 `.asset` 资产文件防止编辑器里资产被污染！**切记不可在运行时修改 ScriptableObject 资产字段而不还原——打包后无碍，编辑器下会写脏资产，用运行时字典倍率传给刷怪计算或克隆一份 `WaveTable` 临时实例**）、宝箱数量与初始奖励。
- **验收断言**：
  1. 玩家不进入光柱时两扇门都不触发；选择「险径」光柱后下一图 `RunState` 记录对应 `RouteModifier`，波次刷怪加成与赠送奖励恰好生效一次。
  2. 选择「常规」光柱时下一图完全走原规则（回归验证第 3 张地图仍是末位无尽逻辑不被分支改乱）。

#### E4. 藏宝室特殊挑战房（4 种规则）
- **状态**：未开始 | **成本**：M | **梯队**：第 3 梯队 | **前置**：E1（晶币）+ **E2-0 波间整备阶段**；奖励池建议已有 A1 专有卡（若有 B3 进化池则奖励更丰厚）
- **借鉴**：枪火藏宝室（特殊规则房间）、Dead Cells 限时门与诅咒宝箱、Hades 混沌房。
- **规则草案**：
  - **入口**：每张图开局时在场地外围（距中心广场 > 25 m 的可站立点；迷宫图放在出生房侧壁旁）生成一道悬浮的「藏宝室裂隙门」（紫青色旋转光环 + 地面光柱，视觉区别于 Boss 后的主题色入口）。每张地图刷 **1 道**，走近水平距离 ≤ 2.5 m 显示「按 E 进入藏宝室：{本图挑战类型名}」。**挑战类型在进门前就明确公示**，玩家根据自身构筑强弱决定是否挑战。**每道裂隙门整局限进 1 次**，完成或放弃后关闭。
  - **可进入时机（安全窗口规则）**：裂隙门只在以下两种安全阶段可进入：
    1. **波间整备阶段（`Phase.Breather`，由 E2-0 提供）**：从挑战房返回后，若当前仍是 `Breather`，将剩余整备倒计时重置为 **10 s**。
    2. **Boss 后光柱已开启且未进入的阶段（`Phase.ExitOpen`）**：因该阶段本身只有玩家走进光柱（水平距离 ≤ 2.5 m）才切图，不会自动推进，挑战往返原地传送不影响光柱状态；从挑战房返回后光柱保持原状（注意把玩家传送回**裂隙门入口坐标**，不在光柱 2.5 m 圈内，防止回来自动进下一图）。
    - 在 `Fighting` 战斗波进行中按 E 进入裂隙门会被拒绝，并提示「请在波次间隙（整备阶段）进入挑战」——避免玩家在挑战房内时主战场波次仍持续推进导致回来被围。
  - **场地实现（同场景远端平台，不新建 Unity 场景）**：在**当前地图中心沿 -Z 方向偏移 400 m（即 `(0, 0, -400)`，远离所有主场地建筑与刷怪点）**的位置，进入挑战时运行时生成一座 **60 m × 60 m 封闭战斗平台**（厚地面板 BoxCollider、四周 5 m 高围墙带碰撞、4 个 2 m 高掩体块、专属深色地面材质区分）。进入与返回均播放 **0.3 s 黑屏淡入淡出**（复用 GDD-003 的淡入淡出黑色 Image 组件思路，sortingOrder 高于普通 HUD、低于死亡/面板），记录并恢复玩家原坐标与镜头朝向；`Time.timeScale` 全程保持 1（选奖励三选一时才临时为 0）。
  - **4 种挑战规则（每张图随机选定 1 种并在裂隙门提示中写明）**：
    1. **限时猎杀**：**60 s** 内累计击杀 **35 只**敌人（平台四角持续分批刷怪，60 s 理论刷出总量约 55 只，供玩家边跑边打）。提前杀满 35 只立即成功并发放奖励：**1 次高稀有权重三选一（Rare/Epic 权重提升至合计 ≥ 80%）+ 60 晶币**；倒计时结束未杀满判失败，保底给 **20 晶币**安慰奖。最后 10 s 屏幕边缘红框闪烁提示催节奏。
    2. **诅咒宝箱**：平台中央放一个金色诅咒箱，玩家靠近按 E 开启后，界面顶部显示「诅咒进度：0 / 20」，随后平台分批刷出共 **25 只**敌人供击杀。**累计击杀满 20 只即解咒成功**；解咒前**玩家每受到 1 次敌方伤害（包括护盾吸收的受击，判定方式与「无伤试炼」一致）立即扣除当前生命的 30%**（扣到不足 5 HP 时最低只扣到剩 1 HP，诅咒本身不直接把人扣死；若被怪物攻击正常打倒则按正常死亡结算）。扣血不会清空已累计的击杀进度。解咒奖励：**连续进行 2 次三选一（第一次选完立即出第二次面板）+ 80 晶币**。平台旁始终设有一个「撤离裂隙」交互点，按 E 可放弃剩余奖励直接返回主场地（已扣生命不返还）。
    3. **无伤试炼**：平台一次性刷出一波高密度组合（20 只蜂群 + 6 只远程 + 2 只自爆，血量按当前地图 `EnemyTypeConfig` 正常缩放），只要**全部击杀完**即算通关。通关时若本挑战全程**未受到过任何敌方伤害（含护盾吸收的受击，即订阅 `PlayerHealth.Damaged` 只要触发即算破无伤）**，获得大奖：**专属三选一共 3 个选项（选项 1：随机 Epic Buff；选项 2：当前武器 Mk +1 级，满级则替换为 80 晶币；选项 3：随机进化卡或随机 Rare Buff）**，并弹金色横幅「完美无伤！」；若中途破过无伤但最终杀完敌人，给基础安慰奖 **30 晶币**。平台 HUD 常驻一行状态文本「无伤状态：保持中 / 已破（仍可拿基础奖）」。
    4. **立体跑酷台**：平台内由代码搭建 **10 个浮空跳台**（石质方块台，台面尺寸 3 m × 3 m）。**第 1 台台面高度 y = 1.2 m，之后每台固定垂直高差 1.2 m（第 10 台台面高度 y = 12.0 m）**，相邻台水平中心间距 4.5 m——垂直高差 1.2 m 严格小于玩家基础单跳高度 1.5 m，保证**没有任何二段跳卡的玩家也能纯靠基础跳跃通关**（这是数值硬约束，不可把高差写成 1.3 m 以上）。其中第 4、第 8 台做成**沿水平 X 轴左右平移**的移动台（振幅 ±1.5 m、周期 3 s，台面高度 y 不变，因此垂直高差恒为 1.2 m）。第 10 台台面上放免费开启的「天空秘宝箱」（开启后得 **1 张随机 Epic Buff + 当前武器 Mk +1 级**，若 Mk 已满则改为 **100 晶币**）。**限时 80 s** 内开箱即胜利；超时则按失败离开（无惩罚，可拿 10 晶币参与奖）。平台底部 y = 0 是实体软垫地板，跳落只掉回地面可重新起跳，**不设掉落伤害**，轻松调剂战斗节奏。
  - **挑战击杀的账本归属（重要规则）**：挑战房内的敌人死亡**正常计入本局击杀统计（供 F1 解锁条件、F6 结算统计使用）与血包掉落**，但**绝不计入 `WaveSpawner` 的主战场波次清波账本**（不能走 `WaveSpawner.Register` 加入 `_alive`，也不能占用 `_queue` 刷怪队列）。平台上的敌人全部由 `ChallengeRoomController` 自己的 `List<EnemyHealth>` 管理生成、存活与清理。

- **工程落点**：
  - 新建 `Arena/ChallengeRoomController.cs` 与 `Props/RiftPortalInteractable.cs`（实现 E2 定义的 `IInteractable`）。
  - **独立生成非波次敌人的方法**：在 `WaveSpawner` 中提取一个公开方法 `SpawnStandaloneEnemy(EnemyKind kind, Vector3 position, float healthMultiplier = 1f)`，内部复用现有刷怪时的预制体选择、`EnemyHealth.SetMaxHealth` 与 `EnemyTypeConfig` 移动/攻击属性初始化逻辑，**但不放入 `_queue` / `_alive` / `_reinforcementQueue`，返回生成的 `EnemyHealth` 引用**交给 `ChallengeRoomController` 持有。立项实现时检查 `EnemyController` 或 `EnemyHealth.Died` 是否有直接回调 `WaveSpawner` 的逻辑：若回调逻辑是「从 `_alive` 列表中移除该实例」，对不在列表中的实例 Remove 是无副作用空操作，安全；若回调里按数量递减计数器，则需给该敌人类打 `standalone` 标记跳过波次计数。
  - 玩家安全传送：记录 `Vector3 _returnPosition` → 黑屏淡入 → 临时禁用 `CharacterController.enabled = false`、修改 `transform.position` 到目标点（平台中心或返回原位）、`Physics.SyncTransforms()`、重新启用 `enabled = true` → 黑屏淡出（沿用 GDD-003 切换章节防止控制器缓存回拉的工程做法）。
  - `GameDirector` 加 `bool IsInChallengeRoom` 标记：挑战期间屏蔽主战场阶段自动推进（若进入前是 `Breather`，进入挑战时**暂停 `Breather` 倒计时**，挑战结束返回后再把 `_phaseTimer` 设为 10 s，避免玩家在 60 s 挑战房内主战场倒计时先归零！这一点比“倒计时继续走再重置”更严谨，直接冻结 `Breather` 倒计时最干净）；若进入前是 Boss 后光柱阶段，光柱实体保持在原坐标不动，玩家返回原裂隙门位置即可。挑战中途玩家死亡走正常 `OnPlayerDied` 流程（无需特殊复活，整个场景按死亡规则重载或回 Hub）。
  - 清理：挑战成功/失败/撤离后，遍历销毁 `ChallengeRoomController` 管理的所有存活敌人、临时掉落物与整个平台根 `GameObject`（在黑屏 0.3 s 内销毁完成并传送回玩家，画面干净无穿帮）。

- **验收断言**：
  1. 在 `Fighting` 战斗波中靠近裂隙门按 E 不进入且提示需在波间进入；在 `Breather` 或 Boss 后光柱阶段可正常进入，挑战期间 `Breather` 倒计时冻结，返回后重置为 10 s；在 Boss 后光柱阶段挑战返回后玩家落点为裂隙门原位置且不会误触发进下一图光柱。
  2. 进入挑战房传送后，`WaveSpawner.Pending + Alive`（主战场剩余敌人）数值不因挑战房刷怪与击杀而变化；挑战房内怪物死亡可正常掉落血包。
  3. 跑酷台任意相邻两台垂直高差均为 1.2 m（≤ 1.25 m），不带二段跳卡的玩家仅使用基础单跳可登顶开箱；移动台只在水平方向移动。
  4. 挑战结束返回后，远端平台所有敌人、箱子与平台物体全部销毁；诅咒宝箱在护盾全吸收受击时也会按「受击」触发扣血惩罚，而生命扣减不会低于 1（仅指诅咒扣血部分，怪物正常伤害仍可致命）。

#### E5. 环境交互与隐藏要素
- **状态**：未开始 | **成本**：S～M | **梯队**：第 3 梯队 | **前置**：B1（若冰桶走元素系统；也可独立用减速代替，不强依赖）
- **规则草案**：
  - **元素桶**（与现有 `ExplosiveBarrel` 并列，每图摆 8～12 个，开局由 `ArenaBuilder` 或新 `BarrelSpawner` 按场地可摆放点放置）：
    - **寒冰桶**（冰蓝发光罐，HP 30）：打爆后对半径 **5.5 m** 内所有敌人附加「寒霜 3 层」效果（冻结普通怪 2 s、精英/Boss 减速 40% 持续 2.5 s，若 B1 未上线则直接用自带减速组件）。寒冰爆发对玩家完全无伤害与减速影响（友好环境道具，鼓励玩家主动引怪到桶旁打爆利用）。
    - **雷暴桶**（金黄电弧罐，HP 30）：打爆后向半径 12 m 内最多 **6 个**敌人跳跃电弧，每个受到 **180% 玩家当前武器单发伤害**（或固定基础 80 点随地图波次成长的伤害，用玩家伤害更跟构筑）并麻痹 0.5 s。
    - 赤砂图的普通爆炸桶可给外观加火焰尾迹不改逻辑（已有爆炸桶逻辑稳定）。注意**元素桶不在 `WaveSpawner` 敌人账本里**，打爆不影响清波（与 `ExplosiveBarrel` 一致）。
  - **隐藏裂缝墙（迷宫图专属玩法）**：第 3 张幽影林苑是程序化迷宫，生成时从非主路径（离 `StartCell → BossRoom` 主 BFS 路径较远）的**墙格**中挑 1～2 个与某个未使用闭合格或外圈相邻的位置，人工**挖出一个 2×2 物理格的隐藏密室**（生成时直接标记为 `SetWalkable` 但**在小地图迷雾中默认不揭开**——`MinimapHud` 自然遵循迷雾，无需特判！），然后在密室的 1 个入口格摆一面「裂缝树墙」（可见的藤蔓岩石障碍模型，带 BoxCollider 与一个轻量 HP 组件 HP 250，头顶/表面有微弱紫色裂纹发光提示细心玩家）：
    - 这面墙**不在小地图上显示为可通行路面**（注意 `MazeGrid.IsWalkable` 初始设为 false 使 BFS 寻路不穿墙、小地图按墙画，等墙被打爆后再 `MazeGrid.SetWalkable(cell, true)` 更新格子并刷新小地图——看 `MinimapHud` 是否每帧重画迷雾格子，若它缓存网格需要调用其刷新方法）。
    - 墙被打爆后（`DamageText` 正常跳伤害让玩家知道打得动、裂纹越来越亮），销毁碰撞与模型，开通通往密室的格子。密室里放：**1 个免费的稀有宝箱（必出 Rare 以上或 Mk+1）+ 3 堆晶币（共 60）**——爱探索、打墙试秘密的玩家获得大奖励。
    - 迷宫外圈边界由现有外圈隐形碰撞墙保护，隐藏密室只在内圈选取绝不挖穿最外圈围墙。
  - **弹跳垫（两图通用）**：在竞技场（地图 1、2）角落各放 2 个「弹跳平台」（2×2 m 圆盘带青色上升箭头纹，无碰撞遮挡，踩上时水平距离 ≤ 1.2 m 且玩家脚底 y 接近盘面时触发）：给玩家一个向上初速度使跃起高度达 **6 m**（`v = sqrt(2 * 24 * 6) ≈ 17 m/s` 的竖直冲量），空中朝某方向（平台旁斜指高空平台的浮空岛）可跳过去。
    - 场地里搭 **1～2 个浮空奖励平台**（位于 y = 6 m 高处、面积 6×6 m，四周无墙），上面放 **1 个高空晶币/宝箱奖励**（上去捡到后给「空中补给包」：随机 Buff 或血包，且平台上能看到全场俯瞰视野——纯奖励不强制，喜欢探索的上去拿）。
    - 玩家从高处落下正常受重力落地（游戏目前掉落伤害为 0，不会摔死，只有 `y < -20f` 保护回出生点——浮空台在场地内掉下落在地面 y=0 很安全）。
- **工程落点**：元素桶参照 `ExplosiveBarrel`（它如何实现被子弹命中触发爆炸——实现 `IDamageable` 让 `PlayerWeapon` 射线能打中，在 `TakeDamage` 扣血到 0 触发爆炸与销毁，直接照搬接口实现）；隐藏墙新建 `Props/BreakableSecretWall.cs`（实现 `IDamageable` + `MonoBehaviour`）与 `MazeBuilder` 生成末尾挂钩（修改 `MazeGrid` 可行走标记前先确认小地图刷新时机——查 `MinimapHud` 如何采样 `MazeGrid.IsWalkable`，若是每帧或 0.2 s 定时重绘采样则改 `SetWalkable` 自动生效，若是启动时一次性烘焙贴图则加一个公开刷新方法）；弹跳垫新建 `Props/JumpPad.cs` 调用给 `PlayerController` 新增的 `public void AddVerticalImpulse(float velocity)`（直接设 `_verticalVelocity = velocity`）。
- **验收断言**：
  1. 寒冰桶被打爆冻结 5.5 m 内敌人且不伤害玩家；雷暴桶电弧最多跳 6 个目标；桶不计入敌人数量。
  2. 隐藏裂缝墙未打爆时玩家与敌人寻路都不能穿过（`MazeGrid.IsWalkable` 为 false）；打爆后格子变可走、玩家能进入密室开箱，且不破坏迷宫最外圈封闭性（外圈墙体完好）。
  3. 玩家踩弹跳垫能跳上 y=6 m 平台，落地后跳跃功能正常无卡死。

---

### F 类：局外成长、角色与长线重复可玩性

#### F1. 横向解锁池（武器/卡牌/装备成就解锁）
- **状态**：未开始 | **成本**：M | **梯队**：第 4 梯队 | **前置**：B/C 扩充后拥有足量“可解锁而不伤基础体验”的新内容
- **借鉴**：RoR2 挑战解锁物品（每个物品/角色有具体挑战条件，完成后永久加入掉落池）、Dead Cells 图纸投入收藏家解锁。
- **设计原则**：**“解锁是增加新玩具，不是把基础平衡必需的卡锁住”**。初始卡池本身必须完整好玩（A1 专有卡建议大部分直接开放或仅少量高阶专有需解锁，避免新手期构筑太薄）。
- **规则草案**：
  - 初始开放：8 把基础枪（AK、SMG、Pistol、Revolver_Small、Knife_1、Shotgun、Sniper、GrenadeLauncher）+ 现有基础 26 张 Buff（A1 新专有也全开放）+ 初始灵佑 5 个。
  - **首批可解锁内容（18 项左右）**，每项绑定一个清晰可完成的挑战条件：
    | 解锁内容 | 类型 | 建议解锁条件 |
    |---|---|---|
    | 左轮 Revolver | 武器（稀有手枪） | 单局累计暴击击杀 40 次 |
    | 战术刀 Knife_2 | 武器（近战） | 用近战武器累计击杀 80 只敌人（跨局累计或单局 50 只，选**跨局累计**更轻松友好） |
    | 铁锹 Shovel | 武器（近战重击） | 用近战单次攻击同时命中 ≥ 3 个敌人（触发一次即可， HUD 横幅提示达成） |
    | 短管炮 ShortCannon | 武器（霰弹） | 通关第 1 张地图（击杀冰封 Boss 至少 1 次，无需整场通关） |
    | 重型狙击枪 Sniper_2 | 武器（史诗狙击） | 单次单发（含穿透合计前首目标）伤害 ≥ 400 |
    | 火箭筒 RocketLauncher | 武器（史诗爆炸） | 用爆炸物/溅射累计击杀 100 只敌人（跨局累计） |
    | 「玻璃」月相卡（F3） | 新卡入池 | 以生命低于 30% 状态连续击杀 30 只怪（或单局受伤后 5 秒内反杀 10 怪，简化为：单场 Boss 战结束时剩余生命 ≤ 20% 且获胜） |
    | 「磁轨贯穿」等超频（C4） | 新改造入池 | 对应枪改装到 Mk.V 一次（每种枪首次 Mk.V 解锁该枪专属超频卡进入后续卡池） |
    | 新主动装备（B5 部分） | 新装备入池 | 例如：用集束手雷单次爆炸炸死 ≥ 6 只怪 → 解锁「电磁轨道炮」入装备池；累计释放主动装备 100 次 → 解锁「哨戒炮台」入池；零伤清完任意一波（非第 1 波）→ 解锁「能量护盾脉冲」。 |
    | 新灵佑（B4 高阶款） | 新灵佑入池 | 例如：不选任何武器卡通关第 2 图 → 解锁「利刃宗师」；一局拿到 ≥ 4 张专有卡并通关第 2 图 → 解锁「孤狼」。 |
    | 新角色原型（F4） | 新角色可出战 | 如「幽灵游侠」：累计冲刺 200 次解锁；「爆破狂人」：累计用溅射/爆炸击杀 300 只怪解锁；「重装壁垒」：累计护盾吸收伤害达 3000 解锁。 |
  - **解锁即时反馈**：达成瞬间（或当帧战斗安全后）屏幕上方弹出金色横幅「🏆 新内容解锁：{名称} — {解锁描述}」，音效提示；若解锁的是武器或角色，营地对应模型上的锁标识去掉；死亡/通关结算面板底部列出本局解锁的所有新内容。
  - **注意卡池稀释问题**：随着解锁卡变多，玩家想要的特定流派卡占比会下降（RoR2 也有“ban 物品”社区诉求）。配套做一个小功能：营地图鉴面板里玩家已解锁的卡可以手动勾选「**暂时封存（Ban）**」（最多同时封存 N 张，比如最多封存已解锁卡的 20%，防止把池子 ban 空），发牌 `OfferFilter` 排除被封存卡——大幅提高构筑自由度与重复可玩性（成本极低，在 `OfferFilter` 加一个 `HashSet<string> BannedIds` 判断即可）。
- **工程落点**：新建 `Progression/UnlockManager.cs`（静态类，仿 `TalentTree`：`PlayerPrefs` 键 `roguetps.unlocks.v1` 存 JSON `{ unlockedIds: [...], counters: {...}, bannedIds: [...] }`；`UnlockDefinition` 静态表 `{ id, title, description, category, Check(UnlockContext) 或事件钩子 }`）。统计计数来源：订阅 `PlayerWeapon.ShotHit`（暴击与伤害）、`EnemyHealth.Died`（击杀归因：记录致死伤害来源标签 `DamageSourceTag`（近战/枪/爆炸/技能/召唤）——**给 `EnemyHealth.TakeDamage` 可选参数加来源标签会改所有调用点？默认参数 `DamageSourceTag source = DamageSourceTag.Weapon` 不破坏现有调用**，顺手支持解锁条件统计！）、`WaveSpawner` 波次完成事件（检测本波是否受伤——订阅 `PlayerHealth.Damaged` 记波内受伤标志）、天赋 `TalentTree` 不计解锁逻辑耦合；`WeaponCatalog` 加 `IsUnlocked(weaponName)`、`OfferFilter` 加未解锁与已封存过滤（**换枪卡与改装卡都要过滤未解锁武器**，否则改装一把未持有的锁定枪逻辑会乱——改装卡本来就要求当前手持该枪才出现，已天然过滤，主要是 `WeaponCatalog.CreateCard` 换枪卡要过滤）。`TalentTree` 的「军械库：开局随机 Rare 武器」也必须只从**已解锁**的 Rare 武器里随机！
- **验收断言**：
  1. 未解锁的「火箭筒」不出现在 `OfferUpgrades` 候选、不出现在随机换枪卡、也不被天赋「军械库」随机出来。
  2. 达成解锁条件后 `UnlockManager.IsUnlocked(id)` 立即为 true 并写入 `PlayerPrefs`，重开游戏进程后仍然保持已解锁；横幅只弹一次不重复弹。
  3. 被封存的卡不进三选一候选；若可用卡池被过滤到不足 3 张，`UpgradeCatalog.PickRandom` 现有兜底仍能正常发牌不报错不卡死。

#### F2. 惩罚契约 Heat + 神器/规则变体试炼
- **状态**：未开始 | **成本**：M | **梯队**：第 4 梯队 | **前置**：按词条勾选时检测对应模块是否已实现（如词缀 Heat 依赖 D1）
- **借鉴**：哈迪斯惩罚契约 Heat、RoR2 神器 Artifacts、枪火重生每日试炼（怪奇梦境/规则变体）。
- **规则草案**：
  - **模式入口（营地）**：在营地天赋祭坛旁加一个「**契约石碑**」（石碑方块 + 幽紫符文火把光，或悬浮石碑），走近按 E 打开契约面板（纯代码 UGUI，与 `TalentTreePanel` / `HubMapPanel` 同风格，与它们互斥开关：石碑面板打开时 Tab/M 不响应，按 Esc 或点关闭按钮关闭）。从营地正常进关（按 E 营门）或按 M 选图时，把当前契约配置带入新 `RunState`。
  - **面板分两个区**：
    - **A 区：挑战契约（Heat 叠加制，可多选累加）**。列 12 条可勾选词条（每条 1～4 Heat，部分有 I/II 档可调档位按钮），面板顶部实时显示「当前 Heat：X 点 · 结算天赋点加成：+{X×10}% · 晶币获取加成：+{X×8}%」：
      | 词条 | Heat | 效果 |
      |---|---|---|
      | 敌潮汹涌 I / II | 2 / 4 | 每波敌人数量 +25% / +50%（对小怪数量做整体乘算并向上取整，Boss 波护卫同样吃） |
      | 精英横行 I / II | 2 / 4 | 每张非首图额外 +1 / +2 只精英（若 D1 未实现则隐藏此词条或降级为额外重装怪） |
      | 脆弱之躯 I / II | 2 / 4 | 玩家受到的所有伤害 +20% / +40%（在护甲减免前乘算） |
      | 精简抉择 | 4 | **每次三选一变为二选一**（Boss 奖励仍三选一给点慰藉，或者全二选一更狠——定为普通波二选一，Boss 保持三选一） |
      | 能量屏障 | 2 | 所有非 Boss 敌人出场自带 20 点护盾（受击先扣盾，类似减 1 次小伤） |
      | 荒野狂奔 | 2 | 敌人移速 +15%、攻击间隔 -15% |
      | 物资紧缩 | 2 | 血包掉率减半、商店与宝箱价格 +30% |
      | 天赋封印 I / II | 2 / 4 | 开局应用天赋时，从天赋树最底层（无前置依赖的一层开始）封印 4 / 8 个已加点 rank（按节点从根到叶扣除 ranks，直接对 `TalentTree.ApplyTo` 前生成一个“扣除后副本 ranks”计算，不改玩家存档真实天赋！） |
      | 弹幕增殖 | 3 | 敌方远程/Boss 弹丸体积 +35%、弹速 +20% |
      | 狂暴时刻 | 2 | Boss 战持续超过 40 s 后，Boss 攻速与移速每秒 +3%（上限 +60%） |
      | 脆弱的护盾 | 1 | 护盾被打碎后的回复延迟 +3 s |
      | 连锁恐慌 | 3 | 自爆怪的爆炸半径 +50%、引信时间 -25% |
    - **B 区：规则变体试炼（整局规则包，单选，0 个 = 标准规则，与 A 区 Heat 可叠加或选规则包时锁定 Heat 二选一——建议规则包与 Heat 互斥，简单清晰：选「标准规则」时才可调 Heat 词条；选一个「试炼规则包」则 Heat 区变灰提示「试炼规则包下不可叠加契约」）**。初版 6 个规则包：
      1. **玻璃天平**（RoR2 玻璃）：所有单位（玩家与全部敌人）造成的伤害 ×3，生命上限 ×0.3（玩家基础 100→30 HP，一枪残血；敌人蜂群 30→9 HP，AK 一枪秒，攻速走位与远程先手的极限博弈）。护盾不受影响或同缩（护盾同缩 0.3，简洁）。
      2. **指挥权柄**（RoR2 指挥）：三选一不再随机，而是每次弹出**当前所有可用卡的自选列表**（过滤掉满层/未持专有/未解锁，按稀有度分栏展示卡片按钮，玩家从列表中自由挑 1 张；重掷键在此模式禁用改为「刷新无意义」隐藏重掷按钮，改为可翻页）。适合硬核构筑玩家爽玩特定组合与测试极限 DPS。
      3. **囤货诅咒**（灵感源自枪火「经济压力」）：**每持有 20 晶币，玩家最大生命降低 2 点**（实时按 `MaxHealth = Max(15, 基础最大生命 - Floor(Coins / 20) * 2)` 重算，生命上限最低压到 15；扣除上限时当前生命同比例下调但不低于 1）；作为对价，本局**晶币掉落数量翻倍、商店与宝箱价格减半**。玩家必须勤跑行脚商与铁砧台把晶币花出去以维持生命上限，囤钱越多越脆弱。生命上限倍率与 Heat 词条等其它上限修正分开乘算，跨图恢复时按钱包晶币数重算一次修正，不重复累扣。
      4. **祸福同箱**：开局灵佑选择完成后（未做灵佑则在第 1 波 `Intro` 前），立即随机直接发放 **3 张互不相同的 Epic Buff + 3 张互不相同的 F3 月相诅咒卡**（不走玩家手选，直接入账生效；若 F3 尚未上线，负面部分改为随机附加 3 项固定负面修正：移速 -15%、受到伤害 +20%、暴击率 -15%），且本局这些诅咒不可移除；作为补偿，玩家后续每次三选一的 Epic 稀有度权重额外 **+30**。
      5. **元素风暴**：若 B1 已上线，每张地图随机一种元素本图伤害 ×2，另一种元素本图完全失效（免疫/无伤害，横幅明确告知「本图元素法则：火焰强化 ×2 · 寒冰失效」），第 3 张图起随机改为「每波开始时轮换生效元素」。
      6. **不死军团**：所有非 Boss 敌人死亡时有 **30% 概率**在原地留下一个持续 2.5 s 复活茧（发光卵囊），2.5 s 后若茧未被打爆则以 50% 血量复活（茧有 40 HP 可被玩家顺手打爆，打爆有碎裂反馈）；作为奖励，所有击杀晶币与血包掉率 +50%（**复活茧必须正确处理 `WaveSpawner` 账本**：茧阶段敌人已死会从 `_alive` 移除，如果茧不算敌人会导致玩家杀了只剩最后一只变茧时波次直接判定胜利通关！所以茧必须作为一个有 HP 的实体**走 `Register` 或阻止清波计数**——初版简化：死亡怪物直接以 30% 概率在原地延迟 1.5 s「原地诈尸」并在 1.5 s 内处于可被打死的骷髅/残骸态继续占用一个“待复活”计数，由 `WaveSpawner.SpawnReinforcements` 或一个 `PendingRevives` 计数并入 `IsWaveCleared` 判断。为稳妥初版先跳过复杂复活账本，改为「**残血狂暴**」规则包：**非 Boss 敌人生命值首次低于 35% 时进入狂暴：体型涨红、移速 +40%、伤害 +25%**——零账本风险，依然非常有压迫感和新鲜感！把复活机制留作以后有精力再做）。**推荐初版用「残血狂暴」替换「不死军团」**，避开清波账本陷阱。
  - **奖励加成结算**：契约/规则包生效时，F6 统一结算函数的结算基础点数乘以 `(1 + Heat × 0.1)`（或试炼规则包固定乘 1.3），向下取整；在 `RunState` 记录 `ActiveHeat`、`ActiveChallengePackId`、`ActivePactIds`（及档位），场景重载后全部恢复。**`AwardRun` 目前只在死亡调用**，配合 F6 的主动撤退一起改：`RunState` 增加 `TalentAwarded` 防重入，死亡或主动撤退时调用一次结算（按当前进度给分）。
- **工程落点**：新建 `Progression/ChallengePactCatalog.cs`（数据与运行时倍率聚合器 `PactModifiers`：敌人数量倍率、玩家受伤倍率、三选一选项数（2 或 3）、敌方护盾附加、商店价格倍率、敌方弹速/体积倍率、天赋封印数、规则包枚举等，全部集中在一个静态/单例配置对象里，各系统读取，不散落查询）；营地新建 `Hub/HubPactPanel.cs` 与石碑交互（照抄 `HubMapPanel` 开关互斥、`TalentTreePanel` 纯代码 UGUI 风格，显示当前 Heat 与每个词条按钮切换）；`HubDirector.EnterArena` 把面板里勾好的词条写入新 `RunState`；`GameDirector.Awake` 在 `TalentTree.ApplyTo` 前后按 `PactModifiers` 应用（天赋封印需在 `TalentTree` 加一个可选的“按覆盖 ranks 计算加成”的辅助接口，不修改玩家真实存档）。HUD 顶部小字常驻显示当前激活的「Heat N」或「试炼：玻璃天平」。
- **验收断言**：
  1. 勾选「精简抉择」后普通波三选一只有 2 张候选（无空卡槽残留），切图后依然为 2 张。
  2. 「玻璃天平」下玩家与敌人最大生命均变为基础 ×0.3、双方造成伤害 ×3（打一发 AK 对蜂群一击必杀，玩家被近战摸一下也极痛），切图重载后效果不丢不叠乘。
  3. 契约面板打开时天赋面板与选图面板不会同时弹出；主动退出/死亡结算后契约配置保留在营地供下一局继续使用（或提供一键清空按钮）。

#### F3. 诅咒卡 / 月相卡（高风险高回报）
- **状态**：未开始 | **成本**：S～M | **梯队**：第 4 梯队（可与 F2 同批，F2「祸福同箱」直接调用） | **前置**：无硬依赖（有洗练/替换渠道体验更好）
- **借鉴**：RoR2 月球物品、枪火诅咒秘卷、哈迪斯混沌祝福。
- **规则草案**：
  - 新增一档特殊卡视觉：**紫黑色边框 + 「月相」标签**（`UpgradeRarity` 不改枚举以免稀有度权重逻辑变动，在 `UpgradeDefinition` 加 `bool IsCursed` / `Scope` 不动，标签在 `HudController.RarityLabel` 优先判断 `IsCursed` 返回「月相 · {原稀有度}」，卡片底色叠深紫 30%）。
  - 入池规则：所有「月相」卡注册进 `UpgradeCatalog` 静态列表（供 `RunState` 引用持久化！）但**默认不进普通随机 `All` 抽取池**（或设独立开关与概率）：普通三选一中有 **6% 概率**某个 Buff 卡位替换为一张月相卡（玩家身上没有「月相亲和」时保持低概率刺激偶遇，不喧宾夺主）；F2「祸福同箱」开局直接发 3 张月相卡、混沌类藏宝室奖励池可定向出月相卡。月相卡也有 `MaxStacks` 上限防止无敌。
  - **首批 10 张月相卡**：
    1. **塑形玻璃**（Rare，唯一）：伤害 +100%，生命上限 -50%（选取时立即扣上限并等比压缩当前血量比例，最低保留 1 HP；**死亡/死亡重开正常清除，不做跨局惩罚**）。
    2. **石流肩甲**（Common，上限 2）：生命上限 +60（并立即回复 60），移速 -12%。
    3. **轻灵肩甲**（Common，上限 2）：移速 +20%，受到的伤害 +15%。
    4. **鲜血渴望**（Rare，唯一）：普通「以战养战」与击杀回血效果全部失效，但你的暴击率 +25%、暴击伤害 +50%。
    5. **狂血沸涌**（Epic，唯一）：每秒流失最大生命的 1%（生命低于 15% 后停止流失保底不自杀），获得伤害 +45%、移速 +15%。
    6. **沉重准星**（Rare，上限 2）：散布 -50%、射程 +30%，射速 -15%。
    7. **贪婪核心**（Common，上限 2）：晶币掉落与商店折扣收益 +40%（或捡血包回血 +30%，若无晶币时），但每次三选一中武器改装卡不再出现（不刷改装只刷 Buff，或反向上限）——简化纯通用：**击杀敌人有 20% 概率额外掉落晶币/血包，但你的护盾回复速度 -40%**。
    8. **反震直觉**（Rare，唯一）：受到伤害时向四周释放一圈冲击波对 6 m 内敌人造成 250% 伤害（CD 1.5 s），但你的生命上限 -20。
    9. **孤注一掷**（Epic，唯一）：生命高于 80% 时伤害 +70%，生命低于 80% 时伤害 -10%（鼓励满血高手保持无伤，配合 C1 冲刺与护盾）。
    10. **过载扳机**（Epic，上限 1）：射速 +60%，单发伤害 -18%，散布 +80%，击退 -30%（远距泼水换高射速，近战泼水收益更高，远近取舍鲜明）。
- **工程落点**：`UpgradeDefinition` 加 `bool IsCursed`；`UpgradeCatalog` 建 `CursedCards` 列表并在 `BuildAll` 中构造（放进 `All` 以兼容 `RunState` 静态引用，但在 `OfferFilter` 默认排除 `IsCursed` 卡，发牌时由 `GameDirector` 按 6% 概率专门从 `CursedCards` 过滤可用项后挑 1 张替换进去，或 `OfferFilter` 加 `AllowCursed` 参数）；`PlayerHealth` 减生命上限时注意已有 `AddMaxHealth` 是否支持负值（查一下 `PlayerHealth.AddMaxHealth` 实现对负数的 Clamp 处理，必要时新增 `ModifyMaxHealth(float delta, bool clampCurrent)` 安全处理当前血量等比缩放）；`WeaponModifiers` 本身支持负数加减（`DamageAdd = -0.18f`、`FireRateAdd = 0.6f` 直接可用）；条件类（鲜血渴望禁击杀回血、狂血沸涌流血、孤注一掷高低血阈值）放 `ConditionalBuffs` 每帧更新（沿用现有 `Apply()` 模式但注意 GDD 提到的“每帧覆写 `DamageBonusMultiplier`”陷阱——项目现已改为条件倍率层，新增条件必须接入现有的乘积/求和提供者里，不要直接覆写公共字段）。
- **验收断言**：
  1. 「塑形玻璃」选取后 `MaxHealth` 减半、当前血量不超过新上限且不低于 1，伤害修正翻倍；跨图切换后效果仍保留且不重复扣血上限（验证 `RestoreFrom` 不会把 `MaxHealth` 二次减半！——**重点**：负向属性修改如果既写进了 `General` 修正、又在 `PlayerHealth` 上限上扣了一次，恢复时 `MaxHealth` 是从 `RunState.MaxHealth` 恢复还是从 `BaseMaxHealth` 重算？`RunState` 有 `MaxHealth` 字段直接快照恢复，只要 `ApplyUpgrade` 只在选取时执行一次、`RestoreFrom` 只恢复快照不重跑 `ApplyUpgrade`，就不会重复扣！检查现有 `MaxHealth` 卡「急救包」是怎么存取的，沿用同一机制即可）。
  2. 「狂血沸涌」流血不会把玩家直接流死（血量 ≤ 15% 上限即停）。
  3. 月相卡默认不出现在普通池随机抽样里，只在低概率事件/F2 特殊规则注入时出现。

#### F4. 多角色 / 战术原型 + 专属觉醒池
- **状态**：未开始 | **成本**：M～L | **梯队**：第 4 梯队 | **前置**：B5（主动装备/技能区分角色），B/A1 卡池扩充（让专属池有得可抽）
- **借鉴**：枪火重生英雄（太子元素猫、行者分身/镇妖索、新英雄能量屏障）+ RoR2 幸存者技能组 + Ball x Pit 角色规则改写。
- **规则草案**：
  - **外观零新模型方案**：复用 Player 预制体与骨骼动画，换不同主色调材质变体（`_BaseColor` 换色或专用材质实例）+ 头顶/肩部/背部小配件（如游侠背后轻披风块、爆破手背上弹药箱方块、壁垒肩上重护甲片），一眼能区分。营地中央篝火旁立 **4 个角色雕像/化身桩**（每个站姿展示该角色招牌枪并缓慢呼吸/旋转，头顶标牌写角色名），玩家走近按 E 切换出战角色（`HubDirector` 保存所选 `archetypeId` 到 `PlayerPrefs` 并在出生时应用）。
  - **角色四件套**：`ArchetypeDefinition`（纯 C# 数据：`Id, Title, Color, Description, StartingWeaponName, StartingEquipmentId, PassiveDescription, ApplyPassive(GameDirector), ExclusivePoolTag`）。
  - **首批 4 个战术原型**：
    1. **先锋突击手（Vanguard，默认初始解锁）**——赤橙点缀色
       - 初始武器：AK；初始主动装备：集束手雷。
       - 被动规则：每波开始后前 6 s 内，射速 +15%、移速 +10%（开局先声夺人）。
       - 专属觉醒池（8 张，通过特殊「觉醒」节点获得，见下）：「先发制人强化」（波初增益延长到 10 s）、「步枪专精」（手持步枪时弹丸伤害 +20%）、「手雷扩容」（集束手雷分裂小弹数 +4）、「战场老兵」（每击杀 1 个精英永久在本局 +4% 伤害，可叠无限层——精英击杀计数钩子）等。
    2. **幽灵游侠（Ranger）**——冰蓝白色（建议条件解锁或初始开放供测试，正式可绑定 F1 解锁）
       - 初始武器：SMG；初始主动装备：寒冰新星（或专属「烟雾弹」：投掷一团 6 m 半径持续 5 s 烟雾，烟雾内敌人丢失目标原地徘徊或减速 50%，玩家在烟雾内获得 30% 闪避/减伤——初版直接用 B5 寒冰新星即可，专属感靠被动与觉醒池拉开；若有余力做专属烟雾弹很贴游侠）。
       - 被动规则：移速 +15%，切枪（B2 若已上线；无 B2 则改为「暴击击杀敌人后 2 s 内移速再 +20%」）后移速额外提升；暴击率 +5%。
       - 专属觉醒池：「幻影连击」（每次暴击后 1.5 s 内射速 +5%，最多叠 8 层）、「寒霜足迹」（移动时每隔 0.5 s 在脚下留 1.5 s 微霜区减速踩过的小怪 30%）、「游侠直觉」（生命低于 40% 时暴击率 +20%）、「双枪之心」（若 B2 在线：切枪冷却降到 0.05 s 且副手也共享 50% 游侠移速加成）。
    3. **爆破狂人（Demolitionist）**——赤红黄色
       - 初始武器：GrenadeLauncher；初始主动装备：集束手雷（或 B5 新增专属「遥控地雷」：按 F 布置一颗地雷在地上，最多同时存在 6 颗，敌人踩到 2 m 内自动引爆造成 350% 伤害，**再次按 F 不会远程引爆而是补雷**——简单可靠不用双击逻辑；若想遥控引爆做成装备专属 F 短按放雷/有雷靠近敌人自爆即可）。
       - 被动规则：所有溅射与爆炸范围 +20%，溅射比例 +15%；自身受到爆炸桶/自爆怪的伤害 -35%（防爆猝死，安全感强）。
       - 专属觉醒池：「焦土政策」（爆炸区域留下 3 s 燃烧地面）、「连锁反应」（被你的爆炸杀死的敌人有 40% 概率再炸一次 2.5 m 小爆炸，递归深度上限 2）、「大口径装药」（爆炸溅射伤害 +40%，但射速 -10%）、「爆破护盾」（每次用爆炸同时炸到 ≥ 4 个敌人时回复 15 点护盾，CD 1 s）。
    4. **重装壁垒（Bulwark）**——橙黄重甲色
       - 初始武器：Shotgun；初始主动装备：**能量屏障**（专属主动装备，CD 14 s）：在玩家正前方 2 m 处展开一面宽 4.5 m、高 2.6 m 的半透明蓝色能量盾墙，持续 **5 s**。**盾墙只拦截敌方弹丸、不阻挡玩家与敌人实体穿行**（不用实体挡人碰撞，避免把玩家自己卡位；实现为敌方弹丸移动步进时对盾墙矩形做线段相交检测，命中即销毁该敌弹并闪蓝光）。屏障存在期间，站在屏障后方 4 m 扇形区域内的玩家每秒回复 **12 点护盾**。屏障开启期间**再次按 F 可提前关闭屏障**，并立即向正前方释放一道宽 5 m、长 12 m 的冲击波，对范围内敌人造成 **200% 武器单发伤害**并击退 4 m（提前关闭后正常进入冷却）。
       - 被动规则：最大护盾 +40（开局自带能量护盾基础），受到的击退减少 50%，近战与霰弹对护盾已破或护盾满值时的敌人各有小额增伤（简化：护盾值 > 50% 时伤害 +12%）。
       - 专属觉醒池：「厚重壁垒」（护盾上限 +50，盾墙持续时间 +2 s）、「反射力场」（盾墙每拦截一发敌弹，向发射方向反弹一颗伤害 80% 的子弹）、「盾击冲撞」（冲刺结束时震退周围敌人并给自己 20 护盾，需 C1）、「不屈防线」（护盾归零后获得 3 s 伤害减免 40%，CD 10 s）。
  - **「觉醒」奖励节点（角色专属三选一的获取节奏）**：除了普通三选一外，新增独立的**觉醒奖励**——在以下时刻弹出（标题「{角色名} · 觉醒强化」）：**击杀第 1、2、3 张地图的 Boss 后各多给 1 次觉醒三选一**（Boss 后现在已有“普通三选一 → 开入口”，改为 **Boss 后先弹普通三选一，选完立刻弹觉醒三选一，两次都选完再开光柱**！这样 Boss 后奖励感翻倍，玩家对 Boss 战期待感暴增；且不需要做复杂经验等级系统，每个地图 Boss 觉醒一次节奏刚刚好，一局 3 图通关共拿 3 次觉醒，末位无尽每多过 5 波 Boss 也再送 1 次觉醒）。
  - **专属池抽取**：`ArchetypeDefinition` 定义该角色 8 张觉醒卡（每局限选 1 层、最多 8 张池里抽 3 张不重复，若玩家 3 次觉醒拿了 3 张后池子还有 5 张，完全够抽；无尽多次觉醒抽满后改为给「通用强化觉醒」：伤害 +15% 或生命上限 +20 或护盾 +30 无限可选不卡壳）。觉醒卡**只对所属角色出现**，其他角色抽不到。
- **工程落点**：`CharacterArchetype` / `ArchetypeCatalog`（静态数据表）；`UpgradeDefinition` 加 `string ExclusiveArchetypeId`（null 通用，非 null 仅该角色可抽）与 `bool IsAwakening`；`RunState` 加 `string ArchetypeId` 与 `int BossesDefeatedForAwakening` / 觉醒次数标记；`GameDirector` 在 Boss 波普通 `ChooseUpgrade` 完成后、进入光柱/下一波阶段前检查是否欠一次觉醒（`_pendingAwakeningOffer` 布尔或计数，处理跨图 `RunState` 也要存避免刚选完普通卡切场景丢觉醒），走与 B4 灵佑类似的面板复用分支（`_offerMode: Normal, CoreRelic, Awakening` 枚举区分当前面板在发哪种牌，`ChooseUpgrade` 按模式分发，代码结构干净不复制粘贴面板逻辑）；`HubDirector` 搭 4 个角色展示台（用 `WeaponPreviewRig` 思路实例化角色模型站桩或直接用玩家预制体复制一份禁用控制器只做展示 + 头顶角色名标牌），按 E 设 `PlayerPrefs` 存档并在 `HubDirector` 出生玩家时应用外观与 `PlayerWeapon` 初始枪；`TalentTree.ApplyTo` 的 `ApplyWeapon` 注意与角色初始枪优先级：天赋「军械库」（开局随机 Rare 武器）若点了的覆盖顺序明确为：**角色默认初始枪 → 天赋军械库（若触发则替换）→ 从 `RunState` 恢复携带枪**，在简报里写死这个优先级。
- **验收断言**：
  1. 切换不同角色进关后，初始枪、初始装备、外观主色、被动效果一致对应；专有池只包含该角色 `ExclusiveArchetypeId` 匹配或为 null 的卡。
  2. Boss 后先出普通三选一、再出觉醒三选一，两者都选完后才进入光柱开启阶段（末位图则进入下一波无尽准备）；中途死亡或切图不丢未选觉醒次数，也不重复发已选过的觉醒。
  3. 「重装壁垒」能量屏障开启期间敌方弹丸无法穿过屏障伤到后方玩家；提前按 F 关闭屏障能向前发出冲击波并进入冷却。

#### F5. 无尽回廊深化
- **状态**：未开始 | **成本**：S～M | **梯队**：第 4 梯队 | **前置**：D1 词缀、D3 多 Boss 技能组（这两项做完后无尽深化非常自然）
- **规则草案**：
  - 修改末位地图无尽尾段（第 3 张图第 11 波起）的规则：
    - **波次词条轮替（Mutation Wave）**：每进入新无尽波，从词条池抽 1 个全局怪物强化词条附加给本波刷出的怪（波次横幅显示「无尽第 12 波 · 本波变异：狂热之血」）：
      - 「迅捷之风」：本波怪移速 +25%；
      - 「厚质甲壳」：本波怪生命额外 +40%、护甲减伤 2 点；
      - 「自爆狂热」：本波死亡的小怪有 15% 概率原地小爆炸（对玩家 10 伤、对其他怪 30 伤）；
      - 「能量护盾」：本波怪出场自带 30 点护盾；
      - 「巨大化」：本波怪体型 ×1.25、击退抗性提升（血量同步 +30%）。
      每波词条不连续重复（记录上一波词条重抽一次）。实现方式：本波刷出的怪统一挂一个轻量 `WaveMutation` 组件存当前波词条，玩家清完波后该批怪已全灭所以无需跨波清理；`IsWaveCleared` 结算照旧。
    - **Boss 轮换与多 Boss**：无尽中每 **5 波**（第 15、20、25、30…波）固定为 Boss 波（修正现在 `bossEveryWaves = 5` 其实已保证第 10、15、20 波是 Boss 波！核实：`IsBossWave` 按 `wave % bossEveryWaves == 0`，所以第 15、20 波本来就是 Boss 波，只是模型/技能只有地图 3 那一套！改进点是**让无尽 Boss 轮换三张图的 Boss 技能组与外观/主题色，并在第 20 波起每隔一次有 30% 概率双 Boss 同场（两只 Boss 各自血量 ×0.65）**）。Boss 死后照样走 Boss 奖励流程（三选一 + 觉醒一次，不开光柱直接开下一波）。
    - **补给喘息**：无尽每清完 **3 波**非 Boss 波（例如 W12、W18 之类或每第 3 波），进入波间整备时额外送一次「免费补给三选一」或行脚商折扣刷新（简化：每 3 波结束额外弹一次普通三选一，让无尽构筑继续成长对抗怪物血量膨胀）。
    - **血量缩放防刮痧/防秒杀平衡**：现在超出第 10 行沿用第 10 行数量只加蜂群——把 `WaveTable.GetRow` 无尽分支微调为：从第 11 波起，**所有类型小怪每多 2 波各 +1 只**（重装、远程、自爆也缓慢增加，而非永远只有蜂群变多导致满屏只有小蜜蜂），蜂群仍按 `endlessSwarmPerWave` 增长但设单波软上限（如蜂群最多 60 只/波、其他各最多 20 只/波，防同屏超过 120 个 CharacterController 卡爆 CPU！**性能红线：同屏存活敌人数设硬上限 `MaxConcurrentEnemies = 60`（可在刷怪器队列里排队等前面死了再补刷，刷怪器本来就是队列 `_queue` 逐只刷出的，只需在刷出循环加一个“当前 `Alive >= maxConcurrent` 时暂停出怪计时等待”的判断即可，完全不破坏清波账本 `Pending = _queue.Count + _reinforcementQueue.Count` 因为排队的还在 `_queue` 里！**——这个并发上限对普通波也很有用，强烈建议顺手加上）。同时怪物 `healthPerWave` 线性成长在后期会被玩家武器指数 DPS 甩开，给无尽怪额外加一层**几何血量成长**：第 10 波后每多 1 波额外乘 `1.04^ (wave - 10)`（第 20 波约 1.48 倍、第 30 波约 2.19 倍）乘在血量上，让 30 波后的 Boss 和精英也能扛住玩家满配几千 DPS 几轮而不被瞬秒。
    - **无尽纪录与里程碑**：`PlayerPrefs` 记录历史最高到达波数（`roguetps.endless.bestWave`），死亡面板与营地石碑展示；每突破 10 的倍数波次（首次到达 15、20、25…波）弹横幅并额外奖励结算天赋点加成（每过一个 5 波 Boss 额外 +3 天赋点基础结算）。
- **工程落点**：`WaveTable.GetRow` 无尽分支、`WaveSpawner`（并发上限判断 + 本波 `WaveMutation` 参数注入 + 无尽 Boss 轮换配置表）、`GameDirector`（无尽波后附加三选一/觉醒与历史最佳波数读写）。注意改 `WaveTable.GetRow` 返回的是 `Clone` 副本（现有注释已写明返回副本不改资产，保持这个好习惯！）。
- **验收断言**：
  1. 同屏存活敌人达到并发上限时刷怪器暂停生成新怪（`Alive` 不超过上限），击杀部分敌人后队列继续补刷，且最终所有刷完杀完仍能正常触发 `IsWaveCleared` 进入下一阶段（绝不因上限死锁卡波）。
  2. 第 15、20 波刷出的 Boss 与常规末位图 Boss 不同（技能组/外观轮换），第 20 波后出现双 Boss 时 `BossAlive` 在所有 Boss 死前保持 true、光柱/清波判定需全部 Boss 死亡后才触发。

#### F6. 局末结算回顾 + 图鉴收藏 + 主动撤退
- **状态**：未开始 | **成本**：S～M | **梯队**：第 4 梯队（建议埋点与天赋撤退结算提前穿插在冲刺 6/7 顺手做） | **前置**：无（统计项随新模块上线逐步补充）
- **规则草案**：
  - **主动撤退与天赋结算公式修正（先修结算痛点）**：
    - 新增 `Esc` 暂停菜单（纯代码 UGUI 小面板：「继续游戏 / 带着战果撤退回营地 / 立即再来一局」），打开时 `timeScale = 0`、`GameInput.GameplayEnabled = false`、`Cursor.lockState = None`，关闭时恢复原状态。玩家点「带着战果撤退回营地」时执行一次天赋结算并回 Hub。
    - **现有结算公式的漏洞**：`TalentTree.AwardRun(MapIndex + 1, Wave)` 传入 `mapsReached = MapIndex + 1`，在地图 1 第 1 波直接送死（`MapIndex = 0`）也会按 `1 × 2 + 0 = 2` 点发放，会诱导“开局挂机速死刷点”（约 20～30 s 一局 2 点，比认真推进效率还高）。
    - **新结算公式定案（供主理人最终拍板，建议值）**：`basePoints = MapIndex * 3 + Mathf.Max(0, Wave - 1) / 2 + BossesKilled * 2`，另设击杀保底 `if (basePoints == 0 && Kills >= 20) basePoints = 1;`；最终点数 = `Floor(basePoints * (1 + ActiveHeat * 0.1f))`（若激活的是规则变体试炼包则乘 1.3 倍；「大赢家」天赋改为对每张**已完成 Boss 击杀的地图**额外 +1 点，或保留每层 +1 总基础点——定案为：`basePoints` 加上 `BossesKilled * BigWinnerBonus`）。效果：第 1 图第 1 波空跑送死为 0 点；打过第 1 图 Boss 进第 2 图后至少 `3 + 2 = 5` 点起，鼓励推进与击杀 Boss 而非速死。
    - **防重复发点**：`RunState` 加 `public bool TalentSettled;`（或结算记录字段）。死亡（`OnPlayerDied`）与主动撤退两条路径统一调用 `GameDirector.SettleRunRewardsAndAwardTalents()`：方法开头若 `TalentSettled` 已为 true 直接返回，否则置 true、执行结算与存档。`AwardRun` 保留一个接收计算好点数的重载（如 `GrantPoints(int points)`）供结算函数调用。
  - **局末结算回顾页**：死亡面板重构（保持 R 返回营地快捷键），展示：
    - 标题行：「旅程终结 · 第 X 张地图 · 第 N 波」（或撤退标题「成功撤退」）；
    - 核心数据栏（2 行小卡片）：本局时长（分:秒）、击杀敌人总数、造成伤害总计、最高单次直击伤害、击败 Boss 数、获得晶币总额/本局剩余；
    - **构筑回顾区**：按获得顺序展示本局拿到的 Buff 卡（小色块 + 名字缩写或简称 + 层数 ×N，最多 3 行超出折叠写「等共 M 张」；进化卡金框、专有卡类别色框、月相卡紫框，一眼看清本局流派）+ 当前武器与 Mk 等级 + 核心灵佑图标 + 激活的 Heat / 试炼规则；
    - **本局新解锁列表**（金色字列出，没有则不显示该区）；
    - 底部按钮：「返回营地（R）」+「再来一局（跳过营地直接重开当前起点图，T 键）」（给想立刻重开一把的玩家省一步进营地走路！`T` 键快速重开 = 回营地逻辑改为直接重开 `Arena`，挺方便）。
  - **图鉴 / 战术终端**（按 **`J`** 在营地或局内任何时候打开只读图鉴，局内打开时 `timeScale = 0` 暂停，`GameplayEnabled = false`，关闭恢复；与 Tab/M 面板互斥）：
    - 页签 1「**武器库**」：14 把枪网格列表，点选后右侧显示 3D 枪模预览（`WeaponPreviewRig.AttachToImage` 现成！直接复用到图鉴）、类别、伤害/射速/射程/弹丸/溅射/穿透参数、定位描述、是否已解锁（未解锁显示灰色剪影与解锁条件）。
    - 页签 2「**构筑与进化**」：列出 Buff 卡与进化配方（未解锁/未遇到过的卡显示「？？？」或灰色名称，已拥有过的显示完整描述；**进化配方做「线索提示」**：未解锁时显示「需要：多重射击 系 ×2 + 溅射 系 ×1」（显示材料名方便玩家主动凑，肉鸽玩家喜欢对着配方凑 build，不像魂系全隐藏反而没人发现））。
    - 页签 3「**敌人与词缀**」：5 种基础怪 + D2 新怪 + D1 词缀 + 各图 Boss 的图文介绍（造型缩略色块 + 名称 + 行为说明 + **对策提示**，例如盾卫兵写「正面大盾减伤 80%，请绕后、用爆炸溅射或连续正面打碎盾牌」、自爆怪写「引信白闪后爆炸，看到白闪立刻冲刺或拉开距离」）——**教学内嵌进图鉴**，降低新玩家被自爆怪/Boss 阴死的学习成本。
- **工程落点**：新建 `Game/RunStatsTracker.cs`（挂 `Game` 上，订阅 `PlayerWeapon.ShotHit` 累加直击伤害与最高单发、`EnemyHealth.Died` 计数（维护全局敌人列表订阅或 `WaveSpawner` 回调统计，注意区分主战场怪与召唤物）、订阅场景/对象创建给新刷的怪挂统计监听、计时用 `Time.time` 扣除选卡暂停时间（因为选卡 `timeScale = 0`，用 `Time.deltaTime` 累加天然只统计实际战斗未暂停时间！很准））；`RunState` 存 tracker 快照字段保证跨图切场景统计不清零；调用上述 `GameDirector.SettleRunRewardsAndAwardTalents()` 与 `TalentTree.GrantPoints`（替换原先仅死亡调用的 `AwardRun` 直调路径）；新建 `UI/RunSummaryPanel.cs`（集成进 `HudController` 死亡分支或独立 Canvas sortingOrder 高于 HUD）与 `UI/CompendiumPanel.cs`（页签按钮 + 列表按钮，纯代码 UGUI 复用 `WeaponPreviewRig`）；`GameInput` 加 `ReadCompendiumPressed()`（`J`）与 `ReadPausePressed()`（`Escape`）含 Override。
- **验收断言**：
  1. 开局第 1 波不杀怪直接死亡，结算天赋点按新公式为 0（不会刷点）；正常击杀推进后死亡或主动撤退只发一次天赋点（重复触发结算函数不重复加）。
  2. 结算面板显示的各 Buff 层数与 `GetStacks` 一致，切换地图后累计伤害与击杀数不重置归零。
  3. 图鉴打开时游戏暂停且角色不动、光标解锁；在局内按 J 打开再关闭后 `timeScale == 1` 且 `GameplayEnabled == true`；从图鉴里切页签与关闭无报错。

---

## 七、统一键位规划表（新增功能前先查此表，严禁撞键）

现有键位核查（`GameInput.cs` 与 `HubDirector`）：
- `WASD / 方向键` 移动；`Mouse X/Y` 视角；`左键` 开火；`Space` 跳跃；
- `1/2/3`（含小键盘）三选一选卡；`R` 重开（仅 `Phase.Dead`）；
- `E` 交互（当前仅 `HubDirector` 用，`Arena` 中 `GameDirector` 未消费 `ReadInteractPressed`）；
- `Tab` 天赋面板（当前营地使用；`TalentTreePanel.Toggle`）；`M` 营地选图面板 / `Arena` 内调试跳地图 2；`N` 调试下一图（`Arena` 与营地 M/N 调试逻辑之前修过回归，动键前先核对 `GameDirector`/`HubDirector` 中 `ReadDebugJumpPressed` 的实际调用点）。

| 按键 | 功能 | 所属模块 | 冲突处理说明 |
|---|---|---|---|
| `WASD` / `Space` / `左键` | 移动 / 跳跃 / 开火 | 已有 | 不动 |
| **`Shift`**（左/右均可） | **冲刺闪避** | C1 | 无冲突，标准动作键 |
| **`鼠标右键`**（按住） | **精瞄 ADS**（非近战枪械） | C2 | 无冲突（`GetMouseButton(1)` 此前未使用） |
| **`F`** | **主动装备 / 技能释放** | B5 | 无冲突（离 WASD 近，比 Q 更顺手；Q 留给重掷） |
| **`滚轮`**（主）/ `C`（备选） | **主副武器切换** | B2 | 避开 `1/2/3`（三选一选卡占用）；仅在 `Phase == Fighting` 且非面板打开时响应 |
| **`Q`** | **重掷三选一** | A2 | 仅 `Phase.Upgrade` 且当前不是「指挥权柄」模式时响应 |
| **`4 / 5 / 6`**（选卡时）或卡片锁定小框 | **锁定对应卡位（1/2/3 号位）参与重掷** | E2（锁定重掷） | 仅三选一打开时有效，平时不占用 |
| `R` | 活着且非面板：换弹（若做 C3）；死亡时：回营地重开 | C3 / 已有 | 用 `CurrentPhase == Phase.Dead` 与 `Phase == Fighting` 严格隔离 |
| `E` | **场景交互**（开箱、行脚商展示台、铁砧台、武器架拿枪、裂隙门、角色雕像、契约石碑、靶场说明牌） | E2/E4/A3/F4/F2 | 统一由一个「最近可交互物」管理器分发，**同帧只执行一次 `ReadInteractPressed()`**（注意不要 `GameDirector` 和 `HubDirector` 两边各读一次把「读一次即清」语义吃掉或漏触发——`Arena` 与 `Hub` 场景互斥不会同时存在两个 Director，安全） |
| `G` | **波间整备阶段：立即开始下一波** | E2-0（波间整备） | 仅波间整备阶段响应，避免误触 |
| `Tab` | 天赋树面板（营地）/ 本局构筑只读速览（局内，可选） | 已有 | 面板打开时 `GameplayEnabled = false` 并释放鼠标，关闭恢复；多面板互斥 |
| `M` | 选择地图面板（营地） | 已有（选图） | **建议把 `Arena` 中的调试跳图 `M` / `N` 改掉**，避免正式玩家局内误触跳图破坏体验：调试跳图改为 **`F8`（跳下一图）/ `F9`（回第 1 图）/ `F10`（开关调试面板）**，仅在 `#if UNITY_EDITOR || DEVELOPMENT_BUILD` 或开关开启时响应。改动前检查现有测试是否引用了 M/N 键（之前 S640 用户专门报过 N/M 切地图回归，若用户习惯保留 N/M 调试键，则保留现状并在 HUD 角落标注调试提示，不强制改——**列为可选项，默认保留现有 N/M 行为以免回归**）。 |
| `J` | **图鉴 / 战术终端** | F6 | 无冲突，局内打开时 `timeScale = 0` |
| `Esc` | **暂停与撤退菜单**（继续 / 主动撤退结算回营地 / 再来一局） | F6 | 无冲突，处理 `timeScale` 恢复 |
| `T`（死亡面板时） | 立即再来一局（不回营地走路，直接重开本局起点图） | F6 | 仅在 `Phase == Dead` 响应，平时 T 不占用或留作扩展 |

---

## 八、数值与平衡锚点（新卡/新技能/新 Boss 对标基准）

写新数值时先对照下表算一遍，不要凭感觉翻倍：

### 8.1 当前武器与伤害基准（不含暴击或含暴击期望参考）

- 玩家基础：生命 `100`，基础暴击率 `0.1`（10%）、基础暴击倍率 `2.0`（未叠卡时暴击期望 `×1.1`）。
- 玩家移速：`6.5 m/s`；跳跃高度 `1.5 m`（重力 `-24`）。
- 6 类武器基础单体 DPS（见 GDD-002 表）：近战 169～180 ＞ 霰弹贴脸 162～163 ＞ 步枪 132～143 ＞ 手枪 125～130 ＞ 狙击 120～127.5（穿透群伤可达 277～349）≈ 爆炸直击 117～120（1 直击 + 2 溅射群伤 234～264）。
- **单发伤害锚点**：以 AK 22（射速 6/s）为 1 倍单发基准；后期玩家伤害经通用（火力强化 +25%/张等）× 专有 × 改装 Mk（每级 +12%）× 条件乘区层层放大，按 GDD-002 第 5.3 节满配快照，后期单发等效伤害可达基础值的 **8～15 倍以上**——**这就是为什么技能、DoT、反伤必须用 `EffectiveDamage` 百分比而不能写死固定数值**。
- **新卡强度参考带**（普通三选一 1 张卡的净收益期望）：
  - Common 通用：主属性约 +15%～20% 等效 DPS（如现有火力强化 +25% 伤害是无上限核心卡，属于偏强基准卡，新 Common 纯加 DPS 不宜普遍超过 +20%）。
  - Rare：约 +25%～35% 等效收益，或“正面明显增强 + 小副作用/条件触发”（如疾风装填 +25% 射速 + 降散布，属于偏强 Rare）。
  - Epic：改变机制、开启新流派、或多卡联动核心（数值本身未必直接 +50%，而是通过溅射/穿透/合成等机制放大）。
  - 专有卡：只对本类别生效且有换枪休眠代价，因此同稀有度下强度可比通用卡高约 **15%～25%**（现有 R4 专有抽取权重 ×2 也是补偿其窄适用面）。
  - 月相（诅咒）卡：正面强度应达到 **Epic 级（+50% 以上或强机制）**，负面代价要让玩家在特定构筑下“能靠操作或别的卡规避”，而不是无差别废号。

### 8.2 敌人血量与 Boss TTK 锚点

- 敌人基础 HP：蜂群 `40 × 0.75 = 30`（地图 1 第 1 波）；重装 `40 × 5.5 = 220` 基础再按地图 healthScale 算（地图 2 第 1 波 220、第 5 波 280）；地图 2 Boss 第 5 波 **2600 HP**，第 10 波 **3850 HP**。
- 玩家到地图 2 Boss 时共经历约 **9 次选卡**。按 GDD-003 4.3 节：中档构筑单体 DPS 约 238 / 294 / 216（AK/霰弹/狙击），Boss TTK 目标 **12～20 s**；强构筑（约 400 DPS）TTK **8～11 s**（秒 Boss 太快了不好展示技能，所以 **Boss 技能前摇 + 硬直窗口设计要保证即使强构筑也能至少放出 1～2 轮特色技能**——做法：Boss 开场 2.0 s 咆哮登场动作后立刻释放第一个招牌技能，让玩家第一时间见到机制！）。
- 地图 1 Boss 原来 640 HP 在只有半血前平 A 时 8～10 s 就倒，一旦给 Boss 加多技能（D3），地图 1 Boss 血量建议上调至 **1200～1500 HP**（Boss 奖励不变，保证第 1 张图关底有仪式感），对应调整需同步更新 GDD-003 附录数值表说明。
- **玩家单次受击伤害参考**：普通小怪近战 6～8、重装 12～21、自爆 25～30、Boss 平 A 20～60（按地图与技能区分）；玩家 100 HP 基础下，普通小怪攻击应在 **12～16 次** 才致命（有护盾与血包缓冲），**Boss 大招（有 ≥0.8 s 红圈预警的技能）单次伤害设在 25～35（最大生命的 25%～35%）**——吃 3 次大招才濒死，既有威慑又不至于“一招失误满血暴毙”。任何持续多段伤害（火海、弹幕）必须做单次命中冷却（如每个伤害源对同一玩家 0.5 s 内最多结算 1 次），防一帧多次重叠瞬秒。

---

## 九、通用工程约束与开发纪律（所有冲刺必须遵守）

### 9.1 代码与项目技术栈约束

- 引擎：Tuanjie `1.11.3`（2022.3.62t20 内核）、URP、**旧版 Input Manager（`UnityEngine.Input`）**，不要用 Input System 注入做正式输入（简报已记录其在编辑器读鼠标不可靠）。
- 代码风格：中文 XML 注释、`sealed class`（除非设计为基类如 `EnemyBrainBase`）、字段 `private readonly` / `_camelCase`、显式类型（少用 `var`，项目现有风格显式类型为主）、Allman 大括号；注释讲「为什么」而非复述「是什么」；**不留未使用的 `using` / 私有字段**（避免 CS0169/CS0414/CS0108 warning）。
- **新 `.cs` 文件离线编译必做**：`Assembly-CSharp.csproj` 被 git 忽略且由编辑器再生，离线 `dotnet build` 前必须手动把新建的 `.cs` 按 `<Compile Include="Assets\Scripts\...cs" />` 格式追加进 `.csproj`（只追加，不改其他内容；文件已删时不要留引用）。新目录如 `Progression/` 下的文件同样追加路径。
- 离线编译命令：
  ```powershell
  $dn = "$env:USERPROFILE\.codely-cli\tmp\bin\unity-lsp-dotnet-10\dotnet.exe"
  & $dn build Assembly-CSharp.csproj -nologo -v q 2>&1 | Select-String -Pattern 'error CS|warning CS' | Select-Object -First 40
  ```
  必须 `0 个错误`，且尽量消掉自己引入的所有 warning（含 CS0108/CS0414/CS0169）。
- 编辑器操作纪律：`tuanjie …` 命令只在主理人授权或担任 Leader 集成验证时使用；Swarm worker 默认不操作编辑器、不 `git commit`（除非主理人要求）、不改他人独占文件。
- UGUI 陷阱：不使用 `"Knob"` 等内置精灵资源（Tuanjie 1.11.3 报错）；实心 `Image` 加 `Outline` 会整块盖住变成色块（迷宫简报踩过），描边用外层大一号 Image 做父物体、内层深色做子物体；面板网格图层 `pivot` 注意与 `MazeGrid` 原点对齐。
- 字体：TMP 使用现有 LiberationSans + NotoSansSC 中文回退，**新增任何生僻中文或特殊符号（如 🏆 emoji、◆、× 等）前，先确认字形图集里有没有**——冲刺 4 已经踩过「幽影林苑」和「选择地图」中文乱码/缺字形问题并专门补过中文字形图集（见提交 `90b8bcc`、`8a2d67e`）。**避免在 UI 文案里用 Emoji（🏆、🔥 等），一律用纯中文 + 常用 ASCII/中文标点（【】、·、×、+、-）**，或者新增字形后先跑字体图集更新流程。本文里提到的「🏆」仅是文档示意，游戏内实际文案写「新内容解锁：XXX」即可。

### 9.2 伤害、状态与钩子的防坑规则

1. **倍率聚合，不互相覆写**：
   - `PlayerWeapon.PerTargetDamageMultiplier` 是单委托字段：所有按目标增伤（压制、步枪聚焦、月相卡等）统一注册到一个聚合器（或在 `PlayerWeapon` 内部 `EvaluatePerTargetMultiplier(EnemyHealth)` 里把所有系统的贡献相乘），禁止后初始化者直接覆盖先初始化者的委托导致功能失效。
   - `EnemyHealth` 若加伤害修正委托（装甲词缀、盾卫减伤、超导减甲、Boss 狂暴受伤倍率），同样由 `EnemyHealth` 内部维护一组修正列表或统一计算函数按顺序结算，不要多个脚本各自 `health.DamageModifier = ...` 互相覆盖。
2. **防递归与防自激**：溅射打溅射、冲击波击杀触发冲击波、反弹子弹再反弹、子母弹分裂子母弹等**必须有深度上限（`depth` 参数或静态重入计数 `if (_resolvingChain) return;`）**。建议给 `PlayerWeapon` / `AreaDamage` 的伤害调用链传一个轻量 `DamageContext`（或简单的 `[ThreadStatic]`/实例级 `int _procDepth` 计数器 + `bool isProc` 标记）：由「触发/溅射/召唤物/DoT/连锁」造成的派生伤害默认 **不再触发新的命中类派生效果（不触发溅射、不触发冲击波、不触发元素附加，除非明确设计允许且限制深度 ≤ 1～2）**——既防无限循环，也防满屏卡顿时特效爆炸。这一条在写 B3 进化、C4 超频、D1 分裂/易爆、B1 元素反应时尤其重要。
3. **账本一致（`WaveSpawner`）**：主战场波次里的怪必须计入 `WaveSpawner` 账本（正常队列刷出、`SpawnReinforcements`、`Register`）；**非波次实体（营地假人、挑战房远端怪、召唤分身诱饵、可破坏裂缝墙、元素桶）绝不 `Register` 进主波次 `_alive`**，否则卡死清波。凡是替代“清光所有怪”作为胜利条件的波次（D4 占点/生存/斩首），清场时必须用不触发死亡掉落与自爆回调的方式移除残余怪。
4. **攻击来源与无敌帧**：`PlayerHealth.TakeDamage` 统一处理 `Invulnerable` 短路（冲刺 C1、护盾全吸收判定、护甲 `Armor` 减免后扣血、`Damaged` 事件在护盾全吸收时也会触发传 0——订阅 `PlayerHealth.Damaged` 做统计或反伤时要判 `actualDamage > 0f`，否则护盾全吸收会误触发背水/反击！——核实冲刺 4 简报集成修正第 10 条：「`PlayerHealth.Damaged` 参数是护甲结算、护盾吸收之后实际扣除的生命（护盾全额吸收时为 0），每次受击都会触发」。因此：
   - 「受伤反伤/诅咒受伤扣血」若希望护盾吸收也算受击（如 D2 无伤试炼、E4 诅咒宝箱），订阅 `Damaged`（每次受击都触发）即可；
   - 若希望“掉血才触发”（如反震直觉掉血反震），判断参数 `amount > 0f`。两者语义不同，写卡片描述时写清楚是「受击时」还是「生命受损时」。）

### 9.3 跨图、场景重载与 `RunState` 持久化规范

- 任何本局有效、跨图应保留的数据，必须：**① 加进 `RunState` 字段 → ② 在 `GameDirector.CaptureTo` 写入 → ③ 在 `GameDirector.RestoreFrom` 恢复**。
- **顺序铁律**（沿用冲刺 4 简报第 5 节修正）：`GameDirector.Awake` 顺序为 `arena.Build` → `spawner.SetMap` → `SpawnPlayer` → `RestoreFrom(run)`（先恢复快照）→ `if (!run.TalentsApplied) { TalentTree.ApplyTo(this); run.TalentsApplied = true; }`（天赋只在开局加一次，不在每次切图重加）。新的**只加一次型**开局修正（如灵佑一次性加属性）应通过 `RunState` 直接恢复修正后的快照或记录 `XxxApplied` 标记防切图重复叠加；而**每次 Awake 都需重挂的实例权重/组件引用**（如 `WeaponUpgradeCardWeightMultiplier` 天赋倍数）按现有惯例每次 `Awake` 重设实例属性、不进存档。
- **ScriptableObject 只读纪律**：`MapDefinition`、`WaveTable`、`MapTheme`、`MazeLayout` 资产在运行时**只读**。路线修正（E3）、Heat 词条（F2）、天赋封印等需要临时改地图参数或天赋效果时，用运行时倍率配置对象或 `Instantiate` 克隆副本，绝不直接改资产字段（否则编辑器退出后资产被永久改脏）。
- `RunState` 的 `Stacks` / `BuffOrder` 以 `UpgradeDefinition` 实例引用为键：所有卡牌（通用、专有、进化、装备卡、月相卡、觉醒卡）都必须由 `UpgradeCatalog` 在静态初始化时创建并保证跨场景引用不变；运行时临时生成的纯描述选项（如核心灵佑三选一）**不要**放进 `Stacks` 字典，单独用 `CoreRelicId` 字符串存 `RunState` 最稳妥。

### 9.4 测试与验收规范

- **自动化输入注入**：所有新按键走 `GameInput` 的 `Override*` 属性（按键沿读后即清、按住型保持），方便不依赖真实键盘鼠标的测试脚本验证（参考 `GameInput` 顶部关于 Tuanjie Input System 虚拟设备不可靠的注释）。
- **指定发牌测试**：验证特定卡效果、前置过滤、进化配方时，用 `GameDirector.ForceOfferForTest(...)` 直接指定三张候选，不用反复重掷拼运气。
- **每项玩法的「验收断言」是最低标准**：立项冲刺时把对应条目的验收断言整理进该冲刺的验证脚本/测试用例，跑通后再加 1～2 个边缘用例（如 Boss 与玩家同帧死、候选池被过滤空、满层后再发同名卡、切图瞬间状态残留）。
- **每完成一项玩法，回写本文档**：
  - 将该项详细条目头部 `状态` 与「三、玩法进度总表」对应行改为 `已完成`（代码好但编辑器未试玩填 `待验收`）。
  - 若实际数值/规则与本文初稿不同，在该条目末尾补一行 `- **实际落地记录**：{日期/冲刺号}，最终采用数值与差异原因`，保持这份总文档永远是“最新真相”，后续开发者不用猜。

---

## 十、后续可补充的深化方向（备忘池，暂未编号）

这些点子本次不急着立项，等前 28 项推进一部分、观察试玩反馈后再决定是否单独立项：

1. **本地双人 / 联机合作（Co-op）**：枪火与 RoR2 联机价值高，但本项目现有代码大量依赖单例 `GameDirector.Instance`、单玩家 `PlayerHealth` 引用（如 `EnemyController` 直接调 `game.PlayerHealth`）、本地鼠标视角独占，改造成联机工作量巨大（L 级以上，涉及网络同步架构重做），**不建议当前阶段碰**。若未来想尝鲜“本地双人同屏/分屏”也需重构目标选择，优先级放低。
2. **武器皮肤与涂装系统**：`WeaponTierVisual` 已能做外观配件变化，后续可用纯材质/颜色与枪口挂件做关卡挑战奖励涂装（配合 F1/F2 Heat 里程碑奖励，解锁 Heat 8 / Heat 16 专属枪涂装），成本低、收藏欲强。
3. **环境陷阱与机关房间扩展**：地刺阵、旋转激光、岩浆喷口（哈迪斯「Heightened Security」词条就是强化陷阱伤害——若后续做陷阱机关，Heat 里可以把陷阱伤害联动起来）。迷宫图加少量可预警的陷阱格（地面先闪黄光 0.8s 再弹刺）能丰富迷宫赶路乐趣。
4. **Boss 连战模式（Boss Rush）**：营地石门旁加第二个传送门或选图面板里加一个「Boss 车轮战」选项：连续打 3 图 3 个 Boss（每场之间给一次整备商店与三选一，不回满血），3 个全杀通关给专属徽章与解锁点——复用现有 Boss 生成与 `RunState` 流程，成本低且很适合硬核玩家。
5. **天气与时间视觉变化**：纯氛围增强（赤砂图间歇沙尘暴降低远距视野但给风系移速、幽影林苑萤火/落叶粒子、冰原飘雪粒子），对玩法数值影响小，可在做美术打磨冲刺时顺带加。
