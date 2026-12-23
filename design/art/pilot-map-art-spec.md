# 附件：赤砂废墟最终生成规格全文（RTPS-ART-002，林绘澄；执行时合并第 3 节 R1～R7）

结论先行：赤砂版共 9 次核心计费（3 个模型生成 + 3 次绑骨 + 2 张材质 + 1 个天空盒），另留 4 次重试预留，合计封顶 13 次；砂眼、自爆换色、入口、Humanoid 探针全部 0 积分。三个生成模型全部走「Rodin 生成 → human_Unity 绑骨 → 导入归一化 1.8 m → Humanoid 版 Toon Shooter Kit（TSK）控制器」路径，体型差异全部交给数值表缩放。配色严格按策划色板：敌人布料 / 甲只用炭黑 #2B2B2E、绯红 #B3202A、骨白 #E8DCC4，琥珀 #FFB13B 只给入口、Boss 眼、砂眼瞳。

## 一、资产清单与计费重估

| # | 资产（建议预制体名） | 用途 / 挂接点 | 来源 | 基础计费 | 重试预留 | 每次验证什么 |
|---|---|---|---|---|---|---|
| 0 | Humanoid 转换探针 | 第 0 步前置门禁 | 本地 TSK Character_Hazmat.fbx 副本 | 0 | 0 | 自动映射、7 段动画可播放、导入链路归一化与 _BaseColor |
| 1 | Enemy_SandRaider 赤砂掠袭者 | EnemyKind.Swarm，scale 0.8 | generate_3d_model + unirig_rig | 2 | 1 | 整条人形管线（造型 → 绑骨 → 导入 → 7 状态 → 白闪 → 死亡） |
| 2 | Enemy_SandShieldbearer 沙匪重盾手 | EnemyKind.Heavy，scale 1.3 | 同上 | 2 | 1 | 宽肩剪影、盾牌是否与躯干粘连、近景质量 |
| 3 | Boss_SandColossus 赤砂巨像 | EnemyKind.Boss，scale 2.0 | 同上 | 2 | 1 | 砂岩巨人剪影、琥珀眼与裂纹、骨白饰边、大体型蒙皮 |
| 4 | Enemy_SandEye 砂眼 | EnemyKind.Ranged | 程序化基础几何体 | 0 | 0 | 尺寸、悬浮、受击白闪、瞳孔发光 |
| 5 | Enemy_SandBomber 沙匪爆破手 | EnemyKind.Bomber | Enemy_Hazmat 预制体变体 + 材质副本 | 0 | 0 | 配色、受击白闪、引信闪烁仍可用 |
| 6 | Mat_RedSand_Ground 沙地地面 | MapTheme.groundMaterial | generate_material | 1 | 0 | 色值 ≈ #D9A066、平铺无重复感 |
| 7 | Mat_Sandstone 砂岩 | 雪崖 / 冰山 / 岩石 / 科研站模块变体 | generate_material | 1 | 0 | 色值 ≈ #B5703F、与地面明度拉开 |
| 8 | Sky_RedSand_Ruins 天空盒 | MapTheme.skyboxMaterial | generate_skybox | 1 | 0 | 地平线与雾色融合、天底无缝、太阳方位与主光一致 |
| 9 | 入口 | 代码生成的传送门 | 程序化 VFX | 0 | 0 | 60 m 外可读、三重编码、不挡枪线 |
| — | 机动预留 | 材质 / 天空盒失败，或蜂群改走"概念图 → 图生 3D" | — | 0 | 1 | — |
| | 合计 | | | 9 | 4 | 13 |

计费口径：每次成功提交的计费工具算 1 次（generate_3d_model、unirig_rig、generate_material、generate_skybox）；失败不计费。0 次的操作：file_upload、import_3d_model_from_url、编辑器脚本、预制体变体与材质副本。不买 Rodin 动作预设，动画复用 Humanoid 版 TSK 控制器。

## 二、三个生成模型的提示词与参数

### 2.1 通用生成参数块（三件共用）
```text
generate_3d_model
  mode: text_to_model
  provider: rodin
  tier: Gen-2.5-Extreme-Low
  material: Shaded            # 平涂色块只要基色贴图
  texture: true
  pbr: false
  mesh_mode: Raw
  quad: false
  with_fbx: true
  generate_parts: false
  rigging_ready: true         # 返回的 task id 可直接作 unirig_rig.asset_id
  hd_texture: false
  texture_quality: standard
  face_limit: 20000           # Boss 30000；蜂群可降到 12000
  negative_prompt: "realistic, photorealistic, PBR, gritty texture detail, extra limbs, extra heads, weapon, text, watermark, base, pedestal, yellow cloth, beige cloth"
  confirm_cost: 读取报价后确认
```
negative_prompt 只对 Tripo 生效，所以全部否定项已写进提示词正文。

### 2.2 绑骨参数块（三件共用）
```text
unirig_rig
  engine: rodin
  asset_id: <generate_3d_model 返回的 task id>   # 优先：自动回挂贴图；没有 id 时改用 model_url = 带贴图的 FBX
  bone_template: human_Unity
  spec: unity
  rig_type: biped
  out_format: fbx
  in_place: true              # 原地循环，位移由 EnemyController 负责
  skinning_method: core
  animation_presets: []       # 不买动作
  confirm_cost: 读取报价后确认
```
导入参数块（按 unity-3d-model-generation 技能的实际参数为准）：
```text
import_3d_model_from_url
  model_url: <绑骨 FBX URL>
  output_type: rigged
  target_size: 1.8            # 全部归一化到 1.8 m
  prefab_output_path: Assets/Art/M02_RedSand/Prefabs/
  prompt: "Red Sand Ruins <名称>, low poly cartoon, normalized to 1.8 m, feet on ground, facing +Z"
```

### 2.3 Boss「赤砂巨像」提示词（face_limit: 30000）
```text
Low poly cartoon sandstone colossus boss for a third-person shooter, a stocky humanoid giant carved from warm reddish-brown sandstone rock (color #B5703F, clearly darker and more saturated than pale sand), huge rounded shoulders, thick chest, oversized blocky fists, short sturdy legs, small head with a heavy brow, carved bone-white (#E8DCC4) ornament bands on the shoulder plates, bracers and belt, dark charcoal (#2B2B2E) cloth wraps around the forearms and waist, a crimson (#B3202A) waist sash, two glowing amber (#FFB13B) eyes deep in the sockets, a few thin bright amber (#FFB13B) cracks on the chest, shoulders and forearms, calm relentless expression, stylized flat colors, simple clean shapes, smooth faceted low-poly surfaces, hand-painted cartoon look, bold readable silhouette, full body, standing upright, A-pose with arms held slightly away from the torso, feet apart, no weapon, no props, no base, no pedestal, no text. Strictly no yellow, beige or pale sand colored cloth or armor.
```
巨大感只靠比例剪影表达；模型导入后仍是 1.8 m，WaveTable 中 Boss scale = 2.0。琥珀眼在引擎里补发光：两颗程序化小球（Ø0.12 m）挂到 Humanoid Head 骨骼上，材质 URP Lit，_BaseColor #FFB13B，_EmissionColor = #FFB13B × 4（HDR）。裂纹默认只保留贴图里的琥珀色块、不发光。数值建议：attackRange 3.2、separationRadius 2.5、knockbackScale 0.2。

### 2.4 蜂群「赤砂掠袭者」提示词（face_limit: 20000，可降 12000）
```text
Low poly cartoon small quick sand raider skirmisher enemy for a third-person shooter, a short wiry bandit with a lean hunched body, long arms and quick legs, narrow sleeves and clearly separated legs, wearing dark charcoal (#2B2B2E) loose cloth tunic, trousers and arm wraps, a crimson (#B3202A) head scarf wrapped around the head and neck with a tail hanging behind, bone-white (#E8DCC4) trim on the scarf edge, sash and ankle wraps, a dark charcoal cloth mask covering the lower face, deep warm brown skin around the eyes, a small bone-white amulet, empty open hands, quick nimble silhouette, stylized flat colors, simple clean shapes, smooth faceted low-poly surfaces, hand-painted cartoon look, bold readable silhouette, full body, standing upright, A-pose with arms held slightly away from the torso, feet apart, no weapon, no props, no base, no text. Strictly no yellow, beige or pale sand colored cloth or skin.
```
小个子靠两头实现：模型比例偏矮瘦 + WaveTable 中 Swarm scale = 0.8（约 1.44 m）。肤色取深暖褐，避开与地面 #D9A066 同族的沙黄。

### 2.5 重装「沙匪重盾手」提示词（face_limit: 20000）
```text
Low poly cartoon heavy shield bearer enemy for a third-person shooter, a broad bulky bandit enforcer with very wide armored shoulders, a thick torso, short strong legs and a small head, wearing dark charcoal (#2B2B2E) heavy plate armor with bone-white (#E8DCC4) painted edge trim on the shoulder plates, chest plate and greaves, a crimson (#B3202A) head scarf under a dark iron helmet, dark iron (#4A4A50) rivets, on the left forearm a tall rectangular dark iron shield (#4A4A50) with a bone-white rim and a crimson vertical stripe, the shield held clearly away from the body with a visible gap, the right hand empty and open, slow heavy intimidating silhouette, stylized flat colors, simple clean shapes, smooth faceted low-poly surfaces, hand-painted cartoon look, bold readable silhouette, full body, standing upright, A-pose with arms held slightly away from the torso, feet apart, no handheld weapon other than the shield, no base, no text. Strictly no yellow, beige or pale sand colored cloth or armor.
```
盾牌取舍：默认让盾牌随模型一起生成，绑在左前臂、与躯干留明显缝隙。绑骨验证时在 EditMode 把 LeftUpperArm 转 ±30°，盾牌应跟着左臂走、不带动躯干。若粘连或蒙皮串到胸口，二选一：① 去掉盾牌重出一次（占用该模型的 1 次重试）；② 程序化铁盾（0 积分）：Box 1.2 × 0.9 × 0.08 m，_BaseColor #4A4A50，四边骨白包边、中间一条绯红竖条，挂到 Humanoid LeftForearm 骨骼上。

### 2.6 导入后的预制体组装
1. 删除导入工具绑定的占位胶囊碰撞体。
2. 根节点加 CharacterController（高 2.0 / 半径 0.45 / 中心 (0,1,0)，蜂群半径 0.4）、CharacterVisual、EnemyHealth、EnemyController、HealthPickupDropper；整树改到 Enemy 层（=9）。
3. Animator 指向 Humanoid 版 TSK 控制器，Apply Root Motion 关闭；CharacterVisual 的 7 个状态名不变。
4. 验收：Animator.avatar.isHuman == true、世界身高 1.8 m（1.7～1.9）、脚底 0.05～0.22 m、所有 Renderer 材质含 _BaseColor、行走 / 攻击采样关节变化 > 15°、PlayFlash() 后整身变白。

### 2.7 色板合规校验
采样布料 / 甲片材质的 _BaseMap 平均色：若色相落在 35°～65°、饱和度 > 25%、明度 > 55%（黄 / 沙色），判为违规。处理顺序：先给该槽 _BaseColor 乘炭黑 #2B2B2E 压色（0 积分）；仍偏黄再用该模型的重试名额重出。Boss 的砂岩躯体 #B5703F 不属于沙黄，但导入后要确认它和地面 #D9A066 的明度差 ≥ 15%。

## 三、程序化「砂眼」规格（0 积分）

| 部件 | 几何体 | 尺寸 | 位置（根在地面 y=0） | 材质（URP Lit，含 _BaseColor） |
|---|---|---|---|---|
| 本体 Body | Sphere | 直径 1.2 m | 子节点 Visual 中心，local (0, 1.2, 0) | 骨白 #E8DCC4，Smoothness 0.35，不发光 |
| 石带 Band_A/B | Torus ×2 | 主半径 0.6 / 管径 0.035 m | 绕球体，分别绕 X 轴倾斜 ±30° | 砂岩 #B5703F，不发光 |
| 虹膜环 Iris | Torus | 主半径 0.17 / 管径 0.03 m | +Z 面 | 炭黑 #2B2B2E |
| 瞳孔 Pupil | Sphere | 直径 0.34 m | local (0, 0, 0.5)，凸出球面 | 琥珀 #FFB13B，自发光 _EmissionColor = #FFB13B × 4（HDR） |
| 碎石环 Ring | Cube ×8～10 | 边长 0.22 m，随机缩放 0.6～1.3、随机旋转 | 子节点 Ring 中心 local (0, 1.2, 0)，环面倾斜 15°，碎石分布在半径 0.95～1.1 m | 砂岩 #B5703F，其中 2 块炭黑 |

悬浮：球心离地 1.2 m，由工程的"飞行"开关维持；Visual 可加 ±0.08 m / 0.8 Hz 的上下浮动。碎石环绕 Y 轴 20°/s 自转。碰撞体：CharacterController 中心 (0, 1.2, 0)、高 1.2、半径 0.6；RangedEnemyBrain 的 muzzleHeight 1.2、muzzleForward 0.7。
发光处理：瞳孔自发光，其余全部非发光色块。受击白闪只改 _BaseColor，不碰 _EmissionColor，所以白闪时瞳孔保持琥珀；本体、石带、碎石绝不能自发光，否则白闪会被压住。亮沙地 + 高环境光 + ACES 会把普通高饱和色块压灰，瞳孔必须用 HDR 自发光才能在 60 m 外保持琥珀读感；强度取 4。
工程最简步骤：新建空预制体 Enemy_SandEye（根在 y=0，整树 Enemy 层）→ 按上表建 Visual 与 Ring，材质放 Assets/Art/M02_RedSand/Mat/SandEye/ → 根节点加 CharacterController、EnemyHealth、EnemyController、RangedEnemyBrain、HealthPickupDropper → 受击处理按主理人修订 R1 → 飞行开关关闭重力并把根节点维持在悬浮高度。

## 四、自爆换色规格（0 积分）

换色基座用 Enemy_Hazmat（连体服 + 兜帽的剪影更贴近"黑色装束的爆破手"），Enemy_Red 作为备选。

### 4.1 材质槽替换
先在编辑器里枚举 Enemy_Hazmat 所有 SkinnedMeshRenderer.sharedMaterials，按角色映射：
| 材质槽角色 | 新材质名 | 处理 |
|---|---|---|
| 防化服主体、手套、靴子 | Mat_Bomber_Suit | _BaseMap 置空，_BaseColor 炭黑 #2B2B2E，Smoothness 0.3 |
| 兜帽 / 头部布料 | Mat_Bomber_Hood | _BaseMap 置空，_BaseColor 绯红 #B3202A |
| 面罩、扣件、金属件 | Mat_Bomber_Gear | _BaseColor 炭黑略亮 #3A3A40，Smoothness 0.5 |
| 饰边、背带、拉链头 | Mat_Bomber_Trim | _BaseColor 骨白 #E8DCC4 |
| 护目镜镜片 | Mat_Bomber_Lens | 保持深色 #1F1F22 |
若兜帽与衣服共用一个材质槽，不强行分色，用一条程序化绯红头巾带（薄 Box 环绕头部，挂 Head 骨骼）补上阵营色。新材质一律新建为 URP Lit，保存到 Assets/Art/M02_RedSand/Mat/Bomber/；不要改 FBX 内嵌材质或原预制体。用 Enemy_Hazmat 做预制体变体 Enemy_SandBomber，只覆写各 SkinnedMeshRenderer 的 m_Materials 数组。

### 4.2 红色炸药罐（默认加）
程序化：Cylinder Ø0.22 × 0.45 m，罐体绯红 #B3202A、中间一圈骨白 #E8DCC4、顶盖炭黑 #2B2B2E，挂在 Spine2（找不到就挂根节点），位于背部偏上。

### 4.3 受击白闪与引信闪烁
CharacterVisual.PlayFlash() 用 MaterialPropertyBlock 把 _BaseColor 设为白色；BomberEnemyBrain 的引信闪烁调用的也是它。替换后的材质都暴露 _BaseColor 即可。验证：对预制体调用 PlayFlash()，整身（含炸药罐）0.1 s 内变纯白再恢复。

## 五、环境材质、天空盒与主题参数

### 5.1 沙地地面材质（计费 1 次）
```text
generate_material
  prompt: "bright pale desert sand ground, fine wind ripples and a few scattered small pebbles, warm sandy orange (#D9A066), low contrast, stylized hand-painted cartoon texture, flat clean look, seamless tileable, top-down view"
  material_preset: sand
  texture_pattern: noise
  material_style: new
  size: 2048x2048
```
材质设置：URP Lit，_BaseMap 平铺 36 × 36（约 5 m 一格，沿用 SnowGround.mat 的做法），_Smoothness 0.05、_Metallic 0，_BaseColor 先保持白色；若成品偏黄或偏亮，用 _BaseColor 压回 #D9A066。

### 5.2 砂岩材质（计费 1 次）
```text
generate_material
  prompt: "warm reddish-brown sandstone rock surface (#B5703F) with visible horizontal sedimentary strata, coarse stylized facets, stylized hand-painted cartoon texture, seamless tileable"
  material_preset: stone
  texture_pattern: horizontal_lines
  material_style: weathered
  size: 1024x1024
```
用于雪崖、冰山、岩石、科研站模块的变体；替换时保留被替换材质原有的 _BaseMap 平铺值。

### 5.3 天空盒（计费 1 次）
```text
generate_skybox
  prompt: "stylized cartoon desert sky panorama, 360 degrees, bright hazy warm sand-colored horizon (#E8B87A) blending into a pale warm cream zenith, low saturation, thin drifting dust haze, a pale sun low on the horizon slightly to one side, faint distant silhouettes of half-buried sandstone ruins and broken spires along the horizon, hand-painted look, no text, no characters, no birds, no lens flare"
  provider: auto
  scene_mode: distant
  nadir_correction: soft
  high_res: false
```
导入为经纬度全景天空材质，与现有 PolarAuroraSky.mat 同一个 Panoramic 着色器，只换 _MainTex；交给 MapTheme.skyboxMaterial，不直接改场景。太阳方位要与主光一致，不一致时旋转天空材质的 _Rotation 对齐。

### 5.4 可直接填入 MapTheme 的环境参数
| 字段 | 建议值 | 说明 |
|---|---|---|
| groundMaterial | Mat_RedSand_Ground | — |
| skyboxMaterial | Sky_RedSand_Ruins | — |
| fogEnabled | true | — |
| fogMode | Linear | 备选保持 ExponentialSquared、fogDensity 0.006 |
| fogColor | #E8B87A | 与天空地平线同色 |
| fogStartDistance / fogEndDistance | 40 / 240 | 80 m 处的崖体仍清晰、带薄雾 |
| sunColor | #FFE2B8 | 暖白，替换现有的冷蓝 |
| sunIntensity | 1.4 | 现有 1.3，沙地偏亮，略提 |
| sunEuler | (48, −35, 0) | 仰角 48°、斜射 |
| ambientSkyColor | #E8B87A | 环境光取雾色，阴影偏暖不发蓝 |
| ambientIntensity | 1.0 | 现有 2.0 配亮天空会过曝 |
| volumeProfile | 现有 P0Volume | ACES + Bloom 保留；沙地若偏暗，曝光 +0.2 |
颜色填法：Inspector 直接填十六进制；脚本赋值用 ColorUtility.TryParseHtmlString(...) 后取 .linear（线性色彩空间）。常用线性值：雾 #E8B87A → (0.807, 0.479, 0.195)；主光 #FFE2B8 → (1.000, 0.760, 0.479)；地面 #D9A066 → (0.694, 0.352, 0.133)；砂岩 #B5703F → (0.462, 0.162, 0.050)；琥珀 #FFB13B → (1.000, 0.440, 0.044)。

### 5.5 现有场景件如何换装（不改原件）
做法统一：在 Assets/Game/Arena/RedSand/ 下为每个原件建预制体变体，只覆写渲染器的材质数组，再由 MapTheme 的预制体数组指向变体；原雪崖、冰山、松树、科研站模块及其材质一律不动。
| 原件 | 变体 | 材质替换 | 附加处理 |
|---|---|---|---|
| SnowCliff（雪崖） | Cliff_Sandstone | snow / Snow_cliff / FBX_snow 2 → Mat_Sandstone；Ice / Snow_rocks / Snow_mountain → Mat_Sandstone_Dark（#8A5430，同一张贴图换色） | 无，仍作围合岩壁 |
| Iceberg / WinterStone / SnowRock | Ruins_BuriedBlock / Rock_Sandstone | 同上；Iceberg_A/Materials 里的 Ice、snow 用的是自定义冰着色器（无 _BaseColor），不要复制，直接新建 URP Lit 材质 | 冰山变体下沉 15% 并在底部加一个压扁的沙色球体（#D9A066）做"半埋" |
| SnowPine（雪松） | Tree_Dead | Bark → #6E5540；Leaves1 → 枯褐 #7A5A3A；关闭 White（积雪）渲染器 | treeCount 45 → 30 |
| ResearchModule / Station_*（科研站模块） | Landmark_SandstoneRuins | 主体材质 → Mat_Sandstone | 关闭或调暗自发光（琥珀只留给需要注意的东西），保留模块自带的开关动画 |
| Crate_A / Crate_White | Crate_Weathered | 保留箱体贴图，_BaseColor 乘风化木 #9C7B55 | — |
| 砖墙类掩体 | BrickWall_RedSand | _BaseColor 乘砖墙 #A8663F | — |
| 爆炸桶 | 保持原样 | — | 红色 = 危险的通用读法 |

## 六、入口（程序化，琥珀 #FFB13B，0 积分）
| 要素 | 规格 |
|---|---|
| 底座环 | Torus，外径 4.0 m、管径 0.25 m，砂岩深色 #8A5430，URP Lit |
| 底座盘 | 圆盘 Ø3.0 m，URP Unlit 自发光琥珀，贴一张脚本生成的 64 × 64 径向渐变贴图，缓慢旋转 |
| 光柱 | 两层叠加混合圆柱，高 20 m：外层半径 1.2 m（不透明度 0.25）、内层半径 0.8 m（0.4），上下渐隐，反向各转 ±15°/s；URP Unlit（可复用项目现有 FxMaterials.Unlit），不投影、无碰撞 |
| 粒子 | URP 粒子系统：最多 80 个、每秒 40 个、寿命 3 s，在半径 1.5 m 的柱体内以 2～4 m/s 上升，尺寸 0.08～0.18 m，琥珀无光照叠加 |
| 点光 | 琥珀 #FFB13B，范围 12 m，强度 4，不投影，位于 y = 2.5 m |
| 触发 | 主理人修订：水平距离 ≤ 2.5 m（沿用工程实现） |
| 出现 | 在 ExitOpen 阶段从地面升起 1.2 m（0.6 s）并闪一下 |

可读性约束：60 m 外可见（20 m 光柱高出掩体与崖体）；琥珀只用于入口、Boss 眼、砂眼瞳；三重编码（环形底座 + 光柱 + HUD 文字）；不与掩体重叠（出现位置周围 5 m 登记进 ArenaBuilder 占用区，需要工程暴露登记接口）；光柱与粒子无碰撞、不投影。

## 七、生成顺序、验证点与重试策略

### 7.1 顺序与验证点
| 步 | 内容 | 计费 | 验证什么 | 不通过时 |
|---|---|---|---|---|
| 0 | Humanoid 探针：复制 Character_Hazmat.fbx，副本导入设置改 Humanoid | 0 | 自动映射成功；7 段动画能以 Humanoid 方式播放；建 Humanoid 版 TSK 控制器 | 路径 2（custom 复刻 TSK 骨架）；仍失败则停止（主理人修订 R6） |
| 0′ | 主题预览：平色材质临时替换地面 / 岩体 + 第五节雾光参数 | 0 | 配色与"换图感"截图 | 调色后再继续 |
| 1 | 蜂群生成 | 1 | A-pose、四肢与躯干分离、无武器无底座、绯红头巾 + 炭黑 + 骨白、无黄 / 沙色 | 重试 1 次 |
| 2 | 蜂群绑骨 | 1 | Avatar 有效 Humanoid、脚底 0.05～0.22 m、身高 1.8 m、贴图已回挂 | 改 bone_template: human 重绑 1 次 |
| 3 | 蜂群导入、组装预制体、进场景 | 0 | 7 状态驱动、受击白闪、死亡、攻击；scale 0.8 下的剪影 | — |
| 4～6 | 地面材质、砂岩材质、天空盒（可与模型生成并行提交） | 3 | 色值达标、平铺无重复感、地平线与雾融合 | 机动预留 1 次；仍失败则用平色兜底 |
| 7 | 砂眼程序化 | 0 | 尺寸、悬浮、瞳孔发光、白闪、死亡 | — |
| 8 | 自爆换色 | 0 | 配色、白闪、引信闪烁 | — |
| 9 | 重装生成 + 绑骨 | 2 | 盾牌是否与躯干粘连，其余同蜂群 | 第 2.5 节取舍 |
| 10 | Boss 生成 + 绑骨 | 2 | 2.0 倍缩放下的剪影、琥珀眼与裂纹、骨白饰边、近景质量 | 重试 1 次 |
| 11 | 入口参数 | 0 | 60 m 可见、三重编码、不挡枪线 | 调参 |
| 12 | 整图验收 | 0 | 换图感、6 只同屏、全场景色板审计 | — |

### 7.2 重试策略
每个模型最多重试 2 次（1 次计入该模型预留，第 2 次动用机动预留）；失败不计费。通过与否看剪影与可绑骨性，不看贴图细节。先微调提示词再换路径。若文本生成两次都偏离，改走"概念设定图 → 图生 3D"（generate_image + image_to_model，2 次，动用机动预留并放弃一条材质重试）。同一模型保留最好的一版。

### 7.3 占位方案（全部 0 积分）
蜂群 / 重装 / Boss：Enemy_Hazmat 套用换色材质，分别缩放 0.8 / 1.3 / 2.0；砂眼：程序化版本即最终资产；自爆：换色即最终资产；地面 / 砂岩：平色 URP Lit #D9A066 / #B5703F；天空盒：相机背景纯色 #E8B87A；入口：程序化版本即最终资产。

## 八、待确认项（已由主理人在执行提示词第 2、3 节裁定）
1 砂眼悬浮：球心离地 1.2 m。2 砂眼白闪对比：靠深色石带与碎石环反白 + 命中闪光。3 砂眼无 Animator 的受击：改用 CharacterVisual 容错 + 空 Animator（主理人修订 R1）。4 Boss 眼与裂纹发光：眼睛程序化琥珀发光球，裂纹只用贴图色块。5 重装盾牌：随模型生成，粘连时退到程序化铁盾。6 自爆炸药罐：加。7 自爆换色基座：Enemy_Hazmat。8 入口位置：沿用工程默认 (0, 0, 12)。9 入口发光：琥珀自发光 + Bloom。10 天空盒：Flare 2K。11 植被：枯树 30 棵。12 雾：线性 40～240 m。13 平台：PC，不做 LOD。14 换装方式：预制体变体 + MapTheme。15 命名：Assets/Art/M02_RedSand/ 与五个预制体名。16 缩放：Swarm 0.8、Heavy 1.3、Bomber 0.95（主理人修订 R3）、Ranged 1.0、Boss 2.0。

---

**落盘注记（主理人修订 R7）**：ART-001 的熔岩主题部分已被本规格取代，管线与可读性约束继续有效。
