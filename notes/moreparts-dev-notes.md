# MorePartsRemix 开发笔记（入口改造 / prefab 方案 / 遗留问题）

## 1. 入口改造：从 ScriptableObject 屎山到正规 ModLoader.Mod

### 改动范围（只动这些）
- 新增 `MorePartsRemix/MorePartsRemixMod.cs`：`public class MorePartsRemixMod : ModLoader.Mod`。
- 重写 `MorePartsRemix/MorePartsPack.cs`：从 `ScriptableObject` + `[CreateAssetMenu]` + 构造函数 `Main=this` + `OnEnable` 里 `new MockMod(...)` 的屎山，改成纯静态门面 `public static MorePartsRemixMod Main => MorePartsRemixMod.Main`。
- 删除 `MorePartsRemix/Utils/MockMod.cs`（假的 `: Mod` 存根，硬编码 ModNameID/DisplayName/Author）。
- 改 `MorePartsRemix/KeySettings.cs`：`Setup()` 用 `SetupKeybindings<KeySettings>(MorePartsRemixMod.Main)`，`Save()` 用 `this.GetPath(MorePartsRemixMod.Main)`；键位保持 Y/U/I/F2/J/K 不变，虚拟键盘模组靠 patch I_Key 触发这些已注册回调，本模组不引用任何虚拟键盘类型，`Dependencies` 为空。

### 新入口实现要点
- override `ModNameID` / `DisplayName` / `Author` / `MinimumGameVersionNecessary` / `ModVersion` / `Description` / `IconLink` / `Dependencies`。
- `ModFolder` 用基类注入的属性，不再有 `FileLocations.GetBaseFolder().GetFolder("/../Saving")` 硬编码；存档全部走 `ModLoader.Base.worldBase.paths.worldPersistentPath`。
- `Load()` 做原 `OnEnable` 的全部工作：`BuildPrefabData()` → `KeySettings.Setup()` → 4 个 SceneHelper hook（OnWorld/OnHub/OnHome 的 Load/Unload）→ `_harmony = new Harmony(ModIdPatching); _harmony.PatchAll()`。
- `Early_Load()` 留空（本模组无需提前 patch）。
- 其余 36 个业务 .cs（ARPA / Buildings / Managers / Parts / Patches / UI / Utils / World）保持原样；所有对 `MorePartsPack.Main.SpawnPoint / .ColoniesInfo / .AntennaPrefab / .ColonyBuildingFactory` 的静态引用通过门面指向新单例，零业务代码改动。

### 纯重构 bug 修复（非 API 适配）
- 入口头部补 `using SFS.World;`（WorldLocation / StaticWorldObject / WorldLoader / Location 都在该命名空间）和 `using MorePartsMod.Utils;`（FileUtils）。
- `Parts/HingeModule.cs` 补 `using System;`（Func<>）。
- `Patches/RocketManagerPatcher.cs:71`：`GetBuildColliderBounds_WorldSpace(out bounds, useLaunchBounds: true, ...)` 改为位置参数 `out bounds, true, ...`（mcs -langversion:7.2 不支持命名参数在前；原版源码也是这样，运行时签名不变）。
- `Utils/FileUtils.cs:18`：`default` 改为 `default(T)`（mcs -langversion:7.2 不支持 C# 7.1 default literal）。以上三处仅语法层，不改 runtime 调用。

## 2. prefab 数据方案（DLL 无 inspector）

### 调查结论
- 原 inspector 数据序列化在 AssetBundle 包内 `assets/toolkit/morepartsdata.asset` / `mockpack.asset`（UnityPy raw 为空，无法读出 PPtr 目标），运行期无可靠方式从 DLL 里还原这些 prefab 引用；而 mod 自带的 MacBuild.unityfs 是 UnityFS bundle，运行时没有公开的按路径取 prefab API 供 mod 使用。
- 采用代码动态构造：`Load() → BuildPrefabData()` 里 `new GameObject(name)` + `AddComponent(...)` 构造骨架。

### 动态构造内容
- `AntennaPrefab`：`new GameObject("Antenna")` + StaticWorldObject + WorldLoader（带 `holder` 子物体和 MeshRenderer）+ WorldLocation + AntennaComponent。满足 `SpaceCenterPatcher` 对 `StaticWorldObject` 和 `WorldLoader.holder` 的要求。
- `ColonyBuildingFactory`：5 个 GameObject，name 严格匹配原 UnityFS prefab.name（`Colony Base` / `Launch Pad` / `VAB` / `Solar Panel` / `Refinery`），因为 `BuildingData.Name => Prefab.name` 直接作为建筑标识/存档名。成本沿用 `ColonyBuildingFactory.GetBuildings()` 原代码（LaunchPad 20/1、VAB 10/4、SolarPanel 4/13、Refinery 12/10），未改业务源文件。

### 待人工补齐（视觉层）
- 这 5 个建筑 prefab 与 Antenna 的 MeshRenderer/MeshFilter/材质、子物体层级（如 Antenna Holder 下的网格结构）在原 inspector 数据里，纯代码构造的 GameObject 没有可见网格；功能（建筑放置、成本、天线状态逻辑、殖民地存档）可跑，但视觉外观缺失。若要还原外观，需要后续由用户手工替换 prefab 数据或提供带网格的资产加载方案。

## 3. 虚拟键盘接入约定
- 本模组保持 `ModKeybindings` 6 键绑定（Y/U/I/F2/J/K）；虚拟键盘模组独立 patch `I_Key.IsKeyDown` 让这些键在手机上触发。两个 DLL 互不引用、独立安装，`Dependencies` 保持空字典。

## 4. 编译链与 runtime API 差异（重要）
- 编译脚本由 lead 提供：`/root/workspace/sfsanalysis/build_v2.sh`，命令：
  `cd /root/workspace/sfsanalysis && ./build_v2.sh /tmp/MorePartsRemix.dll MorePartsRemix/*.cs MorePartsRemix/*/*.cs`
- 编译引用来自 `UpdatePackCli/Assembly-CSharp.dll`（桌面版更新器程序集），但 **runtime 真实 API 以已运行 DLL `/tmp/OriginalMoreParts.dll` 为准**：
  - `SFS.World.Location.GetTerrainHeight(bool)`（桌面版只有 `get_TerrainHeight` 属性）
  - `SFS.WorldBase.Planet.GetTerrainHeightAtAngle(double, bool)`（桌面版只有 1 参数版本）
  - `IFile` 来自 `FolderExtensions.GetFile(IFolder, string)`；`JsonWrapper.SaveAsJson(IFile, object, bool)` / `TryLoadJson<T>(IFile, out T)`
  - `Animator.SetInteger(string, int)` / `SetBool(string, bool)`（string 重载）
- 因此这些调用点源码保持原样，不做"适配桌面版"的修改，否则真机 MissingMethodException。引用程序集由 lead 用 Cecil 修好以匹配 runtime API。
- `Newtonsoft.Json.dll` 引用会与 mcs 的 mscorlib 冲突（netstandard facade 连锁 45 个误报），编译期由 lead 的引用方案处理；`Building.cs` 的 `[JsonIgnore]` 恢复原版写法。

## 5. Open items / 遗留
- 编译产物 `MorePartsRemix/bin/MorePartsRemix.dll` 待 lead 修好引用程序集后用 build_v2.sh 产出并验证（monodis --assemblyref / sigdump）。
- 外观 prefab（网格/材质/子物体层级）待人工补齐，见第 2 节。
