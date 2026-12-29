using System.Collections.Generic;
using RogueTPS.Enemies;
using UnityEngine;

namespace RogueTPS.Combat
{
    /// <summary>范围伤害打谁：只打敌人 / 只打玩家 / 都打。</summary>
    public enum DamageTarget
    {
        Enemies,
        Player,
        All
    }

    /// <summary>
    /// 范围伤害工具：按层筛目标、按 IDamageable 结算；同一个对象有多个碰撞体时，同一次范围伤害只算一次。
    /// 爆炸桶、自爆敌人和之后的机制卡都走这里，不再各写一份 OverlapSphere。
    /// </summary>
    public static class AreaDamage
    {
        private static readonly HashSet<string> WarnedLayers = new HashSet<string>();

        /// <summary>按目标类型（敌人层 / 玩家层）施加范围伤害，返回命中的对象数。</summary>
        public static int Apply(Vector3 center, float radius, float damage, DamageTarget target,
            IDamageable exclude = null, bool horizontalOnly = false, DamageSourceTag source = DamageSourceTag.Unknown)
        {
            return Apply(center, radius, damage, (LayerMask)MaskFor(target), exclude, horizontalOnly, source);
        }

        /// <summary>按显式层掩码施加范围伤害，返回命中的对象数。</summary>
        public static int Apply(Vector3 center, float radius, float damage, LayerMask layerMask,
            IDamageable exclude = null, bool horizontalOnly = false, DamageSourceTag source = DamageSourceTag.Unknown)
        {
            if (damage <= 0f || radius <= 0f) return 0;

            // 去重集合是方法内局部变量：嵌套调用（爆炸桶连锁）不会互相清空。
            var targets = new HashSet<IDamageable>();
            Gather(center, radius, layerMask, targets, horizontalOnly);
            if (exclude != null) targets.Remove(exclude);

            int count = 0;
            foreach (IDamageable target in targets)
            {
                if (target == null || target.IsDead) continue; // 结算过程中可能被前面的爆炸连锁炸死
                Vector3 point = PointOf(target, center);
                if (target is EnemyHealth enemy)
                {
                    enemy.TakeDamage(damage, point, source, false);
                }
                else
                {
                    target.TakeDamage(damage, point);
                }
                count++;
            }
            return count;
        }

        /// <summary>只收集、不结算：把范围内还活着的 IDamageable 去重后放进 results，返回新增的数量。</summary>
        public static int Collect(Vector3 center, float radius, LayerMask layerMask, HashSet<IDamageable> results, bool horizontalOnly = false)
        {
            if (results == null || radius <= 0f) return 0;
            int before = results.Count;
            Gather(center, radius, layerMask, results, horizontalOnly);
            return results.Count - before;
        }

        /// <summary>收集范围内的目标并去重；Apply 与 Collect 共用这一份收集逻辑。</summary>
        private static void Gather(Vector3 center, float radius, LayerMask layerMask, HashSet<IDamageable> results, bool horizontalOnly)
        {
            Collider[] hits = Physics.OverlapSphere(center, radius, layerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider hit = hits[i];
                if (hit == null) continue;

                IDamageable target = hit.GetComponentInParent<IDamageable>();
                if (target == null || target.IsDead) continue;
                if (!results.Add(target)) continue; // 一个对象多个碰撞体：同一次只算一次

                if (!horizontalOnly) continue;

                // 水平距离按对象根节点量：和自爆敌人原来"按脚下位置量水平距离"的判定保持一致。
                Vector3 to = PointOf(target, hit.transform.position) - center;
                to.y = 0f;
                if (to.sqrMagnitude > radius * radius) results.Remove(target);
            }
        }

        private static Vector3 PointOf(IDamageable target, Vector3 fallback)
        {
            return target is Component component ? component.transform.position : fallback;
        }

        /// <summary>敌人层掩码：调用方需要自己遍历命中目标（例如附加击退 / 减速）时用它做 Collect。</summary>
        public static int EnemyLayerMask => MaskFor(DamageTarget.Enemies);

        private static int MaskFor(DamageTarget target)
        {
            switch (target)
            {
                case DamageTarget.Enemies: return LayerOf("Enemy");
                case DamageTarget.Player: return LayerOf("Player");
                default: return LayerOf("Enemy") | LayerOf("Player");
            }
        }

        /// <summary>层名不存在时掩码为 0（打不到任何对象），并只警告一次。</summary>
        private static int LayerOf(string layerName)
        {
            int layer = LayerMask.NameToLayer(layerName);
            if (layer >= 0) return 1 << layer;

            if (WarnedLayers.Add(layerName))
            {
                Debug.LogWarning($"[AreaDamage] 工程里没有 \"{layerName}\" 层，按该层筛选的范围伤害不会命中任何对象。");
            }
            return 0;
        }
    }
}
