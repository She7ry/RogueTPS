# RogueTPS 冲刺 0「地基」验收报告

> 执行会话产出，2026-12-22。按《冲刺 0 执行任务》第 1 节顺序执行（Phase A 文档 → Phase B 步骤 0～11 → Phase C 回归）。全程本地提交，**未推送远程**。

## 1. 文档落盘与检查点

| 项 | 路径 / 哈希 |
|---|---|
| 设计规格 | `design/gdd/weapon-class-and-buff-spec.md`（附件 A 全文 + 开头来源行） |
| 实施方案 | `docs/architecture/sprint0-foundation-plan.md`（附件 B 全文 + R1～R8 合并进对应章节 + 文末「主理人修订记录」） |
| 文档提交 | `df9b978a5d416cbc38ccbf131322afdddd2a8e21` |
| 开工前检查点 | `31f2e3765fa4ad512cee2f010bd56340aa89c7f6`（505 个文件，含 Arena.scene / ArenaBuilder.cs 等开工前已有的人工改动） |

### 步骤 0 基线（Bridge 读取，Play Mode）

- AK 八项：`damage 20 / fireRate 6 / critChance 0.1 / multishot 1 / lifeOnKill 0 / range 90 / spreadDegrees 1.2 / knockbackImpulse 2.5`
- 第 1 波：`GetPlannedCount(Swarm) = 4`（Heavy / Ranged / Bomber / Boss 均为 0）；开局后 `Pending 3 + Alive 1 = 4`
- 层：`Enemy = 9`、`Player = 8`
- 蜂群：第 1 波 HP 20，9.54 m 处 **1 发击杀**

步骤 0 没有文件改动，因此不单独提交，检查点即步骤 0 的提交。

## 2. 每一步的提交、改动文件与验证

| 步骤 | 提交 | 改动文件 | 该步验证结果 |
|---|---|---|---|
| 0 基线 | `31f2e37` | 无（仅检查点） | 基线数值与 WeaponCatalog 的 AK 行一致；第 1 波共 4 只；1 发击杀蜂群 |
| 文档 | `df9b978` | `design/gdd/weapon-class-and-buff-spec.md`、`docs/architecture/sprint0-foundation-plan.md` | 两份文档落盘；R1 连带修订已合并（1.2 示例、A6/A6b） |
| 1 受击接口 | `b676452` | `Assets/Scripts/Combat.meta`、`Combat/IDamageable.cs`(+meta)、`Enemies/EnemyHealth.cs`、`Player/PlayerHealth.cs`、`Props/ExplosiveBarrel.cs` | 编译 0 错误 0 警告；三类均实现 `IDamageable`；敌人 1 发击杀、`Damaged`/`Died` 各 1 次、死后 `TakeDamage` 返回 0 且血量不变；玩家 100 → 92（返回 8）；桶累计 10 不炸、累计 35 爆炸、`BarrelExplosions` +1、爆炸后再调用返回 0 |
| 2 范围伤害 + 爆炸桶 | `c518fe6` | `Combat/AreaDamage.cs`(+meta)、`Props/ExplosiveBarrel.cs` | 范围内 3 个敌人碰撞体只结算 2 次（去重）；每只 200 → 140（恰好 60）；玩家在范围内 HP 不变；`EnemiesDamagedByExplosions` 增量 = 2 |
| 3 自爆迁移 | `0b8a216` | `Enemies/BomberEnemyBrain.cs` | 水平 3 m：玩家 100 → 75；水平 6 m：不扣；范围内另一只敌人 200 → 200；自爆者 `IsDead` + `HasExploded` |
| 4 命中路由 | `ea3817e` | `Player/PlayerWeapon.cs` | 打敌人：HP 20 → 0、`ShotFired` +1、`ShotHit` +1、`EnemyKilled` +1、击退 2.5、飘字对象 0 → 1；打桶：两发累计 40 爆炸、`ShotHit` +2；打地面：`ShotHit` +0；打血包：不触发（见第 5 节） |
| 5 增援与注册 | `44b83c3` | `Waves/WaveSpawner.cs` | B5～B8 全通过（见第 3 节） |
| 6 数值模型类型 | `0f4f094` | `Upgrades/UpgradeCatalog.cs`、`UpgradeScope.cs`(+meta)、`WeaponCatalog.cs`、`WeaponModifiers.cs`(+meta)、`WeaponStatModel.cs`(+meta)、`WeaponType.cs`(+meta) | `All.Count = 23`、`nonGeneral = 0`、武器卡 14；14 把枪类别与 R1 一致；`MaxStacks` 与 R4 一致；模型 AK = 20/6/90/1.2/2.5；两张火力强化 = 30（不是 31.25）；手枪专有在 AK 上不生效、换手枪 72、换回 AK 30；`Exclusive(...)` + `AppliesTo` 正确；`TryFromEffect` 对 MaxHealth / Weapon 返回 false |
| 7 模型接线 | `da05496` | `Game/GameDirector.cs`、`Player/PlayerWeapon.cs` | A1、A2、A4、A5、A9 通过；`WeaponSwapped` 开局 0 次、每次换枪 +1 |
| 8 条件倍率反转 | `e005fb5` | `Upgrades/ConditionalBuffs.cs`、`Player/PlayerWeapon.cs` | A7、A8 通过；`DamageBonusMultiplier` / `FireRateBonusMultiplier` 变为只读兼容视图 |
| 9 专有端到端 | `1de2aa4` | `Game/GameDirector.cs`（新增 `CurrentWeaponType`） | A6、A6b 通过 |
| 10 血包配置 | `f85abd2` | `Game/Prefabs/Enemy_Hazmat.prefab`、`Enemy_Red.prefab`、`Scripts/Props/HealthPickupDropper.cs`、`Scripts/Waves/WaveSpawner.cs` | C1～C5 通过；两个预制体 1/20 → 0.20/8 |
| 11 收尾 | `b5aaf63` | `Player/PlayerWeapon.cs`、`Props/ExplosiveBarrel.cs` | 删除 8 个基础值属性 setter 与 `ExplosiveBarrel.TakeDamage(float)`；全量回归通过；控制台 0 警告 0 错误 |

## 3. 回归验证清单

| 编号 | 结果 | 实测值与备注 |
|---|---|---|
| A1 | 通过 | `20 / 6 / 0.1 / 1 / 0 / 90 / 1.2 / 2.5`，`CurrentWeaponName = AK`，`CurrentWeaponType = Rifle`，`GameDirector.CurrentWeaponType = Rifle` |
| A2 | 通过 | 选火力强化后 `EffectiveDamage = 25`，`PlayerWeapon.Damage`（基础）仍为 20 |
| A3 | 通过 | 换 SMG：`CurrentWeaponName = SMG`，`EffectiveDamage = 15`，`EffectiveFireRate = 11` |
| A4 | 通过 | 两张火力强化 `EffectiveDamage = 30`（同层加法，旧实现会是 31.25） |
| A5 | 通过 | 致命瞄准 / 多重射击 / 以战养战后 `0.25 / 2 / 4`；换 Shotgun 后三项不变；再 8 张致命瞄准 → `EffectiveCritChance = 1`（钳制），基础暴击率始终 0.1 |
| A6 | 通过 | 绑定 `WeaponType.Pistol` 的专有卡：持 AK 选后 `EffectiveDamage` 不变（20），`HasExclusiveModifier(Pistol) = true`；换 Pistol → 48（24 × 2）；换回 AK → 20；再换 Pistol → 仍 48 |
| A6b（R1 连带） | 通过 | 绑定 `WeaponType.Rifle`：持 AK 选后立即生效 40（20 × 2）；换 SMG 仍生效 24（12 × 2）；换 Pistol 休眠 24 |
| A7 | 通过 | 生命 25/100：`IsLowHealthActive = true`，`EffectiveDamage = 35`（20 × 1.25 × 1.4）；回满后 `false`、25 |
| A8 | 通过 | 击杀后 `IsKillFrenzyActive = true`、`EffectiveFireRate = 8.1`；`KillFrenzyTimeLeft` 归 0 后回到 6 |
| A9 | 通过 | Shotgun `35 / 4.5 / 5`；Sniper `160 / 0.1 / 4` |
| A10 | 通过 | `RerollUpgrades()` 返回 true，`RerollsRemaining` 3 → 2，候选 3 张且不含当前武器卡 |
| B1 | 通过 | 敌人 / 玩家 / 爆炸桶均 `is IDamageable`；对已死敌人 `TakeDamage` 返回 0、血量不变、`Died` / `Damaged` 不再触发 |
| B2 | 通过 | 敌人：扣血、`Damaged` 触发、`ShotHit` 触发；桶：`DamageTaken` 20 → 40 满 30 爆炸、`BarrelExplosions` +1；血包：`ShotHit` 不触发（射线直接穿过，见第 5 节第 1 条） |
| B3 | 通过 | 桶旁 2 只敌人（其中一只 2 个碰撞体）+ 玩家在范围内：范围内敌人碰撞体 3 个、玩家碰撞体 1 个；`EnemiesDamagedByExplosions` 增量 = 2；每只 200 → 140；玩家 HP 不变 |
| B4 | 通过 | 自爆贴近玩家：玩家 −25；范围内另一只敌人 200 → 200；自爆者 `IsDead` |
| B5 | 通过 | 第一次 `Register` = true，`Alive` 1 → 2、`EnemiesRemaining` 4 → 5；第二次 = false；击杀后回到 1 |
| B6 | 通过 | `SpawnReinforcements(Bomber, 2)` 返回 2；`Pending = 6`、`GetPendingCount(Bomber) = 2`、`GetReinforcementCount(Bomber) = 2`、`GetPlannedCount(Bomber) = 0`、`EnemiesRemaining = 6`；第一只刷出的是 Bomber（剩余 `pendingBomber = 1`、`pendingSwarm = 4`） |
| B7 | 通过 | 杀光 4 只蜂群、留 2 只自爆：`IsWaveCleared = false`、阶段 `Fighting`；杀完自爆：`IsWaveCleared = true`、阶段 `Upgrade` |
| B8 | 通过 | 请求 10 只增援：`Pending = 14`；采样 6 秒内 `Alive` 最大 6、结尾 `Pending = 8`；`SpawnReinforcements(Boss, 1)` 返回 0 |
| B9 | 通过 | 第 1 波 `Pending + Alive = 4`、`GetPlannedCount(Swarm) = 4`、同步 `StartWave(1)` 后 `Pending = 4`；第 5 波 `IsBossWave = true`、`BossAlive = true`（Boss HP 640）；蜂群 HP 20、9.73 m 处 1 发击杀，与基线一致 |
| C1 | 通过 | `ShouldDrop(k, 0.20, 8, 0.999f)`：k = 1～7 全 false，k = 8 true；`random01 = 0` 时 true |
| C2 | 通过 | `Enemy_Hazmat.prefab` 与 `Enemy_Red.prefab` 均为 `dropChance 0.20 / guaranteedEveryKills 8` |
| C3 | 通过 | 随机：30 杀掉落 7、`PityDrops` 1、掉落后 `KillsSinceLastDrop` 归零（0 次违例）；确定性（强制 `dropChance = 0`）：第 1～7 杀不掉、第 8 杀必掉且 `PityDrops` +1、计数归零 |
| C4 | 通过 | 血量 50 拾取 → 75（+25）、`HealthPickupsCollected` +1；血量 90 拾取 → 100（触顶，不超上限） |
| C5 | 通过 | 击杀 Boss（HP 640）后 `HealthPickupsDropped` +1 |
| G1 | 通过 | 连续 5 波：每波 `Fighting → Upgrade（3 张候选）→ Intro` 正常流转，含 Boss 波；玩家死亡后按 R 重开，数值回到 A1（20 / 6 / 0.1 / 1 / 0 / 90 / 1.2 / 2.5、武器 AK） |
| G2 | 通过 | `ForceOfferForTest` 逐张选完 23 张卡，0 失败；控制台 0 警告 0 错误 |

## 4. 与方案的偏差及原因

1. **A6 改绑 `WeaponType.Pistol`，并新增 A6b。** R1 把 AK 与 SMG 归入同一类（Rifle），原文用 `WeaponType.SMG` 作专有类型既不存在、又与当前武器同类，"选后不生效"的预期无法成立。改为绑定 Pistol 保留原意，另加 A6b 验证"同类专有立即生效"。文档与实施方案已同步。
2. **步骤 8 没有改 `GameDirector.cs`。** 方案把 `BindConditional` 列在步骤 8，但步骤 7 的验收要求里已包含它，实际在步骤 7 落地，步骤 8 只需改 `ConditionalBuffs` 与 `PlayerWeapon`。
3. **Boss 增援返回 0 的实现方式。** 方案只给了 B8 的预期（`SpawnReinforcements(Boss, 1)` 返回 0），没给规则。实现为"Boss 不走增援通道（由波次配表控制）"的硬规则并只警告一次。若冲刺 1/3 需要 Boss 增援，这条要改。
4. **G1 跑了 5 波而不是 3 波。** 默认 `bossEveryWaves = 5`，3 波内不会出现 Boss；为满足"含一次 Boss 波"，实际跑满 5 波。
5. **C3 的"≥ 8 杀必有 `PityDrops`"在随机掉落下不成立。** 随机掉落会不断清零保底计数，30 杀里也可能一次保底都不触发。改为两条验证：随机跑 30 杀看掉落与清零；强制 `dropChance = 0` 跑 9 杀确定性验证保底。
6. **`AreaDamage` 的 `horizontalOnly` 用目标根节点量水平距离。** 与自爆敌人原来"按脚下位置量水平距离"保持一致，而不是用碰撞体最近点。
7. **步骤 10 的提交曾误带字体资产，已修正。** 编辑器试玩时会给动态字体补字形，导致 `Assets/Codely/Fonts/NotoSansSC-Regular SDF.asset` 变更；它属于任务书禁止改动的无关资源，已从步骤 10 的提交中剔除（`--amend`），本冲刺所有提交都不含它。
8. **实施方案 1.2 示例的算术一并校正。** 原文"换到 AK → 25.0"在已有两张火力强化时应为 30.0，且 R1 下 AK 与 SMG 同类专有直接生效，示例已改写（详见文档「R1 连带修订」）。

## 5. 未解决问题与新发现的 bug（只记录，不修）

1. **血包碰撞体是 trigger，与注释不符。** `HealthPickup` 的注释写"血包预制体自带的 BoxCollider 是实心的，会挡路"，实测预制体上的 `BoxCollider.isTrigger = true`；而武器射线用 `QueryTriggerInteraction.Ignore`，所以**子弹会直接穿过血包**。B2 的"打血包"场景实际打不到，只能验证"穿过且不结算伤害"。
2. **瞬移带 `CharacterController` 的对象不会同步物理体。** 直接改 `transform.position` 后，物理查询（射线 / OverlapSphere）打不到新位置；玩家还会下坠，落到 `y < -20` 时被 `PlayerController` 的"掉出世界保护"放回出生点。自动化测试里测血包、敌人时应把被测对象生成在目标位置，而不是瞬移玩家 / 敌人。
3. **编辑器试玩帧率偏低，固定等待不可靠。** 血包拾取、阶段流转等需要轮询等待；固定 250 ms 有时不够（本报告的回归脚本已全部改为轮询）。
4. **Boss 血量与设计目标不一致。** 当前第 5 波 Boss HP 640，设计文档（冲刺 3 草案）目标是 1800；属冲刺 3 范围，本冲刺未动。
5. **数值手感基线：** 第 1 波蜂群 HP 20、AK 单发 20，1 发即可击杀；冲刺 1 调整武器数值时需要一并复核这条基线。

## 6. 冲刺 1 开工前主理人需要知道的事项

1. **叠加方式变了。** 由"逐项相乘"改为"同层加法、层间相乘"：两张火力强化现在是 ×1.5（旧实现 ×1.5625），这是可感知的手感变化。
2. **发牌过滤还没做，但数据齐了。** `UpgradeDefinition` 已有 `Scope` / `WeaponType` / `MaxStacks` / `AppliesTo`，`GameDirector.CurrentWeaponType` 可直接用；"专有卡仅持有同类武器时出现、叠满不再出现、同稀有度内专有权重 ×2"都还是冲刺 1 的事。
3. **换枪规则已按 D2 落地。** 武器卡只替换 5 项基础值；通用修正保留；专有修正按 `WeaponType` 分槽，换类休眠、换回恢复（已验证）。换枪会触发 `PlayerWeapon.WeaponSwapped`，开局初始化不触发——冲刺 1 的瞬态清零订阅它即可。
4. **基础值属性已只读。** `PlayerWeapon` 的 8 个基础值属性 setter 已删除，改数值只能走 `ApplyBase` / `AddGeneralModifier` / `AddExclusiveModifier`。
5. **多重射击尚未换算成弹丸数。** `EffectiveMultishot` = 固有 1 + 层数；霰弹每层 +3、额外弹丸 ±3° 固定偏角仍是冲刺 1 的事。
6. **预埋的事件与钩子：** `PlayerWeapon.ShotFired` / `ShotHit` / `PerTargetDamageMultiplier` / `WeaponSwapped`、`EnemyHealth.Damaged`、`WaveSpawner.SpawnReinforcements` / `Register`。
7. **刷怪器：** 增援优先于配表出场，共用 `maxAlive`（`reinforcementAliveBonus` 默认 0）；`GetPlannedCount` 不含增援，增援用 `GetReinforcementCount` 单独统计；`StartWave` 会清空增援队列与计数。
8. **血包：** 0.20 / 8 + Boss 运行时必掉，两个敌人预制体已同步；`ForceAlwaysDrop()` 可对单只敌人强制必掉。
9. **测试方式：** 工程没有测试程序集（按要求未新建），全部回归靠 Bridge `eval-runtime` + Play Mode；建议沿用本报告的轮询式写法。
