// patch_parts_dll.cs — 原位 IL 修补 MorePartsParts.dll 的 3 类 MissingMethodException
// 用法:
//   mcs -sdk:4.5 -r:Mono.Cecil.dll -out:patch_parts_dll.exe patch_parts_dll.cs
//   mono patch_parts_dll.exe <in.dll> <out.dll>
// 修补:
//   1) Mathf::get_Deg2Rad()        -> ldc.r4 0.017453292519943295f
//   2) Animator::SetInteger(string,int)/SetBool(string,bool)
//                                  -> StringToHash(string) + int 版重载
//   3) UnityAction<UsePartData>::.ctor + AddListener/RemoveListener
//                                  -> PartUseCompat.Add/Remove(Part, object, IntPtr)
//                                     用 Delegate.CreateDelegate 反射构造真实委托，吞异常。
using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

class PatchParts
{
    const float DEG2RAD = 0.017453292519943295f;
    static ModuleDefinition m;
    static MethodReference _hash, _setInt, _setBool, _addHelper, _removeHelper;
    static TypeReference _partRef;

    static void Main(string[] args)
    {
        if (args.Length < 2) { Console.Error.WriteLine("usage: patch_parts_dll.exe <in.dll> <out.dll>"); Environment.Exit(2); }
        var asm = AssemblyDefinition.ReadAssembly(args[0], new ReaderParameters { ReadingMode = ReadingMode.Immediate });
        m = asm.MainModule;

        var animator = m.GetMemberReferences().Select(r => r.DeclaringType).Concat(m.GetTypeReferences())
                        .FirstOrDefault(t => t != null && t.FullName == "UnityEngine.Animator");
        if (animator == null) throw new Exception("Animator type ref not found");
        _hash = MRef("StringToHash", m.TypeSystem.Int32, animator, false, m.TypeSystem.String);
        _setInt = MRef("SetInteger", m.TypeSystem.Void, animator, true, m.TypeSystem.Int32, m.TypeSystem.Int32);
        _setBool = MRef("SetBool", m.TypeSystem.Void, animator, true, m.TypeSystem.Int32, m.TypeSystem.Boolean);

        _partRef = m.GetTypeReferences().FirstOrDefault(t => t.FullName == "SFS.Parts.Part");
        if (_partRef == null) throw new Exception("Part type ref not found");
        BuildCompat();

        int deg = 0, anim = 0, act = 0;
        foreach (var t in All(m.Types))
            if (t.HasMethods)
                foreach (var method in t.Methods)
                    if (method.HasBody) PatchMethod(method, ref deg, ref anim, ref act);

        asm.Write(args[1]);
        Console.WriteLine($"patched: Deg2Rad={deg}, Animator={anim}, Action={act} -> {args[1]}");
    }

    static IEnumerable<TypeDefinition> All(IEnumerable<TypeDefinition> ts)
    { foreach (var t in ts) { yield return t; foreach (var n in All(t.NestedTypes)) yield return n; } }

    static MethodReference MRef(string name, TypeReference ret, TypeReference decl, bool hasThis, params TypeReference[] ps)
    {
        var r = new MethodReference(name, ret, decl) { HasThis = hasThis };
        foreach (var p in ps) r.Parameters.Add(new ParameterDefinition(p));
        return m.ImportReference(r);
    }

    static void BuildCompat()
    {
        var compat = new TypeDefinition("MorePartsMod", "PartUseCompat",
            TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            m.TypeSystem.Object);
        m.Types.Add(compat);
        _addHelper = MakeHelper(compat, "Add", "AddListener");
        _removeHelper = MakeHelper(compat, "Remove", "RemoveListener");
    }

    static MethodDefinition MakeHelper(TypeDefinition compat, string name, string listenerName)
    {
        var meth = new MethodDefinition(name, MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, m.TypeSystem.Void);
        meth.Parameters.Add(new ParameterDefinition("part", ParameterAttributes.None, _partRef));
        meth.Parameters.Add(new ParameterDefinition("target", ParameterAttributes.None, m.TypeSystem.Object));
        meth.Parameters.Add(new ParameterDefinition("mptr", ParameterAttributes.None, new TypeReference("System", "IntPtr", m, m.TypeSystem.CoreLibrary)));
        compat.Methods.Add(meth);

        var b = meth.Body;
        b.InitLocals = true;
        var v = b.Variables;
        var fInfo = new TypeReference("System.Reflection", "FieldInfo", m, m.TypeSystem.CoreLibrary);
        var mInfo = new TypeReference("System.Reflection", "MethodInfo", m, m.TypeSystem.CoreLibrary);
        var pInfo = new TypeReference("System.Reflection", "ParameterInfo", m, m.TypeSystem.CoreLibrary);
        v.Add(new VariableDefinition(fInfo));
        v.Add(new VariableDefinition(m.TypeSystem.Object));
        v.Add(new VariableDefinition(mInfo));
        v.Add(new VariableDefinition(new TypeReference("System", "Type", m, m.TypeSystem.CoreLibrary)));
        v.Add(new VariableDefinition(new TypeReference("System", "Delegate", m, m.TypeSystem.CoreLibrary)));
        v.Add(new VariableDefinition(new ArrayType(m.TypeSystem.Object)));

        var typeType = new TypeReference("System", "Type", m, m.TypeSystem.CoreLibrary);
        var getTypeFromHandle = new MethodReference("GetTypeFromHandle", typeType, typeType) { HasThis = false, Parameters = { new ParameterDefinition(new TypeReference("System", "RuntimeTypeHandle", m, m.TypeSystem.CoreLibrary)) } };
        var typeGetField = new MethodReference("GetField", fInfo, typeType) { HasThis = true, Parameters = { new ParameterDefinition(m.TypeSystem.String), new ParameterDefinition(new TypeReference("System.Reflection", "BindingFlags", m, m.TypeSystem.CoreLibrary)) } };
        var fieldGetValue = new MethodReference("GetValue", m.TypeSystem.Object, fInfo) { HasThis = true, Parameters = { new ParameterDefinition(m.TypeSystem.Object) } };
        var objGetType = new MethodReference("GetType", typeType, m.TypeSystem.Object) { HasThis = true };
        var typeGetMethod = new MethodReference("GetMethod", mInfo, typeType) { HasThis = true, Parameters = { new ParameterDefinition(m.TypeSystem.String) } };
        var getParameters = new MethodReference("get_Parameters", new ArrayType(pInfo), mInfo) { HasThis = true };
        var paramGetType = new MethodReference("get_ParameterType", typeType, pInfo) { HasThis = true };
        var delegateCreate = new MethodReference("CreateDelegate", new TypeReference("System", "Delegate", m, m.TypeSystem.CoreLibrary), new TypeReference("System", "Delegate", m, m.TypeSystem.CoreLibrary))
        { HasThis = false, Parameters = { new ParameterDefinition(typeType), new ParameterDefinition(m.TypeSystem.Object), new ParameterDefinition(new TypeReference("System", "IntPtr", m, m.TypeSystem.CoreLibrary)) } };
        var methodBaseInvoke = new MethodReference("Invoke", m.TypeSystem.Object, mInfo) { HasThis = true, Parameters = { new ParameterDefinition(m.TypeSystem.Object), new ParameterDefinition(new ArrayType(m.TypeSystem.Object)) } };

        var il = b.GetILProcessor();
        var tryStart = Instruction.Create(OpCodes.Nop);
        var end = Instruction.Create(OpCodes.Ret);
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Brtrue_S, tryStart));
        il.Append(Instruction.Create(OpCodes.Ret));
        il.Append(tryStart);
        il.Append(Instruction.Create(OpCodes.Ldtoken, _partRef));
        il.Append(Instruction.Create(OpCodes.Call, m.ImportReference(getTypeFromHandle)));
        il.Append(Instruction.Create(OpCodes.Ldstr, "onPartUsed"));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_6)); // Public | Instance
        il.Append(Instruction.Create(OpCodes.Callvirt, m.ImportReference(typeGetField)));
        il.Append(Instruction.Create(OpCodes.Stloc_0));
        il.Append(Instruction.Create(OpCodes.Ldloc_0));
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Callvirt, m.ImportReference(fieldGetValue)));
        il.Append(Instruction.Create(OpCodes.Stloc_1));
        il.Append(Instruction.Create(OpCodes.Ldloc_1));
        il.Append(Instruction.Create(OpCodes.Callvirt, m.ImportReference(objGetType)));
        il.Append(Instruction.Create(OpCodes.Ldstr, listenerName));
        il.Append(Instruction.Create(OpCodes.Callvirt, m.ImportReference(typeGetMethod)));
        il.Append(Instruction.Create(OpCodes.Stloc_2));
        il.Append(Instruction.Create(OpCodes.Ldloc_2));
        il.Append(Instruction.Create(OpCodes.Callvirt, m.ImportReference(getParameters)));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
        il.Append(Instruction.Create(OpCodes.Ldelem_Ref));
        il.Append(Instruction.Create(OpCodes.Callvirt, m.ImportReference(paramGetType)));
        il.Append(Instruction.Create(OpCodes.Stloc_3));
        il.Append(Instruction.Create(OpCodes.Ldloc_3));
        il.Append(Instruction.Create(OpCodes.Ldarg_1));
        il.Append(Instruction.Create(OpCodes.Ldarg_2));
        il.Append(Instruction.Create(OpCodes.Call, m.ImportReference(delegateCreate)));
        il.Append(Instruction.Create(OpCodes.Stloc, v[4]));
        il.Append(Instruction.Create(OpCodes.Ldloc_2));
        il.Append(Instruction.Create(OpCodes.Ldloc_1));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        il.Append(Instruction.Create(OpCodes.Newarr, m.TypeSystem.Object));
        il.Append(Instruction.Create(OpCodes.Dup));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
        il.Append(Instruction.Create(OpCodes.Ldloc, v[4]));
        il.Append(Instruction.Create(OpCodes.Stelem_Ref));
        il.Append(Instruction.Create(OpCodes.Callvirt, m.ImportReference(methodBaseInvoke)));
        il.Append(Instruction.Create(OpCodes.Pop));
        il.Append(Instruction.Create(OpCodes.Leave_S, end));
        var handler = Instruction.Create(OpCodes.Pop);
        il.Append(handler);
        il.Append(Instruction.Create(OpCodes.Leave_S, end));
        il.Append(end);
        b.ExceptionHandlers.Add(new ExceptionHandler(ExceptionHandlerType.Catch)
        {
            TryStart = tryStart, TryEnd = handler, HandlerStart = handler, HandlerEnd = end,
            CatchType = new TypeReference("System", "Exception", m, m.TypeSystem.CoreLibrary)
        });
        return meth;
    }

    static void PatchMethod(MethodDefinition method, ref int deg, ref int anim, ref int act)
    {
        var il = method.Body.GetILProcessor();
        var ins = method.Body.Instructions.ToArray();
        for (int i = 0; i < ins.Length; i++)
        {
            var x = ins[i];
            var mr = x.Operand as MemberReference; if (mr == null) continue;
            string sig = mr.FullName;
            if (sig.Contains("UnityEngine.Mathf::get_Deg2Rad"))
            {
                il.Replace(x, Instruction.Create(OpCodes.Ldc_R4, DEG2RAD));
                deg++;
            }
            else if (sig.Contains("UnityEngine.Animator::SetInteger(System.String"))
            {
                il.InsertBefore(x, Instruction.Create(OpCodes.Call, _hash)); x.Operand = _setInt; anim++;
            }
            else if (sig.Contains("UnityEngine.Animator::SetBool(System.String"))
            {
                il.InsertBefore(x, Instruction.Create(OpCodes.Call, _hash)); x.Operand = _setBool; anim++;
            }
            else if (sig.Contains("UnityEngine.Events.UnityAction`1") && sig.Contains("UsePartData") && sig.Contains("::.ctor"))
            {
                // 典型 IL: ldfld Part, ldfld onPartUsed, ldarg.0, ldftn Toggle, newobj UnityAction<T>, callvirt AddListener
                // 目标:   ldfld Part, ldarg.0, ldftn Toggle, call PartUseCompat.Add/Remove(Part,object,IntPtr)
                // 因此删除 newobj 之前紧邻的 "ldfld onPartUsed"，并把 callvirt 换成 helper。
                var next = x.Next;
                bool remove = next != null && next.Operand is MemberReference nr && nr.FullName.Contains("RemoveListener");
                // 找并删除紧邻的前一条 ldfld onPartUsed（跳过可能的 nop）
                var prev = x.Previous;
                while (prev != null && prev.OpCode == OpCodes.Nop) prev = prev.Previous;
                if (prev != null && prev.OpCode == OpCodes.Ldfld && prev.Operand is FieldReference fr && fr.Name == "onPartUsed")
                    il.Remove(prev);
                il.Remove(x);
                if (next != null)
                {
                    next.OpCode = OpCodes.Call;
                    next.Operand = remove ? _removeHelper : _addHelper;
                }
                act++;
            }
        }
    }
}
