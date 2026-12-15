# VirtualKeyboard 模组分析笔记（vk-dev）

## 交付
- 源码：`/root/workspace/sfsanalysis/VirtualKeyboard/`（6 个 .cs：ModEntry / VKConfig / VirtualKeyState / CompatGuard / KeyPatches / VirtualKeyboardUI）
- 产物：`/root/workspace/sfsanalysis/VirtualKeyboard/bin/VirtualKeyboard.dll`（16384B）
- 编译：`cd /root/workspace/sfsanalysis && ./build_v2.sh VirtualKeyboard/bin/VirtualKeyboard.dll VirtualKeyboard/{ModEntry,VKConfig,VirtualKeyState,CompatGuard,KeyPatches,VirtualKeyboardUI}.cs`
- 验证：`monodis --assemblyref` = netstandard2.1 / 0Harmony2.16.1 / UnityEngine.CoreModule0.0 / Assembly-CSharp0.0（无 System.Runtime8/Il2Cppmscorlib）；`python3 tools/sigdump.py ...` 确认 `VirtualKeyboard.ModEntry : ModLoader.Mod`，Cecil 读 BaseType=ModLoader.Mod。

## 关键设计
1. **入口**：`ModEntry : ModLoader.Mod`，override 6 个 abstract 属性 + Load()。Load 顺序：读 vk_config.txt → 设置 PulseMode/PulseMs → CompatGuard.Configure → KeyPatches.Install → 建 UI。
2. **patch 目标**：按 lead 提示 patch 具体实现类 `KeybindingsPC/Key` 的三个显式接口方法 `SFS.Input.I_Key.IsKeyDown/IsKeyStay/IsKeyUp`（`AccessTools.Method` + 字符串方法名 + 反射找嵌套类型）；postfix 读 `__instance` 的 `key` 字段→查虚拟状态→命中则 `__result = true`。不 patch 接口本身。
3. **通用性**：不挂任何具体模组的委托。虚拟键按下后，游戏自身的 `KeysNode.ProcessInput` 采样 `IsKeyDown()` 得到 true，于是所有通过 `ModKeybindings.AddOnKeyDown*` / `Screen_Base.AddOnKeyDown` 注册的回调都会被正常触发 —— 对任何用键盘 API 的模组生效，未绑定 MoreParts。
4. **键名字符串化（重要取舍）**：`desktoprefs/UnityEngine.CoreModule.dll` 是空枚举桩（KeyCode 无任何常量，mcs 报 71×CS0117 和 ICE CS0584），所以状态键用 `key.ToString()` 的字符串（"Q"/"Alpha1"/"Space"/"UpArrow"），UI 按钮也用相同字符串。运行时真实枚举 ToString 天然一致；且 patch 里对字段退化为 int 的 interop 情形提供常见键码映射兜底。好处：绕开桩缺陷、兼容任意键位；代价：字符串哈希查找略有开销（每秒数十次，可忽略）。
5. **Arm64/Mobile 跳过**：`CompatGuard` 用程序集名前缀黑名单（默认 `Arm64,Mobile`，大小写不敏感，可在 vk_config.txt 修改）+ 总开关 `enabled`。先扫 `AppDomain.CurrentDomain.GetAssemblies()` 做快速路径（无重构程序集时零开销）；有重构程序集时在 postfix 里用 `StackTrace(false)` 检查调用栈是否来自重构模组程序集，是则 `ShouldSkip()` 返回 true，patch 直接 return 让原结果透传。理由（lead 佐证）：`SfsArm64.TimewarpHost` 用 `Harmony.PatchManager.ClearAllPatcherResolvers()` + 自定义 PatcherResolver，重构版自带 patch 体系，我们不应对其生效。IL2CPP 下栈遍历受限，全部 try/catch 并在异常时按"不跳过"处理保证功能可用。
6. **状态机**：`VirtualKeyState` 用 HashSet+时间戳（Environment.TickCount & 0x7fffffff）；`Press` 再次调用同一键=释放（切换式，适合手机无物理键盘）；`PulseMode=true` 时 Press 后 pulseMs(默认180ms) 惰性释放（点按式）；`IsUp` 释放后 80ms 边沿窗口。UI 的 Mode:T/Mode:P 按钮切换并保存配置。
7. **UI**：`Builder.CreateHolder(SceneToAttach.CurrentScene, ...)` + `CreateWindow(holder.transform, id, w, h, x, y, true, true, 0.92f, title)`；QWERTY 7 行 + 控制行（+/−、Clr、Mode）；缩放 = 改 ScalePercent(40~250) 后 Destroy 旧 window 重建；配置保存到 ModFolder/vk_config.txt（纯 key=value，不依赖游戏 Json）。控件通过 `Builder.CreateButton(window, ...)` 的 GUIElement→Transform 隐式转换作 parent。

## 遗留问题 / 注意
- 未在真实游戏内运行验证（无 IL2CPP 设备环境）；只做了编译期与静态签名验证。
- `CompatGuard` 的栈检测在 IL2CPP 下若 StackTrace 不可用会退化为"不跳过"；此时黑名单前缀不再拦重构版调用。若现场确认冲突，可把策略改为"检测到重构程序集即全局关闭注入"。
- 缩放采用窗口重建（ModGUI 无运行时 resize API），拖动位置 savePosition=true 会保留，但重建时窗口 ID 递增，旧位置可能不继承。
- `SFS.UI.Button` 也实现 I_Key，但未 patch（按 lead 建议）——若某模组的按键绑定到 UI Button 而非 KeybindingsPC.Key，虚拟键对它不生效。
