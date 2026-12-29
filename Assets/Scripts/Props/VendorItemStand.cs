using System.Collections.Generic;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Player;
using RogueTPS.Progression;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// E2 行脚商展台：单个售卖的展台，一次交易后售罄。
    /// 造型为无碰撞的底座 + 按商品类型区分的纯色图标，交互靠距离判定。
    /// </summary>
    public sealed class VendorItemStand : MonoBehaviour, IInteractable
    {
        /// <summary>行脚商售卖的商品类型。</summary>
        public enum VendorItemKind
        {
            RareEpicBuff,
            WeaponUpgrade,
            MedKit,
            Rerolls,
            Equipment,
            ShieldSupply
        }

        private const int RareEpicBuffBasePrice = 45;
        private const int WeaponUpgradeBasePrice = 65;
        private const int MedKitBasePrice = 40;
        private const int RerollsBasePrice = 35;
        private const int EquipmentBasePrice = 50;
        private const int ShieldSupplyBasePrice = 30;

        private static readonly Color SoldOutColor = new Color(0.16f, 0.16f, 0.16f, 1f);

        private readonly List<MeshRenderer> _renderers = new List<MeshRenderer>();
        private VendorItemKind _kind;
        private int _price;
        private bool _soldOut;

        /// <summary>商品类型。</summary>
        public VendorItemKind Kind => _kind;

        /// <summary>实际售价（已含折扣与商店价格倍率）。</summary>
        public int Price => _price;

        /// <summary>是否已售罄。</summary>
        public bool IsSoldOut => _soldOut;

        /// <summary>当前是否可购买。</summary>
        public bool CanInteract => !_soldOut;

        /// <summary>交互提示：未售罄显示商品名与现价，售罄显示「已售罄」。</summary>
        public string Prompt
        {
            get
            {
                if (_soldOut) return "已售罄";
                return "按 E 购买：" + DisplayNameFor(_kind) + "（" + _price + " 晶币）";
            }
        }

        /// <summary>各商品类型的基础价格。</summary>
        public static int BasePriceFor(VendorItemKind kind)
        {
            switch (kind)
            {
                case VendorItemKind.RareEpicBuff: return RareEpicBuffBasePrice;
                case VendorItemKind.WeaponUpgrade: return WeaponUpgradeBasePrice;
                case VendorItemKind.MedKit: return MedKitBasePrice;
                case VendorItemKind.Rerolls: return RerollsBasePrice;
                case VendorItemKind.Equipment: return EquipmentBasePrice;
                case VendorItemKind.ShieldSupply: return ShieldSupplyBasePrice;
                default: return 0;
            }
        }

        /// <summary>各商品类型的显示名。</summary>
        public static string DisplayNameFor(VendorItemKind kind)
        {
            switch (kind)
            {
                case VendorItemKind.RareEpicBuff: return "随机稀有/史诗卡";
                case VendorItemKind.WeaponUpgrade: return "当前武器改装 +1";
                case VendorItemKind.MedKit: return "大医疗包";
                case VendorItemKind.Rerolls: return "重掷次数 +2";
                case VendorItemKind.Equipment: return "随机未持有主动装备";
                case VendorItemKind.ShieldSupply: return "护盾补给";
                default: return string.Empty;
            }
        }

        /// <summary>当前是否还存在未持有的主动装备（EquipmentCatalog.All 排除当前装备）。</summary>
        public static bool HasUnownedEquipment(GameDirector game)
        {
            if (game == null) return false;
            EquipmentDefinition current = game.Equipment != null ? game.Equipment.Equipment : null;
            for (int i = 0; i < EquipmentCatalog.All.Count; i++)
            {
                EquipmentDefinition definition = EquipmentCatalog.All[i];
                if (definition != null && definition != current && UnlockManager.IsEquipmentUnlocked(definition.Id)) return true;
            }
            return false;
        }

        /// <summary>从当前未持有的主动装备里随机选一件；全部已持有或没有装备表时返回 null。</summary>
        public static EquipmentDefinition PickRandomUnownedEquipment(GameDirector game)
        {
            if (game == null) return null;
            EquipmentDefinition current = game.Equipment != null ? game.Equipment.Equipment : null;
            var unowned = new List<EquipmentDefinition>(EquipmentCatalog.All.Count);
            for (int i = 0; i < EquipmentCatalog.All.Count; i++)
            {
                EquipmentDefinition definition = EquipmentCatalog.All[i];
                if (definition != null && definition != current && UnlockManager.IsEquipmentUnlocked(definition.Id)) unowned.Add(definition);
            }
            if (unowned.Count == 0) return null;
            return unowned[Random.Range(0, unowned.Count)];
        }

        /// <summary>
        /// 在指定位置创建展台。实际价格 = CeilToInt(basePrice * discount * RunModifiers.ShopPriceMultiplier)。
        /// </summary>
        public static VendorItemStand Create(Vector3 position, VendorItemKind kind, int basePrice, float discount = 1f)
        {
            GameObject root = new GameObject("VendorItem_" + kind);
            root.transform.position = position;

            VendorItemStand stand = root.AddComponent<VendorItemStand>();
            stand._kind = kind;
            float safeBase = Mathf.Max(0, basePrice);
            float safeDiscount = Mathf.Max(0f, discount);
            float multiplier = Mathf.Max(0f, RunModifiers.ShopPriceMultiplier);
            stand._price = Mathf.Max(0, Mathf.CeilToInt(safeBase * safeDiscount * multiplier));
            stand.BuildVisual();
            return stand;
        }

        private void Awake()
        {
            InteractableManager.Register(this);
        }

        private void OnDestroy()
        {
            InteractableManager.Unregister(this);
        }

        private void BuildVisual()
        {
            Color pedestalColor = new Color(0.20f, 0.18f, 0.16f, 1f);
            Color counterColor = new Color(0.32f, 0.29f, 0.24f, 1f);
            AddPart(PropVisuals.CreateBox(transform, "Pedestal", new Vector3(0f, 0.35f, 0f), new Vector3(0.90f, 0.70f, 0.90f), pedestalColor));
            AddPart(PropVisuals.CreateBox(transform, "Counter", new Vector3(0f, 0.76f, 0f), new Vector3(1.02f, 0.12f, 1.02f), counterColor));

            switch (_kind)
            {
                case VendorItemKind.RareEpicBuff:
                    BuildBuffIcon();
                    break;
                case VendorItemKind.WeaponUpgrade:
                    BuildWeaponUpgradeIcon();
                    break;
                case VendorItemKind.MedKit:
                    BuildMedKitIcon();
                    break;
                case VendorItemKind.Rerolls:
                    BuildRerollsIcon();
                    break;
                case VendorItemKind.Equipment:
                    BuildEquipmentIcon();
                    break;
                case VendorItemKind.ShieldSupply:
                    BuildShieldIcon();
                    break;
            }
        }

        private void BuildBuffIcon()
        {
            Color green = new Color(0.32f, 0.82f, 0.48f, 1f);
            Color purple = new Color(0.68f, 0.38f, 0.95f, 1f);
            AddPart(PropVisuals.CreateBox(transform, "BuffGreenCard", new Vector3(-0.16f, 1.10f, 0f), new Vector3(0.30f, 0.56f, 0.10f), green));
            AddPart(PropVisuals.CreateBox(transform, "BuffPurpleCard", new Vector3(0.16f, 1.10f, 0.03f), new Vector3(0.30f, 0.56f, 0.10f), purple));
        }

        private void BuildWeaponUpgradeIcon()
        {
            Color steel = new Color(0.75f, 0.78f, 0.82f, 1f);
            Color head = new Color(0.95f, 0.78f, 0.32f, 1f);
            AddPart(PropVisuals.CreateBox(transform, "WrenchHandle", new Vector3(0f, 1.13f, 0f), new Vector3(0.14f, 0.62f, 0.12f), steel));
            AddPart(PropVisuals.CreateBox(transform, "WrenchHead", new Vector3(0f, 1.50f, 0f), new Vector3(0.42f, 0.16f, 0.14f), head));
        }

        private void BuildMedKitIcon()
        {
            Color white = new Color(0.95f, 0.96f, 0.97f, 1f);
            Color red = new Color(0.90f, 0.20f, 0.20f, 1f);
            AddPart(PropVisuals.CreateBox(transform, "MedKitBox", new Vector3(0f, 0.89f, 0f), new Vector3(0.62f, 0.14f, 0.62f), white));
            AddPart(PropVisuals.CreateBox(transform, "MedKitCrossH", new Vector3(0f, 0.99f, 0f), new Vector3(0.44f, 0.06f, 0.14f), red));
            AddPart(PropVisuals.CreateBox(transform, "MedKitCrossV", new Vector3(0f, 1.00f, 0f), new Vector3(0.14f, 0.06f, 0.44f), red));
        }

        private void BuildRerollsIcon()
        {
            Color dice = new Color(0.94f, 0.94f, 0.92f, 1f);
            Color pip = new Color(0.12f, 0.12f, 0.12f, 1f);
            AddPart(PropVisuals.CreateBox(transform, "Dice", new Vector3(0f, 1.08f, 0f), new Vector3(0.52f, 0.52f, 0.52f), dice));
            AddPart(PropVisuals.CreateBox(transform, "PipA", new Vector3(-0.13f, 1.345f, -0.13f), new Vector3(0.10f, 0.03f, 0.10f), pip));
            AddPart(PropVisuals.CreateBox(transform, "PipB", new Vector3(0f, 1.345f, 0f), new Vector3(0.10f, 0.03f, 0.10f), pip));
            AddPart(PropVisuals.CreateBox(transform, "PipC", new Vector3(0.13f, 1.345f, 0.13f), new Vector3(0.10f, 0.03f, 0.10f), pip));
        }

        private void BuildEquipmentIcon()
        {
            Color cyan = new Color(0.18f, 0.82f, 0.95f, 1f);
            Color lightCyan = new Color(0.62f, 0.94f, 1f, 1f);
            AddPart(PropVisuals.CreateBox(transform, "CoreStem", new Vector3(0f, 0.90f, 0f), new Vector3(0.18f, 0.16f, 0.18f), lightCyan));
            AddPart(PropVisuals.CreateSphere(transform, "Core", new Vector3(0f, 1.18f, 0f), new Vector3(0.48f, 0.48f, 0.48f), cyan));
        }

        private void BuildShieldIcon()
        {
            Color blue = new Color(0.24f, 0.48f, 0.95f, 1f);
            Color darkBlue = new Color(0.18f, 0.36f, 0.78f, 1f);
            Color lightBlue = new Color(0.62f, 0.86f, 1f, 1f);
            AddPart(PropVisuals.CreateBox(transform, "ShieldLower", new Vector3(0f, 0.90f, 0f), new Vector3(0.30f, 0.20f, 0.16f), darkBlue));
            AddPart(PropVisuals.CreateBox(transform, "ShieldMain", new Vector3(0f, 1.22f, 0f), new Vector3(0.52f, 0.60f, 0.16f), blue));
            AddPart(PropVisuals.CreateBox(transform, "ShieldStripe", new Vector3(0f, 1.53f, 0f), new Vector3(0.26f, 0.04f, 0.10f), lightBlue));
        }

        private void AddPart(GameObject part)
        {
            if (part == null) return;
            MeshRenderer renderer = part.GetComponent<MeshRenderer>();
            if (renderer != null) _renderers.Add(renderer);
        }

        /// <summary>按 E 交互：先做条件预检，再扣款并生效，成功后标记售罄。</summary>
        public void Interact()
        {
            if (_soldOut) return;
            GameDirector game = GameDirector.Instance;
            if (game == null) return;

            EquipmentDefinition equipmentReward = null;
            switch (_kind)
            {
                case VendorItemKind.WeaponUpgrade:
                    if (game.WeaponLevel >= GameDirector.MaxWeaponLevel)
                    {
                        game.ShowToast("已达最高改装 Mk.V");
                        return;
                    }
                    break;

                case VendorItemKind.MedKit:
                    PlayerHealth medHealth = game.PlayerHealth;
                    if (medHealth != null && medHealth.Health >= medHealth.MaxHealth - 0.01f)
                    {
                        game.ShowToast("生命已满");
                        return;
                    }
                    break;

                case VendorItemKind.Equipment:
                    equipmentReward = PickRandomUnownedEquipment(game);
                    if (equipmentReward == null)
                    {
                        game.ShowToast("已拥有全部装备");
                        return;
                    }
                    break;
            }

            if (!game.TrySpendCoins(_price))
            {
                game.ShowToast("晶币不足");
                return;
            }

            switch (_kind)
            {
                case VendorItemKind.RareEpicBuff:
                    UpgradeDefinition card = game.GrantRandomBuffCard(null, true);
                    game.ShowToast("获得：" + (card != null ? card.Title : "稀有补给"));
                    break;

                case VendorItemKind.WeaponUpgrade:
                    game.GrantWeaponLevels(1);
                    game.ShowToast("武器改装 +1");
                    break;

                case VendorItemKind.MedKit:
                    PlayerHealth health = game.PlayerHealth;
                    if (health != null) health.Heal(health.MaxHealth * 0.4f);
                    game.ShowToast("已回复生命");
                    break;

                case VendorItemKind.Rerolls:
                    game.AddRerolls(2);
                    game.ShowToast("重掷次数 +2");
                    break;

                case VendorItemKind.Equipment:
                    game.GrantEquipment(equipmentReward);
                    game.ShowToast("获得装备：" + equipmentReward.Title);
                    break;

                case VendorItemKind.ShieldSupply:
                    PlayerHealth shieldHealth = game.PlayerHealth;
                    if (shieldHealth != null) shieldHealth.RestoreShieldPoints(50f, 20f);
                    game.ShowToast("护盾补给");
                    break;
            }

            MarkSoldOut();
        }

        private void MarkSoldOut()
        {
            _soldOut = true;
            Material dark = FxMaterials.Unlit(SoldOutColor);
            for (int i = 0; i < _renderers.Count; i++)
            {
                if (_renderers[i] != null) _renderers[i].sharedMaterial = dark;
            }
        }
    }
}
