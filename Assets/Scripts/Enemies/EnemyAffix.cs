using System;
using System.Collections;
using System.Collections.Generic;
using RogueTPS.Combat;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Props;
using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>精英词缀类型。</summary>
    public enum AffixType
    {
        /// <summary>迅捷：移速与攻击频率提升，额外增加生命。</summary>
        Swift,

        /// <summary>装甲：每次受击固定减伤，但至少保留一半伤害。</summary>
        Armored,

        /// <summary>分裂：死亡时分裂出两只较弱的无词缀子体。</summary>
        Splitting,

        /// <summary>易爆：死亡后延迟爆炸，伤害玩家与周围敌人。</summary>
        Volatile,

        /// <summary>屏障：拥有可自动回复的护盾，护盾存在时免疫击退。</summary>
        Barrier,

        /// <summary>战旗：为周围非精英敌人提供移速与攻击频率光环。</summary>
        Banner
    }

    /// <summary>
    /// 精英词缀组件：负责精英的属性倍率、颜色光环与头顶标记，
    /// 以及分裂、易爆、屏障、战旗等词缀行为，并在销毁时清理所有修正与静态引用。
    /// </summary>
    public sealed class EnemyAffix : MonoBehaviour
    {
        private const float EliteHealthMultiplier = 2.5f;
        private const float SwiftHealthMultiplier = 1.4f;
        private const float EliteScaleMultiplier = 1.15f;
        private const float SwiftSpeedMultiplier = 1.45f;
        private const float SwiftAttackRateMultiplier = 1.25f;

        private const float ArmoredFlatReduction = 4f;
        private const float ArmoredMinRatio = 0.5f;

        private const float SplitScaleRatio = 0.6f;
        private const float SplitHealthRatio = 0.25f;
        private const float SplitSpeedMultiplier = 1.1f;
        private const float SplitOffset = 0.75f;

        private const float VolatileDelay = 0.5f;
        private const float VolatileRadius = 3f;
        private const float VolatilePlayerDamage = 20f;
        private const float VolatileEnemyDamage = 60f;

        private const float BarrierMaxShield = 80f;
        private const float BarrierRegenDelay = 5f;
        private const float BarrierRegenPerSecond = 20f;

        private const float BannerRadius = 10f;
        private const float BannerSpeedMultiplier = 1.25f;
        private const float BannerAttackRateMultiplier = 1.2f;

        private const float EliteBonusHeal = 20f;
        private const float EliteCooldownReduction = 2f;

        private const string RingObjectName = "AffixRing";
        private const string MarkerObjectName = "AffixMarker";

        private static readonly List<EnemyAffix> ActiveBanners = new List<EnemyAffix>();

        private static readonly Color SwiftColor = new Color(0.15f, 0.95f, 0.95f, 1f);
        private static readonly Color ArmoredColor = new Color(0.75f, 0.78f, 0.82f, 1f);
        private static readonly Color SplittingColor = new Color(0.72f, 0.32f, 1f, 1f);
        private static readonly Color VolatileColor = new Color(1f, 0.35f, 0.12f, 1f);
        private static readonly Color BarrierColor = new Color(0.25f, 0.72f, 1f, 1f);
        private static readonly Color BarrierBrokenColor = new Color(0.2f, 0.35f, 0.5f, 1f);
        private static readonly Color BannerColor = new Color(1f, 0.82f, 0.2f, 1f);
        private static readonly Color WarningColor = new Color(1f, 0.15f, 0.1f, 1f);

        private EnemyHealth _health;
        private EnemyController _controller;
        private EnemyKind _kind;
        private LineRenderer _ring;
        private GameObject _ringObject;
        private GameObject _markerObject;
        private MeshRenderer _markerRenderer;

        private Func<float, Vector3, float> _armorModifier;
        private Func<float, Vector3, float> _barrierModifier;
        private float _barrierShield;
        private float _barrierLastHitTime;
        private float _originalKnockbackScale;
        private bool _knockbackOverridden;

        private Vector3 _deathPosition;
        private bool _initialized;
        private bool _subscribed;
        private bool _diedHandled;
        private bool _rewardGranted;
        private bool _bannerRegistered;

        /// <summary>当前精英的词缀类型。</summary>
        public AffixType Type { get; private set; }

        /// <summary>是否精英（挂了本组件的敌人恒为 true）。</summary>
        public bool IsElite => true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveBanners.Clear();
        }

        /// <summary>
        /// 给已按配表初始化好的敌人挂上精英词缀：放大生命与体型、建立光环和标记，并应用词缀效果。
        /// 返回挂上的组件；敌人或 EnemyHealth 无效时返回 null。
        /// </summary>
        public static EnemyAffix Attach(GameObject enemy, EnemyKind kind, AffixType affixType)
        {
            if (enemy == null) return null;

            EnemyHealth health = enemy.GetComponent<EnemyHealth>();
            if (health == null) return null;

            EnemyAffix existing = enemy.GetComponent<EnemyAffix>();
            if (existing != null) return existing;

            EnemyAffix affix = enemy.AddComponent<EnemyAffix>();
            affix.Type = affixType;
            affix._kind = kind;
            affix._health = health;
            affix._controller = enemy.GetComponent<EnemyController>();
            affix._initialized = true;

            float healthMultiplier = EliteHealthMultiplier * (affixType == AffixType.Swift ? SwiftHealthMultiplier : 1f);
            health.SetMaxHealth(Mathf.Max(1f, health.MaxHealth * healthMultiplier));
            enemy.transform.localScale *= EliteScaleMultiplier;

            HealthPickupDropper dropper = enemy.GetComponent<HealthPickupDropper>();
            if (dropper != null) dropper.Suppress();

            affix.BuildVisuals(ColorFor(affixType));
            affix.SubscribeDied();

            switch (affixType)
            {
                case AffixType.Swift:
                    if (affix._controller != null)
                    {
                        affix._controller.SetSpeedMultiplier(affix, SwiftSpeedMultiplier);
                        affix._controller.SetAttackRateMultiplier(affix, SwiftAttackRateMultiplier);
                    }
                    break;

                case AffixType.Armored:
                    affix._armorModifier = (amount, _) => Mathf.Max(amount - ArmoredFlatReduction, amount * ArmoredMinRatio);
                    health.AddDamageModifier(affix._armorModifier);
                    break;

                case AffixType.Barrier:
                    affix._barrierShield = BarrierMaxShield;
                    affix._barrierLastHitTime = Time.time;
                    affix._barrierModifier = affix.ModifyBarrierDamage;
                    health.AddDamageModifier(affix._barrierModifier);
                    affix.UpdateBarrierState();
                    break;

                case AffixType.Banner:
                    affix.RegisterBanner();
                    break;
            }

            return affix;
        }

        /// <summary>
        /// 查询指定位置是否受战旗光环影响：10 米内存在存活的战旗精英时返回移速 ×1.25、攻击频率 ×1.2，
        /// 多个战旗不叠加；无光环、或自身是精英 / Boss 时返回 1, 1。
        /// </summary>
        public static void GetBannerMultipliers(Vector3 position, EnemyController self, out float speedMultiplier, out float attackRateMultiplier)
        {
            speedMultiplier = 1f;
            attackRateMultiplier = 1f;

            if (self != null)
            {
                if (self.GetComponent<EnemyAffix>() != null) return;
                EnemyTag tag = self.GetComponent<EnemyTag>();
                if (tag != null && tag.IsBoss) return;
            }

            for (int i = ActiveBanners.Count - 1; i >= 0; i--)
            {
                EnemyAffix banner = ActiveBanners[i];
                if (banner == null)
                {
                    ActiveBanners.RemoveAt(i);
                    continue;
                }
                if (!banner._initialized || banner.Type != AffixType.Banner) continue;
                if (banner._diedHandled || !banner.isActiveAndEnabled) continue;
                if (banner._health != null && banner._health.IsDead) continue;

                Vector3 delta = banner.transform.position - position;
                delta.y = 0f;
                if (delta.sqrMagnitude > BannerRadius * BannerRadius) continue;

                speedMultiplier = BannerSpeedMultiplier;
                attackRateMultiplier = BannerAttackRateMultiplier;
                return;
            }
        }

        private void Awake()
        {
            _health = GetComponent<EnemyHealth>();
            _controller = GetComponent<EnemyController>();
        }

        private void OnEnable()
        {
            if (_initialized && Type == AffixType.Banner) RegisterBanner();
        }

        private void OnDisable()
        {
            if (_bannerRegistered || Type == AffixType.Banner) UnregisterBanner();
        }

        private void OnDestroy()
        {
            if (_subscribed && _health != null) _health.Died -= OnDied;
            _subscribed = false;

            if (_armorModifier != null && _health != null)
            {
                _health.RemoveDamageModifier(_armorModifier);
                _armorModifier = null;
            }
            if (_barrierModifier != null && _health != null)
            {
                _health.RemoveDamageModifier(_barrierModifier);
                _barrierModifier = null;
            }

            if (_controller != null)
            {
                _controller.ClearSpeedModifier(this);
                _controller.ClearAttackRateModifier(this);
                if (_knockbackOverridden) _controller.KnockbackScale = _originalKnockbackScale;
            }
            _knockbackOverridden = false;

            UnregisterBanner();

            DestroyVisual(ref _ringObject);
            DestroyVisual(ref _markerObject);
            _ring = null;
            _markerRenderer = null;
        }

        private void Update()
        {
            if (!_initialized || Type != AffixType.Barrier) return;
            if (_health == null || _health.IsDead) return;
            if (_barrierShield >= BarrierMaxShield) return;
            if (Time.time - _barrierLastHitTime < BarrierRegenDelay) return;

            float before = _barrierShield;
            _barrierShield = Mathf.Min(BarrierMaxShield, _barrierShield + BarrierRegenPerSecond * Time.deltaTime);
            if (before <= 0f && _barrierShield > 0f) UpdateBarrierState();
        }

        private void SubscribeDied()
        {
            if (_subscribed || _health == null) return;
            _health.Died += OnDied;
            _subscribed = true;
        }

        private void OnDied(EnemyHealth enemy)
        {
            if (_diedHandled) return;
            _diedHandled = true;
            _deathPosition = transform.position;

            switch (Type)
            {
                case AffixType.Splitting:
                    SpawnSplitChildren();
                    break;

                case AffixType.Volatile:
                    StartCoroutine(VolatileExplosion());
                    break;

                case AffixType.Banner:
                    UnregisterBanner();
                    if (_ringObject != null) _ringObject.SetActive(false);
                    break;
            }

            GrantEliteReward();
        }

        private void GrantEliteReward()
        {
            if (_rewardGranted) return;
            _rewardGranted = true;

            HealthPickup.SpawnBonus(transform.position, EliteBonusHeal);
            GameDirector game = GameDirector.Instance;
            if (game != null && game.Equipment != null) game.Equipment.ReduceCooldown(EliteCooldownReduction);
        }

        private void SpawnSplitChildren()
        {
            Vector3 baseScale = transform.localScale / EliteScaleMultiplier;
            Vector3 childScale = baseScale * SplitScaleRatio;
            float offset = Mathf.Max(0.45f, SplitOffset * Mathf.Abs(baseScale.x));

            Vector3 right = transform.right;
            right.y = 0f;
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
            right.Normalize();

            float childMaxHealth = _health != null ? _health.MaxHealth * SplitHealthRatio : 1f;

            SpawnSplitChild(_deathPosition - right * offset, childScale, childMaxHealth);
            SpawnSplitChild(_deathPosition + right * offset, childScale, childMaxHealth);
        }

        private void SpawnSplitChild(Vector3 position, Vector3 scale, float maxHealth)
        {
            GameObject child = Instantiate(gameObject, position, transform.rotation);
            child.name = gameObject.name + "/Split";
            child.transform.localScale = scale;

            EnemyAffix childAffix = child.GetComponent<EnemyAffix>();
            if (childAffix != null) Destroy(childAffix);

            HealthPickupDropper dropper = child.GetComponent<HealthPickupDropper>();
            if (dropper != null) Destroy(dropper);

            Transform childRing = child.transform.Find(RingObjectName);
            if (childRing != null) Destroy(childRing.gameObject);
            Transform childMarker = child.transform.Find(MarkerObjectName);
            if (childMarker != null) Destroy(childMarker.gameObject);

            Collider childCollider = child.GetComponent<Collider>();
            if (childCollider != null) childCollider.enabled = true;

            EnemyHealth childHealth = child.GetComponent<EnemyHealth>();
            if (childHealth != null) childHealth.SetMaxHealth(Mathf.Max(1f, maxHealth));

            EnemyController childController = child.GetComponent<EnemyController>();
            if (childController != null) childController.MoveSpeed *= SplitSpeedMultiplier;

            GameDirector game = GameDirector.Instance;
            if (game != null && game.Spawner != null && childHealth != null)
            {
                game.Spawner.Register(childHealth, _kind);
            }
        }

        private IEnumerator VolatileExplosion()
        {
            Vector3 position = _deathPosition;
            GameObject warning = SpawnWarningRing(position, VolatileRadius, VolatileDelay);

            yield return new WaitForSeconds(VolatileDelay);

            if (warning != null) Destroy(warning);

            AreaDamage.Apply(position, VolatileRadius, VolatilePlayerDamage, DamageTarget.Player, horizontalOnly: true);
            AreaDamage.Apply(position, VolatileRadius, VolatileEnemyDamage, DamageTarget.Enemies, exclude: _health, horizontalOnly: true);
            ImpactFlash.Spawn(position + Vector3.up * 1f, 2.5f);
        }

        private float ModifyBarrierDamage(float amount, Vector3 hitPoint)
        {
            if (amount <= 0f) return amount;

            _barrierLastHitTime = Time.time;
            if (_barrierShield <= 0f) return amount;

            float absorbed = Mathf.Min(_barrierShield, amount);
            _barrierShield -= absorbed;
            float remaining = amount - absorbed;
            if (_barrierShield <= 0f)
            {
                _barrierShield = 0f;
                UpdateBarrierState();
            }
            return Mathf.Max(0f, remaining);
        }

        private void UpdateBarrierState()
        {
            Color color = _barrierShield > 0f ? BarrierColor : BarrierBrokenColor;
            Material material = FxMaterials.Unlit(color);
            if (_ring != null) _ring.sharedMaterial = material;
            if (_markerRenderer != null) _markerRenderer.sharedMaterial = material;
            UpdateBarrierKnockback();
        }

        private void UpdateBarrierKnockback()
        {
            if (_controller == null) return;

            if (_barrierShield > 0f)
            {
                if (!_knockbackOverridden)
                {
                    _originalKnockbackScale = _controller.KnockbackScale;
                    _knockbackOverridden = true;
                }
                _controller.KnockbackScale = 0f;
            }
            else if (_knockbackOverridden)
            {
                _controller.KnockbackScale = _originalKnockbackScale;
                _knockbackOverridden = false;
            }
        }

        private void RegisterBanner()
        {
            if (Type != AffixType.Banner) return;
            if (!ActiveBanners.Contains(this)) ActiveBanners.Add(this);
            _bannerRegistered = true;
        }

        private void UnregisterBanner()
        {
            ActiveBanners.Remove(this);
            _bannerRegistered = false;
        }

        private void BuildVisuals(Color color)
        {
            float scaleX = Mathf.Max(0.001f, Mathf.Abs(transform.localScale.x));
            float scaleY = Mathf.Max(0.001f, Mathf.Abs(transform.localScale.y));
            float worldRadius = Type == AffixType.Banner
                ? BannerRadius
                : Mathf.Clamp(0.7f * scaleX, 0.7f, 0.9f);
            float localRadius = worldRadius / scaleX;

            _ringObject = new GameObject(RingObjectName);
            _ringObject.layer = gameObject.layer;
            _ringObject.transform.SetParent(transform, false);
            _ringObject.transform.localPosition = new Vector3(0f, 0.06f / scaleY, 0f);
            _ringObject.transform.localRotation = Quaternion.identity;

            int segments = Type == AffixType.Banner ? 64 : 32;
            _ring = _ringObject.AddComponent<LineRenderer>();
            _ring.useWorldSpace = false;
            _ring.loop = true;
            _ring.alignment = LineAlignment.View;
            _ring.textureMode = LineTextureMode.Stretch;
            _ring.positionCount = segments;
            _ring.widthMultiplier = (Type == AffixType.Banner ? 0.16f : 0.1f) / scaleX;
            _ring.startColor = Color.white;
            _ring.endColor = Color.white;
            _ring.sharedMaterial = FxMaterials.Unlit(color);
            _ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ring.receiveShadows = false;

            for (int i = 0; i < segments; i++)
            {
                float angle = Mathf.PI * 2f * i / segments;
                _ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * localRadius, 0f, Mathf.Sin(angle) * localRadius));
            }

            _markerObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _markerObject.name = MarkerObjectName;
            _markerObject.layer = gameObject.layer;
            RemoveCollider(_markerObject);

            float markerWorldHeight = 2.15f;
            Collider bodyCollider = GetComponent<Collider>();
            if (bodyCollider != null)
            {
                float top = bodyCollider.bounds.max.y - transform.position.y;
                markerWorldHeight = Mathf.Max(1.2f, top + 0.35f);
            }

            Transform markerTransform = _markerObject.transform;
            markerTransform.SetParent(transform, false);
            markerTransform.localPosition = new Vector3(0f, markerWorldHeight / scaleY, 0f);
            markerTransform.localRotation = Quaternion.Euler(45f, 45f, 45f);
            markerTransform.localScale = Vector3.one * (0.24f / scaleX);

            _markerRenderer = _markerObject.GetComponent<MeshRenderer>();
            if (_markerRenderer != null)
            {
                _markerRenderer.sharedMaterial = FxMaterials.Unlit(color);
                _markerRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _markerRenderer.receiveShadows = false;
            }
        }

        private static GameObject SpawnWarningRing(Vector3 position, float radius, float duration)
        {
            if (radius <= 0f) return null;

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "AffixVolatileWarning";
            RemoveCollider(go);
            go.transform.position = new Vector3(position.x, position.y + 0.06f, position.z);
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = new Vector3(radius * 2f, 0.05f, radius * 2f);

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = FxMaterials.Unlit(WarningColor);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            Destroy(go, duration);
            return go;
        }

        private static void RemoveCollider(GameObject go)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider == null) return;
            collider.enabled = false;
            Destroy(collider);
        }

        private static void DestroyVisual(ref GameObject visual)
        {
            if (visual == null) return;
            Destroy(visual);
            visual = null;
        }

        private static Color ColorFor(AffixType affixType)
        {
            switch (affixType)
            {
                case AffixType.Swift: return SwiftColor;
                case AffixType.Armored: return ArmoredColor;
                case AffixType.Splitting: return SplittingColor;
                case AffixType.Volatile: return VolatileColor;
                case AffixType.Barrier: return BarrierColor;
                case AffixType.Banner: return BannerColor;
                default: return Color.white;
            }
        }
    }
}
