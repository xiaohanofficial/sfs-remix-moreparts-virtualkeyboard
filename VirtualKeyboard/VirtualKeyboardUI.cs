using System;
using SFS.UI.ModGUI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VirtualKeyboard
{
    /// <summary>
    /// 虚拟键盘界面。
    ///
    /// 初始状态是一个小悬浮球（可拖拽移动）；点击悬浮球展开键盘；
    /// 展开后控制行有 + / - 按钮缩放整个键盘（含所有按钮）。
    /// 没有右下角角标 —— 已按需求移除。
    ///
    /// 缩放采用 transform.localScale —— ModGUI 是绝对像素定位，缩放父节点即可让
    /// 所有子按钮一起缩放，无需重建窗口（重建会丢失按下状态且闪烁）。
    ///
    /// 每行数组元素是「真实的 Unity KeyCode 枚举名」，它既是 VirtualKeyState 的状态键，
    /// 也是运行时 patch 读 __instance.key.ToString() 得到的值，两边必须一致。
    /// DisplayLabel 只用于按钮文字，不参与状态。
    ///
    /// 跨场景：holder 挂在 Builder.SceneToAttach.CurrentScene（当前活动场景的 UI 节点），
    /// 与旧版验证有效的机制一致 —— 这是保证悬浮球一定能显示的关键（BaseScene 挂的
    /// Base_PC 节点在 Android Remix 下不存在，会导致球完全不显示，已回退）。
    /// 切场景时 holder 会随旧场景销毁，Tick 里检测 activeScene 变化后自动重建到新场景，
    /// 于是 主菜单/建造/飞行 都能显示。
    /// 拖拽：Touch（触屏）与 Mouse（鼠标）双路径读取，Remix 内嵌 Mono 下
    /// Input.touchCount/GetTouch 是 Unity 原生 API，可正常读到触点。
    /// 自检标记：悬浮球文字带 K/T 计数（K=keyPatches, T=tickPatches），便于截图诊断。
    /// </summary>
    public static class VirtualKeyboardUI
    {
        static GameObject holder;
        static Window keyWindow;
        static Button ballButton;
        static VKConfig config;

        static int buttonIdCounter = 1000;

        static bool expanded;
        static float uiScale = 1f;
        // 竖屏安全点：距左右边缘足够远（球半径31），避开侧边系统返回手势区。
        // 旧值 -430 会露一半且落在手势区拖不动。
        static Vector2 ballPos = new Vector2(-330f, -150f);
        const float BALL_CLAMP_X = 330f;   // 横向收紧，避开边缘手势区
        const float BALL_CLAMP_Y = 480f;   // 纵向按竖屏高度留安全边距

        // 拖拽状态
        static bool draggingBall;
        static bool suppressBallClick;     // 拖拽过悬浮球后抑制这次的点击展开
        static Vector2 pressStartScreen;
        static Vector2 lastInputLocal;     // 上一次输入（鼠标/触摸）的屏幕坐标

        // 每帧去重：多个 patch 钩子同一帧可能都调 Tick，只处理一次
        static int lastTickFrame = -1;

        // 跨场景：记住 holder 创建时的场景名，变化时重建
        static string holderScene = null;

        // 自检标记：球文字显示 patch 状态（K=keyPatches 数 T=tickPatches 数）
        static string SelfTestLabel()
        {
            return "K" + KeyPatches.PatchCount + "T" + KeyPatches.TickPatchCount;
        }

        static readonly string[][] rows = new string[][]
        {
            new string[] { "Escape", "F1", "F2", "F3", "F4" },
            new string[] { "Alpha1", "Alpha2", "Alpha3", "Alpha4", "Alpha5", "Alpha6", "Alpha7", "Alpha8", "Alpha9", "Alpha0" },
            new string[] { "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P" },
            new string[] { "A", "S", "D", "F", "G", "H", "J", "K", "L" },
            new string[] { "LeftShift", "Z", "X", "C", "V", "B", "N", "M", "RightShift" },
            new string[] { "LeftControl", "LeftAlt", "Space", "Return", "Tab" },
            new string[] { "UpArrow", "DownArrow", "LeftArrow", "RightArrow", "Backspace", "Delete" }
        };

        public static void Create(VKConfig cfg)
        {
            config = cfg;
            BuildAll();
        }

        /// <summary>构建全部 UI（首次和 holder 被销毁后的重建都走这里）。
        /// forceRebuild=true 时先显式销毁旧 holder，再建新的（场景切换用）。</summary>
        static void BuildAll(bool forceRebuild)
        {
            uiScale = config == null ? 1f : Mathf.Clamp(config.ScalePercent / 100f, 0.5f, 2.5f);

            // 场景切换重建：显式销毁旧 holder，避免同名 holder 被 ModGUI 复用导致球不刷新
            if (forceRebuild && holder != null)
            {
                try { UnityEngine.Object.Destroy(holder); }
                catch (Exception) { }
                holder = null;
                ballButton = null;
                keyWindow = null;
            }

            // 首次创建：若已有有效 holder 就不重复建（避免同一场景重复创建）
            if (holder != null) return;

            // CurrentScene：与旧版验证有效的机制一致，保证悬浮球在当前场景一定显示。
            // BaseScene 挂的 "Base_PC"/"UI" 节点在 Android Remix 下不存在，会导致球完全不显示。
            holder = Builder.CreateHolder(Builder.SceneToAttach.CurrentScene, "VirtualKeyboard Holder");
            if (holder == null) return;
            try { holderScene = SceneManager.GetActiveScene().name; }
            catch (Exception) { holderScene = null; }
            BuildBall();
            BuildKeyboard();
            SetExpanded(false);                     // 初始：只显示悬浮球
        }

        static void BuildAll()
        {
            BuildAll(false);
        }

        /// <summary>创建悬浮球（点它展开，拖它移动）。</summary>
        static void BuildBall()
        {
            ballButton = Builder.CreateButton(holder.transform, 62, 62,
                (int)ballPos.x, (int)ballPos.y, delegate
                {
                    // suppressBallClick 由 Tick() 在判定为拖拽后设置，避免拖球误展开
                    if (suppressBallClick)
                    {
                        suppressBallClick = false;
                        return;
                    }
                    SetExpanded(true);
                }, SelfTestLabel());
        }

        /// <summary>创建键盘窗口（展开后显示），控制行带 + / - 缩放。</summary>
        static void BuildKeyboard()
        {
            const int cell = 36, gap = 4, pad = 8, step = cell + gap;
            int maxCols = 0;
            foreach (string[] row in rows) maxCols = Math.Max(maxCols, row.Length);
            int contentW = pad * 2 + maxCols * step - gap + cell;
            int contentH = pad * 2 + (rows.Length + 2) * step - gap + cell;

            int winId = 9000 + (buttonIdCounter++);
            keyWindow = Builder.CreateWindow(holder.transform, winId, contentW, contentH,
                0, 0, true, true, 0.92f, "虚拟键盘");
            if (keyWindow == null) return;

            int top = -pad;
            for (int r = 0; r < rows.Length; r++)
            {
                int y = top - r * step;
                for (int c = 0; c < rows[r].Length; c++)
                {
                    string keyName = rows[r][c];
                    int x = pad + c * step;
                    Builder.CreateButton(keyWindow, cell, cell, x, y,
                        delegate { VirtualKeyState.Press(keyName); }, DisplayLabel(keyName));
                }
            }

            // 控制行：+ / - / 清键 / 模式 / 收起（右下角角标 ◢ 已按需求移除）
            int ctrlY = top - rows.Length * step;
            int ctrlX = pad;
            Builder.CreateButton(keyWindow, cell, cell, ctrlX, ctrlY,
                delegate { ApplyScale(uiScale + 0.1f); }, "+");
            Builder.CreateButton(keyWindow, cell, cell, ctrlX + step, ctrlY,
                delegate { ApplyScale(uiScale - 0.1f); }, "-");
            Builder.CreateButton(keyWindow, cell, cell, ctrlX + step * 2, ctrlY,
                delegate { VirtualKeyState.Clear(); }, "Clr");
            Builder.CreateButton(keyWindow, cell, cell, ctrlX + step * 3, ctrlY, delegate
            {
                config.PulseMode = !config.PulseMode;
                VirtualKeyState.PulseMode = config.PulseMode;
                config.Save();
            }, config.PulseMode ? "Mode:P" : "Mode:T");
            Builder.CreateButton(keyWindow, cell, cell, ctrlX + step * 4, ctrlY,
                delegate { SetExpanded(false); }, "×");
        }

        static void SetExpanded(bool value)
        {
            expanded = value;
            if (ballButton != null) ballButton.Active = !value;
            if (keyWindow != null) keyWindow.Active = value;
        }

        static void ApplyScale(float s)
        {
            uiScale = Mathf.Clamp(s, 0.5f, 2.5f);
            if (keyWindow != null && keyWindow.gameObject != null)
            {
                keyWindow.gameObject.transform.localScale = new Vector3(uiScale, uiScale, 1f);
            }
            if (config != null)
            {
                config.ScalePercent = Mathf.RoundToInt(uiScale * 100f);
                config.Save();
            }
        }

        /// <summary>每帧由游戏自带方法的 Harmony postfix 调用：处理悬浮球拖拽/点击与缩放按钮。</summary>
        public static void Tick()
        {
            // 一帧只处理一次（UIUpdater + InputManager + GameManager 三个钩子可能同帧触发）
            int f = Time.frameCount;
            if (f == lastTickFrame) return;
            lastTickFrame = f;

            // 跨场景：双判据检测 holder 是否属于当前场景。
            //   (a) 活动场景名变化（Home_Mobile <-> Build_Mobile）
            //   (b) holder 实际所在 scene 与活动场景不一致（切场景后旧对象残留但已失效）
            // 命中任一 -> 显式销毁旧 holder 并重建到新场景，保证 Home↔Build 来回切换球始终在。
            string sceneNow = null;
            try { sceneNow = SceneManager.GetActiveScene().name; }
            catch (Exception) { }

            bool sceneChanged = sceneNow != null && holderScene != null && sceneNow != holderScene;
            bool holderWrongScene = false;
            if (holder != null && sceneNow != null)
            {
                try
                {
                    string hs = holder.scene.name;
                    if (hs != null && hs != sceneNow) holderWrongScene = true;
                }
                catch (Exception) { }
            }
            // UnityEngine.Object 的 == null 对"已销毁但未回收"的对象也为 true
            bool holderGone = holder == null;

            if (holderGone || sceneChanged || holderWrongScene)
            {
                expanded = false;
                suppressBallClick = false;
                draggingBall = false;
                try { BuildAll(true); }
                catch (Exception) { }
                if (holder == null) return;
            }

            // 读取当前输入位置与按键状态（触屏优先，鼠标兜底）
            Vector2 mouse;
            bool down, held, up;
            ReadInput(out mouse, out down, out held, out up);

            RectTransform parentRect = holder.transform as RectTransform;

            if (down)
            {
                suppressBallClick = false;
                if (!expanded && PointIn(ballButton, mouse))
                {
                    draggingBall = true;
                    pressStartScreen = mouse;
                    lastInputLocal = ScreenToLocal(parentRect, mouse);
                }
            }

            if (draggingBall && held)
            {
                Vector2 local = ScreenToLocal(parentRect, mouse);
                ballPos += local - lastInputLocal;
                lastInputLocal = local;
                // 收紧边界：避免球心贴到边缘导致露一半或落进系统返回手势区
                ballPos.x = Mathf.Clamp(ballPos.x, -BALL_CLAMP_X, BALL_CLAMP_X);
                ballPos.y = Mathf.Clamp(ballPos.y, -BALL_CLAMP_Y, BALL_CLAMP_Y);
                if (ballButton != null) ballButton.Position = ballPos;
                // 拖动超过阈值 -> 判定为拖拽，抑制本次 OnClick 展开
                if (Vector2.Distance(mouse, pressStartScreen) > 14f) suppressBallClick = true;
            }

            if (up)
            {
                draggingBall = false;
            }
        }

        /// <summary>触屏用 Input.GetTouch(0)，否则用鼠标。Remix 内嵌 Mono 下这两个 Unity 原生 API 都可读。</summary>
        static void ReadInput(out Vector2 pos, out bool down, out bool held, out bool up)
        {
            pos = Vector2.zero;
            down = held = up = false;

            int touchCount = 0;
            try { touchCount = Input.touchCount; }
            catch (Exception) { }

            if (touchCount > 0)
            {
                try
                {
                    Touch t = Input.GetTouch(0);
                    pos = t.position;
                    TouchPhase ph = t.phase;
                    down = ph == TouchPhase.Began;
                    held = ph == TouchPhase.Moved || ph == TouchPhase.Stationary;
                    up = ph == TouchPhase.Ended || ph == TouchPhase.Canceled;
                    return;
                }
                catch (Exception) { /* 触点读取失败则回落鼠标 */ }
            }

            try
            {
                pos = Input.mousePosition;
                down = Input.GetMouseButtonDown(0);
                held = Input.GetMouseButton(0);
                up = Input.GetMouseButtonUp(0);
            }
            catch (Exception) { }
        }

        static Vector2 ScreenToLocal(RectTransform rect, Vector2 screen)
        {
            Vector2 p;
            if (rect != null) RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screen, null, out p);
            else p = screen;
            return p;
        }

        static bool PointIn(Button b, Vector2 screen)
        {
            if (b == null) return false;
            GameObject go = b.gameObject;
            RectTransform rt = go == null ? null : go.transform as RectTransform;
            return rt != null && RectTransformUtility.RectangleContainsScreenPoint(rt, screen, null);
        }

        /// <summary>只缩短按钮文字；状态键名不受影响。</summary>
        static string DisplayLabel(string keyName)
        {
            switch (keyName)
            {
                case "Space": return "Space";
                case "Return": return "Enter";
                case "LeftShift": return "LSh";
                case "RightShift": return "RSh";
                case "LeftControl": return "LCtrl";
                case "LeftAlt": return "LAlt";
                case "Backspace": return "Bksp";
                case "UpArrow": return "^";
                case "DownArrow": return "v";
                case "LeftArrow": return "<";
                case "RightArrow": return ">";
            }
            if (keyName.StartsWith("Alpha")) return keyName.Substring(5);
            return keyName.Length > 4 ? keyName.Substring(0, 4) : keyName;
        }
    }
}
