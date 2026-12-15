# 最终交付攻坚 —— 团队共享简报（2026-12-14）

## 背景与最新事实
- 用户重装 DSH-GO/旧版软件导致原 `/root/workspace/sfsanalysis` 工作区丢失；已从 `/sdcard/Download/DSH-Go/SFSRemix-MoreParts-Source.zip` 恢复到 `/root/workspace`（根目录，不是 sfsanalysis 子目录）。
- **目标游戏版本 = SFS Remix 1.6.00.22**。`MinimumGameVersionNecessary` 必须设为 `1.6.00.22`。
  **1.7 不能用**（原版 1.7 是 com.FLDPXIce 不同包名/不同运行时）。
- 手机实际游戏数据目录：`/sdcard/Android/media/com.MadeinLyx.SpaceflightSimulatorProRemix/`
- 用户因每日用量限额要求**组建团队并行**推进，最后只要 7 个交付物（见下）。

## 已解决：bundle 加载（勿重复）
moreparts.pack 的 AndroidBuild 原是 WindowsBuild 复制，target_platform=19(Windows)、unity_version=2021，游戏 6000 报 `could not open the Android asset bundle`。
已用 UnityPy 同时改三字段解决（详见 packtools/fix_android_bundle.py，报告 notes/split_build_report.md 第8节）：
`BundleFile.version_engine/version_player=6000.1.17f1`、`SerializedFile.set_version(6000.1.17f1)`、`SerializedFile._m_target_platform=13`。
游戏实测 prefab 加载成功。**当前 DSH-Go/更多零件-v5.3.0-remix/moreparts.pack 已是成功版**。

## 待解决：MoreParts DLL 加载（团队1）
游戏日志新异常（15:30，379 行全是 MissingMethodException，共 182 次）：
```
UnityEngine.Mathf::get_Deg2Rad            ← MoreParts 部件脚本每帧调用
UnityEngine.Animator::SetInteger
UnityEngine.Events.UnityAction`1[SFS.Parts.UsePartData]::.ctor
```
根因方向：MorePartsParts.dll 用修补版引用（tools/patchunity.cs 给 CoreModule 补过 Deg2Rad？没有——Mathf.Deg2Rad 是常量字段不是方法），运行时内嵌 Mono 里这些成员签名对不上。
- `Mathf.Deg2Rad` 在 IL2CPP interop 下可能是字段而非 getter，或被裁掉 → 源码里凡用 `Mathf.Deg2Rad` 改成字面常量 `0.017453292519943295f`（等价 180/π）。
- `Animator.SetInteger/SetBool(string,...)` 是 patchunity.exe 补进 refgame 引用程序集的重载，运行时真 UnityEngine.AnimationModule 没有 → 源码里改成 `Animator.SetInteger(int,int)` / `SetBool(int,bool)`（用 Animator.StringToHash 拿 id）。
- `UnityAction<SFS.Parts.UsePartData>` 泛型委托构造 → 改用非泛型委托或 Action<...>。
- ModsSettings.txt 里**没有 MorePartsRemix 条目** → Mod 未在设置注册。需确认加载机制：也许要把 MorePartsRemix.dll 放到正确目录名、或 ModNameID 匹配。ModNameID=`morepartsmod.danielrojas.website`。
- 汉化/作者/描述：源码里已有（Author `dani0105-q1uxu`、Description 含「由q1uxu进行移植」），但用户看不到 = DLL 没被加载。修好加载即可显示。

## 待解决：虚拟键盘（团队2）
用户报告：
1. **建造界面不显示** —— `Builder.CreateHolder(Builder.SceneToAttach.CurrentScene, ...)` 只在创建时的场景建 holder，切到建造场景后消失。需要改成跨场景常驻（DontDestroyOnLoad）或监听场景变化重建。
2. **悬浮球仍拖不动** —— 之前 patch `SFS.UI.UIUpdater.Update` 可能没成功（游戏运行时 Assembly-CSharp 里 UIUpdater 是否存在待确认；刚才查询无输出）。需要确认运行时真实存在的每帧钩子（KeyPatches 的键盘查询 postfix 是确定能跑的，因为它是 SFS 自带方法；但菜单里没有键盘查询）。
3. 保留：初始悬浮球、点击展开、+/- 缩放、去掉右下角角标。
- 当前 VirtualKeyboard.dll(19456B, sha 21eedcfb) 在 DSH-Go/虚拟键盘-v1.0.0/ 和游戏 Mods/VirtualKeyboard/。
- ModsSettings 里 `VirtualKeyboard: true`（已启用），日志无 [VirtualKeyboard] 输出但球能显示（说明 UI 创建了、只是 Debug.Log 没被日志系统捕获）。

## 开源协议（必须在 Readme 声明）
- **MorePartsMod 5.3.0** by dani0105 —— **Apache License 2.0**（原版 zip 内 LICENSE）。移植版必须保留版权/协议声明。
- **UnityPy** —— MIT License（vendor.zip 内自带，用于 bundle 修复工具）。
- **HarmonyLib (0Harmony)** —— MIT License（SFS Remix 运行时自带，仅引用不分发）。
- **Newtonsoft.Json** —— MIT License（仅引用）。
- **SFS Modding Toolkit** by Stef-Moroyna —— 查其 GitHub LICENSE（可能 MIT），仅参考 BuildTarget 知识，未直接分发其代码。
- SFS Remix 本体为闭源，本移植为逆向兼容实现，不分发其任何二进制。

## 交付清单（7个，全部放 /sdcard/Download/DSH-Go/）
1. `Moreparts-Remix.pack` —— 成功加载的 pack（CodeAssembly=MorePartsParts.dll + AndroidBuild 已修三字段）
2. `Moreparts-Remix.dll` —— Mod 入口 DLL（修好加载 + 元信息 + 汉化）
3. `MorepartsReadme.md` —— 安装说明 + 开源协议声明 + 原作者署名
4. `VirtualKeyboard.dll` —— 修好建造界面显示 + 触摸拖拽
5. `VirtualKeyboardREADME.md` —— 说明 + 协议
6. `VirtualKeyboard源码.zip`
7. `Moreparts-Remix源码.zip`

## 编译环境（已恢复）
- build_refgame.sh / build_split.sh：mcs -sdk:4.5 -langversion:7.2，引用 refgame/ + desktoprefs/ + modrefs/
- bash 一律 danger-full-access + justification
- 当前工作目录 /root/workspace（源码就在根目录）
- 元信息铁律：MoreParts Author=`dani0105-q1uxu`、Description 含「由q1uxu进行移植」；键盘 Author=`q1uxu`、Description=`由q1uxu制作的全模组通用虚拟键值输入键盘（无法打字）`
