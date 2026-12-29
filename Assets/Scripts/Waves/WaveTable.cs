using System.Collections.Generic;
using RogueTPS.Enemies;
using UnityEngine;

namespace RogueTPS.Waves
{
    /// <summary>
    /// 波次配表：每一波各类敌人出几只、每类敌人的血量 / 速度 / 缩放、每几波出一个 Boss。
    /// WaveSpawner 没指定资产时用代码里的默认表（CreateDefault），要调数值就建一个资产拖上去。
    /// </summary>
    [CreateAssetMenu(menuName = "RogueTPS/Wave Table", fileName = "WaveTable")]
    public sealed class WaveTable : ScriptableObject
    {
        [SerializeField] private List<WaveRow> rows = CreateDefaultRows();
        [SerializeField] private List<EnemyTypeConfig> types = CreateDefaultTypes();

        [Tooltip("每几波出一只 Boss。0 = 不出 Boss。")]
        [SerializeField] private int bossEveryWaves = 5;

        [Tooltip("超出配表最后一行的波次：沿用最后一行，每多一波给蜂群加这么多只。")]
        [SerializeField] private int endlessSwarmPerWave = 1;

        [Tooltip("从第几波起，刷出的敌人体型额外放大 waveScaleMultiplier 倍。0 = 关闭。")]
        [SerializeField] private int waveScaleFromWave = 3;

        [Tooltip("waveScaleFromWave 及以后的波次固定乘一次这个倍率，不随波次累乘。")]
        [SerializeField] private float waveScaleMultiplier = 1.2f;

        [Tooltip("Boss 是否也跟着乘 waveScaleMultiplier。关掉时 Boss 只用自己 types 里的 scale。")]
        [SerializeField] private bool bossFollowsWaveScale = true;

        public int BossEveryWaves => bossEveryWaves;
        public int EndlessSwarmPerWave => endlessSwarmPerWave;
        public int WaveScaleFromWave => waveScaleFromWave;
        public float WaveScaleMultiplier => waveScaleMultiplier;
        public bool BossFollowsWaveScale => bossFollowsWaveScale;
        public int RowCount => rows != null ? rows.Count : 0;

        /// <summary>建一份代码默认表（不是磁盘上的资产）。</summary>
        public static WaveTable CreateDefault()
        {
            var table = CreateInstance<WaveTable>();
            table.hideFlags = HideFlags.DontSave;
            return table;
        }

        /// <summary>这一波是不是 Boss 波。</summary>
        public bool IsBossWave(int wave)
        {
            return bossEveryWaves > 0 && wave > 0 && wave % bossEveryWaves == 0;
        }

        /// <summary>
        /// 取这一波的配置行：正好命中就返回那一行；在两行之间取最近的前一行；
        /// 超出最后一行时沿用最后一行，并每多一波给蜂群加 endlessSwarmPerWave 只。返回的是副本，不会改资产。
        /// </summary>
        public WaveRow GetRow(int wave)
        {
            WaveRow first = null;
            WaveRow earlier = null;
            WaveRow last = null;
            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    WaveRow row = rows[i];
                    if (row == null) continue;
                    if (first == null || row.wave < first.wave) first = row;
                    if (last == null || row.wave > last.wave) last = row;
                    if (row.wave == wave) return row;
                    if (row.wave < wave && (earlier == null || row.wave > earlier.wave)) earlier = row;
                }
            }

            if (earlier == null) return first; // 配表为空，或波次在第一行之前：给第一行（可能为 null）
            if (last == null || earlier.wave != last.wave) return earlier;

            int wavesPast = Mathf.Max(0, wave - last.wave);
            WaveRow endless = last.Clone(wave);
            // F5：无尽尾段蜂群仍按 endlessSwarmPerWave 增长，但设单波软上限 60；
            // 重装 / 远程 / 自爆每多 2 波各 +1（上限各 20），避免后期全场只有蜜蜂。
            int swarmExtra = wavesPast * Mathf.Max(0, endlessSwarmPerWave);
            int swarmTarget = Mathf.Min(EndlessSwarmSoftCap, last.swarm + swarmExtra);
            endless.swarm = Mathf.Max(last.swarm, swarmTarget);

            int otherExtra = wavesPast / 2;
            if (otherExtra > 0)
            {
                endless.heavy = Mathf.Min(EndlessOtherSoftCap, last.heavy + otherExtra);
                endless.ranged = Mathf.Min(EndlessOtherSoftCap, last.ranged + otherExtra);
                endless.bomber = Mathf.Min(EndlessOtherSoftCap, last.bomber + otherExtra);
            }
            return endless;
        }

        /// <summary>无尽尾段单波蜂群软上限（性能与同屏压力红线）。</summary>
        public const int EndlessSwarmSoftCap = 60;
        /// <summary>无尽尾段单波重装 / 远程 / 自爆各自软上限。</summary>
        public const int EndlessOtherSoftCap = 20;

        /// <summary>取某一类敌人的生成参数；配表里没配这一类时返回 null（刷怪器按默认参数处理）。</summary>
        public EnemyTypeConfig GetType(EnemyKind kind)
        {
            if (types == null) return null;
            for (int i = 0; i < types.Count; i++)
            {
                EnemyTypeConfig config = types[i];
                if (config != null && config.kind == kind) return config;
            }
            return null;
        }

        /// <summary>这一波某类敌人实际使用的体型缩放（生成时乘到预制体根节点上）。</summary>
        public float GetSpawnScale(EnemyKind kind, int wave)
        {
            EnemyTypeConfig config = GetType(kind);
            float scale = config != null && config.scale > 0f ? config.scale : 1f;

            // 第 waveScaleFromWave 波起固定放大一次，不随波次累乘；Boss 可单独不跟。
            bool enlarged = waveScaleFromWave > 0 && wave >= waveScaleFromWave && waveScaleMultiplier > 0f;
            if (enlarged && (kind != EnemyKind.Boss || bossFollowsWaveScale)) scale *= waveScaleMultiplier;
            return scale;
        }

        private static List<WaveRow> CreateDefaultRows()
        {
            return new List<WaveRow>
            {
                new WaveRow { wave = 1, swarm = 4 },
                new WaveRow { wave = 2, swarm = 4, heavy = 1 },
                new WaveRow { wave = 3, swarm = 4, ranged = 2 }, // 远程从第 3 波开始
                new WaveRow { wave = 4, swarm = 4, heavy = 1, ranged = 1, bomber = 2 },
                new WaveRow { wave = 5, swarm = 3, ranged = 1 }, // Boss 波：Boss 之外只配少量杂兵
                new WaveRow { wave = 6, swarm = 5, heavy = 2, ranged = 2, bomber = 1 },
                new WaveRow { wave = 7, swarm = 6, heavy = 2, ranged = 2, bomber = 2 },
                new WaveRow { wave = 8, swarm = 6, heavy = 3, ranged = 3, bomber = 2 },
                new WaveRow { wave = 9, swarm = 7, heavy = 3, ranged = 3, bomber = 3 },
                new WaveRow { wave = 10, swarm = 4, heavy = 1, ranged = 2, bomber = 1 } // Boss 波
            };
        }

        private static List<EnemyTypeConfig> CreateDefaultTypes()
        {
            return new List<EnemyTypeConfig>
            {
                new EnemyTypeConfig
                {
                    kind = EnemyKind.Swarm, healthScale = 0.5f, healthPerWave = 3f,
                    moveSpeed = 4.6f, speedPerWave = 0.1f, maxSpeed = 6.2f,
                    scale = 0.8f, knockbackScale = 1f, attackDamageScale = 0.75f
                },
                new EnemyTypeConfig
                {
                    kind = EnemyKind.Heavy, healthScale = 3f, healthPerWave = 12f,
                    moveSpeed = 2.2f, speedPerWave = 0.05f, maxSpeed = 3.2f,
                    scale = 1.3f, knockbackScale = 0.5f, attackDamageScale = 1.5f
                },
                new EnemyTypeConfig
                {
                    kind = EnemyKind.Ranged, healthScale = 0.75f, healthPerWave = 4f,
                    moveSpeed = 3f, speedPerWave = 0.05f, maxSpeed = 4f,
                    scale = 1f, knockbackScale = 1f, attackDamageScale = 1f
                },
                new EnemyTypeConfig
                {
                    kind = EnemyKind.Bomber, healthScale = 0.6f, healthPerWave = 3f,
                    moveSpeed = 4.2f, speedPerWave = 0.1f, maxSpeed = 5.8f,
                    scale = 0.95f, knockbackScale = 1f, attackDamageScale = 1f
                },
                new EnemyTypeConfig
                {
                    kind = EnemyKind.Boss, healthScale = 12f, healthPerWave = 40f,
                    moveSpeed = 2.6f, speedPerWave = 0.05f, maxSpeed = 3.4f,
                    scale = 1.9f, knockbackScale = 0.2f, attackDamageScale = 2.5f
                }
            };
        }
    }
}
