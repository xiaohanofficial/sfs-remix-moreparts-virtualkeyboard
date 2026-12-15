using System;
using System.IO;
using UnityEngine;

namespace VirtualKeyboard
{
    /// <summary>
    /// 模组入口：标准桌面风格 ModLoader.Mod 子类。
    /// Load() 里做三件事：读配置、装 Harmony patch、建虚拟键盘 UI。
    /// </summary>
    public sealed class ModEntry : ModLoader.Mod
    {
        static string modFolderValue = "";

        public override string ModNameID { get { return "VirtualKeyboard"; } }
        public override string DisplayName { get { return "虚拟键盘"; } }
        public override string Author { get { return "q1uxu"; } }
        public override string Description { get { return "由q1uxu制作的全模组通用虚拟键值输入键盘（无法打字）"; } }
        public override string MinimumGameVersionNecessary { get { return "1.6.00.22"; } }
        public override string ModVersion { get { return "1.0.0"; } }

        public override void Load()
        {
            modFolderValue = ModFolder ?? "";
            VKConfig cfg = VKConfig.Load(modFolderValue);
            VirtualKeyState.PulseMode = cfg.PulseMode;
            VirtualKeyState.PulseMs = cfg.PulseMs;
            CompatGuard.Configure(cfg.Enabled, cfg.PrefixArray());

            // 关键：UI 创建与 patch 安装彻底解耦。
            // 先无条件建 UI（旧版就是这样，球一定能显示），再装 patch。
            // 任一步异常都不阻断另一步，保证"球能显示"这个最小目标。
            try
            {
                VirtualKeyboardUI.Create(cfg);
                UnityEngine.Debug.Log("[VirtualKeyboard] UI created");
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[VirtualKeyboard] UI init failed: " + e.Message);
            }
            try
            {
                KeyPatches.Install();
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[VirtualKeyboard] patch install failed: " + e.Message);
            }
            UnityEngine.Debug.Log("[VirtualKeyboard] loaded, keyPatches=" + KeyPatches.PatchCount +
                " tickPatches=" + KeyPatches.TickPatchCount);
        }
    }
}
