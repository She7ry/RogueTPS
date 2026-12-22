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

        private Collider _collider;
        private PlayerHealth _fallbackPlayer;
        private float _searchTimer;
        private bool _collected;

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
            PropStats.HealthPickupsCollected++;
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
