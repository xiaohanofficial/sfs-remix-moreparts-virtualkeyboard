// MergeAsm.cs — 用 Mono.Cecil 把多个 .NET DLL 合并进一个目标程序集（实验性 / 备选方案）。
//
// 背景：.pack 的 CodeAssembly 是单个 byte[]，一次只能承载一个程序集字节流。
// 若需要「两个 DLL 都进同一个 pack」，必须先 IL 合并为一个 DLL。
// 本工具以 A 为主程序集，把 B（及更多）的类型搬入 A.MainModule，并把原本
// 指向 B 程序集的范围(scope)重映射到 A，避免运行时去找不存在的 B.dll。
//
// 用法:
//   mcs -sdk:4.5 -r:<Mono.Cecil.dll> -out:MergeAsm.exe MergeAsm.cs
//   mono MergeAsm.exe <主.dll> <追加.dll> [追加2.dll ...] <输出.dll>
//
// 局限（务必在真 DLL 就绪后验证）:
//   - 同名类型会冲突；资源/嵌入资源默认不合并（可在 OnBefore 扩展）。
//   - 强命名程序集合并后签名失效（游戏用 Assembly.Load(byte[]) 加载，通常不校验）。
//   - 若两个 DLL 各自都有 : Mod 入口，ModLoader 只取 FirstOrDefault 一个入口，
//     合并后只有一个会被实例化 —— 这种情况下更应走「两个独立 Mod 目录」方案。
using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

class MergeAsm
{
    static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine("usage: mono MergeAsm.exe <primary.dll> <extra.dll> [extra2.dll ...] <out.dll>");
            return 2;
        }
        var outPath = args[args.Length - 1];
        var primaryPath = args[0];
        var extras = args.Skip(1).Take(args.Length - 2).ToArray();

        var mainAsm = AssemblyDefinition.ReadAssembly(primaryPath);
        var main = mainAsm.MainModule;
        Console.WriteLine("primary: {0} ({1} types)", primaryPath, main.Types.Count);

        foreach (var extraPath in extras)
        {
            var extraAsm = AssemblyDefinition.ReadAssembly(extraPath);
            var extra = extraAsm.MainModule;
            var extraName = extraAsm.Name.Name;
            Console.WriteLine("merging: {0} ({1} types)", extraPath, extra.Types.Count);

            // 1) 先把 extra 内部对自身程序集的引用重映射到主程序集。
            //    收集需要改 scope 的 TypeReference：其 Scope 指向 extraName。
            var toRemap = new List<TypeReference>();
            foreach (var t in extra.Types)
                foreach (var tr in CollectTypeRefs(t))
                    if (tr.Scope is AssemblyNameReference anr && anr.Name == extraName)
                        toRemap.Add(tr);

            // Cecil 不允许直接 new TypeReference 覆盖，这里用 ImportReference 得到主模块等价引用，
            // 再逐个把 member 的类型引用替换；简化处理：对字段/参数/返回类型/指令操作数替换。
            foreach (var t in extra.Types)
            {
                RemapMemberTypes(t, extra, main, extraName);
            }

            // 2) 把类型搬入主 module（从源 module 移除后再加入）。
            foreach (var t in extra.Types.ToList())
            {
                if (t.Name == "<Module>") continue;
                extra.Types.Remove(t);
                main.Types.Add(t);
            }
        }

        mainAsm.Write(outPath);
        Console.WriteLine("written: {0} ({1} bytes)", outPath, new System.IO.FileInfo(outPath).Length);
        return 0;
    }

    // 收集一个类型定义树里用到的所有 TypeReference（含基类、接口、字段、方法签名、IL 操作数）。
    static IEnumerable<TypeReference> CollectTypeRefs(TypeDefinition t)
    {
        if (t.BaseType != null) yield return t.BaseType;
        foreach (var i in t.Interfaces) yield return i.InterfaceType;
        foreach (var f in t.Fields) yield return f.FieldType;
        foreach (var p in t.Properties) yield return p.PropertyType;
        foreach (var m in t.Methods)
        {
            yield return m.ReturnType;
            foreach (var p in m.Parameters) yield return p.ParameterType;
            if (m.HasBody)
                foreach (var ins in m.Body.Instructions)
                    if (ins.Operand is TypeReference tr) yield return tr;
        }
        foreach (var n in t.NestedTypes)
            foreach (var tr in CollectTypeRefs(n)) yield return tr;
    }

    // 把 type/member 上指向 extraName 的引用替换为主模块 import 的等价引用。
    static void RemapMemberTypes(TypeDefinition t, ModuleDefinition extra, ModuleDefinition main, string extraName)
    {
        Func<TypeReference, TypeReference> fix = tr =>
        {
            if (tr == null) return null;
            if (tr.Scope is AssemblyNameReference anr && anr.Name == extraName)
            {
                // 用完整名在主模块重新解析；找不到则原样保留（跨程序集引用，运行时按名字加载）
                var resolved = main.Types.FirstOrDefault(x => x.FullName == tr.FullName);
                if (resolved != null) return main.ImportReference(resolved);
                return main.ImportReference(tr);
            }
            if (tr is GenericInstanceType git)
            {
                git.ElementType = fix(git.ElementType);
                for (int i = 0; i < git.GenericArguments.Count; i++)
                    git.GenericArguments[i] = fix(git.GenericArguments[i]);
            }
            return tr;
        };

        if (t.BaseType != null) t.BaseType = fix(t.BaseType);
        foreach (var i in t.Interfaces) i.InterfaceType = fix(i.InterfaceType);
        foreach (var f in t.Fields) f.FieldType = fix(f.FieldType);
        foreach (var p in t.Properties) p.PropertyType = fix(p.PropertyType);
        foreach (var m in t.Methods)
        {
            m.ReturnType = fix(m.ReturnType);
            foreach (var p in m.Parameters) p.ParameterType = fix(p.ParameterType);
            if (m.HasBody)
                foreach (var ins in m.Body.Instructions)
                    if (ins.Operand is TypeReference tr) ins.Operand = fix(tr);
        }
        foreach (var n in t.NestedTypes) RemapMemberTypes(n, extra, main, extraName);
    }
}
