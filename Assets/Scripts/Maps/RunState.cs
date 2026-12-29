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

        /// <summary>冲刺可用充能数；-1 = 未记录（按满充能恢复）。</summary>
        public int DashCharges = -1;
        public float DashRechargeTimer;

        /// <summary>主动装备（B5）：装备 ID、星级、主槽剩余冷却与各充能层计时。</summary>
        public string EquipmentId;
        public int EquipmentStars = 1;
        public float EquipmentCooldownRemaining;
        public float[] EquipmentChargeTimers;

        /// <summary>核心异能（B4）：稳定 ID 与「本局是否已经展示过开局三选一」标记。</summary>
        public string CoreRelicId;
        public bool CoreRelicOffered;

        /// <summary>局内货币「晶币」（E1）：当前钱包与累计获得（结算面板用）。</summary>
        public int Coins;
        public int CoinsEarned;

        /// <summary>双武器槽（B2）：槽 0 主手 / 槽 1 副手，以及当前手持槽位；WeaponName 始终同步为当前手持枪。</summary>
        public List<string> WeaponSlots;
        public int ActiveWeaponSlot;

        /// <summary>弹匣与换弹（C3）：各把枪剩余弹药与当前换弹剩余时间。</summary>
        public Dictionary<string, int> WeaponAmmo;
        public float ReloadRemaining;

        /// <summary>武器超频（C4）：编码 "weaponName:overclockId" 的列表，跨图保留。</summary>
        public List<string> OverclockKeys;

        /// <summary>分支光柱路线（E3）：下一图待生效的路线修正与当前图已生效的路线修正。</summary>
        public string PendingRouteModifier;
        public string ActiveRouteModifier;

        /// <summary>惩罚契约与规则变体试炼（F2）。ActivePactIds 编码 "id:tier"。</summary>
        public int ActiveHeat;
        public List<string> ActivePactIds;
        public string ActiveChallengePackId;

        /// <summary>角色战术原型与觉醒（F4）。</summary>
        public string ArchetypeId;
        public int PendingAwakenings;
        public List<string> AwakeningIds;

        /// <summary>本局统计（F6 结算回顾）：跨图累计，死亡/撤退后用于结算。</summary>
        public float RunTime;
        public int TotalKills;
        public float TotalDamageDealt;
        public float BestSingleHit;
        public int BossesKilled;
        public bool TalentSettled;
        public bool RunEndedByRetreat;
        public List<string> NewlyUnlockedIds;

        /// <summary>本局起始地图下标（死亡面板「再来一局」直接重开起点图用）。</summary>
        public int StartMapIndex;

        /// <summary>F2 祸福同箱是否已发放开局卡组（每局一次）。</summary>
        public bool FortuneBoxGranted;

        /// <summary>F5 无尽每过一个 Boss 额外 +3 结算天赋点的累计值。</summary>
        public int EndlessBossBonusPoints;

        /// <summary>F2 囤货诅咒（HoardCurse）生命上限惩罚重算所需的基准上限与已扣值。</summary>
        public float HoardBaseMaxHealth;
        public float HoardAppliedPenalty;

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
