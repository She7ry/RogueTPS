namespace RogueTPS.Props
{
    /// <summary>
    /// 场景可交互物统一接口（E2 宝箱 / 行脚商 / 铁砧，E4 裂隙门，E5 隐藏房间宝箱等）。
    /// 由 InteractableManager 每帧找玩家周围最近的一个显示交互提示，按 E 执行 Interact。
    /// </summary>
    public interface IInteractable
    {
        /// <summary>底部交互提示文案，如「按 E 开启普通宝箱（25 晶币）」；空串表示不显示。</summary>
        string Prompt { get; }

        /// <summary>当前是否可执行交互（已售罄 / 条件不满足时为 false，只显示提示不执行）。</summary>
        bool CanInteract { get; }

        /// <summary>执行交互。只在 CanInteract 为 true 且玩家按 E 时调用。</summary>
        void Interact();
    }
}
