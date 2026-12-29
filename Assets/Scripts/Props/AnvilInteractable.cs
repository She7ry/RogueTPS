using RogueTPS.Game;
using RogueTPS.Progression;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// E2 铁砧改装台：花费晶币给当前手持武器 +1 改装等级（封顶 Mk.V），未满级时可无限次使用。
    /// </summary>
    public sealed class AnvilInteractable : MonoBehaviour, IInteractable
    {
        /// <summary>铁砧基础改装价格（晶币）。</summary>
        public const int BasePrice = 45;

        private int _price;
        private int _upgradeTimes;

        /// <summary>最终改装价格（晶币）。</summary>
        public int Price => _price;

        /// <summary>已成功改装次数。</summary>
        public int UpgradeTimes => _upgradeTimes;

        /// <summary>当前武器未达到 Mk.V 时可交互。</summary>
        public bool CanInteract
        {
            get
            {
                GameDirector game = GameDirector.Instance;
                return game != null && game.WeaponLevel < GameDirector.MaxWeaponLevel;
            }
        }

        /// <summary>交互提示：满级提示「已达最高改装 Mk.V」，否则显示当前改装价格。</summary>
        public string Prompt
        {
            get
            {
                GameDirector game = GameDirector.Instance;
                if (game != null && game.WeaponLevel >= GameDirector.MaxWeaponLevel) return "已达最高改装 Mk.V";
                return "按 E 铁砧改装：当前武器 Mk+1（" + _price + " 晶币）";
            }
        }

        /// <summary>在指定位置创建铁砧；价格 = CeilToInt(45 * RunModifiers.ShopPriceMultiplier)。</summary>
        public static AnvilInteractable Create(Vector3 position)
        {
            GameObject root = new GameObject("AnvilInteractable");
            root.transform.position = position;

            AnvilInteractable anvil = root.AddComponent<AnvilInteractable>();
            anvil._price = Mathf.Max(0, Mathf.CeilToInt(BasePrice * Mathf.Max(0f, RunModifiers.ShopPriceMultiplier)));
            anvil.BuildVisual();
            return anvil;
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
            Color baseColor = new Color(0.16f, 0.17f, 0.19f, 1f);
            Color waistColor = new Color(0.20f, 0.21f, 0.24f, 1f);
            Color topColor = new Color(0.28f, 0.29f, 0.33f, 1f);
            Color glowColor = new Color(1f, 0.55f, 0.15f, 1f);

            PropVisuals.CreateBox(transform, "Base", new Vector3(0f, 0.30f, 0f), new Vector3(0.70f, 0.60f, 0.50f), baseColor);
            PropVisuals.CreateBox(transform, "Waist", new Vector3(0f, 0.62f, 0f), new Vector3(0.50f, 0.16f, 0.36f), waistColor);
            PropVisuals.CreateBox(transform, "Top", new Vector3(0f, 0.82f, 0f), new Vector3(1.15f, 0.22f, 0.55f), topColor);
            PropVisuals.CreateBox(transform, "Horn", new Vector3(0.68f, 0.82f, 0f), new Vector3(0.32f, 0.16f, 0.32f), topColor);
            PropVisuals.CreateBox(transform, "Glow", new Vector3(0f, 0.94f, 0f), new Vector3(0.72f, 0.04f, 0.16f), glowColor);
        }

        /// <summary>按 E 交互：满级提示；否则扣款并给当前武器 +1 级。</summary>
        public void Interact()
        {
            GameDirector game = GameDirector.Instance;
            if (game == null) return;

            if (game.WeaponLevel >= GameDirector.MaxWeaponLevel)
            {
                game.ShowToast("已达最高改装 Mk.V");
                return;
            }

            if (!game.TrySpendCoins(_price))
            {
                game.ShowToast("晶币不足");
                return;
            }

            game.GrantWeaponLevels(1);
            _upgradeTimes++;
            game.ShowToast("当前武器改装 +1");
        }
    }
}
