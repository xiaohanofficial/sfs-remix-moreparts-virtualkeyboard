using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
class ScanAnimator {
  static int Main(string[] a) {
    var asm = AssemblyDefinition.ReadAssembly(a[0]);
    foreach (var t in asm.MainModule.Types) {
      foreach (var m in t.Methods) {
        if (!m.HasBody) continue;
        foreach (var i in m.Body.Instructions) {
          var mr = i.Operand as MemberReference;
          if (mr != null && (mr.FullName.Contains("Animator") || mr.FullName.Contains("StringToHash")))
            Console.WriteLine(t.FullName+"::"+m.Name+"  "+i.OpCode.Name+"  "+mr.FullName);
        }
      }
    }
    return 0;
  }
}
