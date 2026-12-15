// 遍历程序集所有类型（含嵌套类型），按名称匹配，dump 字段表与方法 IL。
// 用途：读取 SfsGame.Bindings.dll 里 SFS.Parts.CustomAssetsPacksLoader/AssetBundlePack
//       的字段与方法，确认游戏侧按平台选 build 的真实逻辑。
// 编译： mcs -sdk:4.5 -r:/root/workspace/sfsanalysis/tools/Mono.Cecil.dll dump_nested.cs -out:dump_nested.exe
// 运行： mono dump_nested.exe <dll> <匹配名>
using System;
using System.Linq;
using System.Collections.Generic;
using Mono.Cecil;
using Mono.Cecil.Cil;

class DumpNested
{
    static IEnumerable<TypeDefinition> AllTypes(TypeDefinition t)
    {
        yield return t;
        foreach (var n in t.NestedTypes)
            foreach (var x in AllTypes(n))
                yield return x;
    }

    static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("Usage: dump_nested.exe <dll> <match> [methodFilter]");
            return 1;
        }
        var asm = AssemblyDefinition.ReadAssembly(args[0]);
        var match = args[1];
        var filter = args.Length > 2 ? args[2] : null;
        var types = asm.MainModule.Types.SelectMany(AllTypes)
            .Where(t => t.FullName.IndexOf(match, StringComparison.OrdinalIgnoreCase) >= 0)
            .ToList();
        if (types.Count == 0)
        {
            Console.Error.WriteLine("No type matches: " + match);
            return 2;
        }
        foreach (var t in types)
        {
            Console.WriteLine("=== TYPE " + t.FullName + " (base " +
                (t.BaseType != null ? t.BaseType.FullName : "null") + ") ===");
            Console.WriteLine("  -- fields --");
            foreach (var f in t.Fields)
                Console.WriteLine("    " + f.FieldType.FullName + " " + f.Name);
            Console.WriteLine("  -- methods --");
            foreach (var m in t.Methods)
            {
                if (filter != null && m.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                Console.WriteLine("    --- " + m.FullName + " ---");
                if (!m.HasBody) { Console.WriteLine("      (no body / thunk)"); continue; }
                foreach (var i in m.Body.Instructions)
                    Console.WriteLine("      " + i.OpCode.Name + " " +
                        (i.Operand != null ? i.Operand.ToString() : ""));
            }
        }
        return 0;
    }
}
