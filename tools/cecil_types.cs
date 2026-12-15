using System;
using System.Linq;
using Mono.Cecil;

class CecilTypes
{
    static int Main(string[] args)
    {
        if (args.Length < 2) { Console.Error.WriteLine("usage: cecil_types.exe <dll> <type-substr>"); return 1; }
        var asm = AssemblyDefinition.ReadAssembly(args[0]);
        foreach (var t in asm.MainModule.Types)
        {
            if (t.FullName.IndexOf(args[1], StringComparison.OrdinalIgnoreCase) < 0) continue;
            Console.WriteLine("== " + t.FullName + " base=" + (t.BaseType != null ? t.BaseType.FullName : "null"));
            foreach (var f in t.Fields) Console.WriteLine("   F " + f.FieldType.FullName + " " + f.Name + (f.IsStatic ? " [static]" : ""));
            foreach (var m in t.Methods) Console.WriteLine("   M " + m.ReturnType.FullName + " " + m.Name + "(" + string.Join(",", m.Parameters.Select(p => p.ParameterType.FullName)) + ")" + (m.IsStatic ? " [static]" : ""));
        }
        return 0;
    }
}
