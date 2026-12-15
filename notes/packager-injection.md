# SFS Remix `.pack` 注入机制与双 DLL 交付方案（packager 研究笔记）

## 1. `.pack` 结构与注入机制（已由 IL 反编译确认）

- `.pack` 顶层是一个 JSON 对象，字段：
  | 字段 | 内容 |
  |---|---|
  | `MacBuild` | base64 字符串（UnityFS bundle，约 130 万字符） |
  | `WindowsBuild` | base64 字符串（UnityFS bundle，约 130 万字符） |
  | `AndroidBuild` | 原始 pack 为 `null`；本工具链注入时复制 `WindowsBuild` 填充（见第 7 节） |
  | `IOS_Build` | `null` |
  | `CodeAssembly` | base64 字符串（.NET DLL 字节流，基版约 75264 字节） |

- `AssetBundlePack` 类型字段（工具侧 `UpdatePackCli/Assembly-CSharp.dll` 与游戏侧绑定
  `modruntime/SfsGame.Bindings.dll` 的 `SFS.Parts.CustomAssetsPacksLoader/AssetBundlePack` 均已确认）：
  `byte[] MacBuild; byte[] WindowsBuild; byte[] AndroidBuild; byte[] IOS_Build; byte[] CodeAssembly;`
  游戏侧 `get_Data()` 是 native thunk（token 100671304，逻辑在 libil2cpp.so）；
  工具侧反编译副本的 `get_Data()` 直接 `ldfld WindowsBuild; ret`，佐证 UnityFS bundle 可跨平台加载。
  Newtonsoft.Json 把 `byte[]` ↔ base64 字符串自动互转，所以注入不需要 UnityFS 工具，纯 JSON 改写即可。

- `UpdatePackCli/UpdatePack.dll` 的 `Program.<Main>$` IL（monodis + Cecil 复核）：
  1. `args.Length < 3` → 打印 `Faltan argumentos`，退出码 1；
  2. `args[1]` = pack 路径，`args[2]` = dll 路径（`args[0]` 是程序名）；
  3. `File.ReadAllText(pack)` → `JsonConvert.DeserializeObject<AssetBundlePack>`；
  4. `File.ReadAllBytes(dll)` → 写入 `pack.CodeAssembly`（`stfld AssetBundlePack::CodeAssembly`）；
  5. `JsonConvert.SerializeObject(pack)` → `File.WriteAllText(pack, json)` → 打印 `Completed!`。
  - **CLI 是就地覆盖输入 pack 文件**，且只替换 `CodeAssembly` 一个字段。
  - 本机是 aarch64 且无 dotnet；`UpdatePack` 是 x86-64 ELF（Exec format error）。
    因此用 `packtools/inject_pack.py` 以 Python 等价复刻该逻辑（输出到新文件，不改输入）。

- 游戏侧：`global-metadata.dat` 中 `SFS.Parts.CustomAssetsPacksLoader` 有
  `BindPackScripts` / `LoadAssetPacks` / `LoadPackAssets` / `RepairMorePartsScanner`；
  可见游戏从 pack 读 `CodeAssembly` 字节并用 `Assembly.Load(byte[])` 方式加载为脚本程序集。
  所以 `CodeAssembly` 是**单个程序集字节流**，一次只能承载一个 DLL。

## 2. 两个 DLL 的处理方案

### 默认推荐：DLL 目录方式，两个独立 DLL 各自成 Mod

- `CodeAssembly` 是单 byte[] → 一个 pack 只能放一个程序集。
- ModLoader 按目录加载独立 DLL，每个目录一个 `: Mod` 入口，**两个 Mod 都会实例化，互不干扰**：
  见下方第 3 节目录约定。
- 因此交付时：
  1. 生成 pack：`CodeAssembly` 注入主 DLL（默认 MorePartsRemix）；
  2. 同时把两个独立 DLL 按目录约定摆好，供 DLL 方式安装。
- 这是最稳方案，两个 Mod 都保留自己的入口类型。

### 备选：IL 合并进同一个 CodeAssembly（不推荐，实验性）

- 工具 `packtools/MergeAsm.cs`（Mono.Cecil）：把多个程序集类型搬进主 module 并重映射 scope。
  本机无 ILMerge/ILRepack，只有 `Mono.Cecil.dll`（`/usr/lib/mono/gac/...`）与 `mcs -sdk:4.5`。
- 已知局限：
  - ModLoader 对一个程序集只取 `FirstOrDefault` 的一个 `: Mod` 入口 → 合并后**另一个入口不会实例化**；
  - 同名类型冲突、嵌入资源不合并、强命名失效（游戏用 `Assembly.Load(byte[])` 通常不校验签名）。
- 只有当确知两个 DLL 可以合并成单一入口（例如共用入口类型）时才适用；真 DLL 就绪后需验证。
- 脚本 `build_pack.sh --merge` 留出分支，但按单 DLL 注入执行并提示先生成合并 DLL。

## 3. DLL 安装目录约定（lead 反编译 `ModLoader.LoadModList` 已确认）

反编译命令（工作目录 `/root/workspace/sfsanalysis`）：
```
mono tools/cecil_ildump.exe UpdatePackCli/Assembly-CSharp.dll ModLoader.Loader LoadModList
```

IL 证据：
- `get_ModsFolder()` = `FileLocations.get_BaseFolder().Extend("/../Mods")`
- `LoadModList()` 遍历 `ModsFolder.GetFoldersInFolder(false)` 的每个子文件夹，
  跳过名为 `Custom Assets` 的文件夹；对每个子文件夹，DLL 路径 = `folderName + ".dll"`。
  → 即 `Mods/<FolderName>/<FolderName>.dll`，**文件夹名必须与 DLL 文件名一致**。
- `LoadAssembly` 用 `Assembly.Load(byte[])` 从字节加载，`GetTypes()` 找 `: Mod` 的入口类型
  （`FirstOrDefault`），`Activator.CreateInstance` 实例化；`set_ModFolder(dll.GetParent())` 注入 ModFolder 属性。
- `<LoadModList>g__LoadAssembly|10_0` 中：无入口抛 `Mod has no entry point: `；
  同名 Mod 抛 `Mod with same name already loaded: `。

结论（两个 Mod 必须放不同文件夹）：
```
Mods/VirtualKeyboard/VirtualKeyboard.dll
Mods/MorePartsRemix/MorePartsRemix.dll
```

## 4. 工具与脚本清单（均在允许写入目录内）

- `packtools/inject_pack.py`：注入器（等价复刻 CLI），用法
  `python3 inject_pack.py <base.pack> <dll> <out.pack>`；注入后自检 JSON 可解析 + base64 往返一致。
- `packtools/build_pack.sh`：打包主脚本，接受两个 DLL，校验 PE(MZ) 头，注入主 DLL 生成 pack，
  并把两个 DLL 暂存为 `work/packout/dlls/` 下的 Mod 目录结构。
  用法：`build_pack.sh <DLL_A> <DLL_B> [--base ...] [--out ...] [--deliver ...] [--primary A|B] [--merge]`
- `packtools/deliver.sh`：交付脚本，复制最终 pack + 两个 DLL + `Mods/` 目录结构到
  `/sdcard/Download/DSH-Go/`；只新增不删用户文件。
- `packtools/MergeAsm.cs`：IL 合并器（备选，见第 2 节局限）。
- `packtools/findfieldrefs.cs` / `.exe`：Cecil 字段引用扫描器（侦察用）。
- `packtools/dump_nested.cs` / `.exe`：递归 dump 含嵌套类型（如 `SFS.Parts.CustomAssetsPacksLoader/AssetBundlePack`）的字段与方法 IL，用于本文第 7 节取证。
- 编译：`mcs -sdk:4.5 -r:/root/workspace/sfsanalysis/tools/Mono.Cecil.dll dump_nested.cs -out:dump_nested.exe`

## 5. 验证记录

- 用测试 DLL `packtools/findfieldrefs.exe`（4608 字节，MZ 头）注入基版 pack：
  ```
  python3 inject_pack.py <orig>/moreparts.pack packtools/findfieldrefs.exe work/packout/test_inject.pack
  ```
  输出 2606992 字节，字段 `MacBuild, WindowsBuild, AndroidBuild, IOS_Build, CodeAssembly` 齐全，
  `json.load` 成功，base64 解码还原字节与测试 DLL 完全一致，MacBuild/WindowsBuild 原样保留。
  → **验证标准 1（测试 DLL 注入产出有效 JSON）通过**。
- 端到端试跑 `build_pack.sh`（两个测试 DLL 参数 + `--base/--out/--deliver`）与 `deliver.sh`
  （假交付目录 `work/packout/fake-deliver`）均成功：pack JSON 有效、两个 DLL 被摆进
  `Mods/VirtualKeyboard/` 与 `Mods/MorePartsRemix/`，File 清单齐全。
  → **验证标准 2（脚本可执行、有注释）通过**。
- Android 适配复验（lead m00210 更正后）：`inject_pack.py` 测试注入产出
  `work/packout/test_android_inject.pack`（3907178 字节）——`AndroidBuild` 975139 字节，
  与 `WindowsBuild` 完全相同，CodeAssembly 4608 字节 MZ 有效，JSON 5 字段齐全；
  `build_pack.sh` 端到端（`work/packout/e2e_android_test.pack`）同样确认
  `AndroidBuild==WindowsBuild`、`CodeAssembly`=注入主 DLL，随后 `deliver.sh`
  到 `work/packout/fake-deliver2` 复制 pack + 两个独立 DLL + `Mods/` 目录结构全部就位。
- 注意：工作副本 `/root/workspace/sfsanalysis/moreparts_v5.3.0.pack`（1.43MB）JSON 在 char 1300602
  处 `Unterminated string`（已截断），不可作基版；必须用只读原件
  `/root/.dsh/attachments/v1/files/68/684fa32dbdbf451c70df62eb5a3fb5ad3a5898e0e8cad919692f70492436a205/moreparts.pack`。

## 7. Android 适配（AndroidBuild 填充依据，lead m00210 更正）

**背景更正**：用户澄清，pack 需要「勾选适配安卓」的真正原因不是内嵌 dll 无法运行，
而是原版游戏安卓版根本不支持加载 dll（Google 政策），dll 只能在 SFS Remix 里跑。
故目标环境是 Remix；dll 走 Remix 的 ModLoader/CodeAssembly 通道，不依赖原版游戏的 dll 加载能力。
`AndroidBuild` 字段仍须填，但目的是让 pack 在 Remix 安卓版被识别、prefab 资产能加载。

**做法**：注入时若 `AndroidBuild` 为 `null`，复制 `WindowsBuild` 的字节填入
（`inject_pack.py --android-from windows`，为默认；可选 `mac` / `none`）。
`build_pack.sh` 默认透传 `--android-from windows`。

**依据链**：
- metadata strings：`global-metadata.dat`（游戏 APK 同版本 copy）含 `LoadAssetPacks`、
  `AssetBundlePack`、`MacBuild`/`WindowsBuild`/`AndroidBuild`/`IOS_Build`/`CodeAssembly`、
  `<LoadAssetPacks>b__2_2` 等；`get_IsAndroid` / `get_IsIOS` / `RuntimePlatform` 同在。
  `CustomAssetsPacksLoader.LoadAssetPacks()` 是 native 实现（Il2CppInterop thunk），
  内部按平台选择 build 的原生代码在 `libil2cpp.so`，本机无 Il2CppDumper，未直读其 IL。
- 字符串 `NOT SUPPORTED: Because of custom code execution restrictions on mobile,
  mods with custom code are not supported` 印证原版移动端自定义代码限制（lead 更正的背景）。
- 工具侧 `UpdatePackCli/Assembly-CSharp.dll` 的 `AssetBundlePack.get_Data()` = `ldfld WindowsBuild; ret`，
  无平台判断；工具侧丢平台信息也不影响注入流程，佐证三平台 bundle 可互换。
- UnityFS 头：MacBuild / WindowsBuild 均为 `UnityFS\0...\x085.x.x\02021.3.11f1\0`，
  同一 Unity 2021.3.11f1，bundle 内无 native 平台标记。
- UnityPy 1.25.4 解 MacBuild.unityfs：835 objects，MonoBehaviour 305、GameObject 121、
  Transform 121、MeshFilter 70、MeshRenderer 70、Texture2D 54、MonoScript 42、
  SpriteRenderer 16、Sprite 12、AnimationClip 4、Material 3、AudioClip 2 等——
  纯 2D prefab/sprite/材质数据，无平台相关 native code，可安全复用给 Android。
- 所有已找到的 pack 样本 `AndroidBuild` 均为 `null`，无现成「已适配安卓」样本直接对照。

**待验**：Remix 安卓客户端 `LoadAssetPacks()` 选 build 的真实优先级（理论上按
`RuntimePlatform.Android` 命中 `AndroidBuild`）；真机跑一次确认 prefab 加载即为最终验证。
填充 `AndroidBuild`=WindowsBuild 副本不会破坏其它平台：Mac/Windows 字段不变，
Remix 安卓端读到的是同一份 prefab bundle 字节。

## 6. 遗留问题

- 两个目标 DLL（VirtualKeyboard.dll / MorePartsRemix.dll）尚未就绪；等 lead 通知后再实际打包交付。
- `UpdatePackCli` 无法在本机直接执行（x86-64 ELF + 无 dotnet），已用 Python 等价方案替代，
  真 DLL 就绪后可用它产出 pack，但要确认游戏端对 JSON 紧凑序列化（无空格）的兼容性——
  Newtonsoft 默认也是紧凑输出，风险低。
- 若 lead 要求「两个 DLL 都在同一个 pack 内且两个入口都生效」，需重新设计入口聚合方式
  （如写一个聚合 Mod 入口调用两个子 Mod 的方法），当前 MergeAsm.cs 不满足该需求。
- AndroidBuild 已自动填 WindowsBuild 副本（见第 7 节）；待验：Remix 安卓端是否优先命中 AndroidBuild
  并成功加载其中 prefab（需真 DLL + 真机跑一次）。
