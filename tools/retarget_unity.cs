using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Retarget an Il2CppInterop UnityEngine assembly into a classic desktop-style
// reference assembly: base types and all signatures point at mscorlib 4.0,
// method bodies are replaced with trivial IL, custom attributes are dropped.
class RetargetUnity {
  static readonly byte[] MSKey = new byte[] {0xB7,0x7A,0x5C,0x56,0x19,0x34,0xE0,0x89};
  static AssemblyNameReference MSCORLIB, SYSTEM, CORE;
  static Dictionary<string, AssemblyNameReference> unityRefs;

  static bool IsUnityNs(string ns) {
    if (string.IsNullOrEmpty(ns)) return false;
    return ns == "UnityEngine" || ns.StartsWith("UnityEngine.") ||
           ns == "UnityEditor" || ns.StartsWith("UnityEditor.") ||
           ns == "UnityEngineInternal" || ns.StartsWith("UnityEngineInternal.") ||
           ns == "Unity" || ns.StartsWith("Unity.") ||
           ns == "AOT" || ns == "TMPro" || ns.StartsWith("TMPro.") ||
           ns == "Unity.Collections" || ns.StartsWith("Unity.Collections.");
  }

  static void RebuildRefs(ModuleDefinition m) {
    unityRefs = new Dictionary<string, AssemblyNameReference>();
    foreach (var r in m.AssemblyReferences) {
      var n = r.Name;
      if (n == "mscorlib" || n == "System" || n == "System.Core" || n == "netstandard") continue;
      if (n.StartsWith("UnityEngine") || n.StartsWith("Unity.") || n == "Unity.TextMeshPro") {
        if (!unityRefs.ContainsKey(n)) unityRefs[n] = new AssemblyNameReference(n, r.Version);
      }
    }
    m.AssemblyReferences.Clear();
    m.AssemblyReferences.Add(MSCORLIB);
    m.AssemblyReferences.Add(SYSTEM);
    m.AssemblyReferences.Add(CORE);
    foreach (var kv in unityRefs.OrderBy(k=>k.Key)) m.AssemblyReferences.Add(kv.Value);
  }

  static void RetargetType(TypeReference t, ModuleDefinition m) {
    if (t == null) return;
    if (t is GenericParameter) return;
    if (t is ArrayType) { RetargetType(((ArrayType)t).ElementType, m); return; }
    if (t is ByReferenceType) { RetargetType(((ByReferenceType)t).ElementType, m); return; }
    if (t is PointerType) { RetargetType(((PointerType)t).ElementType, m); return; }
    if (t is PinnedType) { RetargetType(((PinnedType)t).ElementType, m); return; }
    if (t is SentinelType) { RetargetType(((SentinelType)t).ElementType, m); return; }
    if (t is OptionalModifierType) { RetargetType(((OptionalModifierType)t).ModifierType, m); RetargetType(((OptionalModifierType)t).ElementType, m); return; }
    if (t is RequiredModifierType) { RetargetType(((RequiredModifierType)t).ModifierType, m); RetargetType(((RequiredModifierType)t).ElementType, m); return; }
    if (t is FunctionPointerType) {
      var fp = (FunctionPointerType)t;
      RetargetType(fp.ReturnType, m);
      foreach (var p in fp.Parameters) RetargetType(p.ParameterType, m);
      return;
    }
    if (t is GenericInstanceType) {
      var gi = (GenericInstanceType)t;
      RetargetType(gi.ElementType, m);
      foreach (var a in gi.GenericArguments) RetargetType(a, m);
      // Il2CppReferenceArray`1 / Il2CppStructArray`1 became System.Object: drop generic args.
      if (gi.ElementType != null && gi.ElementType.Name == "Object" &&
          gi.ElementType.Namespace == "System" && gi.GenericArguments.Count > 0) {
        gi.GenericArguments.Clear();
      }
      return;
    }
    if (t.DeclaringType != null) RetargetType(t.DeclaringType, m);

    var scopeName = "";
    if (t.Scope is AssemblyNameReference) scopeName = ((AssemblyNameReference)t.Scope).Name;
    else if (t.Scope is ModuleDefinition) scopeName = ((ModuleDefinition)t.Scope).Name;

    var ns = t.Namespace ?? "";
    var name = t.Name ?? "";

    if (ns.StartsWith("Il2CppInterop") || ns.StartsWith("Sfs.Interop") ||
        scopeName == "Il2CppInterop.Runtime" || scopeName == "Sfs.Interop.Probe") {
      t.Namespace = "System";
      t.Name = "Object";
      t.Scope = MSCORLIB;
      t.GenericParameters.Clear();
      return;
    }
    if (ns.StartsWith("Il2CppSystem")) {
      t.Namespace = ns.Substring("Il2Cpp".Length);
      t.Scope = MSCORLIB;
      return;
    }
    if (ns == "System" || ns.StartsWith("System.")) {
      t.Scope = MSCORLIB;
      return;
    }
    if (IsUnityNs(ns)) {
      if (scopeName.StartsWith("UnityEngine") || scopeName.StartsWith("Unity.") || scopeName == "Unity.TextMeshPro") {
        if (unityRefs.ContainsKey(scopeName)) t.Scope = unityRefs[scopeName];
      }
      return;
    }
    // Unknown external namespaces: fold into mscorlib as System.Object so no
    // unresolved assembly reference survives in the stubs.
    t.Namespace = "System";
    t.Name = "Object";
    t.Scope = MSCORLIB;
    t.GenericParameters.Clear();
  }

  static void ClearBody(MethodDefinition m) {
    if (m.IsAbstract || m.IsPInvokeImpl || m.IsRuntime || m.IsInternalCall) {
      m.HasThis = m.HasThis;
      return;
    }
    var body = new MethodBody(m);
    body.InitLocals = false;
    var il = body.GetILProcessor();
    if (m.ReturnType.FullName != "System.Void") il.Append(il.Create(OpCodes.Ldnull));
    il.Append(il.Create(OpCodes.Ret));
    m.Body = body;
  }

  static void StripCustomAttributes(ICustomAttributeProvider p) {
    if (p.HasCustomAttributes) p.CustomAttributes.Clear();
  }

  static int Main(string[] args) {
    if (args.Length < 2) {
      Console.Error.WriteLine("usage: retarget_unity.exe <src.dll> <dest.dll>");
      return 1;
    }
    MSCORLIB = new AssemblyNameReference("mscorlib", new Version(4,0,0,0));
    MSCORLIB.PublicKeyToken = MSKey;
    SYSTEM = new AssemblyNameReference("System", new Version(4,0,0,0));
    SYSTEM.PublicKeyToken = MSKey;
    CORE = new AssemblyNameReference("System.Core", new Version(4,0,0,0));
    CORE.PublicKeyToken = MSKey;

    var asm = AssemblyDefinition.ReadAssembly(args[0], new ReaderParameters { ReadWrite = false, ReadSymbols = false });
    var m = asm.MainModule;
    RebuildRefs(m);

    // Drop non-Unity type definitions; they are Il2Cpp runtime plumbing.
    var doomed = m.Types.Where(t => !IsUnityNs(t.Namespace ?? "")).ToList();
    foreach (var t in doomed) m.Types.Remove(t);

    // Retarget every type reference in signatures, bases, custom attributes, etc.
    var refs = m.GetTypeReferences().ToList();
    foreach (var t in refs) RetargetType(t, m);

    // Retarget type definitions' base types and interfaces (definitions are not
    // included in GetTypeReferences() for their own base types in some Cecil builds).
    foreach (var t in m.Types) RetargetTypeDef(t, m);

    // Trivialize method bodies and drop custom attributes.
    foreach (var t in m.Types) SanitizeType(t);

    StripCustomAttributes(asm);
    StripCustomAttributes(m);
    asm.Write(args[1]);
    Console.WriteLine("wrote {0}: types={1} refs={2}", args[1], m.Types.Count,
      string.Join(", ", m.AssemblyReferences.Select(r=>r.Name)));
    return 0;
  }

  static void RetargetTypeDef(TypeDefinition t, ModuleDefinition m) {
    RetargetType(t.BaseType, m);
    foreach (var i in t.Interfaces) RetargetType(i.InterfaceType, m);
    foreach (var f in t.Fields) RetargetType(f.FieldType, m);
    foreach (var p in t.Properties) RetargetType(p.PropertyType, m);
    foreach (var e in t.Events) RetargetType(e.EventType, m);
    foreach (var mm in t.Methods) {
      RetargetType(mm.ReturnType, m);
      foreach (var p in mm.Parameters) RetargetType(p.ParameterType, m);
      foreach (var gp in mm.GenericParameters) foreach (var c in gp.Constraints) RetargetType(c.ConstraintType, m);
    }
    foreach (var gp in t.GenericParameters) foreach (var c in gp.Constraints) RetargetType(c.ConstraintType, m);
    foreach (var nt in t.NestedTypes) RetargetTypeDef(nt, m);
  }

  static void SanitizeType(TypeDefinition t) {
    StripCustomAttributes(t);
    foreach (var f in t.Fields) StripCustomAttributes(f);
    foreach (var mm in t.Methods) {
      StripCustomAttributes(mm);
      ClearBody(mm);
      foreach (var p in mm.Parameters) StripCustomAttributes(p);
    }
    foreach (var p in t.Properties) StripCustomAttributes(p);
    foreach (var e in t.Events) StripCustomAttributes(e);
    foreach (var nt in t.NestedTypes) SanitizeType(nt);
  }
}
