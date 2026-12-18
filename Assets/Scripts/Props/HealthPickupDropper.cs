using RogueTPS.Enemies;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// 挂在敌人预制体上：订阅自身 EnemyHealth.Died，按概率在敌人死亡位置掉落血包，
    /// 并保证每击杀 guaranteedEveryKills 个敌人至少掉 1 个（保底计数是全局的，跨所有带这个组件的敌人，掉落后清零）。
    /// dropChance 默认 1：用户要求每次击杀必掉；调回 0~1 之间即可恢复"概率 + 保底"。
    /// </summary>
    [RequireComponent(typeof(EnemyHealth))]
    public sealed class HealthPickupDropper : MonoBehaviour
    {
        [SerializeField] private GameObject healthPickupPrefab;
        [SerializeField, Range(0f, 1f)] private float dropChance = 1f;
        [SerializeField] private int guaranteedEveryKills = 20;

        private EnemyHealth _health;
        private bool _warnedMissingPrefab;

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
            PropStats.KillsSinceLastDrop++;

            int kills = PropStats.KillsSinceLastDrop;
            bool pity = HealthDropRule.IsGuaranteed(kills, guaranteedEveryKills);
            if (!HealthDropRule.ShouldDrop(kills, dropChance, guaranteedEveryKills, Random.value)) return;
            if (!SpawnPickup()) return; // 生成失败时不清零保底计数，下一次击杀继续尝试

            PropStats.KillsSinceLastDrop = 0;
            PropStats.HealthPickupsDropped++;
            if (pity) PropStats.PityDrops++;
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
