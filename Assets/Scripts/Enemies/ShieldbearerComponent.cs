using System;
using RogueTPS.Combat;
using RogueTPS.Fx;
using RogueTPS.Game;
using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// 盾卫兵：正前方持盾吸收大部分远程伤害，持续承受正面原始伤害达到阈值后破盾并短暂硬直。
    /// 判定与减伤统一走 EnemyHealth 的伤害修正链，避免外部覆写生命字段。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShieldbearerComponent : MonoBehaviour
    {
        private const float ShieldCenterHeight = 1f;
        private const float ShieldOffsetZ = 0.75f;
        private const float ShieldWidth = 1.6f;
        private const float ShieldHeight = 2f;
        private const float ShieldThickness = 0.12f;
        private const float FrontCosine = 0.5f; // cos 60°：玩家位于盾牌正面半角内
        private const float BulletDamageMultiplier = 0.2f;
        private const float ExplosiveDamageMultiplier = 0.6f;
        private const float MeleeDamageMultiplier = 0.5f;
        private const float BreakStunDuration = 1f;
        private const string ShieldObjectName = "Shield";

        private static readonly Color ShieldColor = new Color(0.42f, 0.78f, 1f, 1f);

        private EnemyHealth _health;
        private EnemyController _controller;
        private GameObject _shieldObject;
        private Func<float, Vector3, float> _damageModifier;
        private bool _modifierAttached;
        private bool _removeModifierPending;

        /// <summary>盾是否已被打碎；破盾后永久失去正面减伤。</summary>
        public bool ShieldBroken { get; private set; }

        /// <summary>破盾前累计承受的正面原始伤害（减伤前的传入值）。</summary>
        public float ShieldDamageAccumulated { get; private set; }

        /// <summary>破盾所需的正面原始伤害阈值。</summary>
        public float ShieldThreshold { get; set; } = 300f;

        /// <summary>盾牌正面挡下的命中次数（含击碎盾牌的那一击）。</summary>
        public int BlockedHits { get; private set; }

        private void Awake()
        {
            _health = GetComponent<EnemyHealth>();
            _controller = GetComponent<EnemyController>();
            BuildShield();
            AttachModifier();
        }

        private void LateUpdate()
        {
            // 破盾发生在伤害修正回调里，不能在 EnemyHealth 遍历修正链时原地移除，
            // 这里延迟到本帧末尾解除注册；ShieldBroken 标记已让回调立即失效。
            if (_removeModifierPending) DetachModifier();
        }

        private void OnDestroy()
        {
            DetachModifier();
            if (_shieldObject != null)
            {
                Destroy(_shieldObject);
                _shieldObject = null;
            }
        }

        private float ModifyDamage(float amount, Vector3 hitPoint)
        {
            if (ShieldBroken || amount <= 0f) return amount;
            if (!IsPlayerInFront(hitPoint)) return amount;

            ShieldDamageAccumulated += amount;
            BlockedHits++;

            DamageSourceTag source = _health != null ? _health.LastDamageSource : DamageSourceTag.Unknown;
            float multiplier = ResolveMultiplier(source);
            if (ShieldDamageAccumulated >= ShieldThreshold) BreakShield();
            return amount * multiplier;
        }

        private static float ResolveMultiplier(DamageSourceTag source)
        {
            switch (source)
            {
                case DamageSourceTag.Splash:
                case DamageSourceTag.Explosion:
                    return ExplosiveDamageMultiplier;
                case DamageSourceTag.Melee:
                    return MeleeDamageMultiplier;
                default:
                    return BulletDamageMultiplier;
            }
        }

        private bool IsPlayerInFront(Vector3 hitPoint)
        {
            Vector3 forward = transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) return false;
            forward.Normalize();

            GameDirector game = GameDirector.Instance;
            Vector3 toPlayer;
            if (game != null && game.PlayerTransform != null)
            {
                toPlayer = game.PlayerTransform.position - transform.position;
            }
            else
            {
                // 没有完整对局上下文（单元测试 / 清场阶段）时用命中点兜底，仍按同一夹角规则判断。
                toPlayer = hitPoint - transform.position;
            }

            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 0.0001f) return false;
            return Vector3.Dot(forward, toPlayer.normalized) >= FrontCosine - 0.0001f;
        }

        private void BreakShield()
        {
            if (ShieldBroken) return;
            ShieldBroken = true;
            _removeModifierPending = true;

            if (_shieldObject != null)
            {
                _shieldObject.SetActive(false);
                Destroy(_shieldObject);
                _shieldObject = null;
            }

            if (_controller != null) _controller.ApplyFreeze(BreakStunDuration);
        }

        private void BuildShield()
        {
            if (_shieldObject != null) return;

            GameObject shield = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shield.name = ShieldObjectName;
            shield.layer = gameObject.layer;

            Collider collider = shield.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }

            Transform shieldTransform = shield.transform;
            shieldTransform.SetParent(transform, false);
            shieldTransform.localPosition = new Vector3(0f, ShieldCenterHeight, ShieldOffsetZ);
            shieldTransform.localRotation = Quaternion.identity;
            shieldTransform.localScale = new Vector3(ShieldWidth, ShieldHeight, ShieldThickness);

            MeshRenderer renderer = shield.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = FxMaterials.Unlit(ShieldColor);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            _shieldObject = shield;
        }

        private void AttachModifier()
        {
            if (_modifierAttached || _health == null) return;
            if (_damageModifier == null) _damageModifier = ModifyDamage;
            _health.AddDamageModifier(_damageModifier);
            _modifierAttached = true;
        }

        private void DetachModifier()
        {
            _removeModifierPending = false;
            if (!_modifierAttached || _health == null)
            {
                _modifierAttached = false;
                return;
            }
            _health.RemoveDamageModifier(_damageModifier);
            _modifierAttached = false;
        }
    }
}
