using System;
using System.Linq;
using Mono.Cecil;

class InspectInterop {
  static int Main(string[] args) {
    if (args.Length < 2) { Console.Error.WriteLine("usage: inspect_interop.exe <dll> <type substr>"); return 1; }
    var asm = AssemblyDefinition.ReadAssembly(args[0]);
    var m = asm.MainModule;
    Console.WriteLine("ASM: " + asm.Name.FullName);
    Console.WriteLine("REFS: " + string.Join(" | ", m.AssemblyReferences.Select(r=>r.FullName)));
    var q = args[1];
    var types = m.Types.Where(t => t.FullName.IndexOf(q, StringComparison.OrdinalIgnoreCase)>=0).Take(6);
    foreach (var t in types) {
      Console.WriteLine("== " + t.FullName + " attrs=" + t.Attributes + " base=" + (t.BaseType!=null?t.BaseType.FullName+" ["+t.BaseType.Scope+"]":"null"));
      if (t.IsEnum) Console.WriteLine("   enum underlying=" + t.Fields.FirstOrDefault(f=>f.Name=="value__")?.FieldType);
      foreach (var i in t.Interfaces.Take(10)) Console.WriteLine("   iface " + i.InterfaceType.FullName + " [" + i.InterfaceType.Scope + "]");
      foreach (var f in t.Fields.Take(12)) Console.WriteLine("   field " + f.FieldType.FullName + " " + f.Name + " [" + f.FieldType.Scope + "]");
      foreach (var mm in t.Methods.Take(20)) {
        var ps = string.Join(",", mm.Parameters.Select(p=>p.ParameterType.FullName+"["+p.ParameterType.Scope+"]"));
        Console.WriteLine("   meth " + mm.ReturnType.FullName + " " + mm.Name + "(" + ps + ")");
      }
    }
    return 0;
  }
}
