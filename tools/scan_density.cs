using System;using System.Linq;using Mono.Cecil;using Mono.Cecil.Cil;
class ScanDensity{static int Main(string[] a){
 var asm=AssemblyDefinition.ReadAssembly(a[0]);
 foreach(var t in asm.MainModule.Types) foreach(var m in t.Methods){
  if(!m.HasBody)continue;
  foreach(var i in m.Body.Instructions){var mr=i.Operand as MemberReference;
   if(mr!=null && (mr.Name.IndexOf("Density",StringComparison.OrdinalIgnoreCase)>=0 || mr.Name.IndexOf("atmosphere",StringComparison.OrdinalIgnoreCase)>=0)){
    Console.WriteLine(t.FullName+"::"+m.Name+"  "+i.OpCode.Name+" "+mr.FullName);break;}}
 }
 return 0;}}
