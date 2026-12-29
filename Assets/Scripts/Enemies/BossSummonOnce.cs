using RogueTPS.Characters;
using RogueTPS.Game;
using RogueTPS.Waves;
using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// 地图 2 Boss 的半血一次性召唤：血量首次降到一半以下时先白闪一次（咆哮），
    /// 再向刷怪器请求 3 只蜂群增援。只触发一次；召唤物走增援队列，计入剩余敌人数，必须全部死亡才清波。
    /// 由 WaveSpawner 在生成 Boss 时按地图的 bossSummonOnHalfHealth 挂载，地图 1 的 Boss 不挂。
    /// </summary>
    [RequireComponent(typeof(EnemyHealth))]
    public sealed class BossSummonOnce : MonoBehaviour
    {
        [SerializeField] private EnemyKind summonKind = EnemyKind.Swarm;
        [SerializeField] private int summonCount = 3;
        [SerializeField] private EnemyKind extraSummonKind = EnemyKind.Swarm;
        [SerializeField] private int extraSummonCount = 0;
        [SerializeField] private float healthThreshold = 0.5f;
        [SerializeField] private float roarFlashDuration = 0.3f;

        private EnemyHealth _health;
        private CharacterVisual _visual;
        private bool _summoned;

        /// <summary>按地图配置半血召唤组合（赤砂 Boss：2 蜂群 + 2 自爆怪等）。</summary>
        public void Configure(EnemyKind primaryKind, int primaryCount, EnemyKind extraKind, int extraCount)
        {
            summonKind = primaryKind;
            summonCount = Mathf.Max(0, primaryCount);
            extraSummonKind = extraKind;
            extraSummonCount = Mathf.Max(0, extraCount);
        }

        /// <summary>是否已经召唤过。</summary>
        public bool HasSummoned => _summoned;

        private void Awake()
        {
            _health = GetComponent<EnemyHealth>();
            _visual = GetComponent<CharacterVisual>();
            if (_health == null)
            {
                enabled = false;
                return;
            }
            _health.Damaged += OnDamaged;
        }

        private void OnDestroy()
        {
            if (_health != null) _health.Damaged -= OnDamaged;
        }

        private void OnDamaged(EnemyHealth enemy, float amount)
        {
            // 致命一击不召唤：Boss 已经死了，不再从尸体上刷增援。
            if (_summoned || _health == null || _health.IsDead) return;
            if (_health.MaxHealth <= 0f) return;
            if (_health.Health / _health.MaxHealth > healthThreshold) return;

            _summoned = true;

            if (_visual != null) _visual.PlayFlash(roarFlashDuration);

            WaveSpawner spawner = ResolveSpawner();
            if (spawner != null)
            {
                if (summonCount > 0) spawner.SpawnReinforcements(summonKind, summonCount);
                if (extraSummonCount > 0) spawner.SpawnReinforcements(extraSummonKind, extraSummonCount);
            }
        }

        private static WaveSpawner ResolveSpawner()
        {
            GameDirector game = GameDirector.Instance;
            if (game != null && game.Spawner != null) return game.Spawner;
            return FindObjectOfType<WaveSpawner>();
        }
    }
}
