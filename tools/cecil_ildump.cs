using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

class CecilIlDump
{
    static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("Usage: cecil_ildump.exe <dll> <TypeFullName> [MethodName ...]");
            return 1;
        }
        var asm = AssemblyDefinition.ReadAssembly(args[0]);
        var type = asm.MainModule.Types.FirstOrDefault(t => t.FullName == args[1] ||
            t.FullName.EndsWith("/" + args[1]) || t.Name == args[1]);
        if (type == null)
        {
            Console.Error.WriteLine("Type not found: " + args[1]);
            Console.Error.WriteLine("Candidates: " + string.Join(", ",
                asm.MainModule.Types.Where(t => t.Name.IndexOf(args[1], StringComparison.OrdinalIgnoreCase) >= 0)
                    .Select(t => t.FullName).Take(30)));
            return 2;
        }
        Console.WriteLine("== " + type.FullName + " (base: " + (type.BaseType != null ? type.BaseType.FullName : "null") + ") ==");
        foreach (var m in type.Methods)
        {
            if (args.Length > 2 && !args.Skip(2).Any(n => m.Name.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0))
                continue;
            Console.WriteLine("--- " + m.FullName + " ---");
            if (!m.HasBody) { Console.WriteLine("    (no body)"); continue; }
            foreach (var i in m.Body.Instructions)
                Console.WriteLine("  " + i.OpCode.Name + " " + (i.Operand != null ? i.Operand.ToString() : ""));
        }
        return 0;
    }
}
