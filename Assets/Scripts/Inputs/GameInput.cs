using UnityEngine;

namespace RogueTPS.Inputs
{
    /// <summary>
    /// 读取玩家输入的统一入口，以及"是否接受玩法输入"的开关（选增益、死亡时关闭）。
    ///
    /// 输入来源是旧版 Input Manager（UnityEngine.Input）。这个项目两种输入系统都启用了，
    /// 但 Tuanjie 的 Input System 在编辑器里读到的鼠标数据不可靠，所以没有用 Input System。
    /// 项目设置里的 Active Input Handling 需要保持 "Input Manager (Old)" 或 "Both"。
    /// </summary>
    public static class GameInput
    {
        /// <summary>为 false 时玩家不能移动、射击、转镜头。</summary>
        public static bool GameplayEnabled { get; set; } = true;

        // ---- 以下仅供自动化测试使用，正常游玩不要开启 ----
        // Tuanjie 的 Input System 有一个已知问题：注入到虚拟设备的状态到不了游戏逻辑，
        // 所以自动化测试通过这里直接给出输入值。

        public static bool OverrideEnabled { get; set; }
        public static Vector2 OverrideMove { get; set; }
        public static Vector2 OverrideLook { get; set; }
        public static Vector2 OverrideMousePosition { get; set; }
        public static bool OverrideFire { get; set; }
        public static bool OverrideJump { get; set; }
        public static int OverridePick { get; set; } = -1;
        public static bool OverrideRestart { get; set; }
        public static bool OverrideDebugJump { get; set; }
        public static bool OverrideDebugJumpNext { get; set; }
        public static bool OverrideInteract { get; set; }
        public static bool OverrideTalentPanel { get; set; }
        public static bool OverrideReroll { get; set; }
        public static bool OverrideDash { get; set; }
        public static bool OverrideAimHeld { get; set; }
        public static bool OverrideEquipment { get; set; }
        public static bool OverrideReload { get; set; }
        public static int OverrideWeaponSwitch { get; set; }
        public static bool OverrideEarlyStart { get; set; }
        public static bool OverrideCompendium { get; set; }
        public static bool OverridePause { get; set; }
        public static bool OverrideQuickRestart { get; set; }
        public static int OverrideNumberKey { get; set; }

        /// <summary>移动：WASD 或方向键，x 向右、y 向前。</summary>
        public static Vector2 ReadMove()
        {
            if (OverrideEnabled) return OverrideMove;
#if ENABLE_LEGACY_INPUT_MANAGER
            float x = (Key(KeyCode.D) || Key(KeyCode.RightArrow) ? 1f : 0f)
                    - (Key(KeyCode.A) || Key(KeyCode.LeftArrow) ? 1f : 0f);
            float y = (Key(KeyCode.W) || Key(KeyCode.UpArrow) ? 1f : 0f)
                    - (Key(KeyCode.S) || Key(KeyCode.DownArrow) ? 1f : 0f);
            return new Vector2(x, y);
#else
            return Vector2.zero;
#endif
        }

        /// <summary>鼠标移动量（Input Manager 的 Mouse X / Mouse Y 轴）：x 向右为正，y 向上为正。</summary>
        public static Vector2 ReadLook()
        {
            if (OverrideEnabled) return OverrideLook;
#if ENABLE_LEGACY_INPUT_MANAGER
            return new Vector2(UnityEngine.Input.GetAxisRaw("Mouse X"), UnityEngine.Input.GetAxisRaw("Mouse Y"));
#else
            return Vector2.zero;
#endif
        }

        /// <summary>鼠标在屏幕上的位置（像素，原点在左下角）。只用来判断鼠标是否在游戏画面内。</summary>
        public static Vector2 ReadMousePosition()
        {
            if (OverrideEnabled) return OverrideMousePosition;
#if ENABLE_LEGACY_INPUT_MANAGER
            return UnityEngine.Input.mousePosition;
#else
            return Vector2.zero;
#endif
        }

        public static bool ReadFireHeld()
        {
            if (OverrideEnabled) return OverrideFire;
#if ENABLE_LEGACY_INPUT_MANAGER
            return UnityEngine.Input.GetMouseButton(0);
#else
            return false;
#endif
        }

        /// <summary>右键精瞄（ADS）：按住型持续电平，同帧多次读取结果一致、读取绝不清零。</summary>
        public static bool ReadAimHeld()
        {
            if (OverrideEnabled) return OverrideAimHeld;
#if ENABLE_LEGACY_INPUT_MANAGER
            return UnityEngine.Input.GetMouseButton(1);
#else
            return false;
#endif
        }

        /// <summary>鼠标左键是否在本帧按下。</summary>
        public static bool ReadFirePressed()
        {
            if (OverrideEnabled) return false;
#if ENABLE_LEGACY_INPUT_MANAGER
            return UnityEngine.Input.GetMouseButtonDown(0);
#else
            return false;
#endif
        }

        public static bool ReadJumpPressed()
        {
            if (OverrideEnabled) return OverrideJump;
#if ENABLE_LEGACY_INPUT_MANAGER
            return KeyDown(KeyCode.Space);
#else
            return false;
#endif
        }

        /// <summary>返回本帧按下的增益序号（0 起），没有按下返回 -1。</summary>
        public static int ReadPickPressed()
        {
            if (OverrideEnabled)
            {
                int pick = OverridePick;
                OverridePick = -1;
                return pick;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            if (KeyDown(KeyCode.Alpha1) || KeyDown(KeyCode.Keypad1)) return 0;
            if (KeyDown(KeyCode.Alpha2) || KeyDown(KeyCode.Keypad2)) return 1;
            if (KeyDown(KeyCode.Alpha3) || KeyDown(KeyCode.Keypad3)) return 2;
#endif
            return -1;
        }

        public static bool ReadRestartPressed()
        {
            if (OverrideEnabled) return OverrideRestart;
#if ENABLE_LEGACY_INPUT_MANAGER
            return KeyDown(KeyCode.R);
#else
            return false;
#endif
        }

        /// <summary>调试快捷键（默认 M）：跳到地图 2。正常游玩时按 M 生效，自动化测试走 Override。</summary>
        public static bool ReadDebugJumpPressed()
        {
            if (OverrideEnabled)
            {
                bool pressed = OverrideDebugJump;
                OverrideDebugJump = false;
                return pressed;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            return KeyDown(KeyCode.M);
#else
            return false;
#endif
        }

        /// <summary>调试快捷键（默认 N）：跳到下一张地图（最后一张回到第 1 张）。正常游玩时按 N 生效，自动化测试走 Override。</summary>
        public static bool ReadDebugJumpNextPressed()
        {
            if (OverrideEnabled)
            {
                bool pressed = OverrideDebugJumpNext;
                OverrideDebugJumpNext = false;
                return pressed;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            return KeyDown(KeyCode.N);
#else
            return false;
#endif
        }

        /// <summary>营地交互（默认 E）：靠近营门/天赋祭坛时触发。</summary>
        public static bool ReadInteractPressed()
        {
            if (OverrideEnabled)
            {
                // Override 也是"本帧按下"语义：读一次就清，否则标志保持期间每帧都算按下。
                bool pressed = OverrideInteract;
                OverrideInteract = false;
                return pressed;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            return KeyDown(KeyCode.E);
#else
            return false;
#endif
        }

        /// <summary>数字键 1～9 本帧按下了哪个（0 = 没按）。营地的「选择地图」面板用它快速选定。</summary>
        public static int ReadNumberKeyPressed()
        {
            if (OverrideEnabled)
            {
                int number = OverrideNumberKey;
                OverrideNumberKey = 0;
                return number;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            for (int i = 0; i < 9; i++)
            {
                if (KeyDown((KeyCode)((int)KeyCode.Alpha1 + i))) return i + 1;
                if (KeyDown((KeyCode)((int)KeyCode.Keypad1 + i))) return i + 1;
            }
#endif
            return 0;
        }

        /// <summary>换弹（默认 R）：本帧按下，读一次即清。只在活着且非选卡阶段响应，与死亡重开按 Phase 隔离。</summary>
        public static bool ReadReloadPressed()
        {
            if (OverrideEnabled)
            {
                bool pressed = OverrideReload;
                OverrideReload = false;
                return pressed;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            return KeyDown(KeyCode.R);
#else
            return false;
#endif
        }

        /// <summary>
        /// 切换手持武器请求：滚动滚轮返回 ±1，按 C 或 Q(非选卡时) 返回 +1（循环切到下一槽），没有请求返回 0。
        /// 读一次即清。
        /// </summary>
        public static int ReadWeaponSwitchRequest()
        {
            if (OverrideEnabled)
            {
                int request = OverrideWeaponSwitch;
                OverrideWeaponSwitch = 0;
                return request;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            float wheel = UnityEngine.Input.GetAxisRaw("Mouse ScrollWheel");
            if (wheel > 0.01f) return 1;
            if (wheel < -0.01f) return -1;
            if (KeyDown(KeyCode.C)) return 1;
#endif
            return 0;
        }

        /// <summary>波间整备阶段立即开战（默认 G）：本帧按下，读一次即清。</summary>
        public static bool ReadEarlyStartPressed()
        {
            if (OverrideEnabled)
            {
                bool pressed = OverrideEarlyStart;
                OverrideEarlyStart = false;
                return pressed;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            return KeyDown(KeyCode.G);
#else
            return false;
#endif
        }

        /// <summary>图鉴 / 战术终端（默认 J）：本帧按下，读一次即清。</summary>
        public static bool ReadCompendiumPressed()
        {
            if (OverrideEnabled)
            {
                bool pressed = OverrideCompendium;
                OverrideCompendium = false;
                return pressed;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            return KeyDown(KeyCode.J);
#else
            return false;
#endif
        }

        /// <summary>暂停与撤退菜单（默认 Esc）：本帧按下，读一次即清。</summary>
        public static bool ReadPausePressed()
        {
            if (OverrideEnabled)
            {
                bool pressed = OverridePause;
                OverridePause = false;
                return pressed;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            return KeyDown(KeyCode.Escape);
#else
            return false;
#endif
        }

        /// <summary>死亡面板立即再来一局（默认 T）：本帧按下，读一次即清。</summary>
        public static bool ReadQuickRestartPressed()
        {
            if (OverrideEnabled)
            {
                bool pressed = OverrideQuickRestart;
                OverrideQuickRestart = false;
                return pressed;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            return KeyDown(KeyCode.T);
#else
            return false;
#endif
        }

        /// <summary>天赋面板开关（默认 Tab）。</summary>
        public static bool ReadTalentPanelPressed()
        {
            if (OverrideEnabled)
            {
                // 读一次就清：保持期间每帧翻转会让面板在开/关之间闪烁。
                bool pressed = OverrideTalentPanel;
                OverrideTalentPanel = false;
                return pressed;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            return KeyDown(KeyCode.Tab);
#else
            return false;
#endif
        }

        /// <summary>重掷三选一（默认 Q）：本帧按下，读一次即清，避免按住标志连扣两次重掷。</summary>
        public static bool ReadRerollPressed()
        {
            if (OverrideEnabled)
            {
                bool pressed = OverrideReroll;
                OverrideReroll = false;
                return pressed;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            return KeyDown(KeyCode.Q);
#else
            return false;
#endif
        }

        /// <summary>冲刺闪避（默认左 / 右 Shift）：本帧按下，读一次即清。</summary>
        public static bool ReadDashPressed()
        {
            if (OverrideEnabled)
            {
                bool pressed = OverrideDash;
                OverrideDash = false;
                return pressed;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            return KeyDown(KeyCode.LeftShift) || KeyDown(KeyCode.RightShift);
#else
            return false;
#endif
        }

        /// <summary>主动装备释放（默认 F）：本帧按下，读一次即清。</summary>
        public static bool ReadEquipmentPressed()
        {
            if (OverrideEnabled)
            {
                bool pressed = OverrideEquipment;
                OverrideEquipment = false;
                return pressed;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            return KeyDown(KeyCode.F);
#else
            return false;
#endif
        }

        public static void ClearOverride()
        {
            OverrideMove = Vector2.zero;
            OverrideLook = Vector2.zero;
            OverrideMousePosition = Vector2.zero;
            OverrideFire = false;
            OverrideJump = false;
            OverridePick = -1;
            OverrideRestart = false;
            OverrideDebugJump = false;
            OverrideDebugJumpNext = false;
            OverrideInteract = false;
            OverrideTalentPanel = false;
            OverrideReroll = false;
            OverrideDash = false;
            OverrideAimHeld = false;
            OverrideEquipment = false;
            OverrideReload = false;
            OverrideWeaponSwitch = 0;
            OverrideEarlyStart = false;
            OverrideCompendium = false;
            OverridePause = false;
            OverrideQuickRestart = false;
            OverrideNumberKey = 0;
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        private static bool Key(KeyCode key) => UnityEngine.Input.GetKey(key);

        private static bool KeyDown(KeyCode key) => UnityEngine.Input.GetKeyDown(key);
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            GameplayEnabled = true;
            OverrideEnabled = false;
            OverrideReroll = false;
            OverrideDash = false;
            OverrideAimHeld = false;
            OverrideEquipment = false;
            OverrideReload = false;
            OverrideWeaponSwitch = 0;
            OverrideEarlyStart = false;
            OverrideCompendium = false;
            OverridePause = false;
            OverrideQuickRestart = false;
            OverrideNumberKey = 0;
            ClearOverride();
        }
    }
}
