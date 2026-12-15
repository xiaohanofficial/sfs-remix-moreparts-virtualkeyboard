# MoreParts Remix 移植 + 通用虚拟键盘 —— 源码与构建说明

面向 SFS Remix 开发者。目标：把 PC/Steam 版 MoreParts v5.3.0（内含 DLL 的 .pack）移植到 SFS Remix 安卓版，并提供一个**通用**的屏幕虚拟键盘，让所有依赖键盘输入的模组在触屏设备上可用。

---

## 1. 交付物

| 产物 | 说明 |
|---|---|
| `VirtualKeyboard/` | 通用虚拟键盘模组源码（6 个 .cs）。编译出 `VirtualKeyboard.dll` |
| `MorePartsRemix/` | 重构后的 MoreParts 模组源码（39 个 .cs）。编译出 `MorePartsRemix.dll` |
| `tools/` | Cecil 工具源码：反汇编、签名导出、引用程序集修补、枚举常量恢复、interop→桌面桩生成 |
| `modrefs/`, `refgame/`, `desktoprefs/` | 编译用引用程序集 + 它们的生成器（见第 4 节） |
| `packtools/` | .pack 注入器（Python）+ IL 合并实验工具 |
| `build_refgame.sh`, `build_v2.sh`, `build_mod.sh`, `build_classic.sh` | 各阶段编译脚本 |
| `notes/` | 完整研究笔记（加载器机制、API 签名、pack 格式、各模块设计） |
| `UpdatePackCli/` | 官方 UpdatePack 工具及其依赖（Assembly-CSharp.dll 桌面完整版、Newtonsoft.Json） |
| `README_For_Remix_Devs.md` | 本文档 |

原版素材（非本仓库产出，仅用于对照）：`work/zip/MorePartsMod-5.3.0/`（官方源码+Toolkit prefab）、`uploaded_src/`、`/tmp/OriginalMoreParts.dll`（从原版 pack 的 CodeAssembly 解出）。

---

## 2. 两个模组的设计

### 2.1 通用虚拟键盘（VirtualKeyboard）

**入口** `VirtualKeyboard.ModEntry : ModLoader.Mod`，ModNameID = `VirtualKeyboard`。

**核心机制**：不认识任何具体模组，只 patch「按键查询」这一层，让虚拟按键对所有模组通用。

1. `KeyPatches.Install()` 用 Harmony patch `SFS.Input.KeybindingsPC/Key` 的三个显式接口实现方法：
   - `SFS.Input.I_Key.IsKeyDown` / `IsKeyStay` / `IsKeyUp`
   - 用 postfix：原方法照常读物理键盘；若虚拟状态里该键处于按下/释放边沿，把 `__result` 覆盖为 `true`。
   - patch 的是**具体实现类**而非接口（IL2CPP 下 patch 接口方法不稳定），用反射按 `Name=="Key" && DeclaringType.Name=="KeybindingsPC"` 定位。
2. `KeysNode.ProcessInput` 采样 `IsKeyDown` 时会触发所有通过 `ModKeybindings.AddOnKeyDown*` / `Screen_Base.AddOnKeyDown` 注册的回调 —— 这就是通用性的来源，无需逐个 hook 各模组的委托。
3. 键标识用**字符串键名**（`__instance.key.ToString()`，运行时真实枚举返回 `"Q"`/`"Alpha1"`/`"Space"`/`"UpArrow"`…），既绕开引用桩里 KeyCode 枚举无常量成员的问题，也天然支持玩家自定义绑定。
4. `VirtualKeyState` 维护三态（down/stay/up）+ 键名→按下/释放时间戳；支持切换式与点按式（pulse）两种模式。
5. `VirtualKeyboardUI` 用 `SFS.UI.ModGUI.Builder` 在 CurrentScene 建可缩放窗口（按钮网格），带 `+`/`-` 缩放、清空、切换模式按钮。缩放通过重建窗口实现（ModGUI 窗口尺寸创建时固定）。
6. `CompatGuard` 负责跳过 remix 开发者已重构的模组：调用栈里若出现名字以 `Arm64`/`Mobile` 开头的程序集则本次注入跳过（这些重构版自带 patch 体系，如 `SfsArm64.TimewarpHost` 会 `ClearAllPatcherResolvers`）。黑名单前缀和总开关在 `vk_config.txt` 可配。

**为什么这样设计**：Remix 运行时有完整键盘 API（`I_Key`/`KeybindingsPC`/`ModKeybindings`/`KeysNode`），但触屏设备上没有物理按键往 `I_Key` 状态注入，所以按键回调永不触发。虚拟键盘补齐的就是这一层。

### 2.2 重构版 MoreParts（MorePartsRemix）

**入口** `MorePartsMod.MorePartsRemixMod : ModLoader.Mod`，ModNameID = `morepartsmod.danielrojas.website`（沿用原版，保证存档/依赖兼容）。

**去掉的屎山**（原版问题）：
- 删除 `MockMod` 假 Mod 入口 —— 改为正规 `ModLoader.Mod` 子类，`ModFolder` 用基类注入。
- 删除硬编码 `FileLocations.BaseFolder.GetFolder("/../Saving")` —— 存档走 `SFS.Base.worldBase.paths.worldPersistentPath`（原版真实路径链）。
- `MorePartsPack.cs` 改为静态门面（`public static MorePartsPack.Main => MorePartsRemixMod.Main`），保持各模块引用不变。
- prefab 无法从 bundle 读取（原数据在 `morepartsdata.asset`，Unity inspector 注入，纯 DLL 拿不到）—— `Load()` 里 `BuildPrefabData()` 用代码动态构造 GameObject：Antenna（StaticWorldObject + WorldLoader.holder + MeshRenderer + WorldLocation + AntennaComponent）与 ColonyBuildingFactory 的 5 个建筑（Colony Base / Launch Pad / VAB / Solar Panel / Refinery），**name 严格匹配原 prefab.name**（`BuildingData.Name` 直接取 prefab.name 作存档/UI 标识）。

**保留的功能**：Colonies、Resource Deposits、ARPANET（BFS 路由 + 视线遮挡 + 中继）、7 类新部件、6 个 Harmony patcher、键位 Y/U/I/F2/J/K（走 `ModKeybindings`，玩家可改）。

**关键约束**：所有 `runtime API` 调用**原样保留**，不按桌面版 API 改源码。原因见第 4 节。

---

## 3. SFS Remix 加载器与模组格式（逆向结论）

- Remix 用**自研 ModLoader + arm64 原生桥**（`libsfs_arm64_mods.so`）+ Il2CppInterop/Harmony，**不是** BepInEx/MelonLoader。
- 加载链：`Arm64ModRuntime.c(Context)` 校验并解压 `assets/arm64-mod-runtime.zip` → `System.loadLibrary("sfs_arm64_mods")` → JNI `loadDesktopMods(cacheDir, modsFolder)` → 内嵌 Mono 加载 `Sfs.Interop.Probe.dll` + `Assembly-CSharp.dll` → 反射调用 `DesktopModLoader.Load(modsFolder)`。
- **DLL 模组目录约定**（反编译 `ModLoader.Loader.LoadModList` 确认）：
  - `get_ModsFolder()` = `FileLocations.BaseFolder.Extend("/../Mods")`
  - 遍历 `ModsFolder` 的每个子文件夹（跳过 `Custom Assets`），DLL 路径 = `folderName + ".dll"`
  - 即 `Mods/<FolderName>/<FolderName>.dll`，**文件夹名必须等于 DLL 文件名**。
  - `Assembly.Load(byte[])` → `GetTypes()` 找 `FirstOrDefault` 的 `: Mod` 入口 → `Activator.CreateInstance` → `set_ModFolder(dll.GetParent())`。
  - 一个程序集只取一个 Mod 入口；同名 Mod 会报 `Mod with same name already loaded: `，无入口报 `Mod has no entry point: `。
- 所以两个模组必须放不同文件夹：
  ```
  Mods/VirtualKeyboard/VirtualKeyboard.dll
  Mods/MorePartsRemix/MorePartsRemix.dll
  ```

---

## 4. 编译链：为什么这么复杂（最重要，务必读）

### 4.1 核心矛盾

SFS Remix 运行时的游戏程序集是 **.NET 8 Il2CppInterop 重建版**（`modruntime/Assembly-CSharp.dll` 只有十几个 forwarder 类型，其余游戏类型在 `SfsGame.Bindings.dll`，全部继承 `Il2CppSystem.Object`，引用 `System.Runtime 8`）。直接拿它当编译引用会 CS0012/CS1715、CS0012 `Il2CppSystem.Object` 缺失。

而**真正能加载的桌面风格 DLL**（如已装且真机运行的 `UITools.dll`、`AeroTrajectory.dll`）引用的是**经典布局**：
```
Assembly-CSharp 0.0.0.0（SFS 游戏类型 + ModLoader.Mod 都在这里）
mscorlib 4.0 / netstandard 2.1 (key cc7b13ffcd2ddd51)
0Harmony / Newtonsoft.Json / UnityEngine.* 0.0
```
→ 编译目标必须是**经典风格**，且 **AssemblyRef 要与原版 DLL 一致**，否则运行时找不到类型。

### 4.2 引用程序集的三套来源

| 目录 | 用途 | 生成方式 |
|---|---|---|
| `UpdatePackCli/Assembly-CSharp.dll` | 桌面完整版（1462 类型，mscorlib 布局），是**主要引用源** | 官方 UpdatePack 工具自带 |
| `desktoprefs/*.dll` | 38 个经典风格 UnityEngine.* 桩，由 interop 版 retarget 而来 | `tools/make_desktoprefs.cs`（`CLASSIC_BUILD_README.md` 说明） |
| `modrefs/{MakeRefs.cs,Finalize.cs}` | 生成经典 `Assembly-CSharp.dll` 桩 + 修正输出 DLL 的 AssemblyRef | Cecil |
| `refgame/*.dll` | **最终修补版**：以原版 DLL 的 MemberRef 为准补齐桌面版缺失的 API | `tools/patch_refs.cs` + `/tmp/patchunity.cs`（见 4.3） |

### 4.3 关键：以原版 DLL 的 MemberRef 为准补引用，不改源码

桌面版 `UpdatePackCli/Assembly-CSharp.dll` 的 API 与运行时**不一致**（例如 `Location` 只有 `get_TerrainHeight` 属性、没有 `GetTerrainHeight(bool)`；`JsonWrapper` 收 `FilePath` 而非 `IFile`；无 `IFile`/`IFolder` 接口）。若让源码去适配桌面版 API，运行时必然 `MissingMethodException`。

正确做法（已实现）：从原版 pack 的 `CodeAssembly` 解出 `/tmp/OriginalMoreParts.dll`，用 Cecil dump 它的全部 MemberRef，据此**补引用程序集**：

- `tools/patch_refs.cs`：读桌面版 `Assembly-CSharp.dll` → 输出 `refgame/Assembly-CSharp.dll`：
  - 补 `SFS.World.Location::GetTerrainHeight(bool):double`
  - 补 `SFS.WorldBase.Planet::GetTerrainHeightAtAngle(double,bool):double`
  - 补 `JsonWrapper::SaveAsJson(IFile,object,bool)` / `TryLoadJson<T>(IFile,out T)`
  - 改 `WorldReference.worldPersistentPath` 字段类型为 `IFolder`
  - 新建 `refgame/Assembly-CSharp-firstpass.dll`：`IStorageObject`/`IFile`/`IFolder`/`FolderExtensions.GetFile(IFolder,string)`（**全局命名空间**，且 `GetFile` 带 `ExtensionAttribute`，但 mcs 4.5 对全局命名空间扩展方法识别有问题，源码里改成静态调用 `FolderExtensions.GetFile(folder,name)`）
- `/tmp/patchunity.cs`：给 `refgame/UnityEngine.AnimationModule.dll` 补 `Animator.SetInteger(string,int)`/`SetBool(string,bool)`；给 `refgame/UnityEngine.Physics2DModule.dll` 把 `Collision2D.contacts` 类型改成 `ContactPoint2D[]`。**注意：这两个补丁源码目前在 /tmp，打包时请一并收进 tools/**（见待办）。

**Cecil 修补的坑**：
1. 写回时 resolver 必须能解析所有引用，否则写坏文件（用临时目录复制中间产物）。
2. 必须复用模块里已存在的 `AssemblyNameReference`（如 `Assembly-CSharp-firstpass`）；新建孤立 ref 写回时 Cecil 会 fallback 成当前模块，报 CS7069「claims it is defined in assembly X」。
3. 已有 1 参重载时，条件判断要查「是否存在 2 参重载」而非「是否存在该名字」。
4. 改了 `.cs` 必须重编 `.exe`，否则修改不生效。

### 4.4 编译命令

```bash
cd /root/workspace/sfsanalysis
# 生成/重建 refgame 引用程序集（首次或改了 patch_refs.cs 后）
mcs -sdk:4.5 -out:tools/patch_refs.exe -r:$CECIL tools/patch_refs.cs
mono tools/patch_refs.exe
mono /tmp/patchunity.exe        # Unity 模块补丁

# 编译两个模组
./build_refgame.sh /tmp/MorePartsRemix.dll MorePartsRemix/*.cs MorePartsRemix/*/*.cs
./build_refgame.sh /tmp/VirtualKeyboard.dll VirtualKeyboard/*.cs
```

`build_refgame.sh` 用 `mcs -sdk:4.5 -langversion:7.2`，引用 `refgame/*.dll` + `desktoprefs/*.dll`（跳过损坏的 `UnityEngine.UIElementsModule.dll`）+ `UpdatePackCli/Newtonsoft.Json.dll` + `modruntime/0Harmony.dll` + `modrefs/netstandard.dll`。

**验证**：`monodis --assemblyref <dll>` 应与原版一致（经典风格）。当前两个 DLL 均已编译成功并通过：
- 入口类型正确、ModNameID 不冲突
- 7 个关键 runtime API 签名全部保留（GetTerrainHeight/GetTerrainHeightAtAngle/Animator.SetBool·SetInteger/FolderExtensions.GetFile/Collision2D.get_contacts）
- 类型覆盖 41 vs 41，唯一差异是删掉的 MockMod

---

## 5. .pack 格式与注入 / 安卓适配

- `.pack` 是 JSON，序列化自 `AssetBundlePack`：
  ```
  byte[] MacBuild, WindowsBuild, AndroidBuild, IOS_Build, CodeAssembly;
  ```
  Newtonsoft 序列化 `byte[]` 为 base64 字符串，`null` 字段输出 `null`。
- `CodeAssembly` 是**单个** DLL 字节流（`Assembly.Load(byte[])` 加载）。一个 pack 只能承载一个程序集。
- **安卓适配真相**（查官方 Modding Toolkit `Stef-Moroyna/Spaceflight-Simulator--ModdingToolkit`）：
  - 官方工具**从没有 Android 勾选框**。`Assets/Editor/Builder.cs`（类 `SFS_PartPackModBuilder`，菜单 `SFS/Build Pack`）。commit `8544618806fa5c730e933ede72837b234cfa997d`（2025-11-18，"Added mobile build support (it now always builds to all platforms)"）之前，旧版只有两个勾选：
    ```csharp
    [ShowInInspector, TitleGroup("Build Platforms")]
    public bool Windows, MacOS;
    [Button, ShowInInspector] void BuildMod() { if (!(Windows || MacOS)) return; /* ... */ }
    ```
    该 commit 删掉勾选框与 `BuildMod()`，改成按钮 `BuildPartPackModForAllPlatforms()` 无条件构建全平台。URL: `https://github.com/Stef-Moroyna/Spaceflight-Simulator--ModdingToolkit/commit/8544618806fa5c730e933ede72837b234cfa997d`
  - `AndroidBuild` 严格来说是 Unity `BuildTarget.Android` **单独导出**的 UnityFS bundle，不是复制 WindowsBuild。Builder.cs 逐字：
    ```csharp
    bundlePack.WindowsBuild = BuildAssetBundleForTarget("Windows", BuildTarget.StandaloneWindows64);
    bundlePack.MacBuild      = BuildAssetBundleForTarget("Mac", BuildTarget.StandaloneOSX);
    bundlePack.AndroidBuild  = BuildAssetBundleForTarget("Android", BuildTarget.Android);
    bundlePack.IOS_Build     = BuildAssetBundleForTarget("IOS", BuildTarget.iOS);
    // BuildAssetBundleForTarget 内部：
    BuildPipeline.BuildAssetBundles(relativePath, BuildAssetBundleOptions.None, target);
    ```
    四次独立 `BuildPipeline.BuildAssetBundles(..., target)`，各平台字节不同。`CodeAssembly` 由 `EditorUtility.OpenFilePanel("Custom module (Optional)", ..., "dll")` 读单个 DLL。Builder.cs raw URL: `https://raw.githubusercontent.com/Stef-Moroyna/Spaceflight-Simulator--ModdingToolkit/main/Modding%20Toolkit/Assets/Editor/Builder.cs`
  - 本机无 Unity。两种填充 AndroidBuild 的办法：
    1. **权宜**：`packtools/inject_pack.py --android-from windows` 把 WindowsBuild 原样复制进 AndroidBuild。2D prefab 大多可用，但 bundle 里有 **8 个 Windows 专用 DXT1(TextureFormat 10)/DXT5(12) 纹理**（VAB/ColonyBase/AntennaSprite/refinery/Burn Mark = DXT5；Limestone/Square/color = DXT1），Android GLES 读不了 —— 属"能跑但不严格"。
    2. **严格（推荐，当前唯一 pack 已采用）**：`packtools/build_android_pack.py` 用 **UnityPy 1.25.4**（proot 里已装，纯 Python 无需 Unity）解析 bundle，把 8 个 DXT 纹理解码成 PIL 再 `set_image(img, target_format=...)` 转码为 **ETC2_RGB(45)/ETC2_RGBA8(47)**（GLES3 强制支持），`BundleFile.save(packer='original')` 重新序列化。转码后 835 个对象、42 个 MonoScript 引用、Shader/Material 全部保持不变，仅纹理格式变化（分布 3:34 / 4:12 / 45:3 / 47:5）。
  - Shader 影响评估：bundle 内唯一 Shader `SFS/Part`（pathID -1052888554142386212，`platforms=[4]`，compressedBlob 1543B 不含 D3D/GLES/Metal 明文字节码）被 `Part 1` 材质引用；另 2 个材质（Sprites-Default/AntennaMaterial）引用内置 shader；86 个 Renderer 用材质。UnityPy 未改 shader，是否跨平台需实机验证。2 个 AudioClip 也原样保留。
  - 原版安卓加载不了的根因是**原版游戏安卓版不支持加载内嵌 DLL（Google 政策）**；Remix 用自研 arm64 原生桥 + 内嵌 Mono 绕过，所以 DLL 走 Remix 的 ModLoader 通道、与 pack 的 AndroidBuild 无关。
- 注入命令：
  ```bash
  # 严格版（纹理转码，推荐）：
  python3 packtools/build_android_pack.py <base.pack> <dll> <out.pack> --stats
  # 权宜版（仅复制 WindowsBuild）：
  python3 packtools/inject_pack.py <base.pack> <dll> <out.pack>
  ```

**两种安装方式**：
1. pack 方式：把 `moreparts.pack`（CodeAssembly 注入了 MorePartsRemix.dll）放进 `Mods/Custom Assets/Parts/`；虚拟键盘单独放 `Mods/VirtualKeyboard/VirtualKeyboard.dll`。
2. 纯 DLL 方式：两个 DLL 各放独立文件夹（见第 3 节），pack 只提供 prefab 资产。

---

## 6. 已知限制 / 待办（给开发者接续）

1. **prefab 视觉**：动态构造的 GameObject 只有功能组件和正确 name，网格/材质/子物体层级未提供，建筑/天线在画面上可能是空物体或不显示。需从 Toolkit 的 prefab 手工补齐，或让 Remix 支持从 bundle 读 `morepartsdata.asset`。
2. **`patchunity.cs` 在 /tmp**：打包时应收进 `tools/`（当前本机临时文件，内容见第 4.3 节描述）。
3. **未实机验证**：编译/注入/签名均已静态验证，但没有在真机 Remix 上跑过。安装后请抓日志确认 `[VirtualKeyboard] loaded, patches=N` 与 `Loading MoreParts Remix Mod!`。
4. **Harmony 版本**：Two DLL 引用 `0Harmony 2.16.1.0`（`modruntime/0Harmony.dll`）；原版用 2.10.1。若加载失败，检查 Remix 实际自带的 Harmony 版本并对齐。
5. `Collision2D.contacts` 在桩里被 retarget 成 `Object[]`（元素缺 normal/relativeVelocity/point），已用 `patchunity.cs` 修正为 `ContactPoint2D[]`。

---

## 7. 关键 URL / 参考

- MoreParts 源码：`https://github.com/105-Code/MorePartsMod`（master）
- 论坛说明：`https://sfsforum.com/index.php?threads/moreparts-mod-pc-version-no-mobile.9641/`
- Modding Toolkit：`https://github.com/Stef-Moroyna/Spaceflight-Simulator--ModdingToolkit`（`Assets/Editor/Builder.cs`，安卓构建 commit `85446188`）
- 详细逆向笔记见 `notes/`：`packager-injection.md`、`vk-virtualkeyboard.md`、`moreparts-dev-notes.md`。
