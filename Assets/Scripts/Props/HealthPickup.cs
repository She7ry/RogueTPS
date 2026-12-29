using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Player;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// 血包：玩家进入 pickupRadius 范围内时回血并销毁自己。
    /// 拾取用距离判定，不依赖碰撞体；预制体上的 BoxCollider 是触发器，只用来取 bounds 中心。
    /// 武器射线忽略触发器，直接穿过血包属于预期行为。
    /// </summary>
    public sealed class HealthPickup : MonoBehaviour
    {
        [SerializeField] private float healAmount = 25f;
        [SerializeField] private float pickupRadius = 1.5f;
        [SerializeField] private bool countStats = true;

        private Collider _collider;
        private PlayerHealth _fallbackPlayer;
        private float _searchTimer;
        private bool _collected;

        /// <summary>
        /// 生成独立奖励血包（精英掉落「高纯度血包」等）：不走 PropStats 普通血包统计，不占掉率保底。
        /// 无美术资产依赖，运行时搭一个发光小球。
        /// </summary>
        public static HealthPickup SpawnBonus(Vector3 position, float healAmount)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "BonusHealthPickup";
            go.transform.position = position + Vector3.up * 0.5f;
            go.transform.localScale = Vector3.one * 0.38f;

            Collider collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = FxMaterials.Unlit(new Color(0.45f, 1f, 0.6f, 1f));

            HealthPickup pickup = go.AddComponent<HealthPickup>();
            pickup.healAmount = Mathf.Max(0f, healAmount);
            pickup.countStats = false;
            pickup.pickupRadius = 1.8f;
            return pickup;
        }

        /// <summary>运行时覆盖血包回复量与是否计入 PropStats（预制体复用/特殊掉落用）。</summary>
        public void Configure(float amount, bool countInStats)
        {
            healAmount = Mathf.Max(0f, amount);
            countStats = countInStats;
        }

        private void Awake()
        {
            _collider = GetComponent<Collider>();
        }

        private void Update()
        {
            if (_collected) return;

            PlayerHealth player = ResolvePlayer();
            if (player == null || player.IsDead) return;

            float radius = Mathf.Max(0.1f, pickupRadius);
            Vector3 center = _collider != null ? _collider.bounds.center : transform.position;
            if ((player.transform.position - center).sqrMagnitude > radius * radius) return;

            _collected = true;
            player.Heal(healAmount);
            if (countStats) PropStats.HealthPickupsCollected++;
            Destroy(gameObject);
        }

        private PlayerHealth ResolvePlayer()
        {
            GameDirector game = GameDirector.Instance;
            if (game != null && game.PlayerHealth != null) return game.PlayerHealth;

            // 没有 GameDirector 的测试场景：退回到场景里找 PlayerHealth，每 0.5 秒找一次。
            if (_fallbackPlayer == null)
            {
                _searchTimer -= Time.unscaledDeltaTime;
                if (_searchTimer <= 0f)
                {
                    _searchTimer = 0.5f;
                    _fallbackPlayer = FindObjectOfType<PlayerHealth>();
                }
            }
            return _fallbackPlayer;
        }
    }
}
