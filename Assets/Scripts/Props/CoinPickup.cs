using System.Collections.Generic;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Player;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// 局内货币「晶币」：无碰撞体，轻量自转与上下浮动；玩家靠近后加速磁吸并在接触时入账。
    /// 同时活跃超过 80 枚时，新掉落会合并到最近的已有晶币上（面值累加、模型略微放大）。
    /// </summary>
    public sealed class CoinPickup : MonoBehaviour
    {
        private const int MaxActiveCoins = 80;
        private const float MergeSearchRadius = 25f;
        private const float MagnetRadius = 4.5f;
        private const float CollectRadius = 0.8f;
        private const float MagnetAcceleration = 420f;
        private const float MaxMagnetSpeed = 90f;
        private const float BaseVisualScale = 0.55f;
        private const float BobHeight = 0.12f;
        private const float SpinSpeed = 110f;
        private const float CollectorHeight = 1f;

        private static readonly List<CoinPickup> Active = new List<CoinPickup>();
        private static readonly Color CoinColor = new Color(1f, 0.72f, 0.2f, 1f);

        private Transform _visual;
        private float _bobPhase;
        private Vector3 _magnetVelocity;
        private bool _magnetized;
        private bool _collected;
        private bool _mergedOnce;

        /// <summary>当前场上仍存在的晶币数量。</summary>
        public static int ActiveCount
        {
            get
            {
                PruneDestroyed();
                return Active.Count;
            }
        }

        /// <summary>本次运行累计新建出来的晶币数量（合并到已有晶币不计入）。</summary>
        public static int TotalSpawned { get; private set; }

        /// <summary>累计发生合并的次数。</summary>
        public static int MergedCount { get; private set; }

        /// <summary>这枚晶币的面值。</summary>
        public int Value { get; private set; }

        /// <summary>是否已经历过至少一次合并。</summary>
        public bool IsMerged => _mergedOnce;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Active.Clear();
            TotalSpawned = 0;
            MergedCount = 0;
        }

        /// <summary>生成一枚晶币；活跃数量达到上限时改为合并到最近的已有晶币。</summary>
        public static CoinPickup Spawn(Vector3 position, int value)
        {
            int safeValue = Mathf.Max(1, value);
            PruneDestroyed();

            if (Active.Count >= MaxActiveCoins)
            {
                CoinPickup target = FindMergeTarget(position);
                if (target != null)
                {
                    target.Absorb(safeValue);
                    MergedCount++;
                    return target;
                }
            }

            return CreateNew(position, safeValue);
        }

        /// <summary>把场上所有未拾取晶币的面值全额入账并销毁，返回合计入账面值。</summary>
        public static int AutoCollectAll()
        {
            PruneDestroyed();

            int total = 0;
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                CoinPickup coin = Active[i];
                if (coin == null || coin._collected) continue;

                coin._collected = true;
                total += coin.Value;
                Destroy(coin.gameObject);
            }
            Active.Clear();

            GameDirector game = GameDirector.Instance;
            if (total > 0 && game != null) game.AddCoins(total, true);
            return total;
        }

        /// <summary>清空场上晶币并重置静态计数（新地图构建时调用）。</summary>
        public static void ClearAll()
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                CoinPickup coin = Active[i];
                if (coin == null) continue;

                coin._collected = true;
                if (Application.isPlaying) Destroy(coin.gameObject);
                else DestroyImmediate(coin.gameObject);
            }
            Active.Clear();
            TotalSpawned = 0;
            MergedCount = 0;
        }

        private static CoinPickup CreateNew(Vector3 position, int value)
        {
            var go = new GameObject("Coin");
            go.layer = 0;
            go.transform.position = position;

            CoinPickup coin = go.AddComponent<CoinPickup>();
            coin.Value = value;
            coin._bobPhase = Random.value * Mathf.PI * 2f;
            coin.BuildVisual();
            coin.UpdateVisualScale();

            Active.Add(coin);
            TotalSpawned++;
            return coin;
        }

        private static CoinPickup FindMergeTarget(Vector3 position)
        {
            CoinPickup nearestAny = null;
            CoinPickup nearestInRadius = null;
            float nearestAnySqr = float.MaxValue;
            float nearestInRadiusSqr = MergeSearchRadius * MergeSearchRadius;

            for (int i = 0; i < Active.Count; i++)
            {
                CoinPickup coin = Active[i];
                if (coin == null || coin._collected) continue;

                float sqr = (coin.transform.position - position).sqrMagnitude;
                if (sqr < nearestAnySqr)
                {
                    nearestAnySqr = sqr;
                    nearestAny = coin;
                }
                if (sqr < nearestInRadiusSqr)
                {
                    nearestInRadiusSqr = sqr;
                    nearestInRadius = coin;
                }
            }

            return nearestInRadius != null ? nearestInRadius : nearestAny;
        }

        private void Absorb(int addValue)
        {
            Value += addValue;
            _mergedOnce = true;
            UpdateVisualScale();
        }

        private void BuildVisual()
        {
            var pivot = new GameObject("Visual");
            pivot.layer = gameObject.layer;
            pivot.transform.SetParent(transform, false);
            _visual = pivot.transform;

            GameObject diamond = GameObject.CreatePrimitive(PrimitiveType.Cube);
            diamond.name = "Diamond";
            diamond.layer = gameObject.layer;
            RemoveCollider(diamond);
            diamond.transform.SetParent(_visual, false);
            diamond.transform.localPosition = Vector3.zero;
            diamond.transform.localRotation = Quaternion.Euler(45f, 45f, 45f);
            diamond.transform.localScale = new Vector3(0.62f, 0.62f, 0.62f);

            MeshRenderer renderer = diamond.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = FxMaterials.Unlit(CoinColor);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private void UpdateVisualScale()
        {
            if (_visual == null) return;
            float factor = 0.85f + 0.15f * Mathf.Sqrt(Mathf.Max(1f, Value) / 8f);
            factor = Mathf.Clamp(factor, 1f, 2.6f);
            _visual.localScale = Vector3.one * (BaseVisualScale * factor);
        }

        private void Update()
        {
            if (_collected) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Animate(dt);
            if (dt <= 0f) return;

            GameDirector game = GameDirector.Instance;
            if (game == null) return;

            Transform player = game.PlayerTransform;
            if (player == null) return;

            PlayerHealth health = game.PlayerHealth;
            if (health != null && health.IsDead) return;

            Vector3 toPlayer = player.position - transform.position;
            toPlayer.y = 0f;
            float horizontalSqr = toPlayer.sqrMagnitude;

            if (horizontalSqr <= CollectRadius * CollectRadius
                && (_magnetized || horizontalSqr <= MagnetRadius * MagnetRadius))
            {
                Collect();
                return;
            }

            if (!_magnetized && horizontalSqr <= MagnetRadius * MagnetRadius) _magnetized = true;
            if (!_magnetized) return;

            Vector3 target = player.position + Vector3.up * CollectorHeight;
            Vector3 toTarget = target - transform.position;
            float distance = toTarget.magnitude;
            if (distance <= 0.05f)
            {
                Collect();
                return;
            }

            Vector3 direction = toTarget / distance;
            _magnetVelocity += direction * (MagnetAcceleration * dt);
            if (_magnetVelocity.sqrMagnitude > MaxMagnetSpeed * MaxMagnetSpeed)
            {
                _magnetVelocity = _magnetVelocity.normalized * MaxMagnetSpeed;
            }

            Vector3 step = _magnetVelocity * dt;
            if (step.sqrMagnitude >= distance * distance) transform.position = target;
            else transform.position += step;
        }

        private void Animate(float dt)
        {
            if (_visual == null) return;

            _visual.Rotate(0f, SpinSpeed * dt, 0f, Space.World);
            Vector3 local = _visual.localPosition;
            local.y = Mathf.Sin(Time.time * 3f + _bobPhase) * BobHeight;
            _visual.localPosition = local;
        }

        private void Collect()
        {
            if (_collected) return;
            _collected = true;

            int amount = Value;
            GameDirector game = GameDirector.Instance;
            if (game != null && amount > 0) game.AddCoins(amount, true);

            Active.Remove(this);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            Active.Remove(this);
        }

        private static void PruneDestroyed()
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                if (Active[i] == null) Active.RemoveAt(i);
            }
        }

        private static void RemoveCollider(GameObject go)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider == null) return;
            collider.enabled = false;
            Destroy(collider);
        }
    }
}
