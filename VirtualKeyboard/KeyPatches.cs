using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace VirtualKeyboard
{
    /// <summary>
    /// Harmony patch 入口，两部分：
    ///
    /// 1) 按键注入：patch Key 的三个显式接口方法 SFS.Input.I_Key.IsKeyDown/IsKeyStay/IsKeyUp
    ///    （postfix 覆盖 __result）。跨所有程序集按类型名定位，兼容桌面 KeybindingsPC.Key
    ///    与 Remix 顶层 Key。反射失败（ReflectionTypeLoadException）时用 ex.Types 非 null 项兜底。
    ///
    /// 2) 每帧驱动：patch 游戏自带、所有场景都存在的 Update 方法，postfix 调 VirtualKeyboardUI.Tick()。
    ///    - SFS.UI.UIUpdater.Update （主钩子）
    ///    - SFS.Input.InputManager.Update （全局单例，兜底）
    ///    - SFS.World.GameManager.Update （世界场景兜底）
    ///    Tick 内部 Time.frameCount 去重，一帧只处理一次。
    ///    另外：按键 postfix 里也调 Tick() 作为最后兜底（KeysNode.ProcessInput 每帧查键）。
    ///
    /// 不使用自定义 MonoBehaviour（Remix 内嵌 Mono 下 AddComponent 自定义类型曾导致 splash 崩溃）。
    /// </summary>
    public static class KeyPatches
    {
        static Harmony harmony;
        static FieldInfo keyField;
        static int patched;
        static int tickPatched;

        public static bool Installed { get { return patched > 0; } }
        public static bool TickInstalled { get { return tickPatched > 0; } }
        public static int PatchCount { get { return patched; } }
        public static int TickPatchCount { get { return tickPatched; } }

        public static void Install()
        {
            if (harmony != null) return;
            try
            {
                harmony = new Harmony("virtualkeyboard.sfs");
                InstallKeyPatches(harmony);
                InstallTickPatches(harmony);
                Debug.Log("[VirtualKeyboard] installed keyPatches=" + patched + " tickPatches=" + tickPatched);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[VirtualKeyboard] patch failed: " + e.Message);
            }
        }

        // ---------- 反射兜底工具 ----------
        /// <summary>取程序集全部类型；ReflectionTypeLoadException 时用 ex.Types 里非 null 的兜底。</summary>
        static Type[] SafeGetTypes(Assembly asm)
        {
            if (asm == null) return new Type[0];
            try { return asm.GetTypes(); }
            catch (ReflectionTypeLoadException ex)
            {
                Type[] ts = ex.Types;
                if (ts == null) return new Type[0];
                var list = new System.Collections.Generic.List<Type>();
                foreach (Type t in ts) if (t != null) list.Add(t);
                return list.ToArray();
            }
            catch (Exception) { return new Type[0]; }
        }

        static Assembly[] SafeGetAssemblies()
        {
            try { return AppDomain.CurrentDomain.GetAssemblies(); }
            catch (Exception) { return new Assembly[0]; }
        }

        // ---------- 按键注入 ----------
        static void InstallKeyPatches(Harmony h)
        {
            Type keyType = FindKeyType();
            if (keyType == null) return;
            keyField = FindKeyField(keyType);
            Patch(h, keyType, "SFS.Input.I_Key.IsKeyDown", "PostfixDown");
            Patch(h, keyType, "SFS.Input.I_Key.IsKeyStay", "PostfixStay");
            Patch(h, keyType, "SFS.Input.I_Key.IsKeyUp", "PostfixUp");
        }

        /// <summary>跨所有已加载程序集找 Key 类型：优先 KeybindingsPC.Key 嵌套类，其次顶层 Key。</summary>
        static Type FindKeyType()
        {
            Type fallback = null;
            foreach (Assembly asm in SafeGetAssemblies())
            {
                foreach (Type t in SafeGetTypes(asm))
                {
                    if (t == null || t.Name != "Key") continue;
                    bool inKeybindings = t.DeclaringType != null && t.DeclaringType.Name == "KeybindingsPC";
                    if (AccessTools.Method(t, "SFS.Input.I_Key.IsKeyDown") == null) continue;
                    if (inKeybindings) return t;
                    if (fallback == null) fallback = t;
                }
            }
            return fallback;
        }

        static FieldInfo FindKeyField(Type t)
        {
            FieldInfo f = AccessTools.Field(t, "key");
            if (f != null) return f;
            f = AccessTools.Field(t, "m_key");
            if (f != null) return f;
            return AccessTools.Field(t, "Key");
        }

        static void Patch(Harmony h, Type t, string method, string postfix)
        {
            var mi = AccessTools.Method(t, method);
            if (mi == null) return;
            var pm = AccessTools.Method(typeof(KeyPatches), postfix);
            if (pm == null) return;
            try
            {
                h.Patch(mi, postfix: new HarmonyMethod(pm));
                patched++;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[VirtualKeyboard] patch " + method + " failed: " + e.Message);
            }
        }

        // ---------- 每帧驱动 ----------
        static void InstallTickPatches(Harmony h)
        {
            PatchTick(h, "SFS.UI.UIUpdater", "Update");
            PatchTick(h, "SFS.Input.InputManager", "Update");
            PatchTick(h, "SFS.World.GameManager", "Update");
        }

        static void PatchTick(Harmony h, string typeFullName, string methodName)
        {
            Type t = FindTypeByFullName(typeFullName);
            if (t == null) return;
            MethodInfo mi = AccessTools.Method(t, methodName, new Type[0], null);
            if (mi == null) return;
            MethodInfo pm = AccessTools.Method(typeof(KeyPatches), "OnTick");
            if (pm == null) return;
            try
            {
                h.Patch(mi, postfix: new HarmonyMethod(pm));
                tickPatched++;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[VirtualKeyboard] tick patch " + typeFullName + "." + methodName + " failed: " + e.Message);
            }
        }

        static Type FindTypeByFullName(string fullName)
        {
            // 优先 GetType（不触发 GetTypes 全量加载，最稳）
            foreach (Assembly asm in SafeGetAssemblies())
            {
                try
                {
                    Type t = asm.GetType(fullName, false);
                    if (t != null) return t;
                }
                catch (Exception) { }
            }
            // 兜底：遍历 SafeGetTypes 按 FullName 精确匹配
            foreach (Assembly asm in SafeGetAssemblies())
            {
                foreach (Type t in SafeGetTypes(asm))
                    if (t != null && t.FullName == fullName) return t;
            }
            return null;
        }

        /// <summary>每帧钩子 postfix：调 UI.Tick()（内部按 frameCount 去重）。异常不外抛。</summary>
        static void OnTick()
        {
            try { VirtualKeyboardUI.Tick(); }
            catch (Exception) { }
        }

        // ---------- 按键 postfix 逻辑 ----------
        static string ReadKeyName(object instance)
        {
            if (instance == null || keyField == null) return "";
            try
            {
                object v = keyField.GetValue(instance);
                if (v == null) return "";
                Type vt = v.GetType();
                if (vt.IsEnum) return v.ToString();
                if (v is int) return KeyNameFromCode((int)v);
                return v.ToString();
            }
            catch (Exception) { }
            return "";
        }

        static string KeyNameFromCode(int c)
        {
            if (c >= 48 && c <= 57) return "Alpha" + (c - 48);
            if (c >= 97 && c <= 122) return ((char)(c - 32)).ToString();
            if (c >= 282 && c <= 296) return "F" + (c - 281);
            switch (c)
            {
                case 8: return "Backspace";
                case 9: return "Tab";
                case 13: return "Return";
                case 27: return "Escape";
                case 32: return "Space";
                case 127: return "Delete";
                case 273: return "UpArrow";
                case 274: return "DownArrow";
                case 275: return "RightArrow";
                case 276: return "LeftArrow";
                case 304: return "LeftShift";
                case 305: return "RightShift";
                case 306: return "LeftControl";
                case 307: return "RightControl";
                case 308: return "LeftAlt";
                case 309: return "RightAlt";
                default: return c.ToString();
            }
        }

        // 按键查询每帧都会跑（KeysNode.ProcessInput），postfix 里顺带驱动一次 Tick 作兜底。
        static void PostfixDown(object __instance, ref bool __result)
        {
            OnTick();
            if (CompatGuard.ShouldSkip()) return;
            string k = ReadKeyName(__instance);
            if (k.Length > 0 && VirtualKeyState.IsDown(k)) __result = true;
        }

        static void PostfixStay(object __instance, ref bool __result)
        {
            OnTick();
            if (CompatGuard.ShouldSkip()) return;
            string k = ReadKeyName(__instance);
            if (k.Length > 0 && VirtualKeyState.IsStay(k)) __result = true;
        }

        static void PostfixUp(object __instance, ref bool __result)
        {
            OnTick();
            if (CompatGuard.ShouldSkip()) return;
            string k = ReadKeyName(__instance);
            if (k.Length > 0 && VirtualKeyState.IsUp(k)) __result = true;
        }
    }
}
