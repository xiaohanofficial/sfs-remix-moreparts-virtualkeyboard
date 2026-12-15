# SFS Remix — MoreParts 移植 + 通用虚拟键盘（技术交接 / WIP）

> 状态：**未完成，停止开发，移交 Remix 开发者社区**。
> 目标游戏：**Spaceflight Simulator Pro Remix 1.6.00.22**（`com.MadeinLyx.SpaceflightSimulatorProRemix`）。**1.7 不兼容**（不同包名/运行时）。
> 移植者：q1uxu · 原作者：dani0105（MorePartsMod 5.3.0）

这是一个把桌面版 MoreParts 5.3.0 移植到 SFS Remix 安卓版的尝试，外加一个全模组通用的虚拟键值键盘。部分功能已跑通，但存在若干**尚未解决的运行时/UI 问题**。由于开发者时间/环境限制，现整理源码交社区继续。

---

## 一、目录结构

| 目录 | 内容 |
|---|---|
| `MorePartsRemix/` | MoreParts 的 Mod 入口（通道 B DLL）：Harmony patch、管理器、UI、键位设置、数据 |
| `VirtualKeyboard/` | 通用虚拟键盘全部源码（6 个 .cs） |
| `packtools/` | .pack 注入 / Android bundle 修复 / bundle 汉化 工具 |
| `tools/` | Cecil IL patch 工具、引用修补工具、SFS-Pack-Tools 参考源码 |
| `notes/` | 开发过程记录（拆分边界、构建报告、踩坑记录） |
| `docs/` | 给开发者的 API 笔记（README_For_Remix_Devs.md）与最终简报 |
| `original_upstream/` | MoreParts 官方原版源码与 Toolkit prefab（如有） |
| `builds/` | 编译脚本 |

---

## 二、SFS Remix 的两条 DLL 通道（关键背景）

这是整个移植最核心的机制，务必先理解：

1. **通道 A — pack 脚本（CodeAssembly）**
   `SFS.Parts.CustomAssetsPacksLoader.BindPackScripts` → `ModLoader.ScriptedPackRuntime.Bind(byte[] bundle, byte[] code)` → `AppDomain.Load(byte[])`。
   只用于把 bundle 里 prefab 上的 MonoScript 绑定到部件类型。依赖受限：只能解析核心程序集（netstandard / UnityEngine.CoreModule / Assembly-CSharp / Physics2DModule 等）。**引用 Harmony/Newtonsoft 会 TypeLoadException。**

2. **通道 B — 独立 Mod DLL**
   `Mods/<目录名>/<目录名>.dll` → `DesktopModLoader.Load` → 内嵌 Mono → 找 `: ModLoader.Mod` → `Activator.CreateInstance` → `Load()`。依赖完整（0Harmony/UITools 等可用）。ModsSettings.txt 里用**目录名**作启用键。

因此拆成两个程序集：`MorePartsParts.dll`（部件 MonoBehaviour，走通道 A，塞进 pack 的 CodeAssembly）+ `MorePartsRemix.dll`（Mod 入口/Harmony，走通道 B）。

---

## 三、已解决的关键问题（附证据，勿重复踩坑）

### 3.1 pack 加载 `Unity could not open the Android asset bundle`
**根因**：原 pack 的 `AndroidBuild` 是从 `WindowsBuild` 复制填充的，只转了纹理，**两个元数据没改**：`_m_target_platform=19`（Windows，应为 13 Android）、`unity_version=2021.3.11f1`（游戏是 6000.1.17f1）。
**修复**（`packtools/fix_android_bundle.py`）：UnityPy 同时改 `BundleFile.version_engine/version_player`、`SerializedFile.set_version("6000.1.17f1")`、`SerializedFile._m_target_platform = 13`，再 `bundle.save(packer="lz4")`。
**坑**：必须改 `SerializedFile._m_target_platform` 字段，`target_platform` 只是 property，save 不读它；三个字段要一起改，只改版本字符串无效。

### 3.2 splash（Made In ICE）阶段闪退
**根因**：Mod 入口 `Load()` 里对**动态加载 DLL 的自定义 MonoBehaviour** 调 `AddComponent<T>()`。Remix 是 IL2CPP 主域 + 内嵌 Mono，IL2CPP 无法为动态程序集类型建立 klass 映射 → native SIGSEGV（无 managed 日志，直接闪退）。
**止血**：注释掉 `BuildPrefabData()`、`LoadWorld()` 里的管理器 AddComponent、以及 patcher 里的 `AddComponent<BuildingColonyGUI/CenterOfMassDebug>`。
**代价**：殖民地 GUI / 管理器 / 天线 prefab 的动态构造功能缺失。

### 3.3 发射带旋翼的蓝图瞬间闪退
**根因**：RotorModule 发射实例化路径上的 `Animator` 调用（`GetComponent<Animator>` / `set_speed` / `StringToHash`+`SetBool`）触发同类 native 崩溃。
**止血**（`tools/patch_rotor_animator.cs`）：Cecil IL patch 移除 RotorModule 全部 Animator 调用，保留 FixedUpdate 的 `AddForceAtPosition` 推力。
**代价**：旋翼视觉动画不转了。

### 3.4 MissingMethodException（Mathf.Deg2Rad / Animator string 重载 / UnityAction<UsePartData>）
运行时 `Assembly-CSharp.dll`（33KB）只是 interop 桩，真类型在 `SfsGame.Bindings.dll`（4.6MB）。修补版引用编译的 DLL 调这些方法时签名对不上。
修复：`Mathf.Deg2Rad`→字面常量、`Animator.SetXxx(string,...)`→`int id + StringToHash`、`UnityAction<UsePartData>`→反射式 `PartUseListener`。源码与 CodeAssembly IL 都做了 patch。

### 3.5 虚拟键盘"装了新版就不显示"
**根因**：`Builder.CreateHolder(CurrentScene)` 挂到当前场景 UI 节点可用；新版误改成 `BaseScene`，而 BaseScene 会找 `Base_PC` 场景的 "UI" 节点——安卓 Remix 没这个场景，holder 无效。
**修复**：回退 `CurrentScene`。

---

## 四、遗留的未解决问题（请社区接手）

### 4.1 虚拟键盘
1. **键帽挤在窗口右半边**：`BuildKeyboard` 里按钮坐标全为正数（10~415），而 ModGUI 按钮坐标以父容器中心为原点（`localPosition`）。已尝试按行居中（`startX = -rowW/2`）并改用 `Window.ChildrenHolder`，但用户实测仍挤右侧。可能 `ChildrenHolder` 的锚点/坐标系与假设不符，需要真机反编译 `Builder.CreateButton` 的父节点挂载方式来定。
2. **竖屏悬浮球拖不动**：已设初始 `ballPos=(-330,-150)`、拖动 clamp `x∈[-330,330]`，但触屏拖拽仍不响应。`ReadInput()` 已用 `Input.touchCount/GetTouch`，怀疑 Remix 内嵌 Mono 下 `Input.touch` 读不到，需要从游戏自己的 `SFS.Input.InputManager` 反射拿触点。
3. **球上 KxTy 自检标记**可用来判断 patch 状态（K=keyPatches 数，T=tickPatches 数）。

### 4.2 MoreParts
1. **入口 DLL 功能残缺**：3.2 的止血禁用了所有动态 AddComponent，殖民地 GUI/管理器/天线 prefab 构造缺失。正解是让入口从 pack 里的 `MorePartsData` ScriptableObject 资产读取 prefab 数据，**不要代码 new GameObject + AddComponent**。
2. **旋翼推力不足**：用户点满 RPM 推不动 6 吨火箭。`work_rotor/` 里有 IL 实证：`_diskVelocity` 赋值和 OnChange 回调都在；SFS 推力量纲 = `吨 × 9.8 × 油门`，旋翼公式疑似缺换算系数。`CodeAssembly.thrustfixed.dll` 是未交付的实验品（每帧现算 _diskVelocity），需要真机标定系数后再交付。
3. **外部 CareerPatch mod 每帧刷 899 次 NullReferenceException**（`CareerMobilePage.<BindScroll>`），非本仓库问题，但会拖慢游戏。

---

## 五、构建与注入（给想继续的人）

- 编译：mcs -sdk:4.5 -langversion:7.2，引用 `refgame/` + `desktoprefs/` + `modrefs/`（详见 `builds/`）。
- pack 注入：`packtools/build_android_pack.py`（UnityPy，保留 ETC2 转码）+ `packtools/fix_android_bundle.py`（三字段修复）。
- bundle 汉化：`packtools/localize_bundle.py`（UnityPy 改 TranslatableName，遵守白名单）。
- 环境：在 Android proot Ubuntu 24.04 上开发；UnityPy 用 vendor 预编译 aarch64 版（见源码 zip）。

---

## 六、开源协议与署名

| 项目 | 协议 | 说明 |
|---|---|---|
| **MorePartsMod 5.3.0** by dani0105 | **Apache License 2.0** | 原作，LICENSE 原文见 `LICENSE-MoreParts-Apache-2.0.txt`，本移植保留署名 |
| 移植/汉化 by q1uxu | 同原作 Apache-2.0 | 修改与汉化部分 |
| 虚拟键盘 by q1uxu | Apache-2.0 | 原创 |
| UnityPy | MIT | bundle 工具链依赖 |
| HarmonyLib (0Harmony) | MIT | Remix 运行时自带，仅引用未分发 |
| Newtonsoft.Json | MIT | 仅引用 |
| SFS Modding Toolkit (Stef-Moroyna) | 无标准 LICENSE | 仅参考 BuildTarget 知识，未分发代码 |
| SFS-Pack-Tools (aaaa111ssf) | GPL-3.0 | 仅参考汉化思路，未复用代码 |
| SFS Remix 本体 | 闭源 | 逆向兼容实现，未分发其任何二进制 |

**原作者署名**：MorePartsMod by dani0105 (github.com/dani0105)。移植/汉化：q1uxu。

---

## 七、当前交付物状态（停止开发时的快照）

这些 DLL/pack 可加载进游戏，但含上述遗留问题，仅作参考：
- `Moreparts-Remix.pack` / `Moreparts-Remix.dll`：能加载部件、能进游戏，但入口功能残缺、旋翼推力不足。
- `VirtualKeyboard.dll`：球能显示，但键帽偏右、竖屏拖拽不响应。

详细哈希与构建记录见 `notes/split_build_report.md`。
