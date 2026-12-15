using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

// 从原始 il2cpp-interop UnityEngine 程序集把枚举字面常量值补回 desktoprefs 桩：
// make_desktoprefs.cs 在 sanitize 时清空了常量（field.Constant），导致 KeyCode.Y 等
// 编译期枚举引用报 CS0117。此工具按 (类型全名, 字段名) 匹配，逐字段复制 Constant。
class RestoreEnumConstants {
  static int Main(string[] a) {
    if (a.Length < 2) {
      Console.Error.WriteLine("usage: restore_enum_constants.exe <src_interop.dll> <dest_stub.dll>");
      return 1;
    }
    string srcPath = Path.GetFullPath(a[0]);
    string dstPath = Path.GetFullPath(a[1]);

    // Cecil 写 Constant 需要 Resolve 枚举类型；把 src/dst 所在目录都给 resolver。
    var resolver = new DefaultAssemblyResolver();
    resolver.AddSearchDirectory(Path.GetDirectoryName(srcPath));
    resolver.AddSearchDirectory(Path.GetDirectoryName(dstPath));
    var rp = new ReaderParameters { AssemblyResolver = resolver, ReadWrite = false, ReadSymbols = false };

    var src = AssemblyDefinition.ReadAssembly(srcPath, rp);
    var enumFields = new Dictionary<string, Dictionary<string, object>>();
    foreach (var t in src.MainModule.Types) {
      if (!t.IsEnum) continue;
      var map = new Dictionary<string, object>();
      foreach (var f in t.Fields) {
        if (f.Name == "value__" || !f.HasConstant) continue;
        map[f.Name] = f.Constant;
      }
      if (map.Count > 0) enumFields[t.FullName] = map;
    }

    // 在独立临时目录里读写目标，避免 resolver 与 ReadWrite 打开同一文件冲突。
    string tmpDir = Path.Combine(Path.GetTempPath(), "enumrestore_" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tmpDir);
    string tmpPath = Path.Combine(tmpDir, Path.GetFileName(dstPath));
    File.Copy(dstPath, tmpPath, true);
    var resolver2 = new DefaultAssemblyResolver();
    resolver2.AddSearchDirectory(tmpDir);
    var dst = AssemblyDefinition.ReadAssembly(tmpPath,
      new ReaderParameters { AssemblyResolver = resolver2, ReadWrite = true, ReadSymbols = false });

    int restored = 0, typesTouched = 0;
    foreach (var t in dst.MainModule.Types) {
      Dictionary<string, object> map;
      if (!enumFields.TryGetValue(t.FullName, out map)) continue;
      bool touched = false;
      foreach (var f in t.Fields) {
        object val;
        if (f.Name == "value__" || !map.TryGetValue(f.Name, out val)) continue;
        f.Constant = ConvertConstant(val, f.FieldType);
        restored++; touched = true;
      }
      if (touched) typesTouched++;
    }
    dst.Write();
    dst.Dispose();
    File.Copy(tmpPath, dstPath, true);
    Directory.Delete(tmpDir, true);
    Console.WriteLine("restored {0} constants across {1} enums in {2}", restored, typesTouched, dstPath);
    return 0;
  }

  // 原始 interop 枚举常量底层可能是 int/long/uint 等，统一转成 int 以匹配 stub 的 value__ 类型。
  static object ConvertConstant(object val, TypeReference fieldType) {
    if (val is int) return val;
    try { return Convert.ToInt32(val); } catch { return val; }
  }
}
