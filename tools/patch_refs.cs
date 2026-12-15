using System;
using System.Linq;
using Mono.Cecil;

// 构造与【原版 MorePartsMod.dll 的 MemberRef】签名完全一致的经典风格引用程序集。
// 权威来源是原版 DLL（能从桌面版游戏运行），这样新编译的 DLL 的 MemberRef 与原版一致，
// 运行时（SFS Remix IL2CPP + Il2CppInterop）能正常解析。
class PatchRefs {
  static AssemblyNameReference ANR(string name) =>
    new AssemblyNameReference(name, new Version(0,0,0,0));

  static MethodDefinition Extern(string name, MethodAttributes attrs, TypeReference ret) {
    var mm = new MethodDefinition(name, attrs, ret);
    mm.ImplAttributes = MethodImplAttributes.InternalCall | MethodImplAttributes.Managed;
    return mm;
  }
  static MethodDefinition ExtStatic(string name, TypeReference ret) =>
    Extern(name, MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, ret);
  static MethodDefinition ExtInst(string name, TypeReference ret) =>
    Extern(name, MethodAttributes.Public | MethodAttributes.HideBySig, ret);

  static void Main() {
    System.IO.Directory.CreateDirectory("refgame");

    // Cecil 写回时要解析参数常量引用的 UnityEngine.* 程序集，给 resolver 加搜索目录
    var resolver = new DefaultAssemblyResolver();
    foreach (var d in new[]{"desktoprefs","modruntime","UpdatePackCli","refgame"})
      resolver.AddSearchDirectory(System.IO.Path.GetFullPath(d));
    var rp = new ReaderParameters { ReadingMode = ReadingMode.Immediate, AssemblyResolver = resolver };
    var wp = new WriterParameters();

    // ============ 1. 修补游戏程序集 Assembly-CSharp ============
    var desk = AssemblyDefinition.ReadAssembly("UpdatePackCli/Assembly-CSharp.dll", rp);
    var m = desk.MainModule;
    // 关键：必须复用 m 里已存在的 AssemblyNameReference，孤立 ref 写回时 Cecil 会 fallback 成当前模块
    var fp = m.AssemblyReferences.FirstOrDefault(x => x.Name == "Assembly-CSharp-firstpass");
    if (fp == null) { fp = ANR("Assembly-CSharp-firstpass"); m.AssemblyReferences.Add(fp); }
    Console.WriteLine("firstpass ref scope => " + fp.FullName);
    var IStorage = new TypeReference("", "IStorageObject", m, fp);
    var IFolder  = new TypeReference("", "IFolder", m, fp);
    var IFile    = new TypeReference("", "IFile", m, fp);

    // SFS.World.Location::GetTerrainHeight(bool) : double
    var loc = m.GetType("SFS.World.Location");
    if (loc != null && !loc.Methods.Any(x => x.Name == "GetTerrainHeight")) {
      var mm = ExtInst("GetTerrainHeight", m.TypeSystem.Double);
      mm.Parameters.Add(new ParameterDefinition("usePrecise", ParameterAttributes.None, m.TypeSystem.Boolean));
      loc.Methods.Add(mm);
      Console.WriteLine("+ Location.GetTerrainHeight(bool)");
    }

    // SFS.WorldBase.Planet::GetTerrainHeightAtAngle(double,bool) : double
    var pla = m.GetType("SFS.WorldBase.Planet");
    if (pla != null && !pla.Methods.Any(x => x.Name == "GetTerrainHeightAtAngle" && x.Parameters.Count == 2)) {
      var mm = ExtInst("GetTerrainHeightAtAngle", m.TypeSystem.Double);
      mm.Parameters.Add(new ParameterDefinition("angle", ParameterAttributes.None, m.TypeSystem.Double));
      mm.Parameters.Add(new ParameterDefinition("usePrecise", ParameterAttributes.None, m.TypeSystem.Boolean));
      pla.Methods.Add(mm);
      Console.WriteLine("+ Planet.GetTerrainHeightAtAngle(double,bool)");
    }

    // SFS.Parsers.Json.JsonWrapper IFile 重载
    var jw = m.GetType("SFS.Parsers.Json.JsonWrapper");
    if (jw != null) {
      if (!jw.Methods.Any(x => x.Name == "SaveAsJson" && x.Parameters.Count == 3 && x.Parameters[0].ParameterType.FullName == "IFile")) {
        var mm = ExtStatic("SaveAsJson", m.TypeSystem.Void);
        mm.Parameters.Add(new ParameterDefinition("file", ParameterAttributes.None, IFile));
        mm.Parameters.Add(new ParameterDefinition("data", ParameterAttributes.None, m.TypeSystem.Object));
        mm.Parameters.Add(new ParameterDefinition("pretty", ParameterAttributes.None, m.TypeSystem.Boolean));
        jw.Methods.Add(mm);
        Console.WriteLine("+ JsonWrapper.SaveAsJson(IFile,object,bool)");
      }
      if (!jw.Methods.Any(x => x.Name == "TryLoadJson" && x.Parameters.Count == 2 && x.Parameters[0].ParameterType.FullName == "IFile")) {
        var mm = Extern("TryLoadJson", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, m.TypeSystem.Boolean);
        var gp = new GenericParameter("T", mm);
        mm.GenericParameters.Add(gp);
        mm.Parameters.Add(new ParameterDefinition("file", ParameterAttributes.None, IFile));
        mm.Parameters.Add(new ParameterDefinition("data", ParameterAttributes.Out, new ByReferenceType(gp)));
        jw.Methods.Add(mm);
        Console.WriteLine("+ JsonWrapper.TryLoadJson<T>(IFile,out T)");
      }
    }

    // SFS.WorldBase.WorldReference::worldPersistentPath 字段类型 -> IFolder
    var wr = m.GetType("SFS.WorldBase.WorldReference");
    if (wr != null) {
      var fld = wr.Fields.FirstOrDefault(f => f.Name == "worldPersistentPath");
      if (fld != null) { fld.FieldType = IFolder; Console.WriteLine("~ WorldReference.worldPersistentPath -> IFolder"); }
    }

    desk.Write("refgame/Assembly-CSharp.dll", wp);
    Console.WriteLine("WROTE refgame/Assembly-CSharp.dll");

    // ============ 2. 新建 firstpass 引用程序集 ============
    var fpAsm = AssemblyDefinition.CreateAssembly(
      new AssemblyNameDefinition("Assembly-CSharp-firstpass", new Version(0,0,0,0)),
      "Assembly-CSharp-firstpass", ModuleKind.Dll);
    var fm = fpAsm.MainModule;
    var ifaceAttrs = TypeAttributes.Public | TypeAttributes.Interface | TypeAttributes.Abstract;

    var iso = new TypeDefinition("", "IStorageObject", ifaceAttrs, fm.TypeSystem.Object);
    { var mm = new MethodDefinition("Exists", MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Abstract | MethodAttributes.HideBySig | MethodAttributes.NewSlot, fm.TypeSystem.Boolean); iso.Methods.Add(mm); }
    fm.Types.Add(iso);

    var ifd = new TypeDefinition("", "IFolder", ifaceAttrs, fm.TypeSystem.Object);
    ifd.Interfaces.Add(new InterfaceImplementation(iso));
    fm.Types.Add(ifd);

    var ifile = new TypeDefinition("", "IFile", ifaceAttrs, fm.TypeSystem.Object);
    ifile.Interfaces.Add(new InterfaceImplementation(iso));
    fm.Types.Add(ifile);

    // 用 mscorlib 的 ExtensionAttribute，让 C# 编译器识别 GetFile 为扩展方法
    var extAttrType = fm.ImportReference(typeof(System.Runtime.CompilerServices.ExtensionAttribute));
    var extCtor = new MethodReference(".ctor", fm.TypeSystem.Void, extAttrType) { HasThis = true };

    var fe = new TypeDefinition("", "FolderExtensions", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed, fm.TypeSystem.Object);
    { var mm = ExtStatic("GetFile", ifile);
      mm.Parameters.Add(new ParameterDefinition("folder", ParameterAttributes.None, ifd));
      mm.Parameters.Add(new ParameterDefinition("name", ParameterAttributes.None, fm.TypeSystem.String));
      mm.CustomAttributes.Add(new CustomAttribute(extCtor));
      fe.Methods.Add(mm); }
    fm.Types.Add(fe);

    fpAsm.Write("refgame/Assembly-CSharp-firstpass.dll");
    Console.WriteLine("WROTE refgame/Assembly-CSharp-firstpass.dll");
  }
}
