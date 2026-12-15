using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
class ScanThrust {
  static int Main(string[] a) {
    var asm = AssemblyDefinition.ReadAssembly(a[0]);
    Console.WriteLine("Assembly: "+asm.Name.Name+" types="+asm.MainModule.Types.Count);
    foreach (var t in All(asm.MainModule.Types)) {
      // 名字含 thrust/engine/force/rocket/motor 的类型
      bool nameHit = t.Name.IndexOf("thrust",StringComparison.OrdinalIgnoreCase)>=0 ||
                     t.Name.IndexOf("engine",StringComparison.OrdinalIgnoreCase)>=0 ||
                     t.Name.IndexOf("motor",StringComparison.OrdinalIgnoreCase)>=0 ||
                     t.Name.IndexOf("force",StringComparison.OrdinalIgnoreCase)>=0;
      foreach (var m in t.Methods) {
        if (!m.HasBody) continue;
        bool hit=nameHit;
        string calls="";
        foreach (var i in m.Body.Instructions) {
          var mr=i.Operand as MemberReference;
          if (mr!=null && (mr.Name.IndexOf("AddForce",StringComparison.OrdinalIgnoreCase)>=0 ||
                           mr.Name.IndexOf("thrust",StringComparison.OrdinalIgnoreCase)>=0)) {
            hit=true; calls += " ["+i.OpCode.Name+" "+mr.FullName+"]";
          }
        }
        if (hit) Console.WriteLine(t.FullName+"::"+m.Name+calls);
      }
    }
    return 0;
  }
  static System.Collections.Generic.IEnumerable<TypeDefinition> All(System.Collections.Generic.IEnumerable<TypeDefinition> ts){
    foreach(var t in ts){yield return t; foreach(var n in All(t.NestedTypes)) yield return n;}
  }
}
