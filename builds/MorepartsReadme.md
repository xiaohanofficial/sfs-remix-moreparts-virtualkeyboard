# 更多零件 Remix v5.3.0-remix —— 安装说明与开源声明

适用游戏：**Spaceflight Simulator Pro Remix 1.6.00.22（com.MadeinLyx.SpaceflightSimulatorProRemix）**
**1.7 不可用**（原版 1.7 是 com.FLDPXIce 不同包名/不同运行时）。
本移植版由 q1uxu 移植，原作 MorePartsMod 5.3.0 by dani0105。

## 一、安装步骤

1. 找到游戏数据目录：
   `/sdcard/Android/media/com.MadeinLyx.SpaceflightSimulatorProRemix/Mods/`
2. 将 `Moreparts-Remix.pack` 复制到：
   `Mods/Custom_Assets/Parts/moreparts.pack`
   （目录名严格为 `Custom_Assets/Parts`；pack 内 CodeAssembly 为修好的 MorePartsParts.dll，
   AndroidBuild 的 UnityFS 版本 6000.1.17f1 / target_platform=13 已修好。）
3. 将 `Moreparts-Remix.dll` 复制到：
   `Mods/MorePartsRemix/MorePartsRemix.dll`
   （文件夹名与 DLL 文件名必须一致，Remix 的 ModLoader 按
   `Mods/<文件夹名>/<文件夹名>.dll` 加载。）
4. 在设置的 Mods 页面确认 `MorePartsRemix` 已勾选（ModsSettings.txt 中
   `"MorePartsRemix": true`）。Mod 元信息（名称「更多零件 Remix」、作者
   `dani0105-q1uxu`、版本 `5.3.0-remix`、最低游戏版本 `1.6.00.22`、
   描述含「由q1uxu进行移植」）会随 DLL 加载后显示。
5. 重新启动游戏。

## 二、本次修复内容

### 1. 消除 182 次 MissingMethodException（游戏日志 Diagnostics.log.previous）

| 原异常签名 | 修复方式 | 作用范围 |
|---|---|---|
| `UnityEngine.Mathf::get_Deg2Rad` | 源码内所有 `Mathf.Deg2Rad` 换为字面常量 `0.017453292519943295f`（等价 π/180）；CodeAssembly 内 2 处 get_Deg2Rad 调用 IL 换成 `ldc.r4` 同值 | 部件每帧计算，零 getter 依赖 |
| `UnityEngine.Animator::SetInteger(string,int)` / `SetBool(string,bool)` | 源码改用 `Animator.StringToHash(name)` + `SetInteger(int,int)` / `SetBool(int,bool)`；CodeAssembly 内 4 处 string 版 IL 插入 StringToHash 后改调 int 版重载 | 旋翼、履带动画参数 |
| `UnityEngine.Events.UnityAction\`1[SFS.Parts.UsePartData]::.ctor` | 源码改用 `PartUseListener` 反射封装；CodeAssembly 内 10 处 `newobj UnityAction<UsePartData>` + Add/RemoveListener IL 改为调用注入的 `PartUseCompat.Add/Remove(Part, object, IntPtr)`，内部用 `Delegate.CreateDelegate` 反射构造真实委托类型并吞掉异常 | 所有"使用部件"点击回调 |

修复后 Mod 入口 DLL 的 MemberRef 中已无 `UnityAction<UsePartData>::.ctor`、
`Deg2Rad`、`SetInteger(string,..)`、`SetBool(string,..)`；部件 DLL 同样已无这些引用。

### 2. 已汉化玩家可见文本

**源码层（编入 Moreparts-Remix.dll）：**
- HingeModule：属性滑条 `Max Opening:` → `最大开合角度:`；`Opening Velocity:` → `开合速度:`
- 自动着陆器：`Auto Lander: Not near a planet / Activated / Deactivated / Waiting for burn / Ignition! / Landed!`
  → `自动着陆: 不在行星附近 / 已激活 / 已关闭 / 等待点火 / 点火！ / 已着陆！`
- 地质眼扫描仪：`Max use altitude` → `最大使用高度`；`GeoEye turned OFF/ON` → `地质眼已关闭/已开启`；
  `You can't use in the atmosphere` → `大气层内无法使用`
- 通信天线地标名：`Space Center` → `航天中心`
- 建造菜单：`Insufficient rocket material on ...` / `Ok` → `殖民地火箭材料不足: ...` / `确定`
- 新建殖民地默认显示名：`Colony` → `殖民地`（只影响新建；已有存档名不变）

**bundle 层（编入 Moreparts-Remix.pack 的 AndroidBuild，48 处字符串 / 24 个对象）：**
- 零件名：`Wing/Rotor/Antenna/Hinge/Excavator/GeoEye/AutoLander/Weather balloon/Caterpillar/Piston/...`
  → `机翼/旋翼/天线/铰链/挖掘机/地质眼/自动着陆器/气象气球/履带/活塞/...`
- 属性标签：`Target Landing Speed / Trigger Threshold / Max Angular Velocity / Lenght / Width /
  Incidence / Stall / Coefficient / Height / RPMs / Show lines / Max Opening / Opening Velocity`
  → `目标着陆速度 / 触发阈值 / 最大角速度 / 长度 / 宽度 / 迎角 / 失速 / 系数 / 高度 /
  转速 / 显示线路 / 最大开合角度 / 开合速度`
- 零件描述：12 段英文说明全部译为中文（天线、机翼、旋翼、履带、气球、挖掘机、扫描仪等）

**因兼容保留英文的字段（不改，否则存档/引用崩溃）：**
- 资源常量与货舱标识：`Electronic_Component` / `Construction_Material` / `Material` /
  `Rocket_Material`（源码常量）；bundle 内 `Mass_Unit`、`Landing_Leg_Expanded`、`Basic_Parts`、`None`
  （疑似翻译 key，保留原文交由语言文件解析）
- 建筑 prefab 名：`Colony Base` / `Launch Pad` / `VAB` / `Solar Panel` / `Refinery`（存档/UI 标识）
- 所有 `variableName` / `saves.name` / `m_Name` / `tags` / 公式 `input`、序列化 key、程序标识符

bundle 汉化仅改 `TranslatableName` 字段的显示文本，不碰引用/路径/内部名；汉化后已重新修复
UnityFS 三字段（version_engine/version_player=6000.1.17f1、target_platform=13）。

### 3. 已知问题：旋翼视觉动画已禁用（推力保留）
带旋翼（RotorModule）的蓝图在点击发射瞬间曾闪退到桌面（native 层崩溃，无 managed 日志）。
根因是发射实例化时 RotorModule 调用 `Animator.GetComponent` / `StringToHash` /
`set_speed` / `SetBool` 等 UnityEngine.Animator native 方法。已在本版 pack 的 CodeAssembly
中通过 IL patch 彻底移除这些调用：
- **旋翼模型不再随油门旋转**（动画视觉丢失），此为规避闪退的已知取舍；
- **推力/升力功能完整保留**：FixedUpdate 的致动盘推力计算（AddForceAtPosition）原样保留，
  油门、RPM、大气密度照常参与运算，旋翼仍能提供升力。
履带（ContinuousTrackModule）的 Animator 动画不受影响，仍正常。
Moreparts-Remix.dll 止血版未变（sha256 6b7d0a69...）；仅 pack 内的 CodeAssembly 更新。

## 三、开源协议与署名

- **MorePartsMod 5.3.0** by **dani0105** —— **Apache License 2.0**。
  移植版保留原版权与协议声明；LICENSE 原文随源码包附上。
- **UnityPy** —— MIT License（bundle 修复/汉化工具链使用）。
- **HarmonyLib (0Harmony)** —— MIT License（Remix 运行时自带，仅引用不分发）。
- **Newtonsoft.Json** —— MIT License（仅引用）。
- **SFS Modding Toolkit** by Stef-Moroyna —— 仅参考 BuildTarget/.pack 结构知识，未直接分发其代码。
- **SFS-Pack-Tools**（github.com/aaaa111ssf/SFS-Pack-Tools，GPL-3.0）—— 作为汉化思路参考；
  本工具链自行实现了 typetree 汉化脚本 `packtools/localize_bundle.py`，未复制其源码。
- SFS Remix 本体闭源；本移植为逆向兼容实现，不分发其任何二进制文件。

原作者署名：**MorePartsMod by dani0105 (https://github.com/dani0105)**；
移植/汉化：**q1uxu**。

## 四、文件清单

- `Moreparts-Remix.pack` —— 成功加载版零件包（已汉化 + 已修 CodeAssembly + Android 三字段修复）
- `Moreparts-Remix.dll` —— Mod 入口（修好加载、元信息齐全、玩家可见文本汉化）
- `MorepartsReadme.md` —— 本文件
- `Moreparts-Remix源码.zip` —— 源码与改动说明
