using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// 敌人的身份标记：刷怪时挂到每个敌人根节点上，记录类型、是否 Boss、属于第几波。
    /// 预制体上可以没有它，WaveSpawner 生成时会补上。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyTag : MonoBehaviour
    {
        /// <summary>敌人类型。</summary>
        public EnemyKind Kind { get; private set; }

        /// <summary>是不是 Boss。</summary>
        public bool IsBoss => Kind == EnemyKind.Boss;

        /// <summary>生成时所在的波次。</summary>
        public int Wave { get; private set; }

        public void Initialize(EnemyKind kind, int wave)
        {
            Kind = kind;
            Wave = wave;
        }
    }
}
