# 附件 A：多地图试点技术方案全文（RTPS-ENG-005，程基岩；执行时合并第 3 节 R1～R11）

> 结论先行：技术上可行，试点可以用一张场景 + 两份 MapDefinition 完成，不需要第二张 .scene。推荐「场景重载 + 一个 DontDestroyOnLoad 的本局状态对象」承载跨地图状态（方案 A），ArenaBuilder 按主题参数重建场地。不依赖任何冲刺 2 产物。占位流程约 4.5～5 小时工程量，全部不依赖美术交付；生成模型接入按每个模型 0.5～1 小时另计。

## 一、当前仓库状态
`git status -sb` 仅 `## master`，工作区干净（仓库未配置远程）。HEAD e4db624（冲刺 1 · 报告），其下 e687bd0、bc023d6、e7c6a36、6e784d6、2f3e7ac、0b4eb42、2e02e99 全部是冲刺 1 提交。冲刺 2 产物不存在（43 个脚本中无 MechanicCard*；MapDefinition / MapTheme / RunState / Phase.Exit 等名字未出现）。

已核对的关键代码事实（行号以 HEAD 为准）：
- GameDirector.cs：Phase 枚举 Intro / Fighting / Upgrade / Dead（:22-27）；Awake 里 arena.Build()（:140）→ SpawnPlayer()（:141）→ hud.Bind(this)（:142）；Update 的 Fighting 分支以 spawner.IsWaveCleared 判定进 Upgrade（:168-175）；ChooseUpgrade 末尾回 Intro（:226）；候选池为空时 OfferUpgrades 直接回 Intro（:244）；Restart = SceneManager.LoadScene(gameObject.scene.name)（:494-499）；OnDestroy 把 timeScale 复位（:145-149）。运行时状态全部在字段里：_stacks / _buffOrder（:44-45）、RerollsRemaining（:71）、CurrentWeaponName（:62）、Wave（:58）。
- WaveSpawner.cs：_planned / _reinforcements 硬编码 new int[5]（:34-35）；ResolvePrefab 先取 EnemyTypeConfig.prefab，再 enemyPrefabs[(int)kind % Length]（:327-333）；AttachBrain 静态方法按 kind 补 RangedEnemyBrain / BomberEnemyBrain（:336-347）；Register 单 _boss 引用（:39、:155-172）；StartWave 手写四行 AddToQueue（:195-198）；IsWaveCleared（:49）。
- WaveTable.cs：资产从未创建（Arena.scene:242 为 waveTable: {fileID: 0}），默认表在 CreateDefaultRows / CreateDefaultTypes（:113-160）；无尽行手工复制四个字段（:78-86）。EnemyTypeConfig.prefab（EnemyTypeConfig.cs:14）是第二处预制体登记点。WaveRow 四个命名字段 + GetCount（WaveRow.cs:14-28）。
- ArenaBuilder.cs：全部主题参数是场景序列化字段（Arena.scene:261-292：halfSize 78、plazaRadius 16、groundMaterial、cliffPrefabs、coverPrefabs 70、treePrefabs 45、seed 0）；Build() 开头 Random.InitState 改的是全局随机状态（:57），结尾 Physics.SyncTransforms（:73）；Place / _occupied 私有（:46、:252-291）。场景只有 5 个根对象（BossBar、Game、Global Volume、Directional Light、Main Camera），所有场地内容都是运行时生成，没有手工摆放物。
- EnemyController.cs：[RequireComponent(typeof(CharacterController))]（:12）；重力常量 -24（:15）、isGrounded 与竖直速度在 Update（:122-125）、最终 _controller.Move（:168）；Think 只给水平速度（:137）。无 NavMesh，单射线绕障。
- CharacterVisual.cs：[RequireComponent(typeof(Animator))]（:11），状态名是序列化字段（:27-33），CrossFade 不检查状态是否存在（:151-156）；受击闪白依赖 _BaseColor（:37、:61-75）。
- 现有敌人预制体（Enemy_Hazmat.prefab、Enemy_Red.prefab 结构相同）：TSK 角色预制体的变体；根节点挂 CharacterController（Height 2 / Radius 0.45 / Center (0,1,0)，:497-503）、CharacterVisual（weaponName SMG，:516）、EnemyHealth（maxHealth 40，:538）、EnemyController（moveSpeed 3.4，:553）、HealthPickupDropper（:567-582）；整树 Enemy 层（=9）；基础预制体里的 BoxCollider 被变体移除。TSK 的 Animator 没有 Avatar（m_Avatar: {fileID: 0}），以 Generic 方式播放 CharacterArmature|Idle / Run_Gun / Idle_Shoot / Jump_Idle / HitReact / Punch / Death 等状态，控制器无参数。
- 已有常驻对象：SfxPlayer（BGM 跨场景不重播）、EnemyProjectile / ImpactFlash / Tracer 对象池根节点都是 DontDestroyOnLoad。
- 验证方式沿用冲刺 0/1：无测试程序集，全部通过 Bridge eval-runtime + Play Mode 轮询验证。

## 二、地图定义数据结构

### 决策 D1：MapDefinition 用 ScriptableObject，地图 1 用代码默认实例兜底
- 形态：MapDefinition : ScriptableObject（[CreateAssetMenu]），核心内容是资产引用（敌人预制体、Boss 预制体、WaveTable、MapTheme、入口预制体）。
- 兜底：GameDirector 新增 [SerializeField] MapDefinition[] maps。数组为空时使用 MapDefinition.CreateDefaultIceStation()（CreateInstance + HideFlags.DontSave，与 WaveTable.CreateDefault() 同一模式，WaveTable.cs:40-46），其预制体映射全空、theme = null，表示"沿用 WaveSpawner.enemyPrefabs 兜底数组和 ArenaBuilder 的场景字段"——地图 1 零行为变化、零资产依赖。
- 与技术债①的关系：规则收口为一条链：MapDefinition.prefabs[kind] 是造型的唯一登记点 → 空时退到 WaveSpawner.enemyPrefabs 兜底 → 再空则跳过并告警（现有行为）。EnemyTypeConfig.prefab 这个第二登记点删除。
- 职责划分：策划拥有 MapDefinition（规则、波数、倍率、入口位置）；美术拥有 MapTheme（场地外观），MapDefinition.theme 只是一个引用。

（主理人注：执行时另加 bossName、portalColor、bossSummonOnHalfHealth，见执行提示词第 2 节 D2、D8；另按 D4 把 exitPosition 的默认值改为中心广场 (0,0,0)。）

### 字段草案
```csharp
[CreateAssetMenu(menuName = "RogueTPS/Map Definition", fileName = "MapDefinition")]
public sealed class MapDefinition : ScriptableObject
{
    [Header("标识")]
    public string title = "冰封科研站";
    public string bossTitle = "BOSS";

    [Header("敌人造型：按行为类型取预制体，留空走刷怪器兜底数组")]
    public GameObject swarmPrefab;
    public GameObject heavyPrefab;
    public GameObject rangedPrefab;
    public GameObject bomberPrefab;
    public GameObject bossPrefab;

    [Header("规则")]
    public WaveTable waveTable;               // 空 = WaveTable.CreateDefault()
    [Min(1)] public int waves = 5;            // 清完第几波开入口
    public float healthMultiplier = 1f;
    public float damageMultiplier = 1f;
    [Range(0f, 1f)] public float healOnEnter = 0f;

    [Header("场地")]
    public MapTheme theme;                    // null = 用场景里 ArenaBuilder 的序列化字段

    [Header("入口 / 出口")]
    public Vector3 playerSpawn = new Vector3(0f, 0.1f, 0f);
    public Vector3 exitPosition = new Vector3(0f, 0f, 12f);
    public GameObject exitPrefab;             // 空 = 代码搭一个占位传送门

    public GameObject PrefabFor(EnemyKind kind) { /* 按 kind 返回对应槽 */ }
    public static MapDefinition CreateDefaultIceStation() { /* CreateInstance + DontSave，全部留默认 */ }
}
```

### "同一行为、不同造型"与 EnemyKind 的解耦原则
- EnemyKind 只表示行为/职责：AI 绑定（AttachBrain）、数值（WaveTable.types）、身份（EnemyTag）、HUD 计数全部按它走，不随地图变化。
- 造型由 MapDefinition.PrefabFor(kind) 在生成时解析，新增造型永远不新增 EnemyKind。
- 只有新增行为（例如真正飞行）才动代码；试点不做。
- WaveTable 与 MapDefinition 分离：同一张数值表可被多张地图复用，地图 2 单独建一张 WaveTable 资产。

## 三、刷怪器改造

### 决策 D2：刷怪器只认"当前地图"，预制体解析链收口；顺手偿还技术债①的机械部分

| 位置 | 现状 | 改法 |
|---|---|---|
| 字段 :34-35 | _planned / _reinforcements = new int[5] | 改为 new int[KindCount]，KindCount = Enum.GetValues(typeof(EnemyKind)).Length（静态只读）；越界保护自然跟随 |
| 新增字段 | — | private MapDefinition _map; 与 public void SetMap(MapDefinition map)：记录地图、把 _table 切到 map.waveTable（空则 WaveTable.CreateDefault()）、复位 _warnedMissingPrefab、清空 _boss / _alive / 两个队列、_running = false |
| EnsureTable :252-255 | 只看序列化 waveTable | 改为 _map != null && _map.waveTable != null ? _map.waveTable : (waveTable != null ? waveTable : WaveTable.CreateDefault())；SetMap 之后 _table 置空再懒解析 |
| ResolvePrefab :327-333 | config.prefab → enemyPrefabs[kind % n] | 改为 _map.PrefabFor(kind) → enemyPrefabs[kind % n] → null。删除 EnemyTypeConfig.prefab 及其提示文字；SpawnOne :297 的告警文案改为"地图未配置且兜底数组为空" |
| StartWave :195-198 | 手写四行 AddToQueue | 改为循环 for k in 0..Boss-1: AddToQueue(rest, (EnemyKind)k, row.GetCount((EnemyKind)k)) |
| SpawnOne :261-325 | 血量/速度/缩放来自 _table.GetType | 在 :291-297 之后乘 _map.healthMultiplier；在 :305 之后乘 _map.damageMultiplier；远程/自爆的伤害在 Brain 的序列化字段上，给 EnemyBrainBase 加 public virtual void ScaleDamage(float scale) {}，两个子类各覆写一行；SpawnOne 在 AttachBrain 后对非空 Brain 调一次 |
| AttachBrain :336-347 | 缺才补 | 不改。"缺才补"允许地图 2 的预制体预先挂好调过参数的 Brain |
| _boss 单引用 | 多 Boss 并存会覆盖 | 试点不处理 |
| Register :155-172 | 外部敌人登记 | 不改 |

### 技术债①偿还范围（建议做，单独成步）
1. 数组长度按枚举自动 sizing。
2. StartWave 按枚举遍历。
3. WaveTable.GetRow 的无尽行复制改为 last.Clone(wave) + AddCount(EnemyKind.Swarm, extra)，WaveRow 增加这两个方法。
现在没有 WaveTable 资产存在，改 [Serializable] 结构没有数据迁移成本。不做：自定义 Inspector、按类型索引的数组化 WaveRow。

验证（Bridge）：StartWave(1) 后 Pending == 4、GetPlannedCount(Swarm) == 4（B9 基线不变）；第 11 波无尽行蜂群数 = 第 10 波 + 1；临时构造 MapDefinition（swarmPrefab 指向另一个现有预制体）调 SetMap 后 ResolvePrefab(Swarm) 返回它，Ranged 仍走兜底数组。

## 四、流程改造

### 决策 D3：阶段机增加 ExitOpen 与 Transition；过场不冻结时间
（主理人注：入口改为距离判定，见执行提示词第 2 节 D4。）

| 环节 | 集成点 | 改法 |
|---|---|---|
| 判定"Boss 已清" | GameDirector.Update Fighting 分支 :168-175 | 波清空时记 _exitPending = Wave >= CurrentMap.waves 且非末位地图 |
| 入口出现时机 | ChooseUpgrade 末尾 :226；OfferUpgrades 空池分支 :244 | _exitPending 为真时改调 OpenExit() 而不是回 Intro。保留 Boss 波后的三选一 |
| OpenExit() | 新增 | 在 CurrentMap.exitPosition 实例化 exitPrefab（空则代码搭：底座 + 光柱 + 粒子 + 点光），挂 MapExit 组件，CurrentPhase = ExitOpen，hud.OnExitOpened()。GameplayEnabled 保持 true |
| 进入入口 | MapExit | 水平距离 ≤ 2.5 m 且 CurrentPhase == ExitOpen 且已激活 → game.EnterExit() |
| 过场 | EnterExit() 协程 | GameInput.GameplayEnabled = false；hud.FadeOut(0.5f)（unscaledDeltaTime）；timeScale 保持 1；相机继续跟随；UpdateCursor :504-515 给 Transition 加例外；最后 RunState.Capture(this) → RunState.MapIndex++ → SceneManager.LoadScene |
| 新地图 Awake | GameDirector.Awake :131-143 | 读 RunState.Instance（null = 新一局，索引 0）→ CurrentMap = maps[idx] ?? 默认 → arena.Build(CurrentMap.theme) → spawner.SetMap(CurrentMap) → SpawnPlayer(CurrentMap.playerSpawn) → 有存档则 RestoreFrom(run) → 最后 hud.Bind(this)；Start() 里 hud.OnMapEntered(idx + 1, title) |
| 测试入口 | 新增 public void LoadNextMapForTest() | Bridge 验证不依赖玩家走进入口 |

### 死亡与重开在多地图下的语义（决策 D4）
- 死亡：OnPlayerDied 不变，只把地图信息传给 HUD。
- 按 R 重开 = 从地图 1 开始全新一局：Restart() 第一行加 RunState.Reset()，再 LoadScene。
- 边界：入口已开时被残留弹丸打死同样走死亡流程；MapExit 只在 ExitOpen 阶段响应。

## 五、跨地图状态保留方案

### 决策 D5：推荐方案 A（场景重载 + DontDestroyOnLoad 本局状态对象）

| 关注点 | A. 场景重载 + RunState | B. 不重载，ArenaBuilder.Rebuild(theme) |
|---|---|---|
| WeaponStatModel | 需导出/导入 General（:28）与 Exclusive 字典（:14）。WeaponModifiers 是纯字段类，复制即 new WeaponModifiers().Add(src)；给 PlayerWeapon 加 ExportModifiers(out general, out exclusive) / ImportModifiers(...) | 不动 |
| AcquiredBuffs / _stacks / _buffOrder | 导出两个集合。键是 UpgradeCatalog.All 的静态实例引用（不随场景销毁），无需序列化 | 不动 |
| ConditionalBuffs | LowHealthDamageBonus / KillFrenzyBonus 是从卡叠出来的派生值，恢复时按 _stacks 重推导或直接捕获数值；击杀狂热计时归零 | 不动 |
| GameDirector 单例 | 新 Awake 覆盖 Instance；OnDestroy 已有 Instance == this 守卫 | 不动 |
| HUD 绑定 | 新场景重建整套 UI；Bind 放到状态恢复之后 | 不动 |
| 血量 / 移速 / 重掷 | PlayerHealth 加 Restore(max, current)；PlayerController.MoveSpeed 直接赋值；RerollsRemaining 在 Awake :133 之后被恢复值覆盖 | 不动 |
| 环境与场景 | 天空盒 / 雾 / 光照随场景重载回到场景文件值，再由新地图 ApplyEnvironment 覆盖；尸体、血包、入口随场景卸载全部清掉 | 需显式恢复或每次全量 ApplyTheme；残留对象要手动清理 |
| 物理同步 | 走现有路径：Awake 内 Build + SyncTransforms + 同帧生成玩家 | 新路径：玩家在场时重建，需先传回出生点再重建再同步 |
| 耗时 | 与现在按 R 重开相同，有淡出遮罩 | ~250 次 Instantiate + Measure，预计单帧卡顿 60～200 ms |
| 相机 | SetTarget 重置 yaw/pitch，进图视角归正 | 保持原视角 |
| 未来扩展 | 某张地图想要手工布景可以单独给一个 .scene | 所有地图都必须是程序化竞技场主题 |
| 主要风险 | 导出漏字段 = 静默丢失，需要回归清单 | 残留对象、帧卡顿、第二条生命周期路径 |

选 A 的理由：重开本来就走 LoadScene，A 复用这条已被验证的路径；需要导出的状态有限且可枚举。B 的 Rebuild(theme) 仍建议把 Build() 拆成 Clear() + Generate()，为以后留接口。

### RunState 草案
```csharp
public sealed class RunState : MonoBehaviour
{
    public static RunState Instance { get; private set; }
    public int MapIndex { get; set; }
    public string WeaponName;
    public WeaponModifiers General;                          // 快照副本
    public Dictionary<WeaponType, WeaponModifiers> Exclusive; // 快照副本
    public List<UpgradeDefinition> BuffOrder;                 // 引用 UpgradeCatalog 静态实例
    public Dictionary<UpgradeDefinition, int> Stacks;
    public float MaxHealth, Health, MoveSpeed;
    public int Rerolls;
    public static RunState Create() { /* 新建空物体 + AddComponent + DontDestroyOnLoad + Instance */ }
    public static void Reset()    { /* Destroy(gameObject); Instance = null; */ }
}
```
GameDirector.CaptureTo(RunState s) 与 RestoreFrom(RunState s) 的顺序：先 ImportModifiers → 再 ApplyWeapon(WeaponCatalog.Find(s.WeaponName))（会 ApplyBase 并按当前类别重新解析专有槽）→ PlayerHealth.Restore → MoveSpeed → RerollsRemaining → ConditionalBuffs 两个加成值 → BuffsChanged?.Invoke()。

> 冲刺 2 恢复时的提醒：MechanicCardRuntime 落地后必须同步登记到这份导出清单。

## 六、场地主题化

### 决策 D6：MapTheme : ScriptableObject 保存外观；ArenaBuilder 保持现有私有字段作为"解析后的值"，主题只做覆盖
MapTheme 字段：groundMaterial、cliffPrefabs[]、cliffRows、landmarkPrefabs[]、bigPropPrefabs[] / bigPropCount、coverPrefabs[] / coverCount、treePrefabs[] / treeCount、layoutSeed（0 = 每局随机）、skyboxMaterial、fogEnabled / fogMode / fogColor / fogDensity / fogStartDistance / fogEndDistance、ambientSkyColor / ambientIntensity、sunColor / sunIntensity / sunEuler、volumeProfile（可选）。

ArenaBuilder 改法：
1. public void Build(MapTheme theme = null)：开头 ApplyTheme(theme)——把主题里非空的项覆盖到对应的序列化字段，空项保留场景原值；地图 1（theme = null）完全走现有字段。
2. 把 :55-74 拆成 Clear()（DestroyImmediate(_root.gameObject)，_occupied.Clear()）+ 现有生成逻辑。
3. ApplyEnvironment(MapTheme theme) 在生成后调用：RenderSettings.skybox / fog / fogMode / fogColor / fogDensity 或线性起止、ambientSkyColor / ambientIntensity；平行光用新增的 [SerializeField] private Light sun 改颜色、强度、朝向；volumeProfile 非空则赋给 Global Volume。
4. 雪崖 / 岩石替换：cliffPrefabs 换成岩石预制体即可，排布算法只依赖渲染器包围盒。对美术的要求：替换件必须带静态碰撞体，朝向约定与现有雪崖一致。
5. 天空盒：导成 Cubemap + 天空材质，拖到 MapTheme.skyboxMaterial。

### 随机种子（决策 D7）
现状 Random.InitState 改的是全局 UnityEngine.Random。改法：保存 → 重设 → 生成 → 恢复：
```csharp
var saved = Random.state;
Random.InitState(seed != 0 ? seed : System.Environment.TickCount);
// …生成…
Random.state = saved;
```
Random.state 是标准 API，但本工程没用过，首次使用时用 Bridge 验一次。地图 1 保持 seed 0（随机）；新地图在美术验收前用固定种子，验收后改回 0。

### Rebuild 的可行性与开销
可行：Clear() + Build(theme) 两步。开销主要是 ~250 次 Instantiate 和逐个 Measure，PC 上估计 60～200 ms 单帧卡顿。注意 Destroy 是帧末生效，重建同帧要用 DestroyImmediate 或等一帧；重建后必须再 Physics.SyncTransforms()。

## 七、新敌人预制体的接入要求（本冲刺不执行，留给资产接入任务）

### 7.1 直接替换现有预制体的最低清单（以 Enemy_Hazmat.prefab 为模板）
| 项 | 要求 |
|---|---|
| 根节点组件 | CharacterController + Animator + CharacterVisual + EnemyHealth + EnemyController + HealthPickupDropper；远程/自爆预制体建议预先挂 RangedEnemyBrain / BomberEnemyBrain 并调参 |
| 不要额外碰撞体 | 不保留 TSK 基础预制体的 BoxCollider |
| CharacterController 参数 | 模型归一化到 1.8～2.0 m 高后沿用 Height 2 / Radius 0.45 / Center (0,1,0)；若模型高度 H 不同：Height = H，Center.y = H/2，Radius ≈ 0.22·H |
| 体型缩放 | 根节点缩放保持 1；体型差走 EnemyTypeConfig.scale |
| 层 | 整树 Enemy 层（=9） |
| 血量基线 | EnemyHealth.maxHealth 填 40 |
| 速度基线 | EnemyController.moveSpeed 3.4 会被表的 moveSpeed 覆盖 |
| 血包 | HealthPickupDropper.healthPickupPrefab 必须赋值 |
| 枪口 | 远程模型把 RangedEnemyBrain.muzzleHeight / muzzleForward 按体型设置 |
| 材质 | 必须是 URP Lit（或任何含 _BaseColor 的 shader） |

### 7.2 CharacterVisual 对缺失动画状态的容错
- Awake 里用 Animator.HasState(0, Animator.StringToHash(name)) 预判 7 个状态名，CrossFade 对不存在的状态直接返回；PlayDeath 无死亡状态时不播。
- 新增 [SerializeField] private bool airborneUsesJump = true;：悬浮单位关掉后只用 Idle / Run。
- 状态名是序列化字段，每个新预制体可以填自己控制器的状态名。
- 可选：[SerializeField] private Color tint = Color.white;，Awake 时缓存渲染器材质的 _BaseColor，常驻写入同一个 MaterialPropertyBlock（乘以 tint）。这是"现有两个预制体换色占位"最省的做法（约 15 行）。

### 7.3 悬浮无人机的"无重力"开关放在 EnemyController（决策 D8）
[SerializeField] bool flying; [SerializeField] float hoverHeight = 2.5f;。Update 中 flying 时：grounded = false，_verticalVelocity 朝 (hoverHeight × lossyScale.y − position.y) 做带阻尼追踪；水平仍走 Think / Steer；Awake 订阅 EnemyHealth.Died 把 flying 置回 false，尸体自然落地。

### 7.4 Humanoid 绑骨复用 TSK 动画控制器的可行性与步骤
现状：TSK 的 Animator 没有 Avatar，片段以 Generic 方式播放；TSK 的 FBX 目前不是 Humanoid 导入。可行性：Humanoid 重定向要求三件事同时成立——TSK FBX 改为 Humanoid 导入（自动映射需在编辑器里验证）、生成模型为 Humanoid、新预制体 Animator.avatar 设为生成模型的 Avatar。步骤：① TSK FBX → Rig → Animation Type = Humanoid → Configure 检查映射 → Apply；② 回归玩家与两个敌人；③ 生成模型导入时设 Humanoid；④ 新预制体 Animator 指向 TSK 控制器、Avatar 指向生成模型；⑤ Bridge 检查 HasState 与落地/滑步。建议先做 1 小时探针（只做①②，且用 FBX 副本，不改原件）。

### 7.5 非人形模型的最省处理
四足：用 unimate_motion_generate 生成动作，导入时建 Generic 控制器。无需骨骼动画的模型：控制器只放一个 Idle（或完全没有），动感用代码。

## 八、HUD

| 项 | 位置 | 改法 |
|---|---|---|
| 地图名 / 序号 | Update :112 的波次文本；BuildStatus :403-411 | 波次文本改为 $"{_game.MapTitle} · 第 {_game.Wave} 波" |
| 进图横幅 | OnWaveStarted :124-130 旁新增 OnMapEntered(int index, string title) | 复用 _bannerText 显示 2.5 秒；GameDirector.Start() 在第一张地图也调用一次 |
| 入口开启提示 | 新增 OnExitOpened() | 横幅"传送门已开启" |
| 死亡面板 | ShowGameOver(int wave) :220-224、BuildGameOverPanel :507-523 | 签名改为 ShowGameOver(int mapIndex, string mapTitle, int wave) |
| 淡出遮罩 | 新增 FadeOut(float seconds) / FadeIn() | 全屏 Image 用 unscaledDeltaTime 改 alpha |
| Boss 血条标题 | BossBar.cs:24 的 title | 可选 |
| Bind 幂等 | :88-99 | 先退订再订阅 |

（主理人注：入口提示、死亡面板与三选一副标题的最终文案与字号以执行提示词第 2 节 D9 与附件 B 第六节为准。）

## 九、试点实施步骤与估时
每步独立编译；验证统一为 Bridge eval-runtime + Play Mode 轮询。S0～S7 全部不依赖美术交付。

| 步骤 | 内容 | 估时 | 验证 |
|---|---|---|---|
| S0 偿还技术债①（机械部分） | _planned 按枚举 sizing；StartWave 按枚举遍历；WaveRow.Clone/AddCount；无尽行复用 | 0.5 h | B9 基线：StartWave(1) Pending 4；第 5 波 Boss 640 HP；第 11 波蜂群 = 第 10 波 + 1 |
| S1 地图定义骨架 | MapDefinition + CreateDefaultIceStation()；GameDirector 加 maps / CurrentMap / MapIndex / MapTitle；WaveSpawner.SetMap | 0.5 h | 场景不配置任何资产：HUD、第 1 波基线（A1）与现状完全一致 |
| S2 按地图取预制体与配表 | ResolvePrefab 走 MapDefinition；删除 EnemyTypeConfig.prefab；地图倍率 + EnemyBrainBase.ScaleDamage | 0.5 h | 临时构造地图把蜂群指向另一预制体：生成物名正确；healthMultiplier 1.25 时第 1 波蜂群血量 25 |
| S3 本局状态对象 | RunState（DDOL）；PlayerWeapon.Export/ImportModifiers；PlayerHealth.Restore；CaptureTo/RestoreFrom；ConditionalBuffs 加成值 | 1.0 h | Bridge 选 2 张卡、换枪、扣血后 Capture → LoadScene → 逐项断言：武器名、Damage/FireRate 有效值、AcquiredBuffs 层数、血量上限/当前、移速、重掷次数、ConditionalBuffs 两个加成值 |
| S4 流程 | Phase.ExitOpen/Transition；MapExit；占位入口；淡出；Restart 调 RunState.Reset；UpdateCursor 例外 | 1.0 h | 清完第 5 波 → 选卡后出现入口 → 玩家进入 → 新场景 MapIndex == 1、Wave == 0→1、状态与 S3 清单一致；死亡按 R → MapIndex == 0、数值回到 A1 |
| S5 场地主题化 | MapTheme；Build(theme) = ApplyTheme + Clear + 生成；ApplyEnvironment；随机状态保存/恢复 | 0.75 h | 地图 2 主题换地面材质与雾：SpawnedCount > 0、地面材质已换、RenderSettings.fog 与颜色正确；两次 Build 后玩法随机数序列不因种子固定而重复 |
| S6 HUD | 地图名 + 波次、进图横幅、入口提示、死亡文案、淡出遮罩 | 0.5 h | 文本断言；截图确认排版 |
| S7 占位地图 2 | 建 MapDefinition 资产：两组现有预制体对调、waves 5、固定 layoutSeed；可选 CharacterVisual.tint 换色 | 0.5 h（含 tint +0.25 h） | Bridge 把敌人血量临时调低，连打两张图跑通"Boss → 入口 → 下一图"，全程控制台 0 错误 |
| S7b Boss 半血召唤 | 见执行提示词第 2 节 D8 | 0.5 h | 见执行提示词第 3 节 R4 |
| S7c HUD 补充 | 见执行提示词第 2 节 D9 | 0.5 h | 文案与字号断言 |
| 合计（占位流程） | | ≈ 5.75 h | |
| S8～S10 替换模型（依赖美术） | 本冲刺不做 | — | — |

依赖关系：S0 与 S1 互不依赖；S2 依赖 S1；S3 依赖 S1；S4 依赖 S2、S3；S5 依赖 S1；S6 依赖 S4；S7 依赖 S2、S5；S7b 依赖 S2、S4；S7c 依赖 S6。

## 十、风险与待确认项
| 编号 | 事项 | 默认值 / 处理 |
|---|---|---|
| R1 | Boss 波清完是否仍先三选一再开入口 | 是 |
| R2 | 入口触发器还是按键 | 触发器（主理人改为距离判定） |
| R3 | 死亡后重开从哪张图开始 | 地图 1，全新一局 |
| R4 | 进图时血量如何处理 | 原样携带（主理人改为回复 30%） |
| R5 | 地图 2 难度倍率、波数、Boss 间隔 | 数值由策划定（见执行提示词第 2 节 D7） |
| R6 | waves 不是 Boss 波时何时开入口 | 以"清完第 waves 波"为准 |
| R7 | 全局随机数被 InitState 污染 | 保存/恢复 Random.state |
| R8 | 导出漏字段导致跨图丢状态 | 用 S3 的 Bridge 清单做回归 |
| R9 | 场景重载耗时 | 与现有重开相同 |
| R10 | TSK FBX 改 Humanoid 后现有角色外观变化 | 先做 1 小时探针 |
| R11 | 生成模型的材质是否为 URP Lit、是否含 _BaseColor | 接入时逐模型检查 |
| R12 | 生成模型单位/身高不统一 | 导入时归一化到 1.8 m |
| R13 | 知识缺口 | Random.state、Animator.HasState 为标准 API 但本工程未用过；URP 14.2 下 RenderSettings 雾参数首次用主题时截图确认 |
| R14 | 多 Boss 并存 _boss 覆盖 | 试点不处理 |
| R15 | PropStats 等静态统计在重开时的清零 | 与现状一致 |

## 主理人修订记录（2026-12-23，冲刺 3 执行提示词第 3 节）

| 编号 | 修订内容 | 合并位置 |
|---|---|---|
| R1 | 主题颜色与占位材质按 D1（雾色 #E8B87A、主光 #FFD9A8 强度 ×0.9、地面占位材质 #D9A066）；允许新建占位材质资产 `Assets/Art/M02_RedRuins/Mat_Sand_Placeholder.mat` | 六-决策 D6、决策 D7；S5 / S7 |
| R2 | 入口按 D4：位置 `exitPosition`（默认中心广场 (0,0,0)）、生成后 1.0 s 激活、水平距离 ≤ 2.5 m 传送、外观由代码生成（石环底座 + 加法混合光柱高 20 m + 上升粒子 + 点光，颜色 = portalColor）、横幅与常驻提示文案；`MapExit` 用 Update 距离判定，不用 OnTriggerEnter | 二-字段草案、四-决策 D3 |
| R3 | 末位地图无尽按 D3：以 `MapIndex == maps.Length - 1` 判断；清完第 `waves` 波后若为末位则不开入口、继续下一波 | 四-决策 D3 |
| R4 | `BossSummonOnce` 按 D8：血量首次 ≤ 50% 时先 `CharacterVisual.PlayFlash` 再 `SpawnReinforcements(EnemyKind.Swarm, 3)`，仅一次，召唤物计入剩余数；验证见执行提示词第 3 节 R4 | 九-S7b |
| R5 | 地图 2 数据资产按 D7：`Assets/Data/Maps/WaveTable_RedRuins.asset`、`MapTheme_RedRuins.asset`、`Map_02_RedRuins.asset`（五个预制体槽留空以走现有兜底数组）；`Map_01_IceStation` 不建（代码默认） | 二-决策 D1、九-S7 |
| R6 | HUD 按 D9（顶部第一行 34 pt、进图横幅 56 pt / 2.5 s、Boss 波横幅、第二行琥珀提示、三选一副标题 26 pt、死亡面板 34 pt、淡出遮罩 sortingOrder 20） | 八-HUD、九-S6 / S7c |
| R7 | `RunState` 导出清单补充：`PropStats.KillsSinceLastDrop` 为静态，场景重载不清零（验证即可）；`ConditionalBuffs` 的两个加成值直接捕获数值，不必重导 | 五-决策 D5 |
| R8 | 本冲刺**不做** S8～S10 与 `EnemyController.flying` 字段；留给资产接入任务 | 七-7.3、九-S8～S10 |
| R9 | 允许的场景改动仅限 `GameDirector.maps` 引用；若选择 `Resources.LoadAll<MapDefinition>("Maps")` 方案则不改场景，但须保证加载顺序稳定（按资产名排序） | 四-新地图 Awake |
| R10 | 文档：`design/gdd/map-progression-and-pilot-map.md` 落盘附件 B 全文并合并修订——主题赤砂废墟；造型改为"Boss / 蜂群 / 重装生成新模型（赤砂配色）、远程程序化砂眼、自爆换色"；切换实现改为"场景重载 + RunState"；删除"19 个手工摆放爆炸桶"的表述，改为"场景中不存在爆炸桶实例"；入口颜色琥珀 | 附件 B 文档 |
| R11 | `docs/architecture/sprint3-pilot-map-plan.md` 落盘附件 A 全文并合并本节修订 | 本文档 |
