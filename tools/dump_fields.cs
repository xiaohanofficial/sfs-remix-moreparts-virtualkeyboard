using System;using System.Linq;using Mono.Cecil;
class DumpFields{static void Main(string[] a){var asm=AssemblyDefinition.ReadAssembly(a[0]);
var t=asm.MainModule.Types.First(x=>x.FullName=="MorePartsMod.Parts.RotorModule");
foreach(var f in t.Fields) Console.WriteLine(f.FullName);
foreach(var m in t.Methods) Console.WriteLine(m.Name+" "+(m.HasBody?m.Body.Instructions.Count+" ins":"no body"));}}
