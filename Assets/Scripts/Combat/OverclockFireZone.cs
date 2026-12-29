using System.Collections.Generic;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using UnityEngine;

namespace RogueTPS.Combat
{
    /// <summary>
    /// 龙息弹命中点留下的地面火焰区：持续 duration 秒，每 0.25 秒对半径内敌人结算一次伤害。
    /// 同一位置只保留一个火焰区（不叠加），走 DamageSourceTag.Skill，不触发 ShotHit / 超频递归。
    /// </summary>
    public sealed class OverclockFireZone : MonoBehaviour
    {
        public const float DefaultDuration = 2.5f;
        public const float DefaultRadius = 1.8f;
        public const float TickInterval = 0.25f;
        public const float DedupeDistance = 0.5f;

        private static readonly Color FireColor = new Color(1f, 0.38f, 0.1f, 1f);
        private static readonly List<OverclockFireZone> ActiveZones = new List<OverclockFireZone>();

        private readonly HashSet<IDamageable> _targets = new HashSet<IDamageable>();
        private float _damagePerSecond;
        private float _duration = DefaultDuration;
        private float _radius = DefaultRadius;
        private float _age;
        private float _tickDamage;
        private int _totalTicks;
        private int _ticksDone;
        private bool _initialized;

        /// <summary>每秒伤害（测试观察用）。</summary>
        public float DamagePerSecond => _damagePerSecond;

        /// <summary>火焰区半径（米）。</summary>
        public float Radius => _radius;

        /// <summary>剩余寿命（秒）。</summary>
        public float TimeLeft => Mathf.Max(0f, _duration - _age);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveZones.Clear();
        }

        /// <summary>在指定位置生成火焰区；同一位置已有火焰区时直接复用、不叠加。</summary>
        public static OverclockFireZone Spawn(Vector3 position, float damagePerSecond,
            float duration = DefaultDuration, float radius = DefaultRadius)
        {
            if (damagePerSecond <= 0f || duration <= 0f) return null;

            float dedupeSqr = DedupeDistance * DedupeDistance;
            for (int i = ActiveZones.Count - 1; i >= 0; i--)
            {
                OverclockFireZone existing = ActiveZones[i];
                if (existing == null)
                {
                    ActiveZones.RemoveAt(i);
                    continue;
                }
                if ((existing.transform.position - position).sqrMagnitude <= dedupeSqr) return existing;
            }

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "OverclockFireZone";
            go.transform.position = position + Vector3.up * 0.06f;
            go.transform.rotation = Quaternion.identity;
            // Unity 圆柱默认半径 0.5、高 2：压扁成贴地圆盘。
            go.transform.localScale = new Vector3(radius * 2f, 0.05f, radius * 2f);

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = FxMaterials.Unlit(FireColor);

            OverclockFireZone zone = go.AddComponent<OverclockFireZone>();
            zone._damagePerSecond = damagePerSecond;
            zone._duration = duration;
            zone._radius = Mathf.Max(0.1f, radius);
            zone._totalTicks = Mathf.Max(1, Mathf.RoundToInt(duration / TickInterval));
            zone._tickDamage = damagePerSecond * duration / zone._totalTicks;
            zone._initialized = true;
            ActiveZones.Add(zone);
            return zone;
        }

        private void Update()
        {
            if (!_initialized) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;

            _age += dt;
            int targetTicks = Mathf.Min(_totalTicks, Mathf.FloorToInt(_age / TickInterval + 0.0001f));
            while (_ticksDone < targetTicks)
            {
                _ticksDone++;
                ApplyTick();
            }

            if (_age >= _duration)
            {
                while (_ticksDone < _totalTicks)
                {
                    _ticksDone++;
                    ApplyTick();
                }
                ActiveZones.Remove(this);
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            ActiveZones.Remove(this);
        }

        private void ApplyTick()
        {
            if (_tickDamage <= 0f) return;

            _targets.Clear();
            Collider[] hits = Physics.OverlapSphere(transform.position, _radius,
                AreaDamage.EnemyLayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider hit = hits[i];
                if (hit == null) continue;
                IDamageable target = hit.GetComponentInParent<IDamageable>();
                if (target == null || target.IsDead) continue;
                if (!_targets.Add(target)) continue;

                Vector3 point = target is Component component ? component.transform.position : transform.position;
                if (target is EnemyHealth enemy)
                {
                    enemy.TakeDamage(_tickDamage, point, DamageSourceTag.Skill, false);
                }
                else
                {
                    target.TakeDamage(_tickDamage, point);
                }
            }
        }
    }
}
