// patch_rotor_animator.cs — 止血：移除 RotorModule 发射实例化路径上的所有
// UnityEngine.Animator native 调用（GetComponent<Animator> / set_speed /
// StringToHash / SetBool(int,bool)）。
//
// 背景：带旋翼蓝图点击发射瞬间闪退到桌面 = native 层崩溃。RotorModule.Awake 在
// 发射实例化时执行 GetComponent<Animator>()，RecalculateRotor 经 OnChange 触发
// Animator.speed setter、Animator.StringToHash("isOn")、Animator.SetBool(int,bool)。
// 这些在 Remix 6000.1.17f1 内嵌运行时里可能触发 native 崩溃。旋翼 Animator 仅
// 视觉动画，推力由 FixedUpdate 的 AddForceAtPosition 提供，依赖 _diskVelocity /
// _diskArea，与 Animator 完全无关。
//
// 策略：
//   1) Awake：删除 GetComponent<Animator>() + stfld Animator 两条指令，Animator 字段
//      保持 null（没有任何代码再读它，安全）；保留 _diskArea = PI*R^2 计算。
//   2) RecalculateRotor：白名单重建 —— 保留 throttle/_diskVelocity 计算 + IsOn
//      判断 + 节流阀清零 + ret，剔除 set_speed 块、两处 StringToHash+SetBool 块
//      和中间冗余 ret；brtrue 目标重定向到最终 ret。
//   3) 删除 IsOnHash 字段与 .cctor（若存在）。
//
// 用法:
//   mcs -sdk:4.5 -r:Mono.Cecil.dll -out:patch_rotor_animator.exe patch_rotor_animator.cs
//   mono patch_rotor_animator.exe <in.dll> <out.dll>
using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

class PatchRotorAnimator
{
    static bool IsMember(Instruction i, string frag)
    {
        var mr = i.Operand as MemberReference;
        return mr != null && mr.FullName.Contains(frag);
    }

    static int Main(string[] a)
    {
        if (a.Length < 2)
        {
            Console.Error.WriteLine("usage: patch_rotor_animator.exe <in.dll> <out.dll>");
            return 2;
        }

        var asm = AssemblyDefinition.ReadAssembly(a[0], new ReaderParameters { ReadingMode = ReadingMode.Immediate });
        var m = asm.MainModule;
        var rotor = m.Types.FirstOrDefault(t => t.FullName == "MorePartsMod.Parts.RotorModule");
        if (rotor == null) { Console.Error.WriteLine("RotorModule not found"); return 3; }

        var awake = rotor.Methods.FirstOrDefault(x => x.Name == "Awake");
        var recalc = rotor.Methods.FirstOrDefault(x => x.Name == "RecalculateRotor");
        if (awake == null || !awake.HasBody || recalc == null || !recalc.HasBody)
        {
            Console.Error.WriteLine("Awake/RecalculateRotor missing or no body"); return 4;
        }

        // ---- 1. Awake: 删除 GetComponent<Animator>() + stfld Animator 及其压栈 ----
        // 原 IL 前 4 条 = ldarg.0(this for call) / ldarg.0(this for stfld) /
        // call GetComponent<Animator>() / stfld Animator。四条必须一起删，
        // 否则残留的 ldarg.0 破坏 IL 栈平衡 -> InvalidProgramException。
        var ai = awake.Body.Instructions.ToList();
        int iGetComp = ai.FindIndex(i => IsMember(i, "GetComponent<UnityEngine.Animator>"));
        int iStfldAnim = ai.FindIndex(i => i.OpCode == OpCodes.Stfld && i.Operand is FieldReference fr && fr.Name == "Animator");
        if (iGetComp < 2 || iStfldAnim != iGetComp + 1 ||
            ai[iGetComp - 2].OpCode != OpCodes.Ldarg_0 || ai[iGetComp - 1].OpCode != OpCodes.Ldarg_0)
        {
            Console.Error.WriteLine($"Awake anchor fail: getComp={iGetComp} stfld={iStfldAnim}"); return 5;
        }
        var awakeKeep = ai.Where((_, k) => k < iGetComp - 2 || k > iStfldAnim).ToList();
        var awakeCol = awake.Body.Instructions;
        awakeCol.Clear();
        foreach (var x in awakeKeep) awakeCol.Add(x);

        // ---- 2. RecalculateRotor: 白名单重建 ----
        var ins = recalc.Body.Instructions.ToList();
        int iDiskVel = ins.FindIndex(i => i.OpCode == OpCodes.Stfld && i.Operand is FieldReference fr && fr.Name == "_diskVelocity");
        int iSetSpeed = ins.FindIndex(i => IsMember(i, "Animator::set_speed"));
        int iBrtrue = ins.FindIndex(i => i.OpCode == OpCodes.Brtrue || i.OpCode == OpCodes.Brtrue_S);
        int iRet = ins.Count - 1;
        if (iDiskVel < 0 || iSetSpeed < 0 || iBrtrue < 0 || ins[iRet].OpCode != OpCodes.Ret)
        {
            Console.Error.WriteLine($"recalc anchor fail: diskVel={iDiskVel} setSpeed={iSetSpeed} brtrue={iBrtrue}"); return 6;
        }
        int speedStart = iSetSpeed - 5;
        if (!(ins[speedStart].OpCode == OpCodes.Ldarg_0 &&
              ins[speedStart + 1].OpCode == OpCodes.Ldfld &&
              ((FieldReference)ins[speedStart + 1].Operand).Name == "Animator"))
        {
            Console.Error.WriteLine("speed block anchor mismatch"); return 7;
        }
        if (!IsMember(ins[iBrtrue + 4], "Float_Reference::set_Value"))
        {
            Console.Error.WriteLine("throttle-reset block anchor mismatch"); return 8;
        }

        var keep = new List<Instruction>();
        for (int k = 0; k <= iDiskVel; k++) keep.Add(ins[k]);
        for (int k = iBrtrue - 3; k <= iBrtrue; k++) keep.Add(ins[k]);
        for (int k = iBrtrue + 1; k <= iBrtrue + 4; k++) keep.Add(ins[k]);
        keep.Add(ins[iRet]);
        ins[iBrtrue].Operand = ins[iRet]; // brtrue -> 最终 ret

        var col = recalc.Body.Instructions;
        col.Clear();
        foreach (var x in keep) col.Add(x);

        // ---- 3. 清理静态字段与 .cctor ----
        int removedFields = 0, removedCctor = 0;
        for (int k = rotor.Fields.Count - 1; k >= 0; k--)
            if (rotor.Fields[k].Name == "IsOnHash") { rotor.Fields.RemoveAt(k); removedFields++; }
        for (int k = rotor.Methods.Count - 1; k >= 0; k--)
            if (rotor.Methods[k].Name == ".cctor") { rotor.Methods.RemoveAt(k); removedCctor++; }

        asm.Write(a[1]);
        Console.WriteLine($"Awake: removed 2x ldarg.0 + GetComponent<Animator>() + stfld Animator (kept {awakeKeep.Count}/{ai.Count} ins)");
        Console.WriteLine($"RecalculateRotor: kept {keep.Count}/{ins.Count} ins; removed set_speed + 2x(StringToHash+SetBool) + dead ret");
        Console.WriteLine($"IsOnHash fields removed={removedFields}, .cctor removed={removedCctor}");
        Console.WriteLine("out: " + a[1]);
        return 0;
    }
}
