using System.Collections.Generic;
using RogueTPS.Game;
using RogueTPS.Inputs;
using UnityEngine;

namespace RogueTPS.Props
{
    /// <summary>
    /// 场景交互物管理器：维护当前场景注册的 IInteractable 列表，玩家附近 ≤ 3 m 内找最近的一个，
    /// 把 Prompt 交给 HUD 底部提示条；按 E（读一次即清）执行一次 Interact。
    /// Arena 场景只有 GameDirector 调 Tick，Hub 场景有自己的交互逻辑，不会重复读 E。
    /// </summary>
    public static class InteractableManager
    {
        /// <summary>交互水平距离（米）。</summary>
        public const float MaxDistance = 3f;

        private static readonly List<IInteractable> Items = new List<IInteractable>();
        private static IInteractable _nearest;

        /// <summary>最近一次 Tick 选中并显示提示的交互物（测试观察用）。</summary>
        public static IInteractable Nearest => _nearest;

        /// <summary>当前注册数量。</summary>
        public static int Count => Items.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Items.Clear();
            _nearest = null;
        }

        public static void Register(IInteractable item)
        {
            if (item == null) return;
            if (Items.Contains(item)) return;
            Items.Add(item);
        }

        public static void Unregister(IInteractable item)
        {
            if (item == null) return;
            Items.Remove(item);
            if (ReferenceEquals(_nearest, item)) _nearest = null;
        }

        /// <summary>清空注册表（切图 / 销毁玩家时调用）。</summary>
        public static void Clear()
        {
            Items.Clear();
            _nearest = null;
        }

        /// <summary>每帧由 GameDirector 调用：找最近交互物、刷新 HUD 提示并按 E 执行。</summary>
        public static void Tick(Transform player)
        {
            GameDirector game = GameDirector.Instance;
            bool inputAllowed = game != null
                && player != null
                && GameInput.GameplayEnabled
                && !game.IsBlockingInteraction;

            // E 无论是否允许交互都读一次（读后即清），避免面板/过场期间按下的 E 残留到关闭后触发。
            bool interactPressed = GameInput.ReadInteractPressed();

            _nearest = inputAllowed ? FindNearest(player.position) : null;
            string prompt = _nearest != null ? _nearest.Prompt : string.Empty;
            if (game != null && game.Hud != null) game.Hud.SetInteractPrompt(prompt);

            if (!inputAllowed || _nearest == null || !interactPressed) return;
            if (!_nearest.CanInteract) return;
            _nearest.Interact();
        }

        private static IInteractable FindNearest(Vector3 playerPosition)
        {
            IInteractable best = null;
            float bestSqr = MaxDistance * MaxDistance;
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                IInteractable item = Items[i];
                MonoBehaviour behaviour = item as MonoBehaviour;
                if (item == null || behaviour == null || !behaviour.isActiveAndEnabled)
                {
                    Items.RemoveAt(i);
                    continue;
                }

                Vector3 position = behaviour.transform.position;
                float dx = position.x - playerPosition.x;
                float dz = position.z - playerPosition.z;
                float sqr = dx * dx + dz * dz;
                if (sqr > bestSqr) continue;
                bestSqr = sqr;
                best = item;
            }
            return best;
        }
    }
}
