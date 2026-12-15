
---

## 9. 旋翼部件发射闪退（2026-12-16）

### 症状
带 RotorModule 部件的蓝图点击发射瞬间退出到桌面（native 崩溃，无 managed 异常日志）。普通火箭发射正常。

### 排查结论
- pack 加载成功：日志 `[Scripted Pack] moreparts.pack: 22 prefabs, 16 interpreted components, 0 missing components`，RotorModule 已绑定、0 missing → 不是脚本绑定问题。
- 日志里 1810 个 NRE 全是 CareerPatch.CareerMobilePage 每帧刷屏，与旋翼无关（另一个 mod 的 bug）。
- 崩溃点在发射实例化时执行的 RotorModule 代码路径：静态 `.cctor` 的 `Animator.StringToHash("isOn")`、`Awake` 的 `GetComponent<Animator>`、`RecalculateRotor` 的 `Animator.speed` / `Animator.SetBool(int,bool)`。Remix IL2CPP 内嵌 Mono 下这些 Animator 调用触发 native 崩溃。

### 修复方向
在 CodeAssembly 层 IL patch：移除/短路 RotorModule 的 Animator 相关调用（.cctor 清空、RecalculateRotor 只保留 _diskVelocity 推力计算），保留 FixedUpdate 的 AddForceAtPosition 推力逻辑。重新注入 pack + 重跑 fix_android_bundle.py 确认三字段。视觉动画可丢，推力必须保留。
