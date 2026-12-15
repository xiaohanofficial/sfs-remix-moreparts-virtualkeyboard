using System;
using System.Collections.Generic;
using System.IO;

namespace VirtualKeyboard
{
    /// <summary>
    /// 虚拟键盘配置：纯文本 key=value，避免依赖游戏内部的 Json 封装类型，
    /// 保证只用 mscorlib 就能编译、在经典桌面版与 IL2CPP 版行为一致。
    /// 配置文件放在 ModFolder（ModLoader 给每个模组分配的目录）下。
    /// </summary>
    public sealed class VKConfig
    {
        public bool Enabled = true;        // 总开关：关闭后 Harmony patch 不再注入
        public bool PulseMode = false;     // false=切换式(点一次保持,再点释放)；true=点按式(短暂保持后自动释放)
        public int PulseMs = 180;          // 点按式保持时长(毫秒)，约十几帧，够 ProcessInput 采样到
        public int ScalePercent = 100;     // 键盘整体缩放百分比
        public string SkipPrefixes = "Arm64,Mobile"; // 重构版模组名前缀黑名单(大小写不敏感)

        string folder;

        public static VKConfig Load(string modFolder)
        {
            var c = new VKConfig { folder = modFolder };
            try
            {
                if (!string.IsNullOrEmpty(modFolder) && File.Exists(c.Path))
                {
                    foreach (string raw in File.ReadAllLines(c.Path))
                    {
                        string line = raw == null ? "" : raw.Trim();
                        if (line.Length == 0 || line[0] == '#') continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = line.Substring(0, eq).Trim();
                        string v = line.Substring(eq + 1).Trim();
                        c.Apply(k, v);
                    }
                }
            }
            catch (Exception)
            {
                // 配置损坏时保留默认值，绝不让模组加载失败
            }
            return c;
        }

        void Apply(string k, string v)
        {
            bool b; int i;
            switch (k)
            {
                case "enabled": if (bool.TryParse(v, out b)) Enabled = b; break;
                case "pulseMode": if (bool.TryParse(v, out b)) PulseMode = b; break;
                case "pulseMs": if (int.TryParse(v, out i)) PulseMs = Math.Max(20, i); break;
                case "scale": if (int.TryParse(v, out i)) ScalePercent = Math.Max(50, Math.Min(250, i)); break;
                case "skipPrefixes": SkipPrefixes = v; break;
            }
        }

        string Path
        {
            get { return string.IsNullOrEmpty(folder) ? "vk_config.txt" : System.IO.Path.Combine(folder, "vk_config.txt"); }
        }

        public void Save()
        {
            try
            {
                if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
                var lines = new List<string>
                {
                    "# VirtualKeyboard 配置 (保存后重启游戏或点 UI 即时生效)",
                    "enabled=" + Enabled,
                    "pulseMode=" + PulseMode,
                    "pulseMs=" + PulseMs,
                    "scale=" + ScalePercent,
                    "skipPrefixes=" + SkipPrefixes,
                };
                File.WriteAllLines(Path, lines.ToArray());
            }
            catch (Exception)
            {
                // 只读文件系统等场景静默忽略
            }
        }

        public string[] PrefixArray()
        {
            if (string.IsNullOrEmpty(SkipPrefixes)) return new string[0];
            return SkipPrefixes.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
