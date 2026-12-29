using System;
using RogueTPS.Props;
using UnityEngine;

namespace RogueTPS.Arena
{
    /// <summary>
    /// 藏宝室内部的一次性交互点（诅咒宝箱 / 撤离裂隙 / 天空秘宝箱）。
    /// 交互判定和提示条统一交给 InteractableManager，这里只保存文案、可用状态与回调。
    /// </summary>
    public sealed class ChallengeRoomInteractable : MonoBehaviour, IInteractable
    {
        private string _prompt = string.Empty;
        private bool _canInteract;
        private Action _onInteract;

        /// <summary>不可交互时返回空串，避免提示条残留已开启的宝箱文案。</summary>
        public string Prompt => _canInteract ? _prompt : string.Empty;

        public bool CanInteract => _canInteract;

        public void Configure(string prompt, Action onInteract, bool canInteract)
        {
            _prompt = prompt ?? string.Empty;
            _onInteract = onInteract;
            _canInteract = canInteract;
        }

        public void SetPrompt(string prompt)
        {
            _prompt = prompt ?? string.Empty;
        }

        public void SetCanInteract(bool value)
        {
            _canInteract = value;
        }

        public void Register()
        {
            InteractableManager.Register(this);
        }

        public void Unregister()
        {
            InteractableManager.Unregister(this);
        }

        public void Interact()
        {
            if (!_canInteract) return;
            Action callback = _onInteract;
            if (callback != null) callback();
        }

        private void OnDestroy()
        {
            InteractableManager.Unregister(this);
        }
    }
}
