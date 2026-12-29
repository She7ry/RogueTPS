using RogueTPS.Enemies;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// 挂在敌人预制体上：订阅自身 EnemyHealth.Died，按概率在敌人死亡位置掉落血包，
    /// 并保证每击杀 guaranteedEveryKills 个敌人至少掉 1 个（保底计数是全局的，跨所有带这个组件的敌人，掉落后清零）。
    /// 默认 0.20 / 8；Boss 走 ForceAlwaysDrop() 运行时必掉。
    /// </summary>
    [RequireComponent(typeof(EnemyHealth))]
    public sealed class HealthPickupDropper : MonoBehaviour
    {
        [SerializeField] private GameObject healthPickupPrefab;

        [Tooltip("每次击杀掉落血包的概率（0~1）。0.20 = 期望 5 杀 1 掉。")]
        [SerializeField, Range(0f, 1f)] private float dropChance = 0.2f;

        [Tooltip("保底：连续这么多只敌人没掉血包时，下一只必掉。<= 0 表示关闭保底。")]
        [SerializeField] private int guaranteedEveryKills = 8;

        private EnemyHealth _health;
        private bool _warnedMissingPrefab;
        private bool _suppressed;
        private bool _forceAlwaysDrop;

        /// <summary>
        /// 精英怪用：停用普通血包掉落与保底计数（改由独立「高纯度血包」发放，避免治疗叠加与挤占普通保底）。
        /// 仍保留击杀统计 PropStats.EnemyKills。
        /// </summary>
        public void Suppress()
        {
            _suppressed = true;
        }

        private void Awake()
        {
            _health = GetComponent<EnemyHealth>();
            if (_health == null)
            {
                Debug.LogWarning($"{nameof(HealthPickupDropper)}: {name} 上没有 EnemyHealth，掉落不会生效。", this);
                enabled = false;
                return;
            }
            _health.Died += OnEnemyDied;
        }

        private void OnDestroy()
        {
            if (_health != null) _health.Died -= OnEnemyDied;
        }

        private void OnEnemyDied(EnemyHealth enemy)
        {
            PropStats.EnemyKills++;
            if (_suppressed) return;
            PropStats.KillsSinceLastDrop++;

            int kills = PropStats.KillsSinceLastDrop;
            bool pity = HealthDropRule.IsGuaranteed(kills, guaranteedEveryKills);
            float effectiveChance = _forceAlwaysDrop
                ? 1f
                : Mathf.Clamp01(dropChance * RogueTPS.Progression.RunModifiers.HealthDropChanceMultiplier);
            if (!HealthDropRule.ShouldDrop(kills, effectiveChance, guaranteedEveryKills, Random.value)) return;
            if (!SpawnPickup()) return; // 生成失败时不清零保底计数，下一次击杀继续尝试

            PropStats.KillsSinceLastDrop = 0;
            PropStats.HealthPickupsDropped++;
            if (pity) PropStats.PityDrops++;
        }

        /// <summary>这只敌人本次必掉血包（Boss 用：Boss 和普通敌人共用预制体，只能运行时覆盖这一只）。</summary>
        public void ForceAlwaysDrop()
        {
            _forceAlwaysDrop = true;
            dropChance = 1f;
        }

        private bool SpawnPickup()
        {
            if (healthPickupPrefab == null)
            {
                if (!_warnedMissingPrefab)
                {
                    _warnedMissingPrefab = true;
                    Debug.LogWarning($"{nameof(HealthPickupDropper)}: {name} 没有配 healthPickupPrefab，血包不会掉落。", this);
                }
                return false;
            }

            GameObject go = Instantiate(healthPickupPrefab, transform.position, healthPickupPrefab.transform.rotation);
            go.name = healthPickupPrefab.name;

            // 血包预制体上没挂 HealthPickup 时补一个用默认数值的组件，拾取逻辑才不会失效。
            if (go.GetComponent<HealthPickup>() == null) go.AddComponent<HealthPickup>();
            return true;
        }
    }
}
