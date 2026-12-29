using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>战术敌人角色类型：盾卫兵、激光狙击兵、冲锋破城兵。</summary>
    public enum TacticalRole
    {
        Shielder,
        Sniper,
        Charger
    }

    /// <summary>
    /// 把战术角色行为挂到已实例化的基础敌人上。
    /// 不修改 EnemyTag.Kind，保留刷怪器原本的记账、计数与掉落归属。
    /// </summary>
    public static class TacticalEnemyFactory
    {
        private const float ShielderMoveSpeed = 2.8f;
        private const float SniperMoveSpeed = 2.0f;
        private const float ChargerMoveSpeed = 3.0f;

        /// <summary>按角色补齐/替换 AI 组件并设置基础移动速度；重复调用不会叠加同类组件。</summary>
        public static void Attach(GameObject enemy, TacticalRole role)
        {
            if (enemy == null) return;

            EnemyController controller = EnsureController(enemy);
            switch (role)
            {
                case TacticalRole.Shielder:
                    // 盾卫兵沿用 Heavy 的近战逻辑，只额外挂减伤与破盾组件。
                    if (controller != null) controller.MoveSpeed = ShielderMoveSpeed;
                    EnsureShielder(enemy);
                    break;

                case TacticalRole.Sniper:
                    // 预制体自带的 RangedEnemyBrain 不能再抢开火；SetBrain 会立即接管实际执行权。
                    RemoveBrain<RangedEnemyBrain>(enemy);
                    SniperUnitBrain sniper = enemy.GetComponent<SniperUnitBrain>();
                    if (sniper == null) sniper = enemy.AddComponent<SniperUnitBrain>();
                    if (controller != null)
                    {
                        controller.MoveSpeed = SniperMoveSpeed;
                        controller.SetBrain(sniper);
                    }
                    break;

                case TacticalRole.Charger:
                    // Bomber 预制体自带引信 AI，必须移除，否则可能残留并在切换前被驱动。
                    RemoveBrain<BomberEnemyBrain>(enemy);
                    ChargerBrain charger = enemy.GetComponent<ChargerBrain>();
                    if (charger == null) charger = enemy.AddComponent<ChargerBrain>();
                    if (controller != null)
                    {
                        controller.MoveSpeed = ChargerMoveSpeed;
                        controller.SetBrain(charger);
                    }
                    break;
            }
        }

        private static EnemyController EnsureController(GameObject enemy)
        {
            EnemyController controller = enemy.GetComponent<EnemyController>();
            if (controller == null) controller = enemy.AddComponent<EnemyController>();
            return controller;
        }

        private static void EnsureShielder(GameObject enemy)
        {
            ShieldbearerComponent shield = enemy.GetComponent<ShieldbearerComponent>();
            if (shield == null) enemy.AddComponent<ShieldbearerComponent>();
        }

        private static void RemoveBrain<T>(GameObject enemy) where T : EnemyBrainBase
        {
            T brain = enemy.GetComponent<T>();
            if (brain != null) UnityEngine.Object.Destroy(brain);
        }
    }
}
