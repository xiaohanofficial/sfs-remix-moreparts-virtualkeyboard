// patch_rotor_thrust.cs — 修复"旋翼完全没有推力"
//
// 现象：发射不闪退（Animator 止血已生效），但旋翼 RPM=5000 时推不动 6 吨火箭。
// 根因：FixedUpdate 用的 _diskVelocity 只在 RecalculateRotor 里赋值，靠
// IsOn/Throttle_current.OnChange 回调触发。运行时该回调链失效（或 RPM 引用
// 未刷新）→ _diskVelocity 恒为 0 → vExit=-v0 → thrust=0.5*ρ*A*(v0²-v0²)=0
// → bgt.un 判负 return → 完全无推力。
//
// 修法：在 FixedUpdate 第一条指令前插入一段纯栈 IL，每帧用当前
// RPM.Value / Throttle_current.Value 现算 _diskVelocity，不依赖任何回调：
//   _diskVelocity = (float)((RPM.Value * Throttle_current.Value / 60.0) * 2.0 * Math.PI)
// 纯栈计算，不引入局部变量（FixedUpdate 的 V_0..V_4 保持原样）。
// 不碰 Animator（保持零调用止血），不碰推力公式与 AddForceAtPosition。
//
// 用法:
//   mcs -sdk:4.5 -r:Mono.Cecil.dll -out:patch_rotor_thrust.exe patch_rotor_thrust.cs
//   mono patch_rotor_thrust.exe <in.dll> <out.dll>
using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

class PatchRotorThrust
{
    static FieldReference FieldAfter(MethodDefinition m, string ldName)
    {
        var ins = m.Body.Instructions;
        for (int i = 0; i < ins.Count - 1; i++)
            if (ins[i].OpCode == OpCodes.Ldfld && ins[i].Operand is FieldReference fr && fr.Name == ldName)
                return fr;
        throw new Exception("ldfld " + ldName + " not found in " + m.Name);
    }

    static MethodReference GetValueAfter(MethodDefinition m, string ldName)
    {
        var ins = m.Body.Instructions;
        for (int i = 0; i < ins.Count - 2; i++)
            if (ins[i].OpCode == OpCodes.Ldfld && ins[i].Operand is FieldReference fr && fr.Name == ldName &&
                ins[i + 1].OpCode == OpCodes.Callvirt && ins[i + 1].Operand is MethodReference mr && mr.Name == "get_Value")
                return mr;
        throw new Exception("get_Value after ldfld " + ldName + " not found in " + m.Name);
    }

    static int Main(string[] a)
    {
        if (a.Length < 2) { Console.Error.WriteLine("usage: patch_rotor_thrust.exe <in.dll> <out.dll>"); return 2; }

        var asm = AssemblyDefinition.ReadAssembly(a[0], new ReaderParameters { ReadingMode = ReadingMode.Immediate });
        var rotor = asm.MainModule.Types.FirstOrDefault(t => t.FullName == "MorePartsMod.Parts.RotorModule");
        if (rotor == null) { Console.Error.WriteLine("RotorModule not found"); return 3; }

        var recalc = rotor.Methods.First(x => x.Name == "RecalculateRotor");
        var fixedUp = rotor.Methods.First(x => x.Name == "FixedUpdate");
        if (!recalc.HasBody || !fixedUp.HasBody) { Console.Error.WriteLine("methods no body"); return 4; }

        // 幂等：若 FixedUpdate 已插入现算（存在 stfld _diskVelocity），跳过。
        if (fixedUp.Body.Instructions.Any(i => i.OpCode == OpCodes.Stfld &&
            i.Operand is FieldReference fr && fr.Name == "_diskVelocity"))
        {
            Console.WriteLine("FixedUpdate 已有 _diskVelocity stfld，无需再补（幂等跳过）");
            asm.Write(a[1]);
            return 0;
        }

        // 从 RecalculateRotor 抓取现成的字段/方法引用，复用（同 module，签名一致）
        FieldReference rpmField = FieldAfter(recalc, "RPM");
        FieldReference throttleField = FieldAfter(recalc, "Throttle_current");
        // _diskVelocity 在 RecalculateRotor 里是 stfld（赋值目标），从 FixedUpdate 的 ldfld 取。
        FieldReference diskVelField = FieldAfter(fixedUp, "_diskVelocity");
        MethodReference rpmGet = GetValueAfter(recalc, "RPM");
        MethodReference throttleGet = GetValueAfter(recalc, "Throttle_current");

        var il = fixedUp.Body.GetILProcessor();
        var first = fixedUp.Body.Instructions[0];

        // 纯栈现算：_diskVelocity = (float)((RPM * throttle / 60) * 2 * PI)
        // 栈跟踪（每条执行后深度）：
        // ldarg.0(1) ldarg.0(2) ldfld RPM(2) callvirt get_Value(2) ldarg.0(3)
        // ldfld Throttle(3) callvirt get_Value(3) mul(2) conv.r8(2) ldc.r8 60(3)
        // div(2) ldc.r8 2(3) mul(2) ldc.r8 PI(3) mul(2) conv.r4(2) stfld(0) ✓
        Action<Instruction> add = ins => il.InsertBefore(first, ins);
        add(Instruction.Create(OpCodes.Ldarg_0));
        add(Instruction.Create(OpCodes.Ldarg_0));
        add(Instruction.Create(OpCodes.Ldfld, rpmField));
        add(Instruction.Create(OpCodes.Callvirt, rpmGet));
        add(Instruction.Create(OpCodes.Ldarg_0));
        add(Instruction.Create(OpCodes.Ldfld, throttleField));
        add(Instruction.Create(OpCodes.Callvirt, throttleGet));
        add(Instruction.Create(OpCodes.Mul));
        add(Instruction.Create(OpCodes.Conv_R8));
        add(Instruction.Create(OpCodes.Ldc_R8, 60.0));
        add(Instruction.Create(OpCodes.Div));
        add(Instruction.Create(OpCodes.Ldc_R8, 2.0));
        add(Instruction.Create(OpCodes.Mul));
        add(Instruction.Create(OpCodes.Ldc_R8, Math.PI));
        add(Instruction.Create(OpCodes.Mul));
        add(Instruction.Create(OpCodes.Conv_R4));
        add(Instruction.Create(OpCodes.Stfld, diskVelField));

        // 复核：FixedUpdate 仍无 Animator 调用
        if (fixedUp.Body.Instructions.Any(i => i.Operand is MemberReference mr && mr.FullName.Contains("Animator")))
        { Console.Error.WriteLine("FATAL: Animator reference in FixedUpdate"); return 6; }

        asm.Write(a[1]);
        Console.WriteLine("FixedUpdate: 头部插入 16 条 IL，每帧现算 _diskVelocity（纯栈，无局部变量）");
        Console.WriteLine("  RPM field=" + rpmField.FullName);
        Console.WriteLine("  Throttle field=" + throttleField.FullName);
        Console.WriteLine("  diskVel field=" + diskVelField.FullName);
        Console.WriteLine("  instructions now=" + fixedUp.Body.Instructions.Count);
        Console.WriteLine("out: " + a[1]);
        return 0;
    }
}
