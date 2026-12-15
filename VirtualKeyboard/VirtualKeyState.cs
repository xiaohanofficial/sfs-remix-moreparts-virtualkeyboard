using System.Collections.Generic;

namespace VirtualKeyboard
{
    /// <summary>
    /// 虚拟键状态中心。UI 按钮点击只改这里；Harmony patch 只查这里。
    ///
    /// 设计要点：状态用「键名字符串」而不是 UnityEngine.KeyCode 枚举。
    /// 原因是这台机器的桌面引用桩 desktoprefs/UnityEngine.CoreModule.dll 里
    /// KeyCode 枚举没有任何常量成员（mcs 报 CS0117 / ICE），无法在编译期引用 KeyCode.Q 等符号；
    /// 而运行时游戏的真实枚举 ToString() 正好返回 "Q"/"Alpha1"/"Space"/"UpArrow" 这些名字，
    /// 于是 patch 里读 __instance.key 字段后 ToString() 直接与字符串键名匹配，
    /// 既绕开桩的缺陷，又天然兼容任意键位（对用户自定义绑定同样生效）。
    ///
    /// 语义对齐真实键盘：
    ///   IsKeyDown = 刚按下的边沿 -> 切换模式下保持期为 true；点按模式仅 pulseMs 内 true
    ///   IsKeyStay = 持续按住      -> 保持期内 true
    ///   IsKeyUp   = 刚释放的边沿  -> 释放后约 80ms 内 true
    /// KeysNode.ProcessInput 采样 IsKeyDown 时会触发所有已注册的 onKeyDown 回调，
    /// 无需逐个 hook 各模组的委托注册过程 —— 这是"通用"的核心。
    /// </summary>
    public static class VirtualKeyState
    {
        static readonly HashSet<string> Held = new HashSet<string>();
        static readonly Dictionary<string, long> PressTimes = new Dictionary<string, long>();
        static readonly Dictionary<string, long> ReleaseTimes = new Dictionary<string, long>();

        static bool pulseMode;
        static int pulseMs = 180;

        public static bool PulseMode { get { return pulseMode; } set { pulseMode = value; } }
        public static int PulseMs { get { return pulseMs; } set { pulseMs = value < 20 ? 20 : value; } }

        // Environment.TickCount 约 24.8 天溢出为负，取低 31 位保证单调比较
        static long Now { get { return ((long)System.Environment.TickCount) & 0x7fffffffL; } }

        public static void Press(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (Held.Contains(key)) { Release(key); return; } // 再点一次 = 切换释放
            Held.Add(key);
            PressTimes[key] = Now;
            ReleaseTimes.Remove(key);
        }

        public static void Release(string key)
        {
            if (!Held.Remove(key)) return;
            PressTimes.Remove(key);
            ReleaseTimes[key] = Now;
        }

        public static void Toggle(string key)
        {
            if (Held.Contains(key)) Release(key); else Press(key);
        }

        public static void Clear()
        {
            foreach (string k in new List<string>(Held)) Release(k);
        }

        /// <summary>是否虚拟按下（pulse 模式下超时惰性释放，无需后台线程）。</summary>
        public static bool IsHeld(string key)
        {
            if (!Held.Contains(key)) return false;
            if (pulseMode)
            {
                long t;
                if (PressTimes.TryGetValue(key, out t) && Now - t > pulseMs)
                {
                    Release(key);
                    return false;
                }
            }
            return true;
        }

        public static bool IsDown(string key) { return IsHeld(key); }

        public static bool IsStay(string key) { return IsHeld(key); }

        /// <summary>IsKeyUp：释放后短窗口内 true。</summary>
        public static bool IsUp(string key)
        {
            if (Held.Contains(key)) return false;
            long t;
            if (!ReleaseTimes.TryGetValue(key, out t)) return false;
            return Now - t <= 80;
        }
    }
}
