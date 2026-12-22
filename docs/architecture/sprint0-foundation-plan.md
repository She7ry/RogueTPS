# 附件 B：冲刺 0 实施方案全文（RTPS-ENG-002，程基岩；执行时合并第 3 节 R1～R8）

两个先于方案的事实：
1. 血包"概率 + 保底"机制已经存在：HealthDropRule.ShouldDrop(kills, dropChance, guaranteedEveryKills, random01) 与 PropStats.KillsSinceLastDrop 已实现完整。冲刺 0 的 C 项只需改默认值并同步预制体。两个敌人预制体里序列化了 dropChance: 1、guaranteedEveryKills: 20，只改脚本默认值不会生效，必须同步改预制体。
2. 当前叠加方式是"逐项相乘"：GameDirector.ApplyUpgrade 对 PlayerWeapon.Damage *= 1 + value，两张 +25% 实际为 ×1.5625。新模型改为"比例累加后乘一次"（两张为 ×1.5），这是可感知的数值变化。

## 一、数值模型设计

### 1.1 四层结构与公式（已按 R2 修订）

```
有效值(比例型) = 基础值(WeaponDefinition)
               × (1 + Σ通用比例)
               × (1 + Σ专有比例[当前武器类型])
               × 条件倍率(ConditionalBuffs，仅 Damage / FireRate)

有效值(绝对型) = 钳制( 玩家固有基线(预制体) + Σ通用绝对值 + Σ专有绝对值[当前武器类型] )
```

| 属性 | 来源（基础） | 修正类型 | 钳制 | 条件倍率 |
|---|---|---|---|---|
| Damage | WeaponDefinition.Damage | 比例 | ≥ 0 | ×ConditionalBuffs.DamageMultiplier |
| FireRate | WeaponDefinition.FireRate | 比例 | ≥ 0.1 | ×ConditionalBuffs.FireRateMultiplier |
| Range | WeaponDefinition.Range | 比例（预留） | ≥ 0.5 | — |
| SpreadDegrees | WeaponDefinition.SpreadDegrees | 比例，可为负（预留） | ≥ 0 | — |
| KnockbackImpulse | WeaponDefinition.KnockbackImpulse | 比例（预留） | ≥ 0 | — |
| CritChance | PlayerWeapon 序列化 critChance（0.1） | 绝对 | Clamp01 | — |
| Multishot | PlayerWeapon 序列化 multishot（1） | 绝对（整数） | ≥ 1 | — |
| LifeOnKill | PlayerWeapon 序列化 lifeOnKill（0） | 绝对 | ≥ 0 | — |
| CritMultiplier | PlayerWeapon 序列化（2） | 暂不可修正 | — | — |

说明：前 5 项随武器卡整体替换；后 3 项是玩家固有基线，换枪不动。条件倍率放在最后一级。

### 1.2 公式示例（AK 基础 20 / 6）

```
选「火力强化 +25%」(通用)           → EffectiveDamage = 20 × 1.25                 = 25.0
再选「火力强化 +25%」                → EffectiveDamage = 20 × (1 + 0.25 + 0.25)    = 30.0
换到 SMG(12 / 11)                    → EffectiveDamage = 12 × 1.5 = 18；EffectiveFireRate = 11
选「步枪专有 伤害 +60%」             → 存入 Exclusive[Rifle]（R1：AK 与 SMG 同属步枪）；当前 SMG = 12 × 1.5 × 1.6 = 28.8（R2）
换到 AK（同类）                      → 20 × 1.5 × 1.6 = 48.0（同类专有直接生效）
换到 Pistol(24 / 5)                  → 24 × 1.5 = 36.0（专有休眠，不丢失）
换回 SMG                             → 28.8（专有恢复）
低血 + 背水一战(+40%)                → SMG：28.8 × 1.4 = 40.32；Pistol：36.0 × 1.4 = 50.4
「致命瞄准 +15%」(通用绝对)          → EffectiveCritChance = Clamp01(0.1 + 0.15) = 0.25，换枪后仍 0.25
```

### 1.3 命名与落点

新增（全部在 Assets/Scripts/Upgrades/）：

```csharp
public enum WeaponType { Undefined = 0, Rifle, Pistol, Shotgun, Melee, Sniper, Explosive } // R1：设计定稿 6 类
public enum UpgradeScope { General, Exclusive }

/// 一条增益对武器数值的修正；同类修正通过 Add 累加，不逐项相乘。
public sealed class WeaponModifiers
{
    public float DamageAdd;        // 比例：0.25 = +25%
    public float FireRateAdd;      // 比例
    public float RangeAdd;         // 比例（预留）
    public float SpreadAdd;        // 比例，可为负（预留）
    public float KnockbackAdd;     // 比例（预留）
    public float CritChanceAdd;    // 绝对
    public int   MultishotAdd;     // 绝对
    public float LifeOnKillAdd;    // 绝对

    public static bool TryFromEffect(UpgradeEffect effect, float value, out WeaponModifiers result);
    public void Add(WeaponModifiers other);
    public void Clear();
}

/// 纯 C# 数值模型（不依赖 MonoBehaviour，可用 Bridge Execute 直接验证）。
public sealed class WeaponStatModel
{
    public WeaponDefinition Base { get; }
    public WeaponType CurrentType { get; private set; }
    public WeaponModifiers General { get; }
    public IReadOnlyDictionary<WeaponType, WeaponModifiers> Exclusive { get; }

    public void SetIntrinsic(float critChance, int multishot, float lifeOnKill);
    public void ApplyBase(WeaponDefinition weapon);
    public void AddGeneral(WeaponModifiers modifier);
    public void AddExclusive(WeaponType type, WeaponModifiers modifier);
    public bool HasExclusive(WeaponType type);

    // R2：比例型 = Base × (1 + g) × (1 + e?)；绝对型 = 钳制(intrinsic + g + e?)
    public float Damage { get; }
    public float FireRate { get; }
    public float Range { get; }
    public float SpreadDegrees { get; }
    public float KnockbackImpulse { get; }
    public float CritChance { get; }
    public int   Multishot { get; }
    public float LifeOnKill { get; }
}
```

- 专有修正存储：Dictionary<WeaponType, WeaponModifiers>。内部缓存 _exclusiveCurrent（当前类型的引用，无则 null），在 ApplyBase 与 AddExclusive(当前类型) 时刷新。
- 枚举可追加的保证：代码里不出现任何 switch (WeaponType)、不用 Enum.GetValues().Length 定数组长度、不依赖枚举整数值。
- PlayerWeapon 新增：

```csharp
public WeaponType CurrentWeaponType { get; }
public void ApplyBase(WeaponDefinition weapon);
public void AddGeneralModifier(WeaponModifiers m);
public void AddExclusiveModifier(WeaponType type, WeaponModifiers m);
public bool HasExclusiveModifier(WeaponType type);
public void BindConditional(ConditionalBuffs source);

public float EffectiveDamage           => _stats.Damage * ConditionalDamageMultiplier;
public float EffectiveFireRate         => Mathf.Max(0.1f, _stats.FireRate * ConditionalFireRateMultiplier);
public float EffectiveCritChance       => _stats.CritChance;
public int   EffectiveMultishot        => _stats.Multishot;
public float EffectiveLifeOnKill       => _stats.LifeOnKill;
public float EffectiveRange            => _stats.Range;
public float EffectiveSpreadDegrees    => _stats.SpreadDegrees;
public float EffectiveKnockbackImpulse => _stats.KnockbackImpulse;
```

- 现有 Damage / FireRate / Range / SpreadDegrees / KnockbackImpulse / CritChance / Multishot / LifeOnKill 属性在迁移期保留为"基础值读写"包装，收尾步骤删除 setter。
- Awake 里用序列化字段构造一个无名 WeaponDefinition 作为回退基线，并 SetIntrinsic(critChance, multishot, lifeOnKill)；GameDirector.SpawnPlayer 随后 ApplyBase(WeaponCatalog.Find(CurrentWeaponName))。Player.prefab 序列化值（20 / 6 / 90 / 1.2 / 0.1 / 2 / 1 / 0）与 WeaponCatalog 的 AK 行一致，此步数值零变化。

### 1.4 与 ConditionalBuffs 的叠放顺序（依赖反转）

```csharp
// ConditionalBuffs：Apply() 只更新 IsLowHealthActive，不再写武器
public float DamageMultiplier   => IsLowHealthActive ? 1f + LowHealthDamageBonus : 1f;
public float FireRateMultiplier => IsKillFrenzyActive ? 1f + KillFrenzyBonus : 1f;

// PlayerWeapon：有效值在读取时拉取
private float ConditionalDamageMultiplier   => _conditional != null ? _conditional.DamageMultiplier : 1f;
private float ConditionalFireRateMultiplier => _conditional != null ? _conditional.FireRateMultiplier : 1f;
```

DamageBonusMultiplier / FireRateBonusMultiplier 保留为只读兼容 getter，setter 删除。

### 1.5 换枪后 Buff 保留规则（D2 已确认）

通用永久保留；专有按类型保留、换枪不丢失、换回恢复；条件型视为通用；武器卡整体替换 5 项基础值。

## 二、接口设计

### 2.1 IDamageable（新文件 Assets/Scripts/Combat/IDamageable.cs）

```csharp
namespace RogueTPS.Combat
{
    public interface IDamageable
    {
        bool IsDead { get; }
        /// 已死亡或 amount <= 0 时返回 0 且不触发任何事件。
        float TakeDamage(float amount, Vector3 hitPoint);
    }
}
```

- EnemyHealth : MonoBehaviour, IDamageable：TakeDamage(float, Vector3) 返回 min(amount, 受击前 Health)；新增 event Action<EnemyHealth, float> Damaged。
- PlayerHealth : MonoBehaviour, IDamageable：新增 TakeDamage(float, Vector3) 返回 float；原 TakeDamage(float) 保留为一行包装。
- ExplosiveBarrel : MonoBehaviour, IDamageable：IsDead => _exploded；TakeDamage(float, Vector3) 转调现有逻辑；原 TakeDamage(float) 迁移期保留。

### 2.2 AreaDamage（新文件 Assets/Scripts/Combat/AreaDamage.cs）

```csharp
public enum DamageTarget { Enemies, Player, All }

public static class AreaDamage
{
    public static int Apply(Vector3 center, float radius, float damage, DamageTarget target,
                            IDamageable exclude = null, bool horizontalOnly = false);
    public static int Apply(Vector3 center, float radius, float damage, LayerMask layerMask,
                            IDamageable exclude = null, bool horizontalOnly = false);
}
```

语义：OverlapSphere(center, radius, mask, QueryTriggerInteraction.Ignore)，逐个 GetComponentInParent<IDamageable>()，用复用 List 去重。Enemies → "Enemy" 层，Player → "Player" 层；层名不存在时掩码为 0，首次调用 LogWarning。

迁移后调用方：
- ExplosiveBarrel.Explode：PropStats.EnemiesDamagedByExplosions += AreaDamage.Apply(center, explosionRadius, explosionDamage, DamageTarget.Enemies)；删除 DamageEnemies、_hitBuffer、序列化字段 enemyMask。
- BomberEnemyBrain.Explode：AreaDamage.Apply(transform.position, explosionRadius, explosionDamage, DamageTarget.Player, exclude: Health, horizontalOnly: true)。

### 2.3 PlayerWeapon.Fire 命中路由（含 R3）

```csharp
IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
if (target != null && !target.IsDead)
{
    bool isEnemy = target is EnemyHealth;
    float perTarget = (isEnemy && PerTargetDamageMultiplier != null) ? PerTargetDamageMultiplier((EnemyHealth)target) : 1f; // R3
    bool crit = isEnemy && Random.value < EffectiveCritChance;
    float shotDamage = EffectiveDamage * perTarget;
    float dealt = crit ? shotDamage * critMultiplier : shotDamage;
    target.TakeDamage(dealt, hit.point);
    bool killed = target.IsDead;

    if (isEnemy)
    {
        DamageText.Spawn(hit.point + Vector3.up * 0.35f, dealt, crit);
        var controller = hit.collider.GetComponentInParent<EnemyController>();
        if (controller != null) controller.ApplyKnockback(dir * EffectiveKnockbackImpulse);
        if (killed)
        {
            if (EffectiveLifeOnKill > 0f && _health != null) _health.Heal(EffectiveLifeOnKill);
            EnemyKilled?.Invoke();
        }
    }
}
```

预埋事件：public event Action ShotFired; 与 public event Action<IDamageable, float, bool> ShotHit;

### 2.4 WaveSpawner

```csharp
public bool Register(EnemyHealth enemy, EnemyKind fallbackKind = EnemyKind.Swarm);
public int SpawnReinforcements(EnemyKind kind, int count);
public int GetReinforcementCount(EnemyKind kind);
```

| 问题 | 约定 |
|---|---|
| 增援是否计入 HUD 剩余数 | 是，EnemiesRemaining = Pending + Alive，Pending 为两条队列之和 |
| 是否影响清波 | 是，IsWaveCleared = _running && Pending == 0 && _alive.Count == 0 |
| 上限 | 共用 maxAlive；[SerializeField] int reinforcementAliveBonus = 0 |
| 配表计划数 | GetPlannedCount 不变；增援用 GetReinforcementCount 单独统计 |
| 生成参数 | 与配表敌人一致，把 SpawnOne() 重构为 SpawnOne(EnemyKind kind)；R6：kind == Boss 时调用 HealthPickupDropper.ForceAlwaysDrop() |
| 防卡死 | Update 开头清理 _alive 中已被销毁却未触发 Died 的条目 |
| 换波 | StartWave 清空增援队列与计数 |

## 三、分步实施方案

每步一个独立提交；回滚方式 git revert。

| 步骤 | 内容 | 改动文件 | 新增 / 修改 | 验证 |
|---|---|---|---|---|
| 0 基线 | R8：提交检查点。用 Bridge 记录基线：AK 的 8 项数值、第 1 波 Pending == 4、击杀一只蜂群所需子弹数 | 无 | — | 基线数值与 WeaponCatalog AK 行一致 |
| 1 受击接口 | 新增接口，三个类实现，不改调用方 | 新 Combat/IDamageable.cs；EnemyHealth.cs、PlayerHealth.cs、ExplosiveBarrel.cs | IDamageable；EnemyHealth.TakeDamage 改返回 float + Damaged 事件；PlayerHealth.TakeDamage(float, Vector3)；ExplosiveBarrel.IsDead / TakeDamage(float, Vector3) | 编译；射击敌人扣血、死亡、桶爆炸、玩家受伤均与基线一致 |
| 2 范围伤害工具 + 爆炸桶迁移 | 新增工具；爆炸桶改用 | 新 Combat/AreaDamage.cs；ExplosiveBarrel.cs | 删除 DamageEnemies、_hitBuffer、enemyMask | 桶爆炸：范围内每只敌人扣 60、EnemiesDamagedByExplosions 增量 == 敌人数、玩家不扣血 |
| 3 自爆迁移 | 自爆改用工具 | BomberEnemyBrain.cs | Explode 内距离判定替换为 AreaDamage.Apply(..., Player, exclude: Health, horizontalOnly: true) | 玩家水平 ≤ 4.5 m 扣 25，> 4.5 m 不扣；其它敌人不扣血 |
| 4 武器命中路由 | Fire() 只认接口；R3 预埋 PerTargetDamageMultiplier；预埋 ShotFired / ShotHit | PlayerWeapon.cs | 见二-3 | 打敌人：扣血 / 飘字 / 击退 / 击杀触发 EnemyKilled；打桶：DamageTaken 累计、30 后爆炸；打血包或墙：无伤害 |
| 5 刷怪器增援与注册 | 双队列、Register、防卡死清理 | WaveSpawner.cs | _reinforcementQueue、_reinforcements[]、reinforcementAliveBonus；SpawnOne(EnemyKind)；Pending 合并两队列；StartWave 清增援状态 | 见四 B5–B8 |
| 6 数值模型类型（纯新增） | R1：枚举 6 类并填入 14 行；R4：UpgradeDefinition 加 MaxStacks 并填上限 | 新 Upgrades/WeaponType.cs、UpgradeScope.cs、WeaponModifiers.cs、WeaponStatModel.cs；WeaponCatalog.cs、UpgradeCatalog.cs | WeaponDefinition 构造函数末尾加可选参 WeaponType weaponType = Undefined；UpgradeDefinition 加 Scope、WeaponType、MaxStacks、AppliesTo(WeaponType)，构造末尾加 UpgradeScope scope = General, WeaponType weaponType = Undefined, int maxStacks = 0，新增静态工厂 Exclusive(...) | 编译；现有 23 张卡全部 Scope == General；All.Count == 23；14 把枪类型与附件 A 第一节一致 |
| 7 数值模型接线 | 武器持有模型；导演改为路由；R5 预埋 WeaponSwapped | PlayerWeapon.cs、GameDirector.cs | PlayerWeapon：_stats、ApplyBase、AddGeneralModifier、AddExclusiveModifier、HasExclusiveModifier、CurrentWeaponType、Effective* 八个属性；Update / Fire 改读 Effective*。GameDirector：ApplyWeapon 改为 PlayerWeapon.ApplyBase(weapon)；ApplyUpgrade 的 5 个武器数值 case 合并到 ApplyWeaponStatUpgrade(upgrade)（TryFromEffect → 按 Scope 路由）；SpawnPlayer 取到 PlayerWeapon 后 ApplyBase(WeaponCatalog.Find(CurrentWeaponName)) 并 BindConditional | 见四 A1–A5、A9 |
| 8 条件倍率反转 | ConditionalBuffs 不再写武器 | ConditionalBuffs.cs、PlayerWeapon.cs、GameDirector.cs | ConditionalBuffs：DamageMultiplier / FireRateMultiplier 只读属性，Apply() 只更新 IsLowHealthActive；PlayerWeapon：BindConditional，DamageBonusMultiplier / FireRateBonusMultiplier 改只读兼容 getter | 见四 A7、A8 |
| 9 专有修正端到端 | 不改代码，仅验证；可加 GameDirector.CurrentWeaponType 只读属性供冲刺 1 发牌过滤 | （可选）GameDirector.cs | — | 见四 A6 |
| 10 血包掉落配置 | R6：0.20 / 8；预制体同步；ForceAlwaysDrop；Boss 覆盖；[Tooltip] | HealthPickupDropper.cs；Enemy_Hazmat.prefab、Enemy_Red.prefab；WaveSpawner.cs | 见 R6 | 见四 C1–C5 |
| 11 收尾 | 删除迁移期兼容层 | PlayerWeapon.cs、ExplosiveBarrel.cs | 删除 PlayerWeapon 八个基础值属性的 setter（先全局搜索确认无调用方）、ExplosiveBarrel.TakeDamage(float)；更新 XML 注释；全量回归 | 四全部通过；控制台无新增警告 |

## 四、回归验证清单

前置：GameInput.OverrideEnabled = true，OverrideMousePosition = 屏幕中心，OverrideFire 开火，OverridePick 选卡，GameDirector.ForceOfferForTest(...) 指定候选，每项前 PropStats.Reset()。卡片实例从 UpgradeCatalog.All 取。

| 编号 | 操作 | 预期结果 |
|---|---|---|
| A1 | 开局读 PlayerWeapon 八个 Effective* 与 GameDirector.CurrentWeapon | 20 / 6 / 0.1 / 1 / 0 / 90 / 1.2 / 2.5；CurrentWeaponName == "AK"；CurrentWeaponType == Rifle |
| A2 | ForceOfferForTest([火力强化]) → OverridePick = 0 | EffectiveDamage == 25；PlayerWeapon.Damage（基础）仍为 20 |
| A3 | A2 后 ForceOfferForTest([SMG 武器卡]) → 选 | CurrentWeaponName == "SMG"；EffectiveDamage == 15；EffectiveFireRate == 11 |
| A4 | 两张火力强化 | EffectiveDamage == 30 |
| A5 | 致命瞄准 → 多重射击 → 以战养战 → 换 Shotgun | EffectiveCritChance == 0.25、EffectiveMultishot == 2、EffectiveLifeOnKill == 4；换枪后三项不变；连续 8 张致命瞄准后 EffectiveCritChance == 1 |
| A6 | Bridge 构造 UpgradeDefinition.Exclusive("T", "", UpgradeEffect.Damage, 1f, Rare, WeaponType.Pistol) → 强制发出并选择（当前 AK） | 选后 EffectiveDamage 不变（20）；HasExclusiveModifier(Pistol) == true；换到 Pistol → EffectiveDamage == 48（24 × 2，无通用伤害修正时）；换回 AK → 20；再换 Pistol → 仍 48 |
| A6b（R1 连带） | 同上但绑定 WeaponType.Rifle（当前 AK） | 选后立即生效：EffectiveDamage == 40（20 × 2）；换到 SMG 仍生效 == 24（12 × 2）；换到 Pistol 休眠 == 24 |
| A7 | 火力强化 + 背水一战，把 PlayerHealth 打到 ≤ 35% | IsLowHealthActive == true；EffectiveDamage == 35（20 × 1.25 × 1.4）；回满血 → 25 |
| A8 | 击杀狂热后开火击杀一只敌人 | IsKillFrenzyActive == true；EffectiveFireRate ≈ 8.1；KillFrenzyTimeLeft 归 0 后 EffectiveFireRate == 6 |
| A9 | 换 Shotgun / Sniper | EffectiveRange / SpreadDegrees / KnockbackImpulse 等于目录对应行（35 / 4.5 / 5；160 / 0.1 / 4） |
| A10 | RerollUpgrades() | 候选不含当前武器卡，RerollsRemaining 减 1 |
| B1 | 对 EnemyHealth、PlayerHealth、ExplosiveBarrel 实例做 is IDamageable；对已死敌人调 TakeDamage | 均为 true；返回 0，Health 不变，Died / Damaged 不触发 |
| B2 | 开火打敌人 / 打桶 / 打血包 | 敌人：扣血、Damaged 触发、ShotHit 触发；桶：DamageTaken 累计，满 30 IsExploded，BarrelExplosions == 1；血包：ShotHit 不触发 |
| B3 | 桶旁放两只敌人（其中一只多碰撞体），玩家也站在范围内，引爆 | EnemiesDamagedByExplosions 增量 == 2；每只扣 60；PlayerHealth.Health 不变 |
| B4 | 自爆敌人贴近玩家引爆；另一只敌人站在范围内 | 玩家扣 25；另一只敌人血量不变；自爆者 IsDead |
| B5 | 第 1 波战斗中实例化敌人预制体（不经过刷怪器）→ Register(health)；再次 Register | 第一次 true，Alive +1、EnemiesRemaining +1；第二次 false；击杀后 -1 |
| B6 | 第 1 波开始时 SpawnReinforcements(EnemyKind.Bomber, 2) | 返回 2；Pending == 6、GetPendingCount(Bomber) == 2、GetReinforcementCount(Bomber) == 2、GetPlannedCount(Bomber) == 0；HUD "剩余敌人 6"；空位出现时先刷 Bomber |
| B7 | 击杀全部 4 只蜂群，保留 2 只自爆 | IsWaveCleared == false、CurrentPhase == Fighting；杀完自爆 → 进入 Upgrade |
| B8 | maxAlive == 6 时请求 10 只增援 | 任意帧 Alive <= 6；Pending 保留未刷出数量；SpawnReinforcements(EnemyKind.Boss, 1) 返回 0 |
| B9 | 不调用增援跑第 1 波与第 5 波 | 第 1 波 Pending == 4；第 5 波 BossAlive；与基线一致 |
| C1 | 直接调用 HealthDropRule.ShouldDrop(k, 0.20, 8, 0.999f)，k 从 1 到 8 | k < 8 时 false；k == 8 时 true；random01 == 0 时 true |
| C2 | 读取两个敌人预制体 | dropChance == 0.20、guaranteedEveryKills == 8 |
| C3 | 击杀 ≥ 8 只敌人 | HealthPickupsDropped >= 1、PityDrops >= 1；掉落后 KillsSinceLastDrop == 0 |
| C4 | 走近血包 | HealthPickupsCollected +1，PlayerHealth.Health 回 25（不超上限） |
| C5（R7） | 击杀一只 Boss | HealthPickupsDropped 至少 +1 |
| G1 | 完整跑 3 波含一次 Boss 波，R 重开 | 阶段流转 Intro → Fighting → Upgrade → Intro 正常；重开后数值回到 A1 |
| G2 | ForceOfferForTest 逐张选 23 张卡 | 无异常；控制台无新增 Warning / Error |

## 五、与策划的接口约定

| 项目 | 代码落点 | 策划定稿后要做的 |
|---|---|---|
| 武器类型枚举 | Assets/Scripts/Upgrades/WeaponType.cs；每把枪的类型写在 WeaponCatalog.All 每行最后一个构造参数 | 已由 R1 定稿填入 |
| Buff 作用范围字段 | UpgradeDefinition.Scope 与 WeaponType；数据写在 UpgradeCatalog.BuildAll()，专有卡用 UpgradeDefinition.Exclusive(...) | 只填数据。Value 语义：Damage / FireRate 为比例，CritChance / LifeOnKill 为绝对值，Multishot 为整数 |
| 换枪保留规则 | 由模型自动实现 | D2 已确认 |
| 卡片描述与 HUD 标签 | UpgradeDefinition.Description 仍是手写文本；HudController.RarityLabel 在冲刺 1 加前缀 | 冲刺 1 实现显示 |
| 机制卡事件 | PlayerHealth.Damaged(float)（已有）；EnemyHealth.Damaged(EnemyHealth, float)（步骤 1）；PlayerWeapon.ShotFired / ShotHit（步骤 4）；PerTargetDamageMultiplier（步骤 4，R3）；PlayerWeapon.EnemyKilled 与 EnemyHealth.Died；WaveSpawner.SpawnReinforcements；WeaponSwapped（步骤 7，R5） | 冲刺 2 新增 UpgradeEffect 成员与 MechanicCardRuntime 组件，只订阅事件 |
| 血包数值 | HealthPickupDropper.dropChance / guaranteedEveryKills；HealthDropRule.ShouldDrop 可离线验算 | R6：0.20 / 8，Boss 运行时必掉 |

## 六、工作量与风险

### 6.1 估时（单人，含自测）
步骤 0：0.5 h；1：1 h；2：1.5 h；3：0.5 h；4：1 h；5：2 h；6：1 h；7：3 h；8：1 h；9：1 h；10：1 h；11：2 h。合计 ≈ 15.5 h（约 2 人日）。

### 6.2 风险
1. 叠加方式变更引起数值失真——已由 D1 拍板，A4 验证。
2. 专有卡发牌规则未定——属冲刺 1，冲刺 0 不限制。
3. 接口路由误伤——Fire() 的 hitMask 已排除 Player 层；AreaDamage 一律按层过滤；爆炸桶固定打 Enemy 层。
4. Register 的外部敌人被外部直接 Destroy——步骤 5 已加已销毁条目清理。
5. 增援挤占刷怪位——maxAlive 满时增援等待；Boss 冲刺若需立即召唤，调 reinforcementAliveBonus。
6. 工作区不干净——已由 R8 检查点解决。
7. 知识边界——GetComponentInParent<IDamageable>()、Physics.OverlapSphere 为标准 API；验证全部走 PlayMode + Bridge。

## 七、待确认项
已全部由第 2 节 D1～D10 与第 3 节 R1～R8 裁定，不再开放。

## 主理人修订记录（2026-12-21，冲刺 0 执行提示词第 3 节）

| 编号 | 修订内容 | 合并位置 |
|---|---|---|
| R1 | WeaponType 枚举由占位 9 类改为设计定稿 6 类（Undefined = 0, Rifle, Pistol, Shotgun, Melee, Sniper, Explosive）；WeaponCatalog.All 的 14 行按附件 A 第一节填类型：AK、SMG → Rifle；Pistol、Revolver_Small、Revolver → Pistol；Shotgun、ShortCannon → Shotgun；Knife_1、Knife_2、Shovel → Melee；Sniper、Sniper_2 → Sniper；GrenadeLauncher、RocketLauncher → Explosive；附件 B 第五节占位表中的 AssaultRifle/SMG/Revolver/Launcher 一律按此映射 | 一-1.1、一-1.3、二-2.4、三-步骤 6、五 |
| R2 | 比例型公式改为 基础值 × (1 + Σ通用) × (1 + Σ专有[当前类型]) × 条件倍率；1.2 示例的 25.2 改为 28.8；A6 的 24（12 × 2）在"无通用伤害修正"前提下不变，若此前有火力强化则为 12 × 1.25 × 2 = 30 | 一-1.1、一-1.2、四-A6 |
| R3 | 步骤 4 追加 PlayerWeapon.PerTargetDamageMultiplier（Func<EnemyHealth, float>），在计算 shotDamage 之前调用（为 null 或目标非敌人时视为 1） | 二-2.3、三-步骤 4 |
| R4 | 步骤 6 追加 UpgradeDefinition.MaxStacks（0 = 无上限）并按附件 A 第 2.4 节上限表填入：火力强化 0、快速扳机 6、致命瞄准 6、多重射击 2、以战养战 4、急救包 0、轻装 4、背水一战 2、击杀狂热 2；武器卡 0 | 三-步骤 6 |
| R5 | 步骤 7 追加 PlayerWeapon.WeaponSwapped 事件，在 ApplyBase 末尾触发（SpawnPlayer 的初始化调用不触发，ApplyBase 增加可选参数 notifySwap） | 三-步骤 7 |
| R6 | 步骤 10 数值采用 D7（0.20 / 8），两个敌人预制体同步；HealthPickupDropper 两个字段加 [Tooltip]；新增 ForceAlwaysDrop()；WaveSpawner.SpawnOne(kind) 生成后若 kind == Boss 则调用该方法 | 二-2.4、三-步骤 10、五 |
| R7 | 回归清单追加 C5（击杀一只 Boss 后 HealthPickupsDropped 至少 +1）；C1～C4 中的 [DROP_CHANCE] / [PITY_KILLS] 替换为 0.20 / 8 | 四 |
| R8 | 步骤 0 按第 0 节 Git 协议执行检查点提交 | 三-步骤 0 |

### R1 连带修订（合并时补充）

R1 把 AK 与 SMG 归入同一类（Rifle），因此附件 B 原文里"按武器名区分专有卡"的示例与回归项必须跟着调整，否则与 6 类枚举自相矛盾：

- 一-1.2 示例：原「SMG 专有」改为「步枪专有」，存入 `Exclusive[Rifle]`；R2 的 28.8 保持不变（12 × 1.5 × 1.6）。原文"换到 AK → 25.0（专有不生效但不丢失）"在 R1 下不再成立（AK 同属步枪，专有直接生效），示例改为：换到 AK（同类）→ 20 × 1.5 × 1.6 = 48.0；换到 Pistol → 24 × 1.5 = 36.0（专有休眠、不丢失）；换回 SMG → 28.8（恢复）。原文"换到 AK → 25.0"在已有两张火力强化时应为 30.0，一并校正。
- 四-A6：原文用 `WeaponType.SMG` 作专有类型，R1 下该成员不存在，且与当前武器 AK 同类。改为绑定 `WeaponType.Pistol`（当前 AK 选后 EffectiveDamage 不变；换到 Pistol → 24 × 2 = 48；换回 AK → 20；再换 Pistol → 仍 48），并追加 A6b 验证同类专有立即生效（绑定 Rifle：AK 选后即 20 × 2 = 40；换 SMG 仍生效 12 × 2 = 24；换 Pistol 休眠为 24）。
