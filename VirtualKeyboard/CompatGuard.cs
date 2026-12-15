using System;
using System.Linq;

namespace VirtualKeyboard
{
    /// <summary>
    /// 跳过 Arm64*/Mobile* 重构版的判定。
    ///
    /// 取舍说明（务实方案）：
    /// - 我们的 patch 落在游戏核心类型 KeybindingsPC.Key 上，它不隶属于任何单个 mod，
    ///   无法从 __instance 直接知道"这个 Key 属于哪个模组"。
    /// - 因此用"调用栈中的程序集名前缀"作为来源判据：若触发 IsKeyDown 的调用链里
    ///   存在名字以 Arm64/Mobile 开头的程序集（这些是 remix 开发者适配过的重构版，
    ///   自带 patch 体系，例如 SfsArm64.TimewarpHost 会 ClearAllPatcherResolvers），
    ///   则本次注入跳过，返回原结果，避免与它们的 patch 冲突。
    /// - IL2CPP 下 StackTrace 可能受限，所以全部包在 try/catch 里；并先用一次程序集扫描
    ///   做快速路径：没有任何重构程序集加载时零开销。
    /// - 黑名单前缀可在 vk_config.txt 的 skipPrefixes 调整；总开关 enabled 可全局关闭注入。
    /// </summary>
    public static class CompatGuard
    {
        static bool enabled = true;
        static string[] prefixes = { "Arm64", "Mobile" };
        static bool hasReforgedAssembly; // 是否已加载重构版程序集（启动时/刷新时扫描一次）

        public static void Configure(bool enabledIn, string[] prefixesIn)
        {
            enabled = enabledIn;
            if (prefixesIn != null && prefixesIn.Length > 0) prefixes = prefixesIn;
            Refresh();
        }

        public static void Refresh()
        {
            try
            {
                hasReforgedAssembly = AppDomain.CurrentDomain.GetAssemblies()
                    .Any(a => IsReforgedName(SimpleName(a)) && !IsCore(SimpleName(a)));
            }
            catch (Exception)
            {
                hasReforgedAssembly = false;
            }
        }

        static string SimpleName(System.Reflection.Assembly a)
        {
            try { return a.GetName().Name ?? ""; } catch (Exception) { return ""; }
        }

        static bool IsCore(string name)
        {
            return name == "mscorlib" || name == "System" || name == "System.Core" ||
                   name == "netstandard" || name == "0Harmony" || name == "Assembly-CSharp" ||
                   name.StartsWith("UnityEngine", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("Unity.", StringComparison.OrdinalIgnoreCase);
        }

        static bool IsReforgedName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (string p in prefixes)
                if (!string.IsNullOrEmpty(p) && name.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        /// <summary>postfix 里调用：本次按键查询是否应跳过注入。</summary>
        public static bool ShouldSkip()
        {
            if (!enabled) return true;          // 配置总开关
            if (!hasReforgedAssembly) return false; // 快速路径：没有重构程序集
            try
            {
                var st = new System.Diagnostics.StackTrace(false);
                for (int i = 1; i < st.FrameCount; i++)
                {
                    var frame = st.GetFrame(i);
                    var m = frame == null ? null : frame.GetMethod();
                    var asm = m == null || m.DeclaringType == null ? null : m.DeclaringType.Assembly;
                    if (asm == null) continue;
                    string n = SimpleName(asm);
                    if (IsCore(n)) continue;
                    if (IsReforgedName(n)) return true; // 调用来自重构模组 -> 跳过
                }
            }
            catch (Exception)
            {
                // 栈遍历不可用时按"不跳过"处理，保证功能可用
            }
            return false;
        }
    }
}
