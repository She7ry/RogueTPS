# 附件 B：冲刺 0 独立质量门评审（RTPS-QA-001，严守真）

**门控判定：PASS（无阻塞项；附 1 项应修 + 若干备注，均不阻塞冲刺 1 开工）。** 14 个提交范围干净、29 个文件与方案逐步对应；数值模型、导演路由、受击接口、范围伤害、刷怪器与血包配置均读代码确认符合方案；Bridge 运行时抽查 30 / 40 / 24 / 0.2 / 8 全部成立。唯一与任务书核对项不符的是 WaveSpawner.Register 没有死亡检查，影响有界（最多 3 秒计数虚高），并入冲刺 1 首个提交。

评审方式：只读。读最终代码而非 diff；运行时操作仅限 Bridge 抽查，结束后已退出 Play Mode，工作区仍然干净。

## 一、Git 与提交范围
- 提交数量符合：含检查点 31f2e37 与报告 3062c4a 共 14 个；检查点之后 13 个（文档 1 + 步骤 1～11 + 报告 1）。
- 每个提交只含该步骤声明的文件（步骤 8 未改 GameDirector.cs，报告已声明，理由成立：BindConditional 在步骤 7 已落地，GameDirector.cs:323）。
- 13 个冲刺提交中不含 Assets/Codely/Fonts/*、Arena.scene、ArenaBuilder.cs、Assets/A3DLib/*、ProjectSettings、Packages。
- 工作区干净：git status -sb 仅 "## master"；git stash list 为空。
- 仓库没有配置任何远程，master 无上游。"未推送远程"属实，更准确的说法是"这 14 个提交只存在于本机"。
- 备注：检查点 31f2e37 含 505 个文件，顺带收进了 ProjectSettings/ProjectVersion.txt（Tuanjie 1.11.2 → 1.11.3）和 Packages/manifest.json（Bridge 1.0.97 → 1.0.98）。后续文档版本号应改为 1.11.3。建议尽早配置远程并推送（由用户决定）。

## 二、代码与方案一致性（全部读代码确认）
WeaponStatModel 比例型 = 基础 × (1+通用) × (1+专有)（:118-121 Scale）；同层加法、层间相乘（WeaponModifiers.cs:44-56 Add）；钳制齐全；专有按 WeaponType 字典存储并缓存当前项；GameDirector.ApplyUpgrade 按 Scope 路由（:271-278）；ApplyWeapon 只调 ApplyBase（:284-297）；SpawnPlayer 调 ApplyBase 与 BindConditional（:322-323，notifySwap: false）；CurrentWeaponType 已暴露（:63）；PlayerWeapon.Effective* 公式正确（:65-86），条件倍率乘在最后一级；Fire() 走 IDamageable + PerTargetDamageMultiplier + Effective*（:196-208）；ShotFired / ShotHit / WeaponSwapped 存在；基础值属性无 setter；条件倍率是拉取不是写入；IDamageable、AreaDamage 的层过滤 / 去重 / Ignore / exclude / horizontalOnly 符合；EnemyHealth / PlayerHealth / ExplosiveBarrel 接口实现正确；WaveSpawner.Register 去重（:157-160）、Boss 登记（:165-169）、SpawnReinforcements 计数 / 优先 / 上限 / Boss 返回 0、StartWave 清空、Update 清理、Boss 生成后 ForceAlwaysDrop 均符合；HealthPickupDropper 0.20 / 8 与 ForceAlwaysDrop；两个预制体序列化值 0.20 / 8；WeaponCatalog 14 行 WeaponType 与 R1 一致；UpgradeCatalog 23 张卡全部 General、MaxStacks 与 R4 一致；无 switch (WeaponType)、无 Enum.GetValues。编辑器 compile-summary：errors 0 / warnings 0。
唯一不符合：WaveSpawner.Register（:155-171）没有 enemy.IsDead 判断。

## 三、报告声明抽查
A6b 40 / 24 / 24 成立（读代码 + 运行时）；步骤 6"换手枪 72"成立（24 × 1.5 × 2，证明层间相乘）；A7 35、A8 8.1、B6 Pending 6 均成立。

## 四、遗漏风险扫描
无直写基础值属性；无 ExplosiveBarrel.TakeDamage(float) 调用方；DamageText 每次命中只生成一次（PlayerWeapon.cs:212）；击退使用 EffectiveKnockbackImpulse；ConditionalBuffs 与 PlayerWeapon 的 Update 顺序不再影响当帧数值；已销毁清理不会误删活着的敌人；多 Boss 并存时 _boss 被覆盖（冲刺 3 风险）；AreaDamage 静态去重表在嵌套调用时被清空（当前不可达，冲刺 2 机制卡接入前处理 → 已由冲刺 1 R6 处理）。

## 五、疑点确认（_phaseTimer）
真实代码路径不存在"每帧重置"的风险；该现象只会出现在测试脚本反复把阶段强切回 Fighting 的情况下。_phaseTimer 只有 3 处赋值（:100、:118、:158），:118 位于 case Phase.Fighting 且同帧已切换到 Upgrade。顺带发现：若某次发牌抽不到任何卡（NextOffer 返回空数组 :179-192），ChooseUpgrade 对任何下标都直接返回（:146），玩家会停在 timeScale = 0 的选卡界面。当前 23 张卡不可能发生；冲刺 1 加入叠满过滤后需处理（→ 已由冲刺 1 R5 处理）。

## 六、Bridge 抽查
编辑器 State ready、idle。开局 AK / Rifle，EffectiveDamage 20、FireRate 6；两张火力强化后 30，基础仍 20；再叠 Rifle 专有(+100%) → 60（= 20 × 1.5 × 2），换 SMG 36，换 Pistol 36（专有休眠）；干净状态 AK + Rifle 专有 → 40，换 SMG 24，换 Pistol 24，再叠一张火力 → 50；Enemy_Hazmat.prefab 资产、其内存实例、场景中 Enemy_Red 实例的 dropChance / guaranteedEveryKills 均为 0.2 / 8。结束后已停止 Play Mode，控制台错误 0，工作区干净。

## 七、发现清单

| 严重度 | 位置 | 问题 | 建议修法 | 去向 |
|---|---|---|---|---|
| 应修（低） | WaveSpawner.cs:155-171 | Register 不检查 enemy.IsDead | 空判后加 return false；补回归项 | 冲刺 1 步骤 0b |
| 备注 | HealthPickup.cs:8 | 注释写"BoxCollider 是实心"，实际 isTrigger = true | 修正注释 | 冲刺 1 步骤 13 |
| 备注 | AreaDamage.cs:20、:37 | 静态去重表嵌套调用被清空 | 改局部 HashSet | 冲刺 1 步骤 6（R6） |
| 备注 | WaveSpawner.cs:169、:296、:373 | 多 Boss 并存时 _boss 被覆盖 | 改 Boss 列表或警告 | 冲刺 3 前 |
| 备注 | GameDirector.cs:293-295 | WeaponSwapped 早于 CurrentWeaponName 赋值 | 调整顺序或约定读 PlayerWeapon.CurrentWeaponType | 冲刺 1 步骤 9（R3） |
| 备注 | GameDirector.cs:179-192、:146 | 发牌为空时停在 timeScale = 0 | 保证池子非空或为空时跳过 | 冲刺 1 步骤 8（R5） |
| 备注 | UpgradeCatalog.cs:83-100 | Exclusive(...) 不拒绝 Undefined | 抛异常或回退 | 冲刺 1 步骤 8（R4） |
| 备注 | WaveSpawner.cs:130-150、:184-186 | SpawnReinforcements 不检查 _running | 文档写明或未开波时返回 0 | 后续 |
| 备注 | ExplosiveBarrel.cs:42 | TakeDamage 返回 amount 与接口注释口径不同 | 统一注释 | 后续 |
| 备注 | WaveSpawner.cs:155-171 | 经 Register 登记的 Boss 不会被 ForceAlwaysDrop | Register 里按类型同样调用 | 冲刺 3 若需要 |
| 备注 | 仓库 | 无远程；版本漂移到 1.11.3 | 配置远程；文档改版本号 | 用户决定 |

## 八、并入冲刺 1 的事项
1 Register 死亡检查（步骤 0b）。2 发牌过滤 + 池子非空保证 + Exclusive(Undefined) 防护（步骤 8）。3 WeaponSwapped 时序与瞬态清零（步骤 9、10）。4 多重射击弹丸换算（步骤 2、3）。5 武器数值对齐与第 1 波基线复核（步骤 1、13）。6 血包注释（步骤 13）。7 AreaDamage 去重改局部集合（步骤 6）。留给后续：多 Boss 管理（冲刺 3）、Boss 增援通道、Boss 血量 640 → 1800、仓库远程与备份。
