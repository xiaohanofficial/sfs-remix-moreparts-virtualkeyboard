using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

// 扫描一个程序集中引用指定字段名 / 方法名的所有方法，用于定位 CodeAssembly 的加载点。
// 用法: findfieldrefs.exe <dll> <token>
class FindFieldRefs
{
    static int Main(string[] args)
    {
        if (args.Length < 2) { Console.Error.WriteLine("usage: findfieldrefs.exe <dll> <token>"); return 1; }
        var asm = AssemblyDefinition.ReadAssembly(args[0]);
        var token = args[1];
        foreach (var t in asm.MainModule.Types)
        foreach (var m in t.Methods)
        {
            if (!m.HasBody) continue;
            foreach (var i in m.Body.Instructions)
            {
                var op = i.Operand?.ToString() ?? "";
                if (op.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Console.WriteLine($"{m.FullName} :: {i.OpCode.Name} {op}");
                    break;
                }
            }
        }
        return 0;
    }
}
