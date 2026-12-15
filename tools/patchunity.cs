using System; using System.Linq; using Mono.Cecil;
class P { static void Main(string[] a){
  var resolver=new DefaultAssemblyResolver();
  foreach(var d in new[]{"desktoprefs","modruntime","refgame"}) resolver.AddSearchDirectory(System.IO.Path.GetFullPath(d));
  var rp=new ReaderParameters{ReadingMode=ReadingMode.Immediate,AssemblyResolver=resolver};
  // 1) AnimationModule: 补 Animator.SetInteger(string,int) / SetBool(string,bool)
  var an=AssemblyDefinition.ReadAssembly("desktoprefs/UnityEngine.AnimationModule.dll",rp);
  var am=an.MainModule; var ani=am.GetType("UnityEngine.Animator");
  foreach(var sig in new[]{"SetInteger","SetBool"}){
    bool has=ani.Methods.Any(x=>x.Name==sig && x.Parameters.Count==2 && x.Parameters[0].ParameterType.MetadataType==MetadataType.String);
    if(!has){ var mm=new MethodDefinition(sig,MethodAttributes.Public|MethodAttributes.HideBySig,am.TypeSystem.Void);
      mm.Parameters.Add(new ParameterDefinition("name",ParameterAttributes.None,am.TypeSystem.String));
      mm.Parameters.Add(new ParameterDefinition("value",ParameterAttributes.None,sig=="SetInteger"?am.TypeSystem.Int32:am.TypeSystem.Boolean));
      ani.Methods.Add(mm); Console.WriteLine("+ Animator."+sig+"(string,...)"); }
  }
  an.Write("refgame/UnityEngine.AnimationModule.dll");
  // 2) Physics2DModule: Collision2D.contacts 返回 ContactPoint2D[]
  var pn=AssemblyDefinition.ReadAssembly("desktoprefs/UnityEngine.Physics2DModule.dll",rp);
  var pm=pn.MainModule; var col=pm.GetType("UnityEngine.Collision2D");
  var cp=pm.GetType("UnityEngine.ContactPoint2D");
  var arr=new ArrayType(cp);
  foreach(var p in col.Properties.Where(p=>p.Name=="contacts")) { p.PropertyType=arr; Console.WriteLine("~ Collision2D.contacts -> ContactPoint2D[]"); }
  // 同时修正 getter 返回类型
  foreach(var mm in col.Methods.Where(m=>m.Name=="get_contacts")) mm.ReturnType=arr;
  pn.Write("refgame/UnityEngine.Physics2DModule.dll");
}}
