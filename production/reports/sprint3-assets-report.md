# 冲刺 3 · 赤砂废墟资产生成与接入报告（RTPS-ART-002）

- 报告路径：`production/reports/sprint3-assets-report.md`
- 规格文档：`design/art/pilot-map-art-spec.md`（240 行，提交 `da21ef6`）
- 开工前 HEAD：`633a949c8cf13bd53ab3630979d2da77ab978439`
- 报告撰写时 HEAD：`2c1ebd6`（本报告为紧随其后的一次提交）
- 环境：Tuanjie 1.11.3（2022.3.62t20）、URP 14.2.0-t1、线性色彩空间；Bridge CLI `tuanjie` 1.6.36
- 提交约定：每步一个本地提交，消息 `冲刺 3 · 资产 · 步骤 N：<内容>`，只显式加路径，不 push；提交前 `git restore "Assets/Codely/Fonts/NotoSansSC-Regular SDF.asset"`

## 0. 结论

- 9 次核心计费全部一次成功（3 个模型生成 + 3 次绑骨 + 2 张材质 + 1 个天空盒），**没有动用任何重试预留**；另有 1 次绑骨调用因参数被后端拒绝（不计费）。预留 4 次未用，合计仍在封顶 13 次以内。
- 地图 2「赤砂废墟」已完成接入：5 个敌人预制体、13 个环境预制体、7 个环境材质、1 个沙堆网格、主题与地图数据、入口参数与保留区登记。
- Phase C 整图验收通过：换图感成立、6 只敌人同屏、色板审计通过、真实切图流程通过、第 1 波按真实预制体刷怪、沙地入口 60 m 可读、地图 2 全流程控制台 0 警告 0 错误。
- 规格里「Humanoid 版 TSK 控制器」路线在步骤 0 探针阶段被证伪，按主理人修订 R6 改走路径 2（custom 骨架 + Generic 控制器）。这是本轮最大的一次路线偏离，详见第 3 节。
- 遗留问题与新发现 bug 只记录、未修，集中在第 8 节。

## 1. 预算与计费口径

| 项目 | 规格预算 | 实际 |
|---|---|---|
| 核心计费 | 9 次 | 9 次成功 |
| 重试预留 | 4 次 | 0 次使用 |
| 失败调用 | 不计费 | 1 次（`unirig_rig` 带 `in_place: true` 被拒） |
| 0 积分操作 | 探针、砂眼、自爆换色、入口、编辑器脚本、预制体变体、材质副本 | 全部按 0 积分完成 |

- 宿主侧计费调用**没有返回报价，也没有触发 `confirm_cost` 确认门**（调用参数中不存在 `confirm_cost` 字段），因此不存在「读报价后再确认」的记录。
- 6 条生成提示词与规格第 2.3 / 2.4 / 2.5 / 5.1 / 5.2 / 5.3 节**逐字一致**（脚本比对 `verbatimInSpec=True`）。

## 2. 生成日志（计费调用）

结果 URL 域名统一为 `https://tuanjie-ai-prd.tos-cn-shanghai.volces.com`。任务 ID 记两串：`mcp_task_id`（工具返回、用于 `check_task`）与 `task_id`（宿主后台任务）。所有调用报价均为「未返回」。

### 2.1 调用明细

**#1 步骤 1 · 蜂群模型（成功）**

- 工具：`generate_3d_model`
- 参数：`mode=text_to_model`、`provider=rodin`、`tier=Gen-2.5-Extreme-Low`、`material=Shaded`、`mesh_mode=Raw`、`quad=false`、`texture=true`、`texture_quality=standard`、`pbr=false`、`hd_texture=false`、`face_limit=20000`、`rigging_ready=true`、`with_fbx=true`、`generate_parts=false`、`delight=false`、`export_uv=false`、`negative_prompt`（147 字符）、`prompt`（918 字符，规格 2.4 逐字）
- 任务：`6b2b3964a0ac51d4e8dc6336` / `task-34b7692b-0883-4c73-ae1c-7c889ee7d402`
- 结果：
  - base：`/aigc/model/df78a56795b8e89550d1890625998259_433ded0f.fbx`（未用）
  - base_basic_shaded：`/aigc/model/59900e69f303127d4db1995977ae4340_433ded0f.fbx`（未用）
  - shaded：`/aigc/image/f6cb37f4a9e7d14c62a4a2216db683d4_imgv2.png`（**采用** → `T_Swarm_Raider.png`）

**#2 步骤 4 · 沙地地面材质（成功）**

- 工具：`generate_material`
- 参数：`material_preset=sand`、`material_style=new`、`texture_pattern=noise`、`size=2048x2048`、`prompt`（216 字符，规格 5.1 逐字）
- 任务：`6b2b397d9f59851f3e4fa40d` / `task-85c9788c-776a-42c5-a24e-6dfdfd7590ef`
- 结果：`/aigc/image/e37fc193cf5c2e9e902aaf2249f48a03_imgv2.png`（**采用** → `T_RedSand_Ground.png`，2048×2048）

**#3 步骤 5 · 砂岩材质（成功）**

- 工具：`generate_material`
- 参数：`material_preset=stone`、`material_style=weathered`、`texture_pattern=horizontal_lines`、`size=1024x1024`、`prompt`（176 字符，规格 5.2 逐字）
- 任务：`6b2b397d11f99175adffe51b` / `task-8ea397ee-57de-4909-ba6c-718a53a28134`
- 结果：`/aigc/image/6985a15f8b2eaaac148e6f9884a75980_imgv2.png`（**采用** → `T_Sandstone.png`，1024×1024）

**#4 步骤 6 · 天空盒（成功）**

- 工具：`generate_skybox`
- 参数：`provider=auto`、`scene_mode=distant`、`nadir_correction=soft`、`prompt`（392 字符，规格 5.3 逐字）；未传 `high_res`
- 任务：`6b2b397e9f59851f3e4fa520` / `task-a45c02cd-bb03-43a2-819d-81b1dbae79cd`
- 结果：
  - `/aigc/image/6b2b397e9f59851f3e4fa520/skybox_basic.png`（**采用** → `T_Sky_RedSand_Ruins.png`，实测 2048×1024）
  - `/aigc/image/6b2b397e9f59851f3e4fa520/skybox_high.png`（8192×4096，未导入）
  - 另有 `depth.png`、`hdr.exr`（未导入）

**#5 步骤 2 · 蜂群绑骨（失败，不计费）**

- 工具：`unirig_rig`
- 参数：`asset_id=6b2b3964a0ac51d4e8dc6336`、`engine=rodin`、`bone_template=custom`、`hierarchy_json`（40 节点，1279 字符）、`in_place=true`、`out_format=fbx`、`skinning_method=core`
- 返回：`❌ [InvalidParameter] inPlace requires animationPresets and cannot be used with animationUrls (inPlace)`

**#6 步骤 2 · 蜂群绑骨（成功）**

- 工具：`unirig_rig`，参数同 #5 但去掉 `in_place`
- 任务：`6b2b3aa12b811ef1f991d29b` / `task-177f59a7-ac94-4ac5-825e-7b7de2498627`
- 结果：`/aigc/model/7c8148e857d5b6fc262c739cde69ee0c_433ded0f.fbx`（**采用** → `Swarm_Raider_Rigged.fbx`）；该结果不带贴图，贴图用 #1 的 shaded 图集

**#7 步骤 9 · 重装模型（成功）**

- 工具：`generate_3d_model`，参数同 #1（`face_limit=20000`），`prompt` 1008 字符（规格 2.5 逐字）
- 任务：`6b2b3f9411f99175ad041daf` / `task-e8c79158-b74c-4b97-83c7-8dd013a98fc9`
- 结果：
  - base：`/aigc/model/5667b79fbadaceed1fc2dcd89dc5d9a0_433ded0f.fbx`（未用）
  - base_basic_shaded：`/aigc/model/a424c38691bec2125e1f1056084b2691_433ded0f.fbx`（未用）
  - shaded：`/aigc/image/5e9d1301b2e1c341c6f3eab2c058fea6_imgv2.png`（**采用** → `T_Heavy_Shieldbearer.png`）

**#8 步骤 10 · Boss 模型（成功）**

- 工具：`generate_3d_model`，参数同 #1 但 `face_limit=30000`，`prompt` 998 字符（规格 2.3 逐字）
- 任务：`6b2b3f949f59851f3e53d5d1` / `task-bb44a34d-fa24-4437-8c4a-74c80ff249f9`
- 结果：
  - base：`/aigc/model/cef4b386d5f8e1b26ad648853f1e739a_433ded0f.fbx`（未用）
  - base_basic_shaded：`/aigc/model/5a05ae3c44e2e89e6ae4c3bcdac98676_433ded0f.fbx`（未用）
  - preview：`/aigc/image/1de99d176a2c1d69114a55ec19f94088_imgv2.webp`（未用）
  - shaded：`/aigc/image/5ebf5e8f5295abada685be36af37f79c_imgv2.png`（**采用** → `T_Boss_Colossus.png`）

**#9 步骤 9 · 重装绑骨（成功）**

- 工具：`unirig_rig`，`asset_id=6b2b3f9411f99175ad041daf`，其余同 #6
- 任务：`6b2b417da0ac51d4e8e43814` / `task-669a2f8b-6c7f-4c61-904e-5a08c62f0df4`
- 结果：`/aigc/model/91187b4cfbc872090fd354f03500f44e_433ded0f.fbx`（**采用** → `Heavy_Shieldbearer_Rigged.fbx`）

**#10 步骤 10 · Boss 绑骨（成功）**

- 工具：`unirig_rig`，`asset_id=6b2b3f949f59851f3e53d5d1`，其余同 #6
- 任务：`6b2b417d11f99175ad07c712` / `task-dceabac6-8253-4186-9a68-c1aeeb4460c8`
- 结果：
  - base：`/aigc/model/de4c5311446243230d09ca717d6c597f_433ded0f.fbx`（**采用** → `Boss_Colossus_Rigged.fbx`）
  - base_basic_shaded：`/aigc/model/572a4d703147d372baa2866595cbe757_433ded0f.fbx`（未用）
  - shaded：`/aigc/image/5ebf5e8f5295abada685be36af37f79c_imgv2.png`（与 #8 图集相同）

### 2.2 后端记录（任务文件核实）

| 任务 | 后端类型 | 关键后端参数 |
|---|---|---|
| #1 / #7 / #8 模型 | `rodin_generation` | `tier=Gen-2.5-Extreme-Low`、`quality=medium`、`qualityOverride=20000`（Boss 30000）、`material=Shaded`、`geometryFormat=fbx`、`riggingReady=true`、`rodinEndpoint=hyper3d` |
| #6 / #9 / #10 绑骨 | `rodin_rigging` | `boneTemplate=custom`、`skinningMethod=core`、`geometryFormat=fbx`、`rodinEndpoint=hyper3d` |
| #2 / #3 材质 | `huoshan_seedream` | `model=doubao-seedream-5-5-261028`、`size=2048x2048` / `1024x1024` |
| #4 天空盒 | `flare_skybox` | `sceneMode=distant`、`nadirCorrection=soft`、`quality=medium` |

天空盒后端确认为 Flare，与规格八-10「天空盒：Flare 2K」一致；工程导入的 `skybox_basic.png` 经 HTTP 头核实为 2048×1024。

## 3. 步骤 0：Humanoid 探针与动画路径（R6 路径 2）

**探针做法**

- 复制 `Character_Hazmat.fbx` 用 `AssetDatabase.CopyAsset`（手工改写 GUID 无效：Tuanjie 的 GUID 是加密的 41 字节 base64）。
- 副本导入设置改为 Humanoid，观察自动映射与 7 段动画。

**探针结论**

- TSK 骨架不是标准人形：没有手骨；`Foot.L/R` 是挂在 `Root` 下的 IK 目标；腿与 `Hips` 是兄弟节点。
- 自动映射失败：`isHuman=False`，报错 `Required human bone 'LeftFoot' not found`，`Hips` 被映射到 `Root`、`LeftHand` 映射到 `Thumb1.L`，可用片段 0。
- 用显式 20 骨映射后 avatar 变有效（`Character_Hazmat_HumanoidAvatar`，`isHuman=True`、`isValid=True`），但**转换出来的片段肌肉曲线全是常量**：7 段动画里只有 `Hips` 在动，四肢不动。对照组 Generic 片段为 `Run_Gun` 153.3°、`Punch` 111.3°。
- 结论：Humanoid 路线不可用，按 R6 改走路径 2。

**路径 2 的实现**

- 绑骨：`unirig_rig` 用 `bone_template=custom` + `hierarchy_json`（复刻 TSK 的 40 节点骨架），不使用 `human_Unity` / `spec: unity` / `rig_type: biped` / `in_place`。
- 导入与组装：下载绑骨 FBX 落盘到 `Assets/Art/M02_RedSand/Models/<角色>/`，用 Bridge 脚本导入，按名对齐骨骼（三件均 `aligned=40`，多出的 `model` 是 FBX 网格节点）、归一化到 1.8 m、组装预制体。
- 动画与控制器：Animator 指向 Generic 控制器 `Assets/Art/M02_RedSand/Anim/TSK_Generic_NoScale.controller`；7 段动画为去掉缩放曲线的副本 `Assets/Art/M02_RedSand/Anim/Clips/*_NoScale.anim`（逐个核实 `m_ScaleCurves: []`，骨骼路径形如 `CharacterArmature/Root/Body/Hips/...`）。
- 规格 2.6 验收项的适用性：`Animator.avatar.isHuman == true` 在路径 2 下不适用（Generic 无 Humanoid avatar）；其余项（身高、脚底、材质含 `_BaseColor`、关节变化 > 15°、`PlayFlash()` 整身变白）照做。

## 4. 逐步提交、验证与截图

| 提交 | 内容 | 文件 / 行数 |
|---|---|---|
| `da21ef6` | 文档：赤砂废墟美术规格落盘 | 1 / +240 |
| `d1d9da5` | 步骤 1～3：蜂群生成、custom 绑骨与预制体接入 | 31 / +165,869 |
| `4568a14` | 步骤 4～6：地面材质、砂岩材质与天空盒 | 14 / +991 |
| `0287429` | 步骤 9：重装生成、绑骨与预制体接入 | 9 / +2,160 |
| `254e71a` | 步骤 10：Boss 生成、绑骨、预制体接入与琥珀眼 | 11 / +2,484 |
| `860038b` | 步骤 7：砂眼程序化预制体与飞行/容错支持 | 22 / +2,912 / −4 |
| `b82c2ac` | 步骤 8：自爆换色预制体变体与炸药罐 | 11 / +1,017 |
| `c3c2603` | 步骤 11：入口参数、保留区与地面锚点 | 5 / +390 / −87 |
| `2233fba` | 步骤 12：环境件变体与主题、地图接线 | 48 / +2,570 / −25 |
| `2c1ebd6` | 验收修正：入口粒子改回加法混合 | 1 / +11 / −8 |

> 编号说明：规格 7.1 表里的「步骤 12」是整图验收；本轮把 5.5 环境件换装与接线记为「步骤 12」，整图验收记为 Phase C。

### 步骤 1～3 · 蜂群（`d1d9da5`）

- 产出：`Swarm_Raider_Rigged.fbx`、`T_Swarm_Raider.png`、`Mat_Swarm_Raider.mat`、7 段 `*_NoScale.anim`、`TSK_Generic_NoScale.controller`、`Enemy_SandRaider.prefab`。
- 验证：`aligned=40`、`avatar=none`（Generic）、血包预制体 `quaternius_toon_shooter_game_kit_health`；身体高 1.800 m（scale 1），按配表 0.8 倍约 1.44 m；动画采样 `Run_Gun` 96.5°、`Punch` 111.3°（要求 > 15°）；`PlayFlash()` 后整身变白。
- 截图：`step1_swarm_raw.png`、`step3_swarm.png`、`step3_swarm_v2.png`、`step3_swarm_v3.png`。

### 步骤 4～6 · 材质与天空盒（`4568a14`）

- 产出：`Mat_RedSand_Ground.mat`、`Mat_Sandstone.mat`、`Mat_Sandstone_Dark.mat`、`Sky_RedSand_Ruins.mat` 与 3 张贴图。
- 地面材质：`_BaseMap` 平铺 36×36（规格 5.1）；`_BaseColor` 线性 (0.877, 0.934, 0.905)（≈ sRGB #F1F8F4）。贴图采样平均 sRGB #E7A66B / 线性 (0.800, 0.386, 0.152)，乘基色后成像 **#DAA268**（目标 #D9A066）。
- 砂岩材质：贴图采样平均 sRGB **#9C6441**（步骤 4～6 校验记录 #9B6340），比目标 #B5703F 偏暗偏灰；未重出。
- 砂岩深色：同一张贴图 × `_BaseColor` 线性 (0.774, 0.704, 0.588)，线性空间成像约 **#905B36**；步骤 4～6 校验脚本按 sRGB 相乘记录为 #8A5431（目标 #8A5430）。
- 天空盒：`Sky_RedSand_Ruins.mat` 与 `Assets/Skybox/PolarAuroraSky.mat` 是同一个 Panoramic 着色器（`m_Shader` 同为 `fileID: 108` / `guid: 0000000000000000f000000000000000`），只换 `_MainTex`；`_Rotation = 0`、`_Exposure = 1`、`_Tint` 保持着色器默认 (0.5, 0.5, 0.5, 0.5)。

### 步骤 9 · 重装（`0287429`）

- 产出：`Heavy_Shieldbearer_Rigged.fbx`、`T_Heavy_Shieldbearer.png`、`Mat_Heavy_Shieldbearer.mat`、`Enemy_SandShieldbearer.prefab`。
- 验证：`aligned=40 extra=[model] s0=100 k=1.0039 sFinal=100.4 yFinal=0.272`；身体 `minY 0.100 / maxY 1.900 / h=1.800`；含盾全宽 1.989 m；顶点 20383；关节 `Head (0,1.73,0.11)`、`LowerArm.L (−0.41,1.28,0)`、`LowerArm.R (0.41,1.28,0)`。
- 盾牌随前臂运动、不带动躯干；**盾牌生成在右前臂**（规格 2.5 写左前臂）。
- 截图：`step7_heavy_raw.png`、`step9_heavy_idle.png`、`step9_heavy_run.png`。

### 步骤 10 · Boss（`254e71a`）

- 产出：`Boss_Colossus_Rigged.fbx`、`T_Boss_Colossus.png`、`Mat_Boss_Colossus.mat`、`Mat_Boss_Eye.mat`、`Boss_SandColossus.prefab`。
- 验证：`aligned=40 extra=[model] s0=100 k=1.0265 sFinal=102.7 yFinal=0.235`；身体 `h=1.800`；全宽 1.451 m；顶点 27867；关节位置与重装一致。
- 琥珀眼：程序化小球挂 Head 骨骼，`Mat_Boss_Eye` 的 `_BaseColor` = 琥珀 #FFB13B（线性 1.000, 0.440, 0.044）、`_EmissionColor` = 同色 ×4（线性 4.000, 1.759, 0.175）；模型内 Ø0.06 m，靠 Boss 缩放 2.0 后约 Ø0.12 m。
- 截图：`step8_boss_raw.png`、`step10_boss_face.png`、`step10_boss_idle.png`、`step10_boss_run.png`。

### 步骤 7 · 砂眼（`860038b`）

- 产出：`Torus_Band_0.60x0.035.asset`、`Torus_Iris_0.17x0.030.asset`、`Mat_SandEye_{Body,Band,Iris,Pupil}.mat`、`SandEye_Empty.controller`、`Enemy_SandEye.prefab`；`CharacterVisual.cs`（无 Animator 容错）、`EnemyController.cs`（飞行 / `hoverHeight`）、`SandEyeMotion.cs`。
- 材质：Body 骨白 #E8DCC4、Band 砂岩 #B5703F、Iris 炭黑 #2B2B2E、Pupil 琥珀 #FFB13B 自发光 ×4；其余三个材质 `_EmissionColor` 为 0。
- 预制体核对：`CharacterController` 高 1.2 / 半径 0.6 / 中心 (0, 1.2, 0)；`hoverHeight = 1.2`；`RangedEnemyBrain.muzzleHeight = 1.2`、`muzzleForward = 0.7`；含 `Ring` 碎石环节点。
- 截图：`step7_sandeye.png`、`eye_a_emission_on.png`、`eye_b_emission_off.png`、`eye_m1_5.png`、`eye_m2.png`、`eye_m3.png`。

### 步骤 8 · 自爆（`b82c2ac`）

- 产出：`Mat_Bomber_{Suit,Hood,Gear,Trim}.mat`、`Enemy_SandBomber.prefab`（`Enemy_Hazmat` 的预制体变体）。
- 材质：Suit #2B2B2E（smoothness 0.3）、Hood #B3202A（smoothness 0.3）、Gear #3A3A40（smoothness 0.5）、Trim #E8DCC4（smoothness 0.3）；全部金属度 0、无自发光。
- 炸药罐：预制体内 `Canister` / `Can` / `Cap` / `Band` 四个节点，挂 Torso 骨骼（该骨架无 Spine2）；`explosionDamage = 30`。
- 截图：`hazmat_slots_front.png`、`hazmat_slots_back.png`、`step8_bomber_front.png`、`step8_bomber_back.png`。

### 步骤 11 · 入口（`c3c2603`）

- 产出：`MapExit.cs` 全量重写；`ArenaBuilder.cs` 新增 `ReserveArea(center, radius)` 与 `ArenaPropGroundAnchor` 地面锚点；`GameDirector.cs` 在 `Awake` 里 `arena.ReserveArea(CurrentMap.exitPosition, 5f)`。
- 参数（`MapExit.cs` 常量）：光柱高 20；外层半径 1.2 / 不透明度 0.25，内层半径 0.8 / 不透明度 0.4；自转 ±15°/s；底座盘 Ø3.0（半径 1.5）、12°/s；底座环主半径 1.875 / 管半径 0.125（外径 4.0、管径 0.25）；点光 y=2.5 / 范围 12 / 强度 4；升起距离 1.2、`activateDelay = 0.6`；`PillarGlow = 1.2`、`DiscGlow = 1.5`、`ParticleGlow = 2`；贴图尺寸盘 64×64、光柱 32×64、粒子 16×16；`renderQueue = 3000`。
- 排查与修复：
  1. 纯加法（`One/One`）在接近纯白的雪地上等于没画 → 底座盘与光柱改为 `One/OneMinusSrcAlpha`（发光 RGB 相加 + alpha 遮挡背景），粒子贴图把衰减写进 RGB（原贴图忽略 alpha，粒子呈方块）。
  2. 改完仍不可见 → 运行时诊断读出光柱贴图像素最大仅 0.008：`Mathf.SmoothStep(from, to, t)` 的 `t` 不按 from/to 归一化。改为 `SmoothStep(0,1,v/0.12)` × `1 - SmoothStep(0,1,(v-0.55)/0.45)` 后贴图 max 1.000 / avg 0.675。
- 截图：`step11_portal_near.png`、`step11_portal_far60m.png`（雪地入口，修复后近景与 60 m 远景均清晰）。

### 步骤 12 · 环境件与接线（`2233fba`）

- 产出：`Assets/Game/Arena/RedSand/` 13 个预制体、`Assets/Art/M02_RedSand/Mat/Env/` 7 个材质、`SandMound_4.8m.asset`、`MapTheme_RedRuins.asset`、`Map_02_RedRuins.asset`，以及 `ArenaBuilder.ApplyEnvironment` 末尾的 `DynamicGI.UpdateEnvironment()`。
- 运行时核对（`rt_map2.cs`）：主题生效；入口保留区 0 违规、最近物件 11.79 m；枯树 30 棵；`spawned = 200`（Cliff 86、6 个地标各 1、Rock_Sandstone 8、爆炸桶 19、Ruins_BuriedBlock 10、Module 13、Crate_Weathered_White 16、Crate_Weathered 12、Tree_Dead 30）。
- 视觉问题与修复：
  - 阴影大片纯黑 → 换天空盒后环境光探针未刷新 → `DynamicGI.UpdateEnvironment()`（先运行时验证再写进 `ArenaBuilder`）。
  - 枯树空心 → 针叶是开口锥壳，积雪子网格负责封顶 → 积雪槽改用枯叶色 `Mat_TreeDead_Leaves`（#7A5A3A），删除 `Mat_TreeDead_NoSnow`。
  - 风化箱成黑箱 → 原材质金属度 1 + 白色自发光条 → 金属度 0、smoothness 0.3、关闭 `_EMISSION`。
  - 岩石 UV 把砂岩纹理拉成木纹 → 改平色材质 `Mat_Sandstone_Flat`（#A26C47）/ `Mat_Sandstone_Dark_Flat`（#915B36），两者均无贴图绑定。
  - 沙堆像平板且边缘硬折线 → 四次曲线平滑网格 `SandMound_4.8m`（401 顶点 / 760 三角形，边缘高度与坡度为 0）+ 地面材质本身，UV 按地面方块顶面映射（`u = -x + 0.5`、`v = -z + 0.5`，180 m 边长）换算；删除 `Mat_SandMound`。
  - 模块层理被拉成模糊条带 → 新增 `Mat_Sandstone_Module`（砂岩材质副本，`_BaseMap` 平铺 3×3）。
- 截图：`map2_overview2.png`、`map2_eye.png`、`map2_lineup.png`、`map2_lineup2.png`、`map2_landmark_platform.png`、`map2c_CamMap2Overview2.png`、`map2c_CamLineup.png`、`map2c_CamBlockSide.png`、`map2c_CamBlockTop.png`、`map2c_CamCrate.png`、`map2c_CamModule.png`（`map2_overview.png` 与 `map2b_*` 为中间态，已作废）。

### 验收修正（`2c1ebd6`）

- 现象：粒子在明亮光柱里显暗点。修复：粒子单独改回纯加法混合（`One/One`）并 `ParticleGlow = 2`。
- 截图：`accept_portal_near.png`、`accept_portal_far60m.png`。

## 5. Phase C 整图验收

| 验收项 | 结果 |
|---|---|
| 换图感 | 沙地 #DAA268（H=30）、砂岩崖与地标 #A26C47（H=24）、暖雾暖天、枯树 30 棵 |
| 6 只同屏 | 按配表缩放 0.8 / 0.8 / 1.3 / 1.0 / 0.95 / 2.0 摆拍；砂眼 `flying=True` + `RangedEnemyBrain`；自爆 `BomberEnemyBrain` |
| 色板审计 | 敌人黄沙色像素占比：蜂群 0.0%、重装 0.0%、Boss 0.2%；自发光材质仅 `Mat_Boss_Eye` 与 `Mat_SandEye_Pupil`（实测读数 #FFFF74）；Boss 与地面明度差 81.0%（要求 ≥ 15%） |
| 真实切图 | 地图 1 开入口 → 玩家进入口 → `MapIndex = 1`、标题「赤砂废墟」、主题生效 |
| 波次刷怪 | 第 1 波 `alive = 6`、`pending = 1`；`Enemy_SandRaider` × 5～6 + `Enemy_SandShieldbearer` × 1 |
| 沙地入口 60 m | `riseY = 0`、`activated = True`、`light = 4.00`、`range = 12`、`particles = 60`、`colliders = 0`；玩家位于 (0, 0.08, −20) |
| 控制台 | 地图 2 全流程 0 警告 0 错误 |

色板审计备注：自爆兵保留的原版冲锋枪木质部件 `Wood` #D2B98E（H=38, S=0.33, V=0.82）落在规格 2.7 的黄沙区间内，未做压色。

## 6. 与规格的偏差及原因

**流程与管线**

1. 计费确认门：宿主计费调用未返回报价、未触发 `confirm_cost`（参数中无该字段）。
2. 绑骨参数：规格 2.2 的 `human_Unity` / `spec: unity` / `rig_type: biped` / `in_place: true` 全部未用；实际 `bone_template=custom` + 40 节点 `hierarchy_json` + `engine=rodin` + `skinning_method=core` + `out_format=fbx`。带 `in_place: true` 会被后端拒绝（见 #5）。
3. 动画与控制器：规格 2.6 的 Humanoid 版 TSK 控制器改为 Generic 控制器 + 去缩放曲线动画副本，无 Humanoid avatar（原因见第 3 节）。
4. 导入方式：规格 2.2 提到的 `import_3d_model_from_url` 在本会话工具集中不可用；改为下载 URL 落盘 + Bridge 脚本导入与组装。
5. 步骤编号：规格 7.1 的「步骤 12 = 整图验收」在本轮记为 Phase C，「步骤 12」用于 5.5 环境件换装与接线。

**角色**

6. 重装盾牌在右前臂（规格 2.5 写左前臂）。
7. 自爆炸药罐挂 Torso（规格 4.2 写 Spine2，找不到挂根节点；该骨架无 Spine2）。
8. 未建 `Mat_Bomber_Lens`（规格 4.1 列了护目镜镜片材质；原预制体没有独立镜片槽）。
9. 自爆兵保留原版冲锋枪，木质部件落在黄沙色区间（见第 5 节备注）。
10. Boss 眼模型内 Ø0.06 m（规格 2.3 写 Ø0.12 m），靠缩放 2.0 后约 Ø0.12 m。
11. ×4 自发光在 ACES 下读数偏黄（实测 #FFFF74，规格期望琥珀 #FFB13B）。
12. Boss 贴图平均色偏暗（Y=0.079，标称 #B5703F 为 0.218）。

**入口**

13. 入口位置沿用工程默认 `exitPosition = (0, 0, 0)`（规格八-8 写 (0, 0, 12)）。
14. 混合与贴图：底座盘与光柱用「加亮 + 按不透明度遮挡背景」（`One/OneMinusSrcAlpha`），粒子用纯加法（`One/One`）；三个 Glow 倍率（盘 1.5 / 光柱 1.2 / 粒子 2）；盘贴图是 64×64 径向渐变 + 6 瓣调制，光柱贴图是 32×64 上下渐隐 + 条纹（规格 6 只写「64×64 径向渐变」）。
15. `ArenaBuilder` 新增 `ReserveArea` 占用登记、`ArenaPropGroundAnchor` 地面锚点、`ApplyEnvironment` 末尾 `DynamicGI.UpdateEnvironment()`（规格 6 只要求「暴露登记接口」）。

**环境件**

16. 本工程的 Iceberg 就是围合岩壁，因此 `Cliff_Sandstone` 不做规格 5.5 的「下沉 15% + 压扁沙色球体」；半埋处理落在掩体 `Ruins_BuriedBlock`（套壳预制体：单位变换根 + 嵌套实例，因为 WinterStone 原件根节点带非均匀缩放与旋转，子物体无法精确抵消变换）。
17. 沙堆用四次曲线平滑网格 + 地面材质，替代规格 5.5 的「压扁沙色球体（#D9A066）」。
18. 岩石用平色材质替代砂岩贴图材质（UV 拉伸问题）。
19. 模块新增 `Mat_Sandstone_Module`（平铺 3×3），规格 5.5 只写「主体材质 → Mat_Sandstone」。
20. 风化箱在规格 5.5 的「保留贴图 + `_BaseColor` 乘 #9C7B55」之外，另把金属度改 0、smoothness 0.3、关闭自发光。
21. 枯树没有按规格 5.5「关闭积雪渲染器」，而是把积雪子网格材质槽换成枯叶色（否则露出空心）。
22. 命名 `Crate_Weathered_White`（规格 5.5 只写 `Crate_Weathered`）。
23. 工程没有砖墙预制体，未建 `BrickWall_RedSand`。
24. 主题原 `groundMaterial` 引用的 GUID（`b3ea8578…`）已失效，重新绑定为 `Mat_RedSand_Ground`（`fdf635af…`）。
25. 地面材质 `_BaseColor` 不是纯白而是线性 (0.877, 0.934, 0.905)，用于把生成贴图压回目标沙色（规格 5.1 允许「偏黄或偏亮时用 `_BaseColor` 压回」）。
26. 砂岩深色用浅暖色基色 (0.774, 0.704, 0.588) 乘贴图，而不是规格 5.5 的「#8A5430 换色」。
27. 砂岩贴图平均色 #9C6441 与目标 #B5703F 有差距，未动用预留重出。
28. 天空盒请求未传 `high_res`（规格 5.3 写 `high_res: false`）；导入 2K 的 `skybox_basic.png`，未导入 8192×4096 的 `skybox_high.png`；未按规格 5.3 核对太阳方位与主光是否一致（`_Rotation = 0`）。

**主题参数**

29. `ambientSkyColor`（#E8B87A）在工程当前的环境光模式（Skybox）下不生效，字段已按规格填但无实际影响。
30. 沙地曝光不需要规格 5.4 的「+0.2」（只记录，未改）。
31. 地图 2 是末位地图，正常流程不开入口；`exitPrefab` 为空（入口由代码生成）。

## 7. 最终资产清单与路径

**文档**

- `design/art/pilot-map-art-spec.md`
- `production/reports/sprint3-assets-report.md`（本报告）

**敌人预制体（`Assets/Game/Prefabs/`）**

- `Enemy_SandRaider.prefab`（Swarm，scale 0.8）
- `Enemy_SandShieldbearer.prefab`（Heavy，scale 1.3）
- `Enemy_SandEye.prefab`（Ranged，scale 1.0）
- `Enemy_SandBomber.prefab`（Bomber，scale 0.95）
- `Boss_SandColossus.prefab`（Boss，scale 2.0）

**角色模型与贴图（`Assets/Art/M02_RedSand/`）**

- `Models/Swarm_Raider/Swarm_Raider_Rigged.fbx`、`Models/Heavy_Shieldbearer/Heavy_Shieldbearer_Rigged.fbx`、`Models/Boss_Colossus/Boss_Colossus_Rigged.fbx`
- `Models/SandEye/Torus_Band_0.60x0.035.asset`、`Models/SandEye/Torus_Iris_0.17x0.030.asset`
- `Models/Env/SandMound_4.8m.asset`
- `Textures/T_Swarm_Raider.png`、`T_Heavy_Shieldbearer.png`、`T_Boss_Colossus.png`（各 2048×2048）、`T_RedSand_Ground.png`（2048×2048）、`T_Sandstone.png`（1024×1024）、`T_Sky_RedSand_Ruins.png`（2048×1024）

**动画（`Assets/Art/M02_RedSand/Anim/`）**

- `TSK_Generic_NoScale.controller`、`SandEye_Empty.controller`
- `Clips/Idle_NoScale.anim`、`Idle_Shoot_NoScale.anim`、`Run_Gun_NoScale.anim`、`Punch_NoScale.anim`、`HitReact_NoScale.anim`、`Jump_Idle_NoScale.anim`、`Death_NoScale.anim`

**材质（`Assets/Art/M02_RedSand/Mat/`）**

- 角色：`Mat_Swarm_Raider.mat`、`Mat_Heavy_Shieldbearer.mat`、`Mat_Boss_Colossus.mat`、`Mat_Boss_Eye.mat`
- 砂眼：`SandEye/Mat_SandEye_Body.mat`、`Mat_SandEye_Band.mat`、`Mat_SandEye_Iris.mat`、`Mat_SandEye_Pupil.mat`
- 自爆：`Bomber/Mat_Bomber_Suit.mat`、`Mat_Bomber_Hood.mat`、`Mat_Bomber_Gear.mat`、`Mat_Bomber_Trim.mat`
- 场景：`Mat_RedSand_Ground.mat`、`Mat_Sandstone.mat`、`Mat_Sandstone_Dark.mat`、`Sky_RedSand_Ruins.mat`
- 环境：`Env/Mat_TreeDead_Bark.mat`、`Mat_TreeDead_Leaves.mat`、`Mat_Crate_Weathered.mat`、`Mat_Crate_White_Weathered.mat`、`Mat_Sandstone_Flat.mat`、`Mat_Sandstone_Dark_Flat.mat`、`Mat_Sandstone_Module.mat`

**环境预制体（`Assets/Game/Arena/RedSand/`）**

- `Cliff_Sandstone.prefab`、`Rock_Sandstone.prefab`、`Ruins_BuriedBlock.prefab`、`Tree_Dead.prefab`
- `Landmark_SandstoneRuins_Blue.prefab`、`_White`、`_Red`、`_Grey`、`_Voxel`、`_Platform`、`_Module`
- `Crate_Weathered.prefab`、`Crate_Weathered_White.prefab`

**数据（`Assets/Data/Maps/`）**

- `MapTheme_RedRuins.asset`：`groundMaterial = Mat_RedSand_Ground`、`skyboxMaterial = Sky_RedSand_Ruins`、`fogEnabled = 1`、`fogMode = 1 (Linear)`、`fogColor = (0.807, 0.479, 0.195)`、`fogStartDistance = 40`、`fogEndDistance = 240`、`ambientSkyColor = (0.807, 0.479, 0.195)`、`ambientIntensity = 1`、`sunColor = (1.000, 0.760, 0.479)`、`sunIntensity = 1.4`、`sunEuler = (48, −35, 0)`、`volumeProfile = P0Volume`、`cliffRows = 0`、`bigPropCount = 0`、`coverCount = 0`、`treeCount = 30`、`layoutSeed = 2026`
- `Map_02_RedRuins.asset`：五个预制体槽 = `Enemy_SandRaider` / `Enemy_SandShieldbearer` / `Enemy_SandEye` / `Enemy_SandBomber` / `Boss_SandColossus`；`waveTable = WaveTable_RedRuins`、`theme = MapTheme_RedRuins`、`playerSpawn = (0, 0.1, 0)`、`exitPosition = (0, 0, 0)`、`exitPrefab = null`、`portalColor = (1.000, 0.440, 0.044)`、`enemyTint = (1, 1, 1)`

**脚本改动**

- `Assets/Scripts/Maps/MapExit.cs`（全量重写）、`Assets/Scripts/Arena/ArenaBuilder.cs`、`Assets/Scripts/Arena/ArenaPropGroundAnchor.cs`（新增）、`Assets/Scripts/Game/GameDirector.cs`、`Assets/Scripts/Characters/CharacterVisual.cs`、`Assets/Scripts/Enemies/EnemyController.cs`、`Assets/Scripts/Enemies/SandEyeMotion.cs`（新增）

## 8. 未解决问题与新发现（只记录，未修）

1. **末位地图越界**：在末位地图（地图 2）手动开入口后走进去，会切到不存在的地图索引并回落到默认冰站。属真实边界问题。
2. **地图 1 入口颜色偏浅黄**：`MapDefinition.portalColor` 的默认值按 sRGB 数值存成了线性色。
3. **地图 1 入口与出生点重合**：站在出生点中心开入口会被立即传送。
4. **入口升起动画可能被吞**：首帧着色器编译卡顿会让 0.6 s 的升起动画看不出来。
5. **Boss 贴图偏暗**：贴图平均色 Y=0.079，标称 #B5703F 为 0.218。
6. **砂岩贴图偏暗偏灰**：平均 #9C6441，目标 #B5703F；未重出。
7. **天空盒太阳方位未核对**：`Sky_RedSand_Ruins.mat` 的 `_Rotation = 0`，未按规格 5.3 核对与主光 (48, −35, 0) 是否一致；`_Tint` 保持着色器默认 (0.5, 0.5, 0.5, 0.5)，而 `PolarAuroraSky.mat` 为 (1, 1, 1, 1)。
8. **自爆兵武器色板**：原版冲锋枪木质部件 #D2B98E 落在黄沙区间。
9. **蒙皮 bounds 不可靠**：摆拍时 `renderer.bounds` 读到的蜂群高度 0.84 m，与构建期顶点 AABB 的 1.800 m 不一致（bounds 与当前姿势相关），测量需用顶点 AABB。
10. **测试脚本瞬移玩家**：直接改 `transform.position` 会被 `CharacterController.Move` 写回出生点，需先关控制器再移动。
11. **播放模式空转会阵亡**：空转会让 `phase = Dead`，`JumpToMapForDebug` 拒绝跳转；每轮测试前需 `tuanjie command editor stop`。
12. **换天空盒必须刷新探针**：不调用 `DynamicGI.UpdateEnvironment()` 时阴影会大片纯黑（已在 `ArenaBuilder.ApplyEnvironment` 修正，此处作为易踩坑点记录）。
13. **运行时脚本异常被逐条吞掉**：`eval-editor` / `eval-runtime` 顶层语句的异常逐条记录后继续执行；`env_wire.cs` 对 float 属性取 `intValue` 抛错但赋值已落盘，需用复核脚本确认（`env_verify.cs` 复核通过）。
14. **删除重建材质后预制体引用可能变 null**：需 `AssetDatabase.ImportAsset(prefabPath, ForceSynchronousImport)` 强制重导入。

## 9. 复现与操作备忘

- 截图与测试脚本位于 `Temp/`、`Temp/shots/`（gitignored，未入库）；本报告的截图清单仅供本地复核。
- 常用 Bridge 命令：`tuanjie status`、`tuanjie command editor refresh|stop`、`tuanjie command console --action get|clear --level error|warning|log`、`tuanjie command eval-editor --stdin`、`tuanjie command eval-runtime --stdin`、`tuanjie command screenshot --action capture_specific_camera --camera <name> --static-reason "..." --output <path>`。
- 颜色赋值：`ColorUtility.TryParseHtmlString(hex, out c)` 后取 `.linear`。常用线性值：雾/环境 #E8B87A → (0.807, 0.479, 0.195)；主光 #FFE2B8 → (1.000, 0.760, 0.479)；地面 #D9A066 → (0.694, 0.352, 0.133)；砂岩 #B5703F → (0.462, 0.162, 0.050)；琥珀 #FFB13B → (1.000, 0.440, 0.044)；#8A5430 → (0.254, 0.089, 0.030)。
- 预制体变体做法：`PrefabUtility.InstantiatePrefab(src)` → 改 `sharedMaterials` → `SaveAsPrefabAsset`；原件根节点带非均匀缩放 + 旋转时改用「单位变换根 + 嵌套实例」的套壳预制体。
