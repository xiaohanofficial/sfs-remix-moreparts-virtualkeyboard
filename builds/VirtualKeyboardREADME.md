# 虚拟键盘 VirtualKeyboard v1.0.0

by **q1uxu** — 全模组通用虚拟键值输入键盘（无法打字）

适用于 **SFS Remix 1.6.00.22**（`MinimumGameVersionNecessary = 1.6.00.22`）。

---

## 功能说明

一个悬浮在游戏界面上的虚拟按键面板。它不输入文字，而是向游戏注入**虚拟键值**（等价于真实键盘按键的按下/保持/释放），因此可与任何读取 SFS 按键系统的模组协同工作。

- **初始状态**：屏幕上一个可拖拽的悬浮球（⌨）。
- **点击悬浮球**：展开 7 行键盘（含功能键、数字、字母、方向键、控制键）。
- **拖拽悬浮球**：移动悬浮球位置（触屏/鼠标均可）。拖动后不会误触发展开。
- **+ / - 按钮**：实时缩放整个键盘（0.5x ~ 2.5x），缩放即时生效并写入配置。
- **Clr 按钮**：释放所有当前保持的虚拟键。
- **Mode:T / Mode:P**：切换按键模式——
  - `Mode:T`（切换式）：点一次保持按下，再点一次释放。
  - `Mode:P`（点按式）：按下约 180ms 后自动释放。
- **× 按钮**：收起键盘，回到悬浮球。
- **跨场景常驻**：主菜单 / 建造 / 飞行场景均显示。悬浮 UI 挂载在游戏的常驻基础场景节点上，并在每帧检查失效时自动重建。

> 说明：右下角缩放角标已按需求移除，缩放统一用 `+ / -` 按钮。

> 诊断标记：悬浮球上显示的 `KxTy`（如 `K3T3`）是自检信息——
> `K` 后数字 = 成功安装的按键注入 patch 数，`T` 后数字 = 成功安装的每帧驱动 patch 数。
> 只要能看到球，就说明 UI 正常；数字用于判断 patch 是否生效。

## 安装路径

把 `VirtualKeyboard.dll` 放到游戏 Mods 目录：

```
/sdcard/Android/media/com.MadeinLyx.SpaceflightSimulatorProRemix/Mods/VirtualKeyboard/VirtualKeyboard.dll
```

并在 `ModsSettings.txt` 中确保 `VirtualKeyboard: true`（已启用）。

配置文本 `vk_config.txt` 位于同一目录，可选字段：

```
enabled=true          # 总开关
pulseMode=false       # 默认切换式
pulseMs=180           # 点按式保持时长
scale=100             # 键盘缩放百分比 50~250
skipPrefixes=Arm64,Mobile  # 跳过注入的模组名前缀黑名单
```

## 操作方式

1. 启动游戏后，屏幕上出现悬浮球。
2. 单击悬浮球 → 展开键盘。
3. 需要某个键时点它；切换式下再点一次松开，点按式下自动松开。
4. 用 `+ / -` 调整大小，`Clr` 清空按键状态，`×` 收起。
5. 拖动悬浮球可把它移到不遮挡的位置。

## 技术实现（简述）

- 通过 HarmonyLib 对游戏自身的 `SFS.Input.I_Key.IsKeyDown / IsKeyStay / IsKeyUp` 三个显式接口方法打 postfix，把虚拟键状态覆盖进按键查询结果。所有走 SFS 按键系统的模组自动生效，无需逐模组适配。
- 每帧驱动使用游戏自带且全场景存在的方法 postfix：
  `SFS.UI.UIUpdater.Update`（主）、`SFS.Input.InputManager.Update`（兜底）、
  `SFS.World.GameManager.Update`（兜底）。`Time.frameCount` 去重，一帧只处理一次输入。
- 不使用自定义 MonoBehaviour（避免 Remix 内嵌 Mono 下 AddComponent 自定义类型导致 splash 崩溃）。
- 触摸拖拽读取 Unity 原生 `Input.touchCount / Input.GetTouch`，无触摸时回落到鼠标输入。

## 开源协议声明

- **虚拟键盘程序本体**：原创作品，作者 **q1uxu**。保留署名与出处。
- **HarmonyLib (0Harmony)**：MIT License。由 SFS Remix 运行时自带，本项目**仅引用**，不随包分发其二进制。
- **ModGUI / SFS Remix**：闭源软件，本项目仅将其作为 API 参考与运行时依赖，**未分发其任何二进制或源码**。
- 适用游戏版本：**1.6.00.22**（其它版本行为不保证）。
