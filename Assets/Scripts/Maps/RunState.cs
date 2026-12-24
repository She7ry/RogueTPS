using System.Collections.Generic;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Maps
{
    /// <summary>
    /// 一局游戏的跨地图状态：挂在 DontDestroyOnLoad 的空物体上，场景重载时把构筑、武器和血量带到下一张地图。
    /// 没有这个对象时按新一局处理（从地图 1 第 1 波开始）；按 R 重开时销毁它。
    /// 键是 UpgradeCatalog.All 里的静态实例引用，不随场景销毁，所以不用序列化。
    /// </summary>
    public sealed class RunState : MonoBehaviour
    {
        public static RunState Instance { get; private set; }

        /// <summary>下一张地图在 maps 数组里的下标。</summary>
        public int MapIndex;

        public string WeaponName;

        /// <summary>通用修正的快照副本。</summary>
        public WeaponModifiers General;

        /// <summary>按类别保存的专有修正快照副本（含当前休眠的槽）。</summary>
        public Dictionary<WeaponType, WeaponModifiers> Exclusive;

        /// <summary>已获得的 Buff 卡，按获得顺序。</summary>
        public List<UpgradeDefinition> BuffOrder;

        /// <summary>每张 Buff 卡的层数。</summary>
        public Dictionary<UpgradeDefinition, int> Stacks;

        public float MaxHealth;
        public float Health;
        public float MoveSpeed;
        public int Rerolls;

        /// <summary>条件型增益的两个加成值（从卡叠出来的派生值，直接捕获数值）。</summary>
        public float LowHealthDamageBonus;
        public float KillFrenzyBonus;

        /// <summary>各把枪的改装等级（Mk 等级，1 = Mk.I）。没记录的枪按 1 级算。</summary>
        public Dictionary<string, int> WeaponLevels;

        /// <summary>ConditionalBuffs.ExportState 导出的跨图条件增益（顺序见 ConditionalBuffs）。</summary>
        public float[] ConditionalState;

        /// <summary>本局是否已经应用过天赋加成（每局只应用一次，切图不重复加）。</summary>
        public bool TalentsApplied;

        /// <summary>护盾 / 护甲 / 荆棘的跨图快照。</summary>
        public float MaxShield;
        public float Shield;
        public float ShieldRegenPerSecond = 10f;
        public float ShieldRegenDelay = 4f;
        public float Armor;
        public float ThornsDamage;

        /// <summary>新建（或取回）本局状态对象。</summary>
        public static RunState Create()
        {
            if (Instance != null) return Instance;

            var go = new GameObject("RunState");
            DontDestroyOnLoad(go);
            return go.AddComponent<RunState>();
        }

        /// <summary>丢弃本局状态：下一张场景按新一局开始。</summary>
        public static void Reset()
        {
            if (Instance == null) return;

            RunState state = Instance;
            Instance = null;
            Destroy(state.gameObject);
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }
    }
}
