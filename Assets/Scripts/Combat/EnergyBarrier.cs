using System.Collections.Generic;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using RogueTPS.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace RogueTPS.Combat
{
    /// <summary>
    /// 重装壁垒专属主动装备「能量屏障」：在玩家前方展开可拦截敌弹的半透明能量盾墙，
    /// 玩家站在盾墙后方时持续回复护盾；可提前关闭并释放矩形冲击波。
    /// </summary>
    public sealed class EnergyBarrier : MonoBehaviour
    {
        /// <summary>盾墙宽度（米）。</summary>
        public const float Width = 4.5f;
        /// <summary>盾墙高度（米）。</summary>
        public const float HeightValue = 2.6f;
        /// <summary>基础持续时间（秒）。</summary>
        public const float BaseDuration = 5f;
        /// <summary>站在盾墙后方时的护盾回复速度（每秒）。</summary>
        public const float ShieldRegenPerSecond = 12f;

        private const float Thickness = 0.12f;
        private const float DeployDistance = 2f;
        private const float BehindRange = 4f;
        private const float BehindHalfWidth = 2.5f;
        private const float ShockwaveLength = 12f;
        private const float ShockwaveHalfWidth = 2.5f;
        private const float ShockwaveDamageRatio = 2f;
        private const float ShockwaveKnockback = 4f;
        private const float ReflectDamageRatio = 0.8f;
        private const float DefaultDamage = 20f;

        private static readonly List<EnergyBarrier> ActiveBarriers = new List<EnergyBarrier>();

        private Transform _owner;
        private PlayerWeapon _weapon;
        private PlayerHealth _health;
        private float _duration;
        private float _age;
        private Vector3 _center;
        private Vector3 _normal;
        private Vector3 _right;
        private float _halfWidth;
        private float _height;
        private float _bottomY;
        private Material _material;
        private bool _expired;

        /// <summary>当前场上仍存活的屏障数量。</summary>
        public static int ActiveCount
        {
            get
            {
                PruneExpired();
                return ActiveBarriers.Count;
            }
        }

        /// <summary>是否开启反射力场（拦截时反弹伤害子弹）。</summary>
        public bool Reflect { get; private set; }

        /// <summary>屏障是否已过期或已关闭。</summary>
        public bool IsExpired => _expired || _age >= _duration;

        /// <summary>盾墙底面中心的世界坐标。</summary>
        public Vector3 Center => _center;

        /// <summary>盾墙法线（水平朝前）。</summary>
        public Vector3 Normal => _normal;

        /// <summary>盾墙右方向（水平）。</summary>
        public Vector3 Right => _right;

        /// <summary>盾墙半宽（米）。</summary>
        public float HalfWidth => _halfWidth;

        /// <summary>盾墙高度（米）。</summary>
        public float Height => _height;

        /// <summary>盾墙底部高度（世界 Y）。</summary>
        public float BottomY => _bottomY;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveBarriers.Clear();
        }

        /// <summary>
        /// 在 owner 前方 2 米展开能量屏障：宽 4.5 米、高 2.6 米，持续 5 秒 + durationBonus。
        /// </summary>
        public static EnergyBarrier Deploy(Transform owner, PlayerWeapon weapon, PlayerHealth health,
            float durationBonus = 0f, bool reflect = false)
        {
            if (owner == null) return null;

            Vector3 forward = owner.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();

            Vector3 right = Vector3.Cross(Vector3.up, forward);
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
            right.Normalize();

            Vector3 ownerPosition = owner.position;
            Vector3 center = new Vector3(
                ownerPosition.x + forward.x * DeployDistance,
                ownerPosition.y,
                ownerPosition.z + forward.z * DeployDistance);

            GameObject root = new GameObject("EnergyBarrier");
            root.transform.position = center;
            root.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);

            EnergyBarrier barrier = root.AddComponent<EnergyBarrier>();
            barrier._owner = owner;
            barrier._weapon = weapon;
            barrier._health = health;
            barrier._duration = BaseDuration + Mathf.Max(0f, durationBonus);
            barrier.Reflect = reflect;
            barrier._age = 0f;
            barrier._expired = false;
            barrier._center = center;
            barrier._normal = forward;
            barrier._right = right;
            barrier._halfWidth = Width * 0.5f;
            barrier._height = HeightValue;
            barrier._bottomY = ownerPosition.y;

            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "Wall";
            wall.transform.SetParent(root.transform, false);
            wall.transform.localPosition = new Vector3(0f, HeightValue * 0.5f, 0f);
            wall.transform.localRotation = Quaternion.identity;
            wall.transform.localScale = new Vector3(Width, HeightValue, Thickness);

            Collider collider = wall.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                if (Application.isPlaying) Destroy(collider);
                else DestroyImmediate(collider);
            }

            MeshRenderer renderer = wall.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                barrier._material = CreateBarrierMaterial();
                if (barrier._material != null) renderer.sharedMaterial = barrier._material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            ActiveBarriers.Add(barrier);
            return barrier;
        }

        /// <summary>
        /// 检测线段 from→to 是否穿过任一存活屏障的矩形范围；命中时返回最近屏障与命中点。
        /// 若屏障开启反射力场，会对最近敌人造成 80% 武器伤害。
        /// </summary>
        public static bool TryInterceptSegment(Vector3 from, Vector3 to, out EnergyBarrier barrier, out Vector3 hitPoint)
        {
            barrier = null;
            hitPoint = to;

            float bestT = float.MaxValue;
            bool found = false;

            for (int i = ActiveBarriers.Count - 1; i >= 0; i--)
            {
                EnergyBarrier candidate = ActiveBarriers[i];
                if (candidate == null)
                {
                    ActiveBarriers.RemoveAt(i);
                    continue;
                }
                if (candidate.IsExpired) continue;
                if (!candidate.TryIntersect(from, to, out float t, out Vector3 point)) continue;

                if (t < bestT)
                {
                    bestT = t;
                    barrier = candidate;
                    hitPoint = point;
                    found = true;
                }
            }

            if (found && barrier != null && barrier.Reflect)
            {
                barrier.ReflectProjectile(hitPoint);
            }
            return found;
        }

        /// <summary>指定玩家当前是否有存活屏障。</summary>
        public static bool IsActiveFor(Transform owner)
        {
            if (owner == null) return false;
            for (int i = ActiveBarriers.Count - 1; i >= 0; i--)
            {
                EnergyBarrier barrier = ActiveBarriers[i];
                if (barrier == null)
                {
                    ActiveBarriers.RemoveAt(i);
                    continue;
                }
                if (!barrier.IsExpired && barrier._owner == owner) return true;
            }
            return false;
        }

        /// <summary>
        /// 提前关闭指定玩家最近的屏障，并以其位置向前释放宽 5 米、长 12 米的矩形冲击波：
        /// 范围内敌人受到 200% 武器伤害并被击退 4 米。成功关闭返回 true。
        /// </summary>
        public static bool RequestCloseEarly(Transform owner, PlayerWeapon weapon)
        {
            if (owner == null) return false;

            EnergyBarrier target = null;
            for (int i = ActiveBarriers.Count - 1; i >= 0; i--)
            {
                EnergyBarrier barrier = ActiveBarriers[i];
                if (barrier == null)
                {
                    ActiveBarriers.RemoveAt(i);
                    continue;
                }
                if (barrier.IsExpired || barrier._owner != owner) continue;
                target = barrier;
                break;
            }
            if (target == null) return false;

            ApplyShockwave(owner, weapon);
            target.Expire();
            return true;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            _age += dt;
            if (_age >= _duration)
            {
                Expire();
                return;
            }

            if (_health == null || _health.IsDead) return;
            Transform owner = _owner;
            if (owner == null) return;
            if (IsBehindWall(owner.position))
            {
                _health.RestoreShieldPoints(ShieldRegenPerSecond * dt, 0f);
            }
        }

        private void OnDestroy()
        {
            _expired = true;
            ActiveBarriers.Remove(this);
            if (_material != null)
            {
                if (Application.isPlaying) Destroy(_material);
                else DestroyImmediate(_material);
                _material = null;
            }
        }

        private bool IsBehindWall(Vector3 playerPosition)
        {
            Vector3 delta = playerPosition - _center;
            delta.y = 0f;
            float normalDistance = Vector3.Dot(delta, _normal);
            if (normalDistance > 0f || normalDistance < -BehindRange) return false;
            float lateral = Vector3.Dot(delta, _right);
            return Mathf.Abs(lateral) <= BehindHalfWidth;
        }

        private bool TryIntersect(Vector3 from, Vector3 to, out float t, out Vector3 point)
        {
            t = 0f;
            point = from;
            if (_expired) return false;

            float d1 = Vector3.Dot(from - _center, _normal);
            float d2 = Vector3.Dot(to - _center, _normal);
            if (Mathf.Abs(d1) < 0.00001f && Mathf.Abs(d2) < 0.00001f) return false;
            if ((d1 > 0f && d2 > 0f) || (d1 < 0f && d2 < 0f)) return false;

            float denominator = d1 - d2;
            if (Mathf.Abs(denominator) < 0.000001f) return false;

            float rawT = d1 / denominator;
            if (rawT < -0.0001f || rawT > 1.0001f) return false;

            t = Mathf.Clamp01(rawT);
            point = from + (to - from) * t;

            Vector3 relative = point - _center;
            float lateral = Vector3.Dot(relative, _right);
            if (Mathf.Abs(lateral) > _halfWidth + 0.0001f) return false;
            if (point.y < _bottomY - 0.0001f || point.y > _bottomY + _height + 0.0001f) return false;
            return true;
        }

        private void ReflectProjectile(Vector3 hitPoint)
        {
            float baseDamage = _weapon != null ? _weapon.EffectiveDamage : DefaultDamage;
            float damage = baseDamage * ReflectDamageRatio;
            EnemyHealth target = FindNearestEnemy(hitPoint);
            if (target != null && damage > 0f)
            {
                target.TakeDamage(damage, target.transform.position, DamageSourceTag.Skill, false);
                Tracer.Spawn(hitPoint, target.transform.position + Vector3.up * 0.9f);
            }
            ImpactFlash.Spawn(hitPoint, 0.35f);
        }

        private static EnemyHealth FindNearestEnemy(Vector3 point)
        {
            EnemyHealth best = null;
            float bestSqr = float.MaxValue;
            EnemyHealth[] all = UnityEngine.Object.FindObjectsOfType<EnemyHealth>();
            for (int i = 0; i < all.Length; i++)
            {
                EnemyHealth enemy = all[i];
                if (enemy == null || enemy.IsDead) continue;
                float sqr = (enemy.transform.position - point).sqrMagnitude;
                if (sqr > bestSqr) continue;
                bestSqr = sqr;
                best = enemy;
            }
            return best;
        }

        private static void ApplyShockwave(Transform owner, PlayerWeapon weapon)
        {
            Vector3 origin = owner.position;
            Vector3 forward = owner.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;

            float baseDamage = weapon != null ? weapon.EffectiveDamage : DefaultDamage;
            float damage = baseDamage * ShockwaveDamageRatio;

            var damaged = new HashSet<EnemyHealth>();
            Collider[] hits = Physics.OverlapSphere(origin, ShockwaveLength + 2f,
                AreaDamage.EnemyLayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider hit = hits[i];
                if (hit == null) continue;

                EnemyHealth enemy = hit.GetComponentInParent<EnemyHealth>();
                if (enemy == null || enemy.IsDead || !damaged.Add(enemy)) continue;

                Vector3 delta = enemy.transform.position - origin;
                delta.y = 0f;
                float along = Vector3.Dot(delta, forward);
                if (along < -0.001f || along > ShockwaveLength + 0.001f) continue;
                float lateral = Mathf.Abs(Vector3.Dot(delta, right));
                if (lateral > ShockwaveHalfWidth + 0.001f) continue;

                enemy.TakeDamage(damage, enemy.transform.position, DamageSourceTag.Skill, false);
                EnemyController controller = enemy.GetComponent<EnemyController>();
                if (controller == null) continue;

                Vector3 push = delta;
                if (push.sqrMagnitude < 0.0001f) push = forward;
                controller.ApplyKnockbackDistance(push, ShockwaveKnockback);
            }
        }

        private void Expire()
        {
            if (_expired) return;
            _expired = true;
            ActiveBarriers.Remove(this);
            if (Application.isPlaying) Destroy(gameObject);
            else DestroyImmediate(gameObject);
        }

        private static void PruneExpired()
        {
            for (int i = ActiveBarriers.Count - 1; i >= 0; i--)
            {
                EnergyBarrier barrier = ActiveBarriers[i];
                if (barrier == null || barrier.IsExpired) ActiveBarriers.RemoveAt(i);
            }
        }

        private static Material CreateBarrierMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) return null;

            var material = new Material(shader);
            material.hideFlags = HideFlags.HideAndDontSave;

            Color tint = new Color(0.25f, 0.75f, 1f, 0.38f);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", tint);
            if (material.HasProperty("_Color")) material.SetColor("_Color", tint);
            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
            if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
            if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 0f);
            if (material.HasProperty("_SrcBlend")) material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend")) material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_SrcBlendAlpha")) material.SetInt("_SrcBlendAlpha", (int)BlendMode.One);
            if (material.HasProperty("_DstBlendAlpha")) material.SetInt("_DstBlendAlpha", (int)BlendMode.OneMinusSrcAlpha);
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = 3000;
            material.SetShaderPassEnabled("ShadowCaster", false);
            return material;
        }
    }
}
