using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Build a classic-style UnityEngine reference set from Il2CppInterop assemblies.
// All Il2Cpp* signatures are mapped onto mscorlib 4.0; method bodies are emptied.
class MakeDesktopRefs {
  const string Src = "/root/workspace/sfsanalysis/modruntime";
  const string Out = "/root/workspace/sfsanalysis/desktoprefs";

  static readonly byte[] MSKey = new byte[] {0xB7,0x7A,0x5C,0x56,0x19,0x34,0xE0,0x89};
  static AssemblyNameReference MSCORLIB, SYSTEM, CORE;
  static ModuleDefinition MOD;
  static DefaultAssemblyResolver RESOLVER;

  static string[] Modules = {
    "UnityEngine.CoreModule", "UnityEngine.UI", "UnityEngine.UIModule",
    "UnityEngine.TextRenderingModule", "UnityEngine.AnimationModule",
    "UnityEngine.IMGUIModule", "UnityEngine.InputLegacyModule",
    "UnityEngine.Physics2DModule", "UnityEngine.PhysicsModule",
    "UnityEngine.ParticleSystemModule", "UnityEngine.AudioModule",
    "UnityEngine.UnityWebRequestModule", "UnityEngine.UnityWebRequestTextureModule",
    "UnityEngine.ImageConversionModule", "UnityEngine.JSONSerializeModule",
    "UnityEngine.AndroidJNIModule", "UnityEngine.AssetBundleModule",
    "UnityEngine.UnityAnalyticsModule", "UnityEngine.HierarchyCoreModule",
    "UnityEngine.SharedInternalsModule", "UnityEngine.TerrainModule",
    "UnityEngine.GridModule", "UnityEngine.VideoModule", "UnityEngine.VRModule",
    "UnityEngine.XRModule", "UnityEngine.DirectorModule", "UnityEngine.AIModule",
    "UnityEngine.SpriteShapeModule", "UnityEngine.SubsystemsModule",
    "UnityEngine.TilemapModule", "UnityEngine.PropertiesModule",
    "UnityEngine.InputModule", "UnityEngine.InputForUIModule",
    "UnityEngine.UIElementsModule", "UnityEngine.TextCoreFontEngineModule",
    "UnityEngine.TextCoreTextEngineModule", "UnityEngine.UnityAnalyticsCommonModule",
    "Unity.TextMeshPro", "Unity.Analytics.StandardEvents"
  };

  static bool IsUnityNs(string ns) {
    if (string.IsNullOrEmpty(ns)) return false;
    return ns=="UnityEngine" || ns.StartsWith("UnityEngine.") ||
           ns=="UnityEditor" || ns.StartsWith("UnityEditor.") ||
           ns=="UnityEngineInternal" || ns.StartsWith("UnityEngineInternal.") ||
           ns=="Unity" || ns.StartsWith("Unity.") ||
           ns=="AOT" || ns=="TMPro" || ns.StartsWith("TMPro.");
  }

  static TypeReference Obj() { return new TypeReference("System","Object",MOD,MSCORLIB); }

  static int Arity(string name) {
    int i=name.LastIndexOf('`');
    if(i<0 || i==name.Length-1) return 0;
    int n; return int.TryParse(name.Substring(i+1),out n)?n:0;
  }

  static TypeReference Simple(string ns, string name, AssemblyNameReference scope, int arity=0) {
    var t=new TypeReference(ns,name,MOD,scope);
    for(int i=0;i<arity;i++) t.GenericParameters.Add(new GenericParameter("T"+i,t));
    return t;
  }

  // Map an interop type reference onto a classic mscorlib / Unity type reference.
  static TypeReference Map(TypeReference t, Dictionary<string,AssemblyNameReference> unityRefs) {
    if(t==null) return null;
    if(t is GenericParameter) return t;

    if(t is ArrayType) { var a=(ArrayType)t; return new ArrayType(Map(a.ElementType,unityRefs),a.Rank); }
    if(t is ByReferenceType) return new ByReferenceType(Map(((ByReferenceType)t).ElementType,unityRefs));
    if(t is PointerType) return new PointerType(Map(((PointerType)t).ElementType,unityRefs));
    if(t is PinnedType) return new PinnedType(Map(((PinnedType)t).ElementType,unityRefs));
    if(t is SentinelType) return new SentinelType(Map(((SentinelType)t).ElementType,unityRefs));
    if(t is OptionalModifierType) { var o=(OptionalModifierType)t; return new OptionalModifierType(Map(o.ModifierType,unityRefs),Map(o.ElementType,unityRefs)); }
    if(t is RequiredModifierType) { var o=(RequiredModifierType)t; return new RequiredModifierType(Map(o.ModifierType,unityRefs),Map(o.ElementType,unityRefs)); }
    if(t is FunctionPointerType) {
      var fp=(FunctionPointerType)t;
      var n=new FunctionPointerType { ReturnType=Map(fp.ReturnType,unityRefs) };
      foreach(var p in fp.Parameters) n.Parameters.Add(new ParameterDefinition(Map(p.ParameterType,unityRefs)));
      return n;
    }
    if(t is GenericInstanceType) {
      var gi=(GenericInstanceType)t;
      var et=gi.ElementType;
      var ens=et.Namespace??""; var en=et.Name??"";
      // Il2Cpp array wrappers -> real CLR arrays.
      if(en.StartsWith("Il2Cpp") && en.Contains("Array"))
        return new ArrayType(Obj());
      if(ens.StartsWith("Il2CppInterop")||ens.StartsWith("Sfs.Interop")) return Obj();
      var mappedEt=Map(et,unityRefs);
      var ngi=new GenericInstanceType(mappedEt);
      foreach(var a in gi.GenericArguments) ngi.GenericArguments.Add(Map(a,unityRefs));
      return ngi;
    }

    string scopeName="";
    if(t.Scope is AssemblyNameReference) scopeName=((AssemblyNameReference)t.Scope).Name;
    else if(t.Scope is ModuleDefinition) {
      scopeName=((ModuleDefinition)t.Scope).Name;
      if(scopeName.EndsWith(".dll")) scopeName=scopeName.Substring(0,scopeName.Length-4);
    }
    var ns=t.Namespace??""; var name=t.Name??"";

    if(ns.StartsWith("Il2CppInterop")||ns.StartsWith("Sfs.Interop")||scopeName=="Il2CppInterop.Runtime"||scopeName=="Sfs.Interop.Probe")
      return Obj();
    if(ns.StartsWith("Il2CppSystem")) return Simple(ns.Substring(6),name,MSCORLIB,Arity(name));
    if(ns=="System"||ns.StartsWith("System.")) return Simple(ns,name,MSCORLIB,Arity(name));
    if(IsUnityNs(ns)) {
      var sc=unityRefs.ContainsKey(scopeName)?unityRefs[scopeName]:MSCORLIB;
      return Simple(ns,name,sc,Arity(name));
    }
    return Obj();
  }

  static void ClearBody(MethodDefinition mm) {
    if(mm.IsAbstract||mm.IsPInvokeImpl||mm.IsRuntime||mm.IsInternalCall) return;
    var body=new MethodBody(mm);
    var il=body.GetILProcessor();
    if(mm.ReturnType.FullName!="System.Void") il.Append(il.Create(OpCodes.Ldnull));
    il.Append(il.Create(OpCodes.Ret));
    mm.Body=body;
  }

  static void Sanitize(TypeDefinition t, Dictionary<string,AssemblyNameReference> unityRefs) {
    if(t.HasCustomAttributes) t.CustomAttributes.Clear();
    // Unity 4.x desktop API has no optional-argument methods. The interop
    // assemblies add optional Il2Cpp args to many methods; after mapping they
    // collide with the legacy overloads and cause CS0121 ambiguity.
    foreach(var mm in t.Methods.ToList())
      if(mm.Parameters.Any(p=>(p.Attributes & (ParameterAttributes.Optional|ParameterAttributes.HasDefault))!=0))
        t.Methods.Remove(mm);
    if(t.BaseType!=null) t.BaseType=Map(t.BaseType,unityRefs);
    for(int i=0;i<t.Interfaces.Count;i++) t.Interfaces[i].InterfaceType=Map(t.Interfaces[i].InterfaceType,unityRefs);
    foreach(var f in t.Fields) {
      if(f.HasCustomAttributes) f.CustomAttributes.Clear();
      f.FieldType=Map(f.FieldType,unityRefs);
      if(f.HasConstant) f.Constant=null; // enum constants need unresolvable enum scope
    }
    foreach(var p in t.Properties) { if(p.HasCustomAttributes) p.CustomAttributes.Clear(); p.PropertyType=Map(p.PropertyType,unityRefs); }
    foreach(var e in t.Events) { if(e.HasCustomAttributes) e.CustomAttributes.Clear(); e.EventType=Map(e.EventType,unityRefs); }
    foreach(var mm in t.Methods) {
      if(mm.HasCustomAttributes) mm.CustomAttributes.Clear();
      mm.ReturnType=Map(mm.ReturnType,unityRefs);
      foreach(var p in mm.Parameters) { if(p.HasCustomAttributes) p.CustomAttributes.Clear(); p.ParameterType=Map(p.ParameterType,unityRefs); if(p.HasConstant) p.Constant=null; }
      foreach(var gp in mm.GenericParameters) for(int i=0;i<gp.Constraints.Count;i++) gp.Constraints[i].ConstraintType=Map(gp.Constraints[i].ConstraintType,unityRefs);
      ClearBody(mm);
    }
    foreach(var gp in t.GenericParameters) for(int i=0;i<gp.Constraints.Count;i++) gp.Constraints[i].ConstraintType=Map(gp.Constraints[i].ConstraintType,unityRefs);
    foreach(var nt in t.NestedTypes) Sanitize(nt,unityRefs);
  }

  // After mapping, several distinct interop overloads collapse to the same
  // signature (e.g. several Log(object) variants). Keep only the first.
  static void Dedupe(TypeDefinition t) {
    var seen=new HashSet<string>();
    foreach(var mm in t.Methods.ToList()) {
      var key=mm.Name+"("+string.Join(",",mm.Parameters.Select(p=>p.ParameterType.FullName))+")";
      if(!seen.Add(key)) t.Methods.Remove(mm);
    }
    foreach(var nt in t.NestedTypes) Dedupe(nt);
  }

  static void Process(string mod, string dir) {
    var src=Path.Combine(Src,mod+".dll");
    if(!File.Exists(src)) return;
    var asm=AssemblyDefinition.ReadAssembly(src,new ReaderParameters{ReadWrite=false,ReadSymbols=false,AssemblyResolver=RESOLVER});
    var m=asm.MainModule; MOD=m;
    var unityRefs=new Dictionary<string,AssemblyNameReference>();
    foreach(var r in m.AssemblyReferences) {
      var n=r.Name;
      if(Modules.Contains(n)&&!unityRefs.ContainsKey(n)) unityRefs[n]=new AssemblyNameReference(n,r.Version);
    }
    m.AssemblyReferences.Clear();
    m.AssemblyReferences.Add(MSCORLIB); m.AssemblyReferences.Add(SYSTEM); m.AssemblyReferences.Add(CORE);
    // Self-references use the module's own AssemblyName (no .dll suffix).
    if(!unityRefs.ContainsKey(asm.Name.Name)) unityRefs[asm.Name.Name]=new AssemblyNameReference(asm.Name.Name,asm.Name.Version);
    foreach(var kv in unityRefs.OrderBy(k=>k.Key)) m.AssemblyReferences.Add(kv.Value);

    foreach(var t in m.Types.Where(t=>!IsUnityNs(t.Namespace??"")).ToList()) m.Types.Remove(t);
    foreach(var t in m.Types) Sanitize(t,unityRefs);
    foreach(var t in m.Types) Dedupe(t);
    if(asm.HasCustomAttributes) asm.CustomAttributes.Clear();
    if(m.HasCustomAttributes) m.CustomAttributes.Clear();

    var dst=Path.Combine(dir,mod+".dll");
    asm.Write(dst);
    Console.WriteLine("wrote {0}: types={1}",Path.GetFileName(dst),m.Types.Count);
  }

  static int Main(string[] args) {
    MSCORLIB=new AssemblyNameReference("mscorlib",new Version(4,0,0,0)); MSCORLIB.PublicKeyToken=MSKey;
    SYSTEM=new AssemblyNameReference("System",new Version(4,0,0,0)); SYSTEM.PublicKeyToken=MSKey;
    CORE=new AssemblyNameReference("System.Core",new Version(4,0,0,0)); CORE.PublicKeyToken=MSKey;
    RESOLVER=new DefaultAssemblyResolver();
    RESOLVER.AddSearchDirectory("/usr/lib/mono/4.5");
    RESOLVER.AddSearchDirectory(Src);
    Directory.CreateDirectory(Out);
    foreach(var mod in Modules.Distinct()) Process(mod,Out);
    return 0;
  }
}
