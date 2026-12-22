# 附件 A：冲刺 1 实施方案全文（RTPS-ENG-003，程基岩；执行时合并第 3 节 R1～R10）

基线：HEAD = 3062c4a，工作区干净。以下行号均取自该提交的代码。

## 一、冲刺 0 接口确认

| 报告第 6 节条目 | 代码位置 | 结论 |
|---|---|---|
| 1 叠加改为同层加法、层间相乘 | WeaponStatModel.cs:118-121（Scale） | 属实 |
| 2 发牌过滤未做，数据已齐 | UpgradeCatalog.cs:40（Scope）、:43（WeaponType）、:46（MaxStacks）、:58-62（AppliesTo）；GameDirector.cs:63（CurrentWeaponType） | 属实 |
| 3 换枪规则与 WeaponSwapped | PlayerWeapon.cs:107-111；初始化不触发见 GameDirector.cs:322（notifySwap: false） | 属实 |
| 4 基础值属性只读 | PlayerWeapon.cs:49-56 只有 getter | 属实 |
| 5 EffectiveMultishot = 固有 1 + 层数 | WeaponStatModel.cs:98、PlayerWeapon.cs:74 | 属实，尚不是弹丸数 |
| 6 预埋事件 | ShotFired :92、ShotHit :95、WeaponSwapped :98、PerTargetDamageMultiplier :104；EnemyHealth.cs:23（Damaged）；WaveSpawner.cs:130（SpawnReinforcements）、:155（Register） | 全部存在 |
| 7～9 刷怪器、血包、测试方式 | WaveSpawner.cs:284 把刷出的敌人设到 Enemy 层；HealthPickupDropper.cs:79 运行时补挂 HealthPickup | 属实 |

报告第 5 节第 1 条也已复核：敌人预制体引用的血包是 quaternius_toon_shooter_game_kit_health.prefab（Enemy_Hazmat.prefab:579），其 BoxCollider 在第 86 行，m_IsTrigger: 1 在第 100 行。注释确实写错了。

需要指出的不符与缺口：
1. ShotHit 的语义撑不住多弹丸。注释（PlayerWeapon.cs:94）是"每次打中一个 IDamageable 触发一次"。霰弹 8 颗弹丸打同一个敌人会触发 8 次，飘字（:212）和击退（:214-215）也会各来 8 次。冲刺 2 的持续压制要求"同帧多弹丸只叠 1 层"。本方案把这三个动作改为每次开火、每个目标合并成一次。
2. AreaDamage.Apply 表达不了溅射规则。它只支持单个 exclude（AreaDamage.cs:24-25）并且立即结算（:59），做不到"多个直击目标不吃溅射、同一敌人只结算一次、重叠取最高"。需要新增一个只收集不结算的 Collect。
3. 爆炸桶不在 Enemy 层，而且文本搜索找不到任何对它的引用。AreaDamage.Apply(DamageTarget.Enemies) 只查 Enemy 层（AreaDamage.cs:65-73）。工程只有 Player 和 Enemy 两个自定义层，没有道具层。"溅射可引爆爆炸桶"只能用 Bridge 现建的桶来验证。（主理人注：预制体按 GUID 引用脚本，已由 R7 安排按 guid 核实。）
4. PickRandom 没有过滤入口。现有签名是 PickRandom(int, IReadOnlyList<UpgradeDefinition>)（UpgradeCatalog.cs:142），PickWeightedIndex 是私有的，且同稀有度内是等概率（:204-213）。R1、R2、R4 都要改签名。旧签名只有两个调用点：GameDirector.cs:191 和 :208。
5. R4 无法用正式卡池验证。冲刺 1 卡池里没有专有卡，ForceOfferForTest 又绕过发牌，UpgradeCatalog.All 是静态只读列表。需要给 PickRandom 加一个可选的候选来源参数作测试口。
6. 飘字没有对象池。DamageText.Spawn 每次新建 GameObject（DamageText.cs:40），上限 40 个（:19）。不合并的话，18 弹丸一次开火就会用掉近一半额度。
7. 版本：ProjectSettings/ProjectVersion.txt 实际是 m_TuanjieEditorVersion: 1.11.3（2022.3.62t20）。
8. 工程里没有 CODELY.md、系统索引、架构总览、ADR 等文档；本方案沿用 sprint0-foundation-plan.md 的约定。

## 二、分步实施方案

通用约定见本提示词第 0 节（提交卫生、回滚、测试摆位）。

### 步骤 0 · 基线记录（0.5 h）
不改文件。用 Bridge 记录：AK 的八项有效值、第 1 波蜂群 1 发击杀、14 把枪当前数值。产出写进本冲刺报告。

### 步骤 0b · 质量门修正（0.25 h，R2）
见第 3 节 R2。

### 步骤 1 · 武器数据层（1.5 h）
- 改动文件：Assets/Scripts/Upgrades/WeaponCatalog.cs；新增 Assets/Scripts/Upgrades/WeaponTypeInfo.cs（及 .meta）；Assets/Scripts/Upgrades/UpgradeCatalog.cs（只改第 226 行的文案）。
- WeaponDefinition 新增只读属性：PelletCount、SplashRadius、SplashRatio、PierceCount、MeleeArcDegrees、FalloffStartDistance、FalloffEndDistance、FalloffMinRatio、PelletCap、MultishotPelletsPerStack。
- 构造函数末尾追加可选参数，顺序为 pelletCount = 1, splashRadius = 0, splashRatio = 0, pierceCount = 0, meleeArcDegrees = 0, falloffStartDistance = 0, falloffEndDistance = 0, falloffMinRatio = 1, pelletCap = 0, multishotPelletsPerStack = 1。这样 PlayerWeapon.cs:289-290 的回退构造不用改。
- 派生谓词（按数据分支，不 switch 枚举）：
  - bool IsMelee => MeleeArcDegrees > 0f
  - int MaxHitTargets => IsMelee ? Mathf.Max(1, PierceCount) : 1 + PierceCount（近战的 PierceCount 直接是命中上限）
  - bool HasSplash => SplashRadius > 0f && SplashRatio > 0f
  - bool HasFalloff => FalloffEndDistance > FalloffStartDistance
- 互斥校验：构造函数里，如果 HasSplash && PierceCount > 0 && !IsMelee，执行 Debug.LogWarning。
- 14 行数据取自设计规格 5.2（见 design/gdd/weapon-class-and-buff-spec.md）。近战的散布填 0，衰减填 0 / 0 / 1。特殊行：Shotgun 弹丸 8、衰减 10/32/0.5、上限 18、每层 +3；ShortCannon 弹丸 6、衰减 8/28/0.5、上限 16、每层 +3；Knife_1 / Knife_2 / Shovel 弧度 120、命中上限 1 / 2 / 3；Sniper / Sniper_2 穿透 2 / 3；GrenadeLauncher 溅射 4.0 m / 50%；RocketLauncher 6.0 m / 60%。
- Description 重写（替换 :45）：格式"类别 · 弹丸 N · 伤害 X · 射速 Y/秒 · 射程 Z"，HasSplash 追加"溅射 R m / P%"，非近战且 PierceCount > 0 追加"穿透 N"。数值格式用 0.##。近战文案见 D10。
- WeaponTypeInfo：static string DisplayName(WeaponType) 与 static Color Color(WeaponType)，用字典存"步枪、手枪、霰弹、近战、狙击、爆炸"与类别色（D9）。
- 文案：UpgradeCatalog.cs:226 的多重射击描述改为"每次开火 +1 弹丸（霰弹类 +3），最多叠 2 层"。
- 验证：Bridge 读取 WeaponCatalog.All 的 14 行逐项比对设计 5.2；14 条 Description 格式正确；构造一个同时带溅射和穿透的定义确认出现 1 条警告；游戏内 AK 的 EffectiveDamage == 22。
- 这一步落地后霰弹枪在步骤 3 之前暂时只有 1 颗弹丸、12 点伤害，属于中间状态。

### 步骤 2 · 弹丸数模型（1 h）
- 改动文件：Upgrades/WeaponStatModel.cs、Player/PlayerWeapon.cs。
- WeaponStatModel 新增 public int MultishotStacks => Mathf.Max(0, General.MultishotAdd + ExclusiveMultishotAdd);
- PlayerWeapon 新增 public int EffectivePelletCount：Base.PelletCount + Stats.MultishotStacks × Base.MultishotPelletsPerStack，PelletCap > 0 时取较小值，最小为 1。
- 现有 Multishot 与 EffectiveMultishot 保持不变，作为"层数口径"的只读视图，A5 继续使用。
- 验证（Bridge）：AK 依次 1、2、3；Shotgun 8、11、14；ShortCannon 6、9、12；Bridge 构造 Exclusive("T", "", UpgradeEffect.Multishot, 1f, Rare, WeaponType.Shotgun)，叠加通用 2 层后共 5 层：Shotgun 23 → 钳制 18；ShortCannon 21 → 钳制 16。

### 步骤 3 · Fire() 骨架：多弹丸、固定偏角、独立暴击、事件合并（2.5 h）
- 改动文件：Player/PlayerWeapon.cs。
- 签名（private）：void Fire()；void TracePellet(int index, Vector3 muzzle, Vector3 baseDir)；static float FixedOffsetDegrees(int index)（按 R1 实现）；float FalloffRatio(float distance)（本步恒返回 1，步骤 4 填实现）；void FlushDirectEvents()；void ApplySplash()（本步恒返回，步骤 6 填实现）；void FireMelee(...)（本步恒返回，步骤 7 填实现）；私有结构 DirectAccumulator { float Damage; bool Crit; Vector3 Point; Vector3 Dir; }。ShotHit 的注释改为"每次开火、每个被直接命中的 IDamageable 触发一次，伤害为该次开火对该目标的直击合计"。
- 改动内容：
  - 弹丸数从 EffectiveMultishot（:177）改为 EffectivePelletCount。
  - 删除横向偏移 transform.right * ((i - …) * 0.07f)（:186-187），换成固定偏角。偏角用 Quaternion.AngleAxis(角度, upAxis) 实现，upAxis 取 aimCamera.transform.up，没有相机时用 Vector3.up。先加偏角，再走 ApplySpread（:254）。
  - 每颗弹丸独立判定暴击，现有逻辑保留。
  - 每颗弹丸即时调用 TakeDamage（:206），保持现有手感。
  - 伤害、暴击、命中点、方向先累加进"目标 → DirectAccumulator"字典。开火结束时由 FlushDirectEvents 对每个目标各执行一次 ShotHit、一次飘字、一次击退。
  - 击杀处理保持在击杀发生的那一刻：回血和 EnemyKilled（:217-221）。
- 验证（Bridge）：订阅 ShotFired、ShotHit、EnemyKilled 计数；AK 选一张多重射击后对 1000 HP 靶子开火一次：ShotFired +1，ShotHit +1 且伤害 44，飘字对象 +1；散布为 0 的手枪加两张多重射击（3 颗弹丸），开火后立刻读取 TracerPool 下启用实例的 transform.forward，三发相对基准方向的夹角约为 0°、3°、3°，第 2 发偏左，第 3 发偏右；暴击率设为 1 时每颗弹丸都按暴击结算。

### 步骤 4 · 霰弹距离衰减（0.5 h）
- 改动文件：Player/PlayerWeapon.cs。
- FalloffRatio(float distance)：没有衰减或 distance <= start 时返回 1；否则 Mathf.Lerp(1f, FalloffMinRatio, Mathf.InverseLerp(start, end, distance))。不要依赖 InverseLerp 在起止相等时的引擎行为。
- 接入点：TracePellet 里按 hit.distance 计算。
- 验证（靶子摆在离枪口指定距离处，按 R9 修正预期）：Shotgun 5 m 处合计 96；21 m 处每颗 9，合计 72；31 m 处合计约 50.2（≥32 m 为 48）。ShortCannon 18 m 处合计 90；27 m 处合计约 63（≥28 m 为 60）。AK 在任何距离都是 22。

### 步骤 5 · 穿透（1.5 h）
- 改动文件：Player/PlayerWeapon.cs。
- 常量 PierceDamageRetention = 0.75f（冲刺 2 的贯穿弹卡到来时再迁入数值模型）；实例字段 RaycastHit[] _hits = new RaycastHit[64]，以及缓存的按距离升序 IComparer<RaycastHit>。
- TracePellet 从 Physics.Raycast（:191）改为：① Physics.RaycastNonAlloc(muzzle, dir, _hits, shotRange, hitMask, QueryTriggerInteraction.Ignore)；② 对前 n 项按距离排序；③ 逐个处理，上限 Base.MaxHitTargets；④ 没找到 IDamageable 的命中视为墙或地面，直接终止；⑤ 已死亡的对象跳过；⑥ 本次开火已经直击过的对象跳过（同一敌人的多个碰撞体只算一次）；⑦ 第 k 个目标的伤害乘以 0.75^(k-1)；⑧ 曳光终点取最后一个处理的命中点。
- 验证（三个 1000 HP 的靶子排在 10、14、18 m 的直线上，第四个在 22 m）：Sniper 伤害依次 120、90、67.5，第四个不受伤；Sniper_2 四个都命中，伤害依次 150、112.5、84.4、63.3；两个靶子之间放一堵墙：只有第一个受伤；正前方放一个带两个碰撞体的靶子：只扣一次 120；非穿透武器（AK）的行为与步骤 3 相同。

### 步骤 6 · 溅射（2 h）
- 改动文件：Combat/AreaDamage.cs、Player/PlayerWeapon.cs。
- AreaDamage 新增 public static int Collect(Vector3 center, float radius, LayerMask layerMask, HashSet<IDamageable> results, bool horizontalOnly = false)，只收集、去重、不结算；把现有 Apply（:31-63）的收集循环抽成私有方法供两者共用；按 R6 把去重改为方法内局部 HashSet，删除静态去重表。
- PlayerWeapon 新增 void ApplySplash()，以及开火级暂存 List<Vector3> _splashCenters、List<float> _splashAmounts、Dictionary<IDamageable, float> _splash。掩码常量：Enemy 层加 Default 层（D5）。
- 改动内容：
  - TracePellet 每次命中都记录一个溅射中心：命中点 hit.point，金额 = 该弹丸衰减后、暴击前的伤害 × SplashRatio。打墙也记录。射线没有命中任何物体时不产生溅射。
  - ApplySplash 对每个中心调用 Collect。不在直击集合里的目标，记下"已有值"和"本次值"中的较大者。
  - 全部弹丸处理完后，每个目标调用一次 TakeDamage。调用前检查 IsDead（可能已被爆炸桶连锁炸死）。
  - 溅射不调用 PerTargetDamageMultiplier，不判定暴击，不击退，不触发 ShotHit。溅射击杀敌人时，回血并触发一次 EnemyKilled。掩码不含 Player 层。
- 验证：GrenadeLauncher 直击 A（65），B、C 在 2 m 内（各 32.5），D 在 6 m 处（0）。玩家站在 3 m 内，血量不变。ShotHit 只触发 1 次。RocketLauncher：A 100，B、C 各 60。溅射去重：火箭筒加一张多重射击，两颗弹丸都直击 A，A 受 200，ShotHit 1 次；B 只受 60 一次。引爆：榴弹打在距桶 2 m 的地面上，桶受到 32.5，不低于 30，爆炸，BarrelExplosions +1；桶在 6 m 外时 DamageTaken 不变。重跑 B3、B4。按 R7 执行 S1-14b 核实。

### 步骤 7 · 近战分支（1.5 h）
- 改动文件：Player/PlayerWeapon.cs（另调用 CharacterVisual.PlayPunch()，:135）。
- 签名：void FireMelee(...)；实例字段 Collider[] _overlaps = new Collider[64] 和 List<(IDamageable Target, float Distance, Vector3 Dir)> _meleeCandidates。
- 流程：① 弹丸数在这里等于挥击次数，多重射击的每一层多一次独立挥击。② 每次挥击以 transform.position 为中心，调用 Physics.OverlapSphereNonAlloc(origin, EffectiveRange, …)。③ 取 IDamageable，过滤已死亡的对象并去重。④ 计算水平夹角，保留夹角 ≤ MeleeArcDegrees / 2 的目标。⑤ 按距离升序，取前 MaxHitTargets 个。⑥ 每个目标受全额伤害，独立判定暴击。⑦ 累加进直击字典，击退方向取"玩家指向目标"的水平方向。⑧ 每个命中点出现一次 ImpactFlash，不出曳光。⑨ 前一次挥击击杀的敌人，会从后续挥击中消失。
- 表现：近战调用 visual.PlayPunch()，其他武器照旧调用 PlayShoot()（:230）。音效暂不变。
- 验证（三个靶子分别在正前方 3 m、50° 方向、70° 方向，另一个在 12 m 处）：Knife_1 只有正前方的受伤，伤害 65；Knife_2 正前方和 50° 的受伤；Shovel 前三个各受 120，没有衰减，12 m 的不受伤；正前方 3 m 和 6 m 各有一个靶子，拿 Knife_1：只有 3 m 的受伤。

### 步骤 8 · 发牌过滤、专有权重、保底、重掷（2.5 h）
- 改动文件：新增 Upgrades/OfferFilter.cs；Upgrades/UpgradeCatalog.cs；Game/GameDirector.cs。
- 签名：
  - public sealed class OfferFilter，字段 CurrentWeaponType、IReadOnlyDictionary<UpgradeDefinition, int> Stacks、IReadOnlyList<UpgradeDefinition> Exclude、bool BuffOnly；方法 bool Allows(UpgradeDefinition candidate)。
  - UpgradeCatalog 新增 public const float ExclusiveWeightMultiplier = 2f；新增 public static List<UpgradeDefinition> PickRandom(int count, OfferFilter filter, IReadOnlyList<UpgradeDefinition> source)，原有两个重载保留并内部转调它。
  - GameDirector 新增 private UpgradeDefinition[] DrawOffer(IReadOnlyList<UpgradeDefinition> source, IReadOnlyList<UpgradeDefinition> previous)；public int LastOfferRedrawCount { get; private set; }；public UpgradeDefinition[] DrawOfferForTest(IReadOnlyList<UpgradeDefinition> source)（只用于观测，不改阶段）。
  - 按 R4：Exclusive(...) 对 Undefined 抛 ArgumentException。按 R5：空池逐级放宽兜底。
- 改动内容：NextOffer（:179-192）和 RerollUpgrades（:199-215）都改调 DrawOffer，伪代码见第三节。
- 验证（Bridge；本步先允许 Stacks == null，步骤 9 再接上真实层数）：
  - R1：候选来源为"4 张通用普通卡加 1 张 Exclusive(…, Shotgun)"，当前武器是 Shotgun 时抽 300 次三选一，专有卡有出现；换到手枪后 300 次里出现 0 次。
  - R4：同一来源，当前武器是 Shotgun，单抽 4000 次，专有卡占比约为 33.3%（2/6），容差 ±1.5 个百分点。
  - R5：用正式卡池调 300 次 DrawOfferForTest，每一次都至少有 1 张非武器卡；LastOfferRedrawCount 取值在 0 到 3 之间。
  - 退化池：候选来源只有 14 张武器卡，调用后不死循环，返回 3 张武器卡。
  - 重掷：CurrentOffer 不含上一批，也不含当前武器卡，RerollsRemaining 减 1。重跑 A10。
  - S1-28（R4 防护）、S1-29（R5 空池兜底）。

### 步骤 9 · 层数字典、已选卡列表、变更事件（1 h）
- 改动文件：Game/GameDirector.cs。
- 签名：private readonly Dictionary<UpgradeDefinition, int> _stacks；private readonly List<UpgradeDefinition> _buffOrder；public readonly struct AcquiredBuff { public readonly UpgradeDefinition Card; public readonly int Stacks; public readonly bool IsActive; }；public IReadOnlyList<AcquiredBuff> AcquiredBuffs { get; }；public int GetStacks(UpgradeDefinition card)；public event Action BuffsChanged；private void OnWeaponSwapped()。
- 改动内容：ChooseUpgrade（:144-159）在 ApplyUpgrade 之后，对非武器卡把层数加 1，首次获得时加入 _buffOrder，然后触发 BuffsChanged。SpawnPlayer 在 BindConditional（:323）之后订阅 PlayerWeapon.WeaponSwapped，回调里只触发 BuffsChanged。IsActive = Card.AppliesTo(CurrentWeaponType)。一局重开会重载场景、重建导演，状态自然清空。按 R3 调整 ApplyWeapon 中的武器名赋值时机。
- 验证：选两张多重射击后 GetStacks == 2；换枪后层数不变；持 AK 时用 ForceOfferForTest 选一张手枪专有卡：IsActive == false，换到手枪后变为 true，换回 AK 又变回 false，层数一直是 1；BuffsChanged 触发次数：选 Buff 卡 +1，换枪 +1，选武器卡 +1（因为换枪），开局 0；步骤 8 的 R2 用例：多重射击叠满 2 层后抽 300 次三选一，它出现 0 次；用 Bridge 构造 maxStacks: 1 的专有卡选 1 次后也不再出现；S1-23b（R3 时序）。

### 步骤 10 · 换枪瞬态清零（0.5 h）
- 改动文件：Upgrades/ConditionalBuffs.cs。
- Bind（:50-57）和 OnDestroy（:59-62）里增加对 _weapon.WeaponSwapped 的订阅和退订；新增 private void OnWeaponSwapped()，内容是 _frenzyTimer = 0f; Apply();。
- 验证：选击杀狂热，击杀一只敌人后 IsKillFrenzyActive == true，KillFrenzyTimeLeft 约为 3；换枪后立即为 false 和 0，EffectiveFireRate 回到基础值；KillFrenzyBonus 不变，再次击杀可以重新触发；开局时 KillFrenzyTimeLeft == 0。重跑 A7、A8。

### 步骤 11 · HUD：武器区与 Buff 条（3 h）
- 改动文件：UI/HudController.cs。
- 签名：private void BuildWeaponArea(Transform root)（在 BuildUi :177-196 里 BuildHealth 之后调用）；RefreshWeaponArea()；RefreshBuffBar()；RefreshConditionalStates()；私有类 BuffSlotView；Bind（:65-72）里订阅 _game.BuffsChanged，OnDestroy（:60-63）里退订。
- 验证（Bridge 读取各 TextMeshProUGUI 的 text、color、alpha）：开局显示"突击步枪"和"步枪"，徽标绿色；换到霰弹枪后显示"霰弹枪"和"霰弹"，徽标橙色；选两张多重射击后有一格显示"多重射击 2/2"；选三次火力强化后显示"火力强化 ×3"；手枪专有卡在持 AK 时是休眠格：透明度 0.4，文字含"休眠"，换到手枪后变成方形底、蓝色描边；一次获得 13 张不同的 Buff 时只显示 12 格；背水一战生效时对应格透明度随时间起伏；击杀狂热期间对应格显示剩余秒数。

### 步骤 12 · HUD：卡面标签、描述、底色、换枪提示（1.5 h）
- 改动文件：UI/HudController.cs。
- 签名：RarityLabel(UpgradeDefinition)（:123-129，签名不变，逻辑重写）；新增 private static string CardDescription(UpgradeDefinition upgrade)；CardColorFor 的参数从 UpgradeRarity 改为 UpgradeDefinition（:142-145）。按 R8 并入武器卡换枪提示。
- 验证：标签：火力强化"通用 · 普通"；多重射击"通用 · 稀有"；霰弹枪武器卡"武器 · 霰弹 · 稀有"。描述：榴弹发射器"爆炸 · 弹丸 1 · 伤害 65 · 射速 1.8/秒 · 射程 70 · 溅射 4 m / 50%"；狙击枪末尾"穿透 2"。Bridge 专有卡的描述末行"换枪后休眠，换回霰弹类重新生效"，卡底色向类别色偏移 16%。持 AK 且已选一张手枪专有卡时，手枪武器卡显示"换枪后休眠："之外的类别数为 0、步枪类休眠提示按 R8 规则显示。重跑 G2。

### 步骤 13 · 收尾与全量回归（3 h）
- 只改注释：Props/HealthPickup.cs:9 改为"拾取用距离判定，不依赖碰撞体；预制体上的 BoxCollider 是触发器，只用来取 bounds 中心。武器射线忽略触发器，直接穿过血包属于预期行为"；PlayerWeapon.cs:284 和 WeaponCatalog.cs:49-50 两处"与 AK 行一致"的注释已不成立，改写。
- 执行：第六节全部项目；数值基线 F；控制台 0 警告 0 错误；git log --oneline 3062c4a..HEAD -- "Assets/Codely/Fonts/NotoSansSC-Regular SDF.asset" 输出为空。

## 三、发牌算法设计

### 3.1 伪代码（含 R5 空池兜底）

```
// ---------- GameDirector ----------
NextOffer():
    if _forcedOffer 非空: 返回它并清空（测试通道，不走过滤与保底）
    return DrawOffer(source: null, previous: null)

RerollUpgrades():
    前置检查同现状（GameDirector.cs:201-202）
    next = DrawOffer(source: null, previous: _offer)      // 同一套过滤；上一批进 Exclude
    next.Count == 0 → return false（不扣次数）
    _offer = next；RerollsRemaining--；刷新界面

DrawOffer(source, previous):
    exclude = previous ?? 空
    currentCard = UpgradeCatalog.FindWeaponCard(CurrentWeaponName)
    currentCard != null 且不在 exclude 里 → exclude.Add(currentCard)
    filter = new OfferFilter { CurrentWeaponType, Stacks = _stacks, Exclude = exclude, BuffOnly = false }
    draws = 0
    do:
        offer = UpgradeCatalog.PickRandom(3, filter, source)
        draws++
    while IsAllWeapons(offer) && draws <= 1 + MaxWeaponOnlyRedraws   // 最多 3 次整体重抽
    LastOfferRedrawCount = draws - 1

    if offer.Count == 0:                                   // R5 空池兜底
        filter.IgnoreStacks = true;  offer = PickRandom(3, filter, source)
    if offer.Count == 0:
        filter.IgnoreScope = true;  offer = PickRandom(3, filter, source)
    if offer.Count == 0:  return offer                       // 调用方：空则跳过发牌进入 Intro

    if IsAllWeapons(offer):                                // 兜底
        filter.BuffOnly = true
        buff = UpgradeCatalog.PickRandom(1, filter, source)
        buff.Count > 0 → offer[offer.Count - 1] = buff[0]
    return offer.ToArray()

IsAllWeapons(offer) => offer.Count > 0 && 全部 c.IsWeapon

// ---------- OfferFilter.Allows(c) ----------
c == null                              → false
Exclude 按引用包含 c                   → false
BuffOnly && c.IsWeapon                 → false
!IgnoreScope && c.Scope == Exclusive && !c.AppliesTo(CurrentWeaponType)   → false   // R1
!IgnoreStacks && c.MaxStacks > 0 && Stacks != null && Stacks[c] >= c.MaxStacks → false   // R2
→ true

// ---------- UpgradeCatalog ----------
PickRandom(count, filter, source):
    source ??= All
    pool = source 中 filter.Allows 为真且稀有度权重 > 0 的卡（新建列表，放引用）
    result = []
    while result.Count < count && pool.Count > 0:
        i = PickWeightedIndex(pool); result.Add(pool[i]); pool.RemoveAt(i])   // 不放回
    return result

PickWeightedIndex(pool):
    // ① 稀有度：每个仍在池中的稀有度只算一次权重（60/30/10），与它下面有几张卡无关（现状 :176-202 不变）
    按权重抽出一个稀有度 chosen；一个都不剩时退回等概率

    // ② 同稀有度内加权（R4）：通用 1、专有 ×2。加权蓄水池，单次遍历，不建中间列表
    total = 0; pick = -1
    for i in pool:
        if pool[i].Rarity != chosen: continue
        w = pool[i].Scope == Exclusive ? ExclusiveWeightMultiplier : 1
        total += w
        if Random.value * total < w: pick = i          // 选中概率 = w / total
    return pick >= 0 ? pick : Random.Range(0, pool.Count)
```

加权蓄水池的最终选中概率是 w_k / total_n。权重全为 1 时退化为现状的 1/seen，所以没有专有卡时，正式卡池的分布不变。

### 3.2 层数字典的维护时机

| 时机 | 是否累加 | 说明 |
|---|---|---|
| 选卡成功（ChooseUpgrade 调用 ApplyUpgrade 之后） | 是，仅非武器卡 | R2 的依据；按卡实例（引用）作键，Bridge 构造的测试卡是独立实例，互不干扰 |
| 换枪（WeaponSwapped） | 否 | 休眠只影响 IsActive，层数和获得顺序都不动 |
| 重掷、整体重抽 | 否 | 这些只产生候选，不产生获得 |
| 武器卡 | 否进字典 | 武器卡靠"当前武器卡不出"排除，没有叠满的概念 |
| 开局初始化（notifySwap: false） | 否 | 不触发 WeaponSwapped |
| 一局重开 | 自动清空 | 场景重载，导演重建 |

## 四、Fire() 重构设计

### 4.1 结算顺序伪代码

```
Fire():
    w = Stats.Base
    读 EffectiveRange / Spread / CritChance / Damage / KnockbackImpulse   // 读一次，整次开火共用
    muzzle、baseDir 的计算同现状（:172-175）
    pellets = EffectivePelletCount
    清空本次开火暂存：直击目标集合、直击累加字典、逐目标倍率缓存、溅射中心列表

    ShotFired?.Invoke()                               // 【A】每次开火 1 次，位置不变（:181）

    if w.IsMelee: FireMelee(...)
    else: for p in 0..pellets-1: TracePellet(p, ...)  // 伤害在这里即时结算

    ApplySplash()                                     // 全部弹丸之后，每个目标最多 1 次
    FlushDirectEvents()                               // 合并后的 ShotHit / 飘字 / 击退

    枪口闪光、PlayShoot 或 PlayPunch、PlayShoot 音效    // 同现状（:229-231）

TracePellet(p, muzzle, baseDir):
    dir = baseDir
    if p > 0: dir = AngleAxis(FixedOffsetDegrees(p), upAxis) * dir   // 固定偏角（R1：±3° 交替）
    dir = ApplySpread(dir, spread)                                   // 独立散布
    n = RaycastNonAlloc(...); 按 distance 升序排序
    hitCount = 0; end = muzzle + dir * shotRange
    for hit in 排序后的命中:
        end = hit.point
        if w.HasSplash: 记录溅射中心 (hit.point, 直击前伤害 × SplashRatio)
        target = hit.collider.GetComponentInParent<IDamageable>()
        if target == null: break                        // 墙、地面：阻断
        if target.IsDead: continue
        if 本次开火已直击 target: continue              // 多碰撞体去重
        hitCount++
        falloff = FalloffRatio(hit.distance)
        if target 是 EnemyHealth:
            perTarget = 缓存里有则取出，否则 PerTargetDamageMultiplier?.Invoke(enemy) ?? 1，并写入缓存   // 【B】
        else: perTarget = 1
        dealt = EffectiveDamage × falloff × perTarget × 0.75^(hitCount-1)
        crit = target 是 EnemyHealth && Random.value < critChance       // 每颗弹丸、每个目标独立
        if crit: dealt ×= critMultiplier
        target.TakeDamage(dealt, hit.point)                            // 【C】即时结算
        累加到直击字典（伤害、暴击、命中点、方向）
        ImpactFlash(hit.point - dir * 0.05, 0.12)
        if target 是 EnemyHealth && target.IsDead:
            回血；EnemyKilled?.Invoke()                                // 【D】每次击杀 1 次
        if hitCount >= w.MaxHitTargets: break
    Tracer.Spawn(muzzle, end)

FlushDirectEvents():
    for (target, acc) in 直击字典:
        ShotHit?.Invoke(target, acc.Damage, acc.Crit)                  // 【E】每个目标 1 次
        if target 是 EnemyHealth:
            DamageText.Spawn(acc.Point + up*0.35, acc.Damage, acc.Crit)  // 每个目标 1 条
            ApplyKnockback(acc.Dir × 击退)                               // 每个目标 1 次

ApplySplash():
    if !w.HasSplash || 没有溅射中心: return
    for (center, amount) in 溅射中心:
        AreaDamage.Collect(center, w.SplashRadius, Enemy|Default, 结果集)
        for t in 结果集: t 不在直击集合 → _splash[t] = max(旧值, amount)
    for (t, dmg) in _splash:
        if t.IsDead: continue                                           // 可能已被连锁爆炸炸死
        t.TakeDamage(dmg, t 的根位置)
        if t 是 EnemyHealth:
            DamageText.Spawn(…, dmg, false)
            if t.IsDead: 回血；EnemyKilled?.Invoke()                    // 【D】溅射击杀同样 1 次
```

### 4.2 事件与钩子的触发位置和次数

| 符号 | 触发位置 | 次数（每次开火） | 不触发的情况 |
|---|---|---|---|
| 【A】ShotFired | 弹丸循环之前，与现状 :181 相同 | 恒为 1 | — |
| 【B】PerTargetDamageMultiplier | 每颗弹丸计算伤害之前；同一敌人在本次开火内只求值 1 次，其余弹丸用缓存 | 等于本次开火直击到的敌人数 | 目标不是敌人（如爆炸桶）；溅射目标 |
| 【C】TakeDamage | 每颗弹丸命中时立即调用 | 弹丸 × 穿透链上的目标数 | — |
| 【D】EnemyKilled | 敌人血量归零的那一刻，直击和溅射都算 | 等于本次开火击杀的敌人数 | 被爆炸桶连锁炸死的敌人（现状就不算武器击杀） |
| 【E】ShotHit | 全部弹丸结算后，按目标合并 | 等于被直击的 IDamageable 数（含爆炸桶） | 溅射目标；打墙、打血包 |

此外，EnemyHealth.Damaged 由 TakeDamage 内部触发，所以直击每颗弹丸触发 1 次，溅射每个目标触发 1 次。

## 五、HUD 实现要点

- 现有结构：Awake 里调用 EnsureBuilt，再由 BuildUi（HudController.cs:177-196）依次建出血条、状态文字、准星、横幅、选卡面板和死亡面板。所有元素都靠 CreateImage（:334）、CreateText（:343）、Place（:356）三个工具函数用代码生成。在 BuildUi 里 BuildHealth 之后加一行 BuildWeaponArea(root)，再在 Bind 里订阅 _game.BuffsChanged。不需要 Prefab，也不需要改场景。
- Buff 条数据来源：已选卡、层数、休眠状态来自 GameDirector.AcquiredBuffs（步骤 9）；当前武器名和类别来自 _game.CurrentWeapon，再经 WeaponTypeInfo 取显示名和类别色。BuffsChanged 触发时重建武器区和 Buff 条；条件型状态放在 Update 里读取 _game.ConditionalBuffs，字符串变化时才写 text。HUD 只读，不保存游戏状态。
- 布局与样式：参考分辨率 1920×1080，血条在左下角 (48, 48)，大小 380×30（:201）。武器名锚点左下角 (48, 6)，220×36，白色 22 号字；类别徽标紧跟其后 64×26，底色为类别色，深色字；Buff 格从 x = 360, y = 2 起横排，每格 72×44，间距 6，共 12 格。12 格在 BuildWeaponArea 里一次性建好，刷新时只改文字和颜色。通用生效：圆形底、亮色，名称缩写加层数；专有生效：方形底，描边为类别色（Outline 组件）；专有休眠：透明度 0.4，灰阶，文字"休眠"。层数文字：MaxStacks > 0 时"名称 n/上限"，否则"×n"。超过 12 张只显示前 12 张。
- 卡面：标签——通用卡"通用 · 稀有度"，专有卡"类别名 专有 · 稀有度"，武器卡"武器 · 类别名 · 稀有度"。描述——武器卡直接用 WeaponDefinition.Description；专有卡在原描述后换行追加"换枪后休眠，换回X类重新生效"（描述区域 340×180，:292，最长约 5 行）。底色——专有卡取卡片底色与类别色的 16% 插值，其他卡按稀有度（:142-145）。圆形底可尝试内置精灵 Resources.GetBuiltinResource<Sprite>("Knob")，取不到时退回方形底。

## 六、回归清单

前置条件同冲刺 0：GameInput.OverrideEnabled = true，鼠标位置设在屏幕中心，每项之前执行 PropStats.Reset()。卡片实例取自 UpgradeCatalog.All。

### 6.1 S1 系列（含主理人新增项）

| 编号 | 操作 | 预期 |
|---|---|---|
| S1-00（R2） | 对已死亡敌人调用 WaveSpawner.Register | 返回 false；Alive 与 EnemiesRemaining 不变 |
| S1-01 | Bridge 读取 WeaponCatalog.All | 14 行的弹丸、伤害、射速、射程、散布、击退、溅射、穿透、弧度、衰减与设计 5.2 一致 |
| S1-02 | 构造一个同时带溅射和穿透的定义；再看控制台 | 前者出现 1 条警告；正式 14 行没有任何警告 |
| S1-03 | 读取 14 条武器卡描述 | 格式正确；短管炮射速显示 1.35，重型狙击显示 0.85 |
| S1-04 | 依次选多重射击，读取 EffectivePelletCount | AK 1、2、3；Shotgun 8、11、14；ShortCannon 6、9、12；Bridge 构造霰弹专有多重射击后分别钳制在 18 和 16 |
| S1-05 | 散布为 0 的手枪带两张多重射击，开火后读取曳光方向 | 三发的偏角约为 0°、−3°、+3° |
| S1-05b（R1） | 同上再加一张 Bridge 构造的多重射击（5 颗弹丸） | 偏角为 0°、−3°、+3°、−3°、+3° |
| S1-06 | 暴击率为 0 和 1 时用多弹丸开火 | 前者没有暴击；后者每颗弹丸都按暴击结算 |
| S1-07 | 霰弹枪在 5 m 处打 1000 HP 靶子 | 靶子受 96；ShotHit 触发 1 次，伤害 96；飘字 +1；击退速度为 5，而不是被 8 次击退顶到上限 6 |
| S1-08 | 霰弹枪和短管炮在不同距离打靶（R9） | Shotgun：5 m 96，21 m 72，31 m 约 50.2（≥32 m 为 48）；ShortCannon：18 m 90，27 m 约 63（≥28 m 为 60） |
| S1-09 | 狙击枪和重型狙击打一条直线上的四个靶子 | Sniper：120、90、67.5，第四个 0；Sniper_2：150、112.5、84.4、63.3 |
| S1-10 | 正前方放一个带两个碰撞体的靶子 | 只扣一次伤害 |
| S1-11 | 两个靶子之间放一堵墙 | 只有第一个受伤，曳光止于墙面 |
| S1-12 | 榴弹直击 A，B、C 在 2 m 内，D 在 6 m 处，玩家在 3 m 内 | A 65，B、C 各 32.5，D 0，玩家血量不变，ShotHit 1 次；火箭筒对应 100、60、60 |
| S1-13 | 火箭筒带一张多重射击，两颗弹丸直击 A，B 在溅射范围内 | A 受 200，ShotHit 1 次；B 只受 60 一次 |
| S1-14 | 榴弹打在距桶 2 m 的地面上；再把桶放到 6 m 外重做 | 近处：桶受 32.5 后爆炸，BarrelExplosions +1；远处：DamageTaken 不变 |
| S1-14b（R7） | 按 ExplosiveBarrel.cs.meta 的 guid 搜索 Assets/**/*.prefab 与 *.unity | 结果（有 / 无引用及具体文件）写入报告 |
| S1-15 | 近战打 0°、50°、70° 三个方向的靶子和一个 12 m 外的靶子 | Knife_1 只打中 0° 的；Knife_2 打中 0° 和 50° 的；Shovel 三个都打中，12 m 的不受伤 |
| S1-16 | Shovel 打中三个靶子 | 每个都正好受 120，没有穿透衰减 |
| S1-17 | Knife_1 面对同一方向 3 m 和 6 m 处的两个靶子 | 只有 3 m 处的受伤 |
| S1-18 | R1：当前武器分别是霰弹枪和手枪，各抽 300 次三选一 | 专有卡在前者出现，在后者出现 0 次 |
| S1-19 | R2：多重射击叠满后抽 300 次；再选 1 张 maxStacks: 1 的 Bridge 专有卡后重抽 | 两张卡都不再出现 |
| S1-20 | R4：4 张通用普通卡加 1 张专有普通卡，单抽 4000 次 | 专有卡占比约为 33.3% |
| S1-21 | R5：正式卡池调 300 次；候选只有武器卡时再调一次 | 前者每次至少有 1 张非武器卡；后者不死循环，返回 3 张 |
| S1-22 | 重掷过滤：叠满多重射击后持霰弹枪重掷 | 候选不含多重射击，不含上一批，不含当前武器卡，剩余次数减 1 |
| S1-23 | 层数字典：选两张多重射击后换枪；再选手枪专有卡后换枪 | 层数分别是 2 和 1，换枪后不变；专有卡的 IsActive 是 假、真、假 |
| S1-23b（R3） | 在 BuffsChanged 回调里读 GameDirector.CurrentWeaponName / CurrentWeaponType | 换枪后立即为新枪的名称与类别 |
| S1-24 | 换枪清零：击杀狂热生效后换枪 | 换枪前为真、剩余约 3 秒；换枪后为假、剩余 0；加成值不变；再次击杀可以重新触发 |
| S1-25 | HUD 文本：开局、换枪、选卡、休眠、超过 12 张、武器卡换枪提示（R8） | 见步骤 11、12 的验证点 |
| S1-26 | 数值基线 F（见 6.3） | 全部符合 |
| S1-27 | 提交卫生：git log --oneline 3062c4a..HEAD -- "Assets/Codely/Fonts/NotoSansSC-Regular SDF.asset" | 输出为空 |
| S1-28（R4） | 用 WeaponType.Undefined 调用 UpgradeDefinition.Exclusive(...) | 抛 ArgumentException |
| S1-29（R5） | 把 UpgradeCatalog.All 全部放入 Exclude 后调用 DrawOfferForTest | 不死锁；返回非空，或阶段正常流转不停在 timeScale 0 |

### 6.2 必须重跑的冲刺 0 旧项

| 编号 | 新预期 | 变化原因 |
|---|---|---|
| A1 | 22 / 6 / 0.1 / 1 / 0 / 90 / 1.2 / 2.5 | AK 伤害 20 → 22 |
| A2 | EffectiveDamage == 27.5 | 22 × 1.25 |
| A3 | 换 SMG 后伤害 13.75，射速 13 | SMG 11 / 13 |
| A4 | 两张火力强化后 33 | 22 × 1.5 |
| A5 | 0.25 / 2 / 4，换霰弹枪后不变 | EffectiveMultishot 仍是层数口径；必须重跑确认没被误改 |
| A6 | 持 AK 不变 22；换手枪 50；换回 22；再换手枪 50 | 手枪 24 → 25 |
| A6b | 选后 44；换 SMG 22；换手枪 25 | AK 22、SMG 11、手枪 25 |
| A7 | 38.5 | 22 × 1.25 × 1.4 |
| A8 | 8.1，不变 | 换枪清零新增了行为，必须重跑 |
| A9 | Shotgun 12 / 4.5 / 5；Sniper 120 / 0.1 / 4 | 数值变化 |
| A10 | 不变 | 重掷走了新代码路径 |
| B2 | 打敌人扣 22、击退 2.5；打桶第二发爆炸（累计 44，不低于 30）；打血包不触发 | 命中路由重写 |
| B3、B4 | 不变 | AreaDamage 抽了公共方法并改局部去重（R6） |
| B9 | 第 1 波蜂群仍然 1 发击杀；Boss 640 HP | 即基线 F |
| C3、C4、C5 | 不变 | 击杀节奏变化，需要确认掉落逻辑没有受影响 |
| G1、G2 | 不变 | 全流程冒烟；23 张卡逐张选择 |

B1、B5～B8、C1、C2 涉及的代码本次没有改动，可以不重跑（B5 涉及 Register，因 R2 改动需补跑一次）。

### 6.3 数值基线 F

- 第 1 波蜂群（20 HP）：AK 22，1 发；SMG 11，2 发；手枪 25，1 发。其余单弹丸武器都是 1 发。霰弹枪命中 2 颗弹丸即可击杀，短管炮命中 1 颗即可击杀。
- 第 5 波 Boss（当前 640 HP，不计暴击和增益，全弹丸命中）：

| 武器 | 每次开火伤害 | 击杀发数 | 理论击杀时间（首发现即刻，按（发数 − 1）/ 射速） |
|---|---|---|---|
| AK | 22 | 30 | 4.83 秒 |
| SMG | 11 | 59 | 4.46 秒 |
| Pistol | 25 | 26 | 5.00 秒 |
| Revolver_Small | 32 | 20 | 4.75 秒 |
| Revolver | 52 | 13 | 4.80 秒 |
| Shotgun | 96（10 m 内）；48（32 m 处） | 7；14 | 3.53 秒；7.65 秒 |
| ShortCannon | 120（8 m 内）；60（28 m 处） | 6；11 | 3.70 秒；7.41 秒 |
| Knife_1 | 65 | 10 | 3.46 秒 |
| Knife_2 | 80 | 8 | 3.18 秒 |
| Shovel | 120 | 6 | 3.33 秒 |
| Sniper | 120 | 6 | 5.00 秒 |
| Sniper_2 | 150 | 5 | 4.71 秒 |
| GrenadeLauncher | 65 | 10 | 5.00 秒 |
| RocketLauncher | 100 | 7 | 5.00 秒 |

- 执行方式：S1-26a 用 Bridge 按 WeaponCatalog 的数据离线计算发数和时间，与上表比对。S1-26b 在游戏里抽查 AK 对 Boss：第 30 发击杀。

## 七、估时与风险

估时（单人，含自测）：步骤 0 0.5 h、0b 0.25 h、1 1.5 h、2 1 h、3 2.5 h、4 0.5 h、5 1.5 h、6 2 h、7 1.5 h、8 2.5 h、9 1 h、10 0.5 h、11 3 h、12 1.5 h、13 3 h，合计约 22.75 小时（约 3 人日）。试枪 1～2 小时另计。

风险：
- 爆炸桶没有确认的生成入口，也不在 Enemy 层：溅射引爆只能用 Bridge 现建的桶验证；掩码包含 Default 层；是否补摆放入口由 R7 核实结果决定（冲刺 3）。
- 史诗稀有度的 3 张卡全是武器卡：按现权重估算，约两成的发牌会是三张武器卡并触发重抽；保底之后武器卡在单张候选里的占比大约从六成降到五成。已告知策划，兜底见 R5。
- 新中文文案首次显示时，动态字体需要现场生成字形：首次显示可能有一帧卡顿；编辑器里会弄脏字体资产。源字体 NotoSansSC-Regular.otf 已随动态字体资产引用，构建后能出字；提交时排除字体资产。
- 多弹丸带来性能开销：曳光池与命中闪光池上限各 48，霰弹枪每秒约 31 条曳光，仍在池容量内；Fire() 使用 RaycastNonAlloc 与 OverlapSphereNonAlloc 加复用缓冲，飘字和击退按目标合并。
- 近战没有专门的挥击动画和音效：暂用 PlayPunch() 加枪声。
- 内置圆形精灵在 Tuanjie 1.11.3 下未经验证：取不到时退回方形底。
- 步骤 3～7 连续改同一个方法：中途回滚会有冲突，逆序回滚或整段回退。

## 八、待确认项（原 19 项，已全部由本提示词第 2、3 节裁定）

1 偏角读法 → D1/R1：±3° 交替。2 弹丸结算时序 → D2：逐颗即时。3 ShotHit 语义 → D3。4 击退 → D3。5 PerTargetDamageMultiplier → D3。6 穿透链上的爆炸桶 → D4。7 溅射掩码与爆炸桶生成入口 → D5 + R7。8 爆炸类武器打空 → D5。9 近战细节 → D6。10 保底兜底 → D7 + R5。11 PelletCap / MultishotPelletsPerStack → D8。12 类别色与图标 → D9。13 近战武器卡描述 → D10。14 超过 12 张 → D11。15 S3 换枪提示 → D12 + R8。16 条件型状态 HUD → D13。17 字体资产提交 → D14。18 换枪是否清零射击冷却 → D15：不动。19 版本与文档 → D16。

## 主理人修订记录（2026-12-22，冲刺 1 执行提示词第 3 节）

| 编号 | 修订内容 | 合并位置 |
|---|---|---|
| R1 | 偏角：步骤 3 的 `FixedOffsetDegrees(i)` 改为 `i == 0 ? 0 : (i % 2 == 1 ? -3f : 3f)`（±3° 交替，不递增）。S1-05 预期不变（0°、−3°、+3°）；新增 S1-05b：散布为 0 的手枪带两张多重射击再加一张 Bridge 构造的多重射击（5 颗弹丸），偏角为 0°、−3°、+3°、−3°、+3° | 二-步骤 3、六-S1-05 / S1-05b |
| R2 | 新增步骤 0b · 质量门修正：`WaveSpawner.Register` 在空判后加 `if (enemy.IsDead) return false;`；新增 S1-00；提交信息 `冲刺 1 · 步骤 0b：Register 死亡检查（冲刺 0 质量门应修项）` | 二-步骤 0b、六-S1-00 |
| R3 | 步骤 9 时序：`GameDirector.ApplyWeapon` 中把 `CurrentWeaponName = weapon.Name` 的赋值移到调用 `PlayerWeapon.ApplyBase(...)` 之前，使 WeaponSwapped 触发时导演上的武器名与类型已是新枪；新增 S1-23b | 二-步骤 9、六-S1-23b |
| R4 | 步骤 8 防护：`UpgradeDefinition.Exclusive(...)` 在 weaponType 为 `WeaponType.Undefined` 时抛 `ArgumentException`；新增 S1-28 | 二-步骤 8、六-S1-28 |
| R5 | 步骤 8 空池兜底：除"全是武器卡"兜底外，若 `PickRandom` 返回空列表，按顺序放宽：① 去掉 Stacks 过滤重抽；② 去掉 Scope 过滤，只保留"排除上一批与当前武器卡"；③ 仍为空则跳过本次发牌直接进入 Intro，绝不停在 timeScale = 0 的选卡界面；新增 S1-29 | 二-步骤 8、三-3.1、六-S1-29 |
| R6 | 步骤 6 去重：`AreaDamage.Apply` 的去重改为方法内局部 `HashSet<IDamageable>`，删除静态去重表（消除嵌套调用被清空的隐患）；新增的 `Collect` 与 `Apply` 共用同一个收集函数；重跑 B3、B4 确认行为不变 | 二-步骤 6、六-6.2 |
| R7 | 步骤 6 核实项：新增 S1-14b，读取 `Assets/Scripts/Props/ExplosiveBarrel.cs.meta` 的 guid，在 `Assets/**/*.prefab` 与 `Assets/**/*.unity` 中搜索该 guid，记录是否存在引用爆炸桶的预制体或场景；结果写入报告，本冲刺不改任何预制体或场景 | 二-步骤 6、六-S1-14b |
| R8 | 步骤 12 并入 S3：武器卡卡面在选中前显示"换枪后休眠：<类别名>专有 ×N"（N 按 `GameDirector.AcquiredBuffs` 中 Scope == Exclusive、WeaponType 等于该武器卡类别、且当前 IsActive == false 的数量计算）；验证加入 S1-25 | 二-步骤 12、六-S1-25 |
| R9 | S1-08 预期修正：霰弹枪 31 m 处合计约 50.2（≥32 m 才是 48）；短管炮 27 m 处合计约 63（≥28 m 才是 60） | 二-步骤 4、六-S1-08 |
| R10 | 文档与报告中的引擎版本写 1.11.3 | 全文 |
