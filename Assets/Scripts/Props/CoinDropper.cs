using RogueTPS.Enemies;
using RogueTPS.Game;
using RogueTPS.Progression;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// 挂在敌人上：订阅 EnemyHealth.Died，按敌人类型掉落晶币。
    /// 精英掉 2 枚面值 8；Boss 掉 3 枚面值 20 并额外自动入账 20；蜂群 60% 概率掉 1 枚面值 2；
    /// 重装 / 远程 / 自爆各掉 1 枚面值 5。所有面值都会乘 RunModifiers.CoinsDropMultiplier 并保持整数。
    /// </summary>
    [RequireComponent(typeof(EnemyHealth))]
    public sealed class CoinDropper : MonoBehaviour
    {
        private const float DropHeightOffset = 0.4f;
        private const float DropSpread = 0.55f;

        private EnemyHealth _health;
        private bool _dropped;

        private void Awake()
        {
            _health = GetComponent<EnemyHealth>();
            if (_health != null) _health.Died += OnEnemyDied;
        }

        private void OnDestroy()
        {
            if (_health != null) _health.Died -= OnEnemyDied;
        }

        /// <summary>确保敌人身上挂了 CoinDropper；没有 EnemyHealth 时返回 null。</summary>
        public static CoinDropper Ensure(GameObject enemy)
        {
            if (enemy == null) return null;

            CoinDropper existing = enemy.GetComponent<CoinDropper>();
            if (existing != null) return existing;
            if (enemy.GetComponent<EnemyHealth>() == null) return null;
            return enemy.AddComponent<CoinDropper>();
        }

        /// <summary>
        /// 按类型与精英 / Boss 标记直接掉落晶币（主控给挑战房独立怪等非标准敌人手调）。
        /// 位置参数为敌人死亡位置，晶币会生成在 y + 0.4 附近。
        /// </summary>
        public static void DropForKind(EnemyKind kind, Vector3 position, bool elite, bool boss)
        {
            if (boss || kind == EnemyKind.Boss)
            {
                SpawnCoins(position, 3, ScaleValue(20));
                int bonus = ScaleValue(20);
                GameDirector game = GameDirector.Instance;
                if (game != null && bonus > 0) game.AddCoins(bonus, true);
                return;
            }

            if (elite)
            {
                SpawnCoins(position, 2, ScaleValue(8));
                return;
            }

            switch (kind)
            {
                case EnemyKind.Swarm:
                    if (Random.value < 0.6f) SpawnCoins(position, 1, ScaleValue(2));
                    break;
                case EnemyKind.Heavy:
                case EnemyKind.Ranged:
                case EnemyKind.Bomber:
                    SpawnCoins(position, 1, ScaleValue(5));
                    break;
            }
        }

        private void OnEnemyDied(EnemyHealth enemy)
        {
            if (_dropped) return;
            _dropped = true;

            EnemyTag tag = GetComponent<EnemyTag>();
            bool boss = tag != null && tag.IsBoss;
            EnemyAffix affix = GetComponent<EnemyAffix>();
            bool elite = affix != null && affix.IsElite;
            EnemyKind kind = tag != null ? tag.Kind : EnemyKind.Swarm;
            if (tag != null && tag.IsBounty) kind = EnemyKind.Swarm;

            Vector3 position = enemy != null ? enemy.transform.position : transform.position;
            DropForKind(kind, position, elite, boss);
        }

        private static int ScaleValue(int baseValue)
        {
            return Mathf.Max(1, Mathf.RoundToInt(baseValue * RunModifiers.CoinsDropMultiplier));
        }

        private static void SpawnCoins(Vector3 position, int count, int value)
        {
            if (count <= 0) return;

            Vector3 basePosition = position + Vector3.up * DropHeightOffset;
            if (count == 1)
            {
                CoinPickup.Spawn(basePosition, value);
                return;
            }

            float startAngle = Random.Range(0f, Mathf.PI * 2f);
            for (int i = 0; i < count; i++)
            {
                float angle = startAngle + Mathf.PI * 2f * i / count;
                Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * DropSpread;
                CoinPickup.Spawn(basePosition + offset, value);
            }
        }
    }
}
