using UnityEngine;

namespace RogueTPS.Combat
{
    /// <summary>
    /// 一切能受伤的对象：敌人、玩家、爆炸桶。武器命中和范围伤害只认这个接口，不认具体类型。
    /// </summary>
    public interface IDamageable
    {
        /// <summary>是否已经死亡（爆炸桶：是否已经爆炸）。</summary>
        bool IsDead { get; }

        /// <summary>
        /// 扣血并返回实际扣掉的生命（不超过受击前的剩余生命）。
        /// 已死亡或 amount &lt;= 0 时返回 0，且不触发任何事件。
        /// </summary>
        float TakeDamage(float amount, Vector3 hitPoint);
    }
}
