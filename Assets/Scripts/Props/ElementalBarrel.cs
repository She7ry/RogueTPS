using System.Collections.Generic;
using RogueTPS.Audio;
using RogueTPS.Combat;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Player;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>元素桶类型：寒冰 / 雷暴。</summary>
    public enum ElementalBarrelKind
    {
        Ice,
        Thunder
    }

    /// <summary>
    /// E5 元素桶：累计受到 30 点伤害后爆炸。
    /// 寒冰桶对 5.5 m 内敌人施加冻结（精英与 Boss 改为减速）；雷暴桶对 12 m 内最近 6 个敌人造成 180% 武器伤害并短暂麻痹。
    /// 两者都不伤害玩家、其他桶，也不计入刷怪器敌人账本。
    /// </summary>
    public sealed class ElementalBarrel : MonoBehaviour, IDamageable
    {
        private const float MaxHealth = 30f;
        private const float IceRadius = 5.5f;
        private const float IceFreezeDuration = 2f;
        private const float EliteSlowPercent = 0.4f;
        private const float EliteSlowDuration = 2.5f;
        private const float ThunderRadius = 12f;
        private const int ThunderMaxTargets = 6;
        private const float ThunderDamageRatio = 1.8f;
        private const float ThunderFallbackDamage = 60f;
        private const float ThunderParalyzePercent = 0.6f;
        private const float ThunderParalyzeDuration = 0.5f;
        private const float EffectHeight = 0.8f;

        private static readonly Color IceBodyColor = new Color(0.42f, 0.82f, 1f, 1f);
        private static readonly Color IceHighlightColor = new Color(0.78f, 0.96f, 1f, 1f);
        private static readonly Color ThunderBodyColor = new Color(0.92f, 0.66f, 0.16f, 1f);
        private static readonly Color ThunderHighlightColor = new Color(1f, 0.9f, 0.42f, 1f);

        private Collider _collider;

        /// <summary>累计爆炸过的元素桶数量（测试观察用）。</summary>
        public static int ExplodedCount { get; private set; }

        /// <summary>本桶的类型。</summary>
        public ElementalBarrelKind Kind { get; private set; }

        /// <summary>是否已经爆炸。</summary>
        public bool IsExploded { get; private set; }

        /// <summary>IDamageable：元素桶的「死亡」就是已经爆炸。</summary>
        public bool IsDead => IsExploded;

        /// <summary>已经累计受到的伤害。</summary>
        public float DamageTaken { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ExplodedCount = 0;
        }

        /// <summary>在指定位置创建一个元素桶（位置通常为地面 y = 0）。</summary>
        public static ElementalBarrel Create(Vector3 position, ElementalBarrelKind kind)
        {
            var root = new GameObject(kind == ElementalBarrelKind.Ice ? "IceBarrel" : "ThunderBarrel");
            root.layer = 0;
            root.transform.position = position;

            CapsuleCollider collider = root.AddComponent<CapsuleCollider>();
            collider.radius = 0.45f;
            collider.height = 1.4f;
            collider.center = new Vector3(0f, 0.7f, 0f);
            collider.isTrigger = false;

            BuildVisual(root.transform, kind);

            ElementalBarrel barrel = root.AddComponent<ElementalBarrel>();
            barrel.Kind = kind;
            barrel._collider = collider;
            Physics.SyncTransforms();
            return barrel;
        }

        /// <summary>受击入口：累计伤害达到 30 时爆炸并销毁自己；返回本次计入的伤害。</summary>
        public float TakeDamage(float amount, Vector3 hitPoint)
        {
            if (IsExploded || amount <= 0f) return 0f;

            DamageTaken += amount;
            SfxPlayer.PlayHit();
            if (DamageTaken >= MaxHealth) Explode();
            return amount;
        }

        /// <summary>立刻爆炸；已经爆炸过时什么也不做。</summary>
        public void Explode()
        {
            if (IsExploded) return;
            IsExploded = true;
            ExplodedCount++;

            if (_collider != null) _collider.enabled = false;

            Vector3 center = transform.position;
            Vector3 effectCenter = center + Vector3.up * EffectHeight;
            if (Kind == ElementalBarrelKind.Ice) ExplodeIce(center, effectCenter);
            else ExplodeThunder(center, effectCenter);

            Destroy(gameObject);
        }

        private static void ExplodeIce(Vector3 center, Vector3 effectCenter)
        {
            List<EnemyHealth> enemies = CollectEnemies(center, IceRadius);
            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyHealth enemy = enemies[i];
                if (enemy == null || enemy.IsDead) continue;

                EnemyController controller = enemy.GetComponent<EnemyController>();
                if (controller == null) continue;

                EnemyTag tag = enemy.GetComponent<EnemyTag>();
                bool boss = tag != null && tag.IsBoss;
                EnemyAffix affix = enemy.GetComponent<EnemyAffix>();
                bool elite = affix != null && affix.IsElite;
                if (boss || elite) controller.ApplySlow(EliteSlowPercent, EliteSlowDuration);
                else controller.ApplyFreeze(IceFreezeDuration);
            }

            SpawnRing(center, IceRadius, IceHighlightColor, 0.18f, 0.35f);
            ImpactFlash.Spawn(effectCenter, 2.2f);
        }

        private static void ExplodeThunder(Vector3 center, Vector3 effectCenter)
        {
            GameDirector game = GameDirector.Instance;
            PlayerWeapon weapon = game != null ? game.PlayerWeapon : null;
            float weaponDamage = weapon != null ? weapon.EffectiveDamage : ThunderFallbackDamage;
            if (weaponDamage <= 0f) weaponDamage = ThunderFallbackDamage;
            float damage = weaponDamage * ThunderDamageRatio;

            List<EnemyHealth> candidates = CollectEnemies(center, ThunderRadius);
            candidates.Sort((a, b) =>
            {
                float aSqr = (a.transform.position - center).sqrMagnitude;
                float bSqr = (b.transform.position - center).sqrMagnitude;
                return aSqr.CompareTo(bSqr);
            });

            int count = Mathf.Min(ThunderMaxTargets, candidates.Count);
            Vector3 previousPoint = effectCenter;
            for (int i = 0; i < count; i++)
            {
                EnemyHealth enemy = candidates[i];
                if (enemy == null || enemy.IsDead) continue;

                Vector3 enemyPosition = enemy.transform.position;
                Vector3 hitPoint = enemyPosition + Vector3.up * EffectHeight;
                Tracer.Spawn(previousPoint, hitPoint);
                previousPoint = hitPoint;

                enemy.TakeDamage(damage, enemyPosition, DamageSourceTag.Environment);
                if (!enemy.IsDead)
                {
                    EnemyController controller = enemy.GetComponent<EnemyController>();
                    if (controller != null) controller.ApplySlow(ThunderParalyzePercent, ThunderParalyzeDuration);
                }
                ImpactFlash.Spawn(hitPoint, 0.9f);
            }

            ImpactFlash.Spawn(effectCenter, 2.6f);
        }

        private static List<EnemyHealth> CollectEnemies(Vector3 center, float radius)
        {
            var results = new List<EnemyHealth>(ThunderMaxTargets);
            var seen = new HashSet<EnemyHealth>();

            Collider[] hits = Physics.OverlapSphere(center, radius, AreaDamage.EnemyLayerMask, QueryTriggerInteraction.Ignore);
            AddEnemies(hits, center, radius, seen, results);

            // 极端情况下（测试场景没有把敌人放到 Enemy 层）兜底按 EnemyHealth 组件收集，仍不波及玩家或其它桶。
            if (results.Count == 0)
            {
                hits = Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Ignore);
                AddEnemies(hits, center, radius, seen, results);
            }
            return results;
        }

        private static void AddEnemies(Collider[] hits, Vector3 center, float radius, HashSet<EnemyHealth> seen, List<EnemyHealth> results)
        {
            if (hits == null) return;
            float radiusSqr = radius * radius;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider hit = hits[i];
                if (hit == null) continue;

                EnemyHealth enemy = hit.GetComponentInParent<EnemyHealth>();
                if (enemy == null || enemy.IsDead) continue;
                if (!seen.Add(enemy)) continue;

                Vector3 delta = enemy.transform.position - center;
                if (delta.sqrMagnitude > radiusSqr) continue;
                results.Add(enemy);
            }
        }

        private static void BuildVisual(Transform parent, ElementalBarrelKind kind)
        {
            Color bodyColor = kind == ElementalBarrelKind.Ice ? IceBodyColor : ThunderBodyColor;
            Color highlightColor = kind == ElementalBarrelKind.Ice ? IceHighlightColor : ThunderHighlightColor;

            GameObject body = CreateVisualPrimitive(PrimitiveType.Cylinder, "Body", parent,
                new Vector3(0f, 0.65f, 0f), new Vector3(0.8f, 0.62f, 0.8f), bodyColor);
            body.transform.localRotation = Quaternion.identity;

            CreateVisualPrimitive(PrimitiveType.Cube, "Core", parent,
                new Vector3(0f, 0.72f, 0f), new Vector3(0.52f, 0.24f, 0.52f), highlightColor);

            GameObject ringObject = new GameObject("TopRing");
            ringObject.layer = 0;
            ringObject.transform.SetParent(parent, false);
            ringObject.transform.localPosition = new Vector3(0f, 1.32f, 0f);
            LineRenderer ring = ringObject.AddComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.alignment = LineAlignment.View;
            ring.textureMode = LineTextureMode.Stretch;
            ring.positionCount = 32;
            ring.widthMultiplier = 0.08f;
            ring.startColor = Color.white;
            ring.endColor = Color.white;
            ring.sharedMaterial = FxMaterials.Unlit(highlightColor);
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.receiveShadows = false;
            for (int i = 0; i < 32; i++)
            {
                float angle = Mathf.PI * 2f * i / 32;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * 0.43f, 0f, Mathf.Sin(angle) * 0.43f));
            }
        }

        private static GameObject CreateVisualPrimitive(PrimitiveType type, string name, Transform parent,
            Vector3 localPosition, Vector3 localScale, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.layer = 0;

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }

            Transform t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = localPosition;
            t.localScale = localScale;

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = FxMaterials.Unlit(color);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            return go;
        }

        private static void SpawnRing(Vector3 center, float radius, Color color, float width, float lifetime)
        {
            if (radius <= 0f) return;

            var go = new GameObject("ElementalBarrelRing");
            go.layer = 0;
            go.transform.position = new Vector3(center.x, center.y + 0.06f, center.z);

            LineRenderer ring = go.AddComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.alignment = LineAlignment.View;
            ring.textureMode = LineTextureMode.Stretch;
            ring.positionCount = 48;
            ring.widthMultiplier = width;
            ring.startColor = Color.white;
            ring.endColor = Color.white;
            ring.sharedMaterial = FxMaterials.Unlit(color);
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.receiveShadows = false;
            for (int i = 0; i < 48; i++)
            {
                float angle = Mathf.PI * 2f * i / 48;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
            }

            Destroy(go, lifetime);
        }
    }
}
