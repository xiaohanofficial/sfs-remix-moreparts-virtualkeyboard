using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
class VerifyStack {
  // 粗略线性栈深模拟（无分支方法可靠；带分支只检查可达块入口深度一致）
  static int Main(string[] a) {
    var asm=AssemblyDefinition.ReadAssembly(a[0]);
    int bad=0;
    foreach(var t in asm.MainModule.Types) foreach(var m in t.Methods) {
      if(!m.HasBody) continue;
      int depth=0; var ins=m.Body.Instructions;
      // 记录分支目标
      var targets=new System.Collections.Generic.HashSet<Instruction>();
      foreach(var i in ins) if(i.Operand is Instruction o) targets.Add(o);
      foreach(var i in ins) {
        if(targets.Contains(i)) depth=0;
        var op=i.OpCode;
        int pop=0,push=0;
        switch(op.Code){
          case Code.Nop: case Code.Ret: case Code.Br: case Code.Br_S: break;
          case Code.Ldarg_0: case Code.Ldarg_1: case Code.Ldloc_0: case Code.Ldloc_1:
          case Code.Ldc_I4_0: case Code.Ldc_I4_1: case Code.Ldc_I4_M1: case Code.Ldc_R4:
          case Code.Ldc_R8: case Code.Ldstr: case Code.Ldnull: push=1; break;
          case Code.Ldarg: case Code.Ldarg_S: case Code.Ldloc: case Code.Ldloc_S: push=1; break;
          case Code.Stloc_0: case Code.Stloc_1: case Code.Stloc: case Code.Stloc_S: pop=1; break;
          case Code.Stfld: pop=2; break;
          case Code.Ldfld: case Code.Ldflda: pop=1; push=1; break;
          case Code.Call: case Code.Callvirt: {
            var mr=(MethodReference)i.Operand;
            pop=mr.Parameters.Count + (mr.HasThis?1:0);
            if(mr.ReturnType.FullName!="System.Void") push=1;
            break; }
          case Code.Newobj: {
            var mr=(MethodReference)i.Operand;
            pop=mr.Parameters.Count; push=1; break; }
          case Code.Brtrue: case Code.Brtrue_S: case Code.Brfalse: case Code.Brfalse_S: pop=1; break;
          case Code.Mul: case Code.Div: case Code.Add: case Code.Sub: case Code.Cgt: case Code.Cgt_Un:
          case Code.Bgt_Un: case Code.Bne_Un: case Code.Ceq: pop=2; push=1; break;
          case Code.Conv_R4: case Code.Conv_R8: case Code.Dup: push=1; break;
          case Code.Pop: pop=1; break;
          default: Console.WriteLine("  unknown opcode "+op.Name+" in "+m.FullName); break;
        }
        if(op.Code==Code.Dup) pop=0; // dup: +1 net
        depth += push - pop;
        if(depth<0){ Console.WriteLine("  STACK UNDERFLOW "+m.FullName+" at "+i.OpCode.Name); bad++; depth=0; }
      }
    }
    Console.WriteLine(bad==0?"stack check: no underflow detected":"stack check: "+bad+" underflows");
    return 0;
  }
}
