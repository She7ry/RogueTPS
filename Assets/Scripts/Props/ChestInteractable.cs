using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Player;
using RogueTPS.Progression;
using RogueTPS.Upgrades;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// E2 宝箱：普通宝箱（25 晶币）与稀有秘宝箱（60 晶币）。全部用代码搭建无碰撞造型，交互靠距离判定。
    /// 普通箱随机给 Buff / 治疗 / 重掷次数；稀有箱先扣钱并标记开启，再打开 Rare/Epic 三选一。
    /// </summary>
    public sealed class ChestInteractable : MonoBehaviour, IInteractable
    {
        /// <summary>普通宝箱基础价格（晶体）。</summary>
        public const int NormalBasePrice = 25;
        /// <summary>稀有秘宝箱基础价格（晶体）。</summary>
        public const int RareBasePrice = 60;

        private static readonly Color NormalBodyColor = new Color(0.45f, 0.27f, 0.12f, 1f);
        private static readonly Color NormalLidColor = new Color(0.37f, 0.22f, 0.10f, 1f);
        private static readonly Color RareBodyColor = new Color(0.30f, 0.17f, 0.44f, 1f);
        private static readonly Color RareLidColor = new Color(0.24f, 0.13f, 0.36f, 1f);
        private static readonly Color LockGoldColor = new Color(1f, 0.78f, 0.24f, 1f);
        private static readonly Color RareBeamColor = new Color(0.72f, 0.36f, 1f, 1f);
        private static readonly Color OpenedBodyColor = new Color(0.17f, 0.15f, 0.13f, 1f);
        private static readonly Color OpenedLidColor = new Color(0.13f, 0.12f, 0.10f, 1f);
        private static readonly Color OpenedLockColor = new Color(0.16f, 0.15f, 0.13f, 1f);

        private bool _rare;
        private bool _free;
        private int _price;
        private bool _opened;
        private int _timesOpened;

        private GameObject _beam;
        private Transform _lid;
        private MeshRenderer _bodyRenderer;
        private MeshRenderer _lidRenderer;
        private MeshRenderer _lockRenderer;

        /// <summary>最终价格（晶币）。免费箱为 0。</summary>
        public int Price => _price;

        /// <summary>是否已开启（只能开启一次）。</summary>
        public bool IsOpened => _opened;

        /// <summary>是否稀有秘宝箱。</summary>
        public bool IsRare => _rare;

        /// <summary>实际开箱次数（最多 1）。</summary>
        public int TimesOpened => _timesOpened;

        /// <summary>未开启时始终可交互（晶币不足由 Interact/Open 内提示「晶币不足」）；已开启后不可交互。</summary>
        public bool CanInteract => !_opened;

        /// <summary>
        /// 交互提示：未开启按类型显示价格，已开启显示「已开启」。
        /// </summary>
        public string Prompt
        {
            get
            {
                if (_opened) return "已开启";
                if (_free) return "按 E 开启免费宝箱";
                if (_rare) return "按 E 开启稀有秘宝箱（" + _price + " 晶币）";
                return "按 E 开启普通宝箱（" + _price + " 晶币）";
            }
        }

        /// <summary>
        /// 在指定位置创建一个宝箱。priceOverride &gt;= 0 时直接作为最终价格（不再乘商店价格倍率）；
        /// free 为 true 时价格恒为 0 且优先于 priceOverride。价格取整使用 Mathf.CeilToInt。
        /// </summary>
        public static ChestInteractable Create(Vector3 position, bool rare, bool free = false, float priceOverride = -1f)
        {
            GameObject root = new GameObject(rare ? "RareChest" : "NormalChest");
            root.transform.position = position;

            ChestInteractable chest = root.AddComponent<ChestInteractable>();
            chest._rare = rare;
            chest._free = free;
            chest._price = ResolvePrice(rare, free, priceOverride);
            chest.BuildVisual();
            return chest;
        }

        private static int ResolvePrice(bool rare, bool free, float priceOverride)
        {
            if (free) return 0;
            if (priceOverride >= 0f) return Mathf.Max(0, Mathf.CeilToInt(priceOverride));
            float basePrice = rare ? RareBasePrice : NormalBasePrice;
            return Mathf.Max(0, Mathf.CeilToInt(basePrice * Mathf.Max(0f, RunModifiers.ShopPriceMultiplier)));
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
            Transform root = transform;
            Color bodyColor = _rare ? RareBodyColor : NormalBodyColor;
            Color lidColor = _rare ? RareLidColor : NormalLidColor;

            GameObject body = PropVisuals.CreateBox(root, "Body", new Vector3(0f, 0.30f, 0f), new Vector3(1.10f, 0.60f, 0.80f), bodyColor);
            _bodyRenderer = body.GetComponent<MeshRenderer>();

            GameObject lid = PropVisuals.CreateBox(root, "Lid", new Vector3(0f, 0.68f, 0f), new Vector3(1.16f, 0.22f, 0.86f), lidColor);
            _lid = lid.transform;
            _lidRenderer = lid.GetComponent<MeshRenderer>();

            GameObject lockPart = PropVisuals.CreateBox(root, "Lock", new Vector3(0f, 0.52f, 0.44f), new Vector3(0.24f, 0.24f, 0.12f), LockGoldColor);
            _lockRenderer = lockPart.GetComponent<MeshRenderer>();

            if (_rare)
            {
                GameObject beams = new GameObject("RareBeams");
                beams.transform.SetParent(root, false);
                PropVisuals.CreateBox(beams.transform, "GoldBeam", new Vector3(-0.12f, 1.90f, 0f), new Vector3(0.10f, 3.20f, 0.10f), LockGoldColor);
                PropVisuals.CreateBox(beams.transform, "PurpleBeam", new Vector3(0.12f, 1.90f, 0f), new Vector3(0.10f, 3.20f, 0.10f), RareBeamColor);
                _beam = beams;
            }
        }

        /// <summary>按 E 交互：未开启时等同于调用 Open。</summary>
        public void Interact()
        {
            Open();
        }

        /// <summary>
        /// 开启宝箱：先校验并扣钱，成功扣钱后立刻标记已开启（发光熄灭变暗），再发放奖励或打开面板。
        /// 晶币不足只提示不扣钱，也不改变开启状态。公开方法便于测试直接调用。
        /// </summary>
        public void Open()
        {
            if (_opened) return;
            GameDirector game = GameDirector.Instance;
            if (game == null) return;

            if (_price > 0)
            {
                if (!game.TrySpendCoins(_price))
                {
                    game.ShowToast("晶币不足");
                    return;
                }
            }

            MarkOpened();

            if (_rare)
            {
                game.OpenRewardOffer(RewardOfferKind.RareOrEpic);
                return;
            }

            float roll = Random.value;
            if (roll < 0.70f)
            {
                GrantFallbackOrCard(game);
            }
            else if (roll < 0.90f)
            {
                PlayerHealth health = game.PlayerHealth;
                if (health == null || health.Health >= health.MaxHealth - 0.01f)
                {
                    GrantFallbackOrCard(game);
                }
                else
                {
                    health.Heal(25f);
                    game.ShowToast("获得补给：回复 25 生命");
                }
            }
            else
            {
                game.AddRerolls(1);
                game.ShowToast("获得补给：重掷次数 +1");
            }
        }

        private static void GrantFallbackOrCard(GameDirector game)
        {
            UpgradeDefinition card = game.GrantRandomBuffCard();
            if (card != null)
            {
                game.ShowToast("获得补给：" + card.Title);
                return;
            }
            game.AddRerolls(1);
            game.ShowToast("获得补给：重掷次数 +1");
        }

        private void MarkOpened()
        {
            _opened = true;
            _timesOpened++;

            if (_bodyRenderer != null) _bodyRenderer.sharedMaterial = FxMaterials.Unlit(OpenedBodyColor);
            if (_lidRenderer != null) _lidRenderer.sharedMaterial = FxMaterials.Unlit(OpenedLidColor);
            if (_lockRenderer != null) _lockRenderer.sharedMaterial = FxMaterials.Unlit(OpenedLockColor);
            if (_beam != null) _beam.SetActive(false);

            if (_lid != null)
            {
                _lid.localPosition = new Vector3(0f, 0.84f, -0.18f);
                _lid.localRotation = Quaternion.Euler(-28f, 0f, 0f);
            }
        }
    }
}
