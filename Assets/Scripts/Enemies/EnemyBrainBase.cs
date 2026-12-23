using RogueTPS.Characters;
using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// 外部敌人 AI 的基类。挂在敌人根节点上之后，EnemyController 只负责重力、击退和移动，
    /// 方向与攻击由子类的 Think 决定。蜂群 / 重装 / Boss 不用它，沿用 EnemyController 自带的近战。
    /// 子类不要再写 Awake（会盖掉基类的），初始化放在 OnAwake。
    /// </summary>
    public abstract class EnemyBrainBase : MonoBehaviour
    {
        /// <summary>移动与击退的执行者（EnemyController）。预制体缺这个组件时不会移动。</summary>
        protected EnemyController Motor { get; private set; }

        protected EnemyHealth Health { get; private set; }

        protected CharacterVisual Visual { get; private set; }

        private void Awake()
        {
            Motor = GetComponent<EnemyController>();
            Health = GetComponent<EnemyHealth>();
            Visual = GetComponent<CharacterVisual>();
            if (Motor != null) Motor.SetBrain(this);
            OnAwake();
        }

        protected virtual void OnAwake()
        {
        }

        /// <summary>
        /// 由 EnemyController 在每帧移动前调用（只在能行动时调用）。
        /// 返回本帧的水平期望速度；faceDirection 是期望朝向。
        /// </summary>
        public abstract Vector3 Think(float dt, Transform target, out Vector3 faceDirection);

        /// <summary>按地图倍率缩放这个 AI 自己的伤害（远程弹丸 / 自爆爆炸）。默认什么都不做。</summary>
        public virtual void ScaleDamage(float scale)
        {
        }

        /// <summary>到目标的水平距离、水平方向（距离太近时用自身朝向兜底）。</summary>
        protected void GetFlatTarget(Transform target, out float distance, out Vector3 direction)
        {
            Vector3 to = target != null ? target.position - transform.position : transform.forward;
            to.y = 0f;
            distance = to.magnitude;
            direction = distance > 0.01f ? to / distance : transform.forward;
        }
    }
}
