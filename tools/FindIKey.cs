using System;
using System.Linq;
using Mono.Cecil;

class FindIKey
{
    static void Main(string[] args)
    {
        var asm = AssemblyDefinition.ReadAssembly(args[0]);
        foreach (var t in asm.MainModule.Types)
        {
            foreach (var i in t.Interfaces)
            {
                var name = i.InterfaceType.FullName;
                if (name.Contains("I_Key") || name.Contains("Keybindings"))
                    Console.WriteLine($"{t.FullName} implements {name}");
            }
        }
        Console.WriteLine("--- methods referencing I_Key ---");
        foreach (var t in asm.MainModule.Types)
        {
            foreach (var m in t.Methods)
            {
                if (!m.HasBody) continue;
                foreach (var ins in m.Body.Instructions)
                {
                    var s = ins.Operand?.ToString() ?? "";
                    if (s.Contains("I_Key") && (s.Contains("IsKey") || s.Contains("IsKeyDown") || s.Contains("IsKeyStay")))
                    {
                        Console.WriteLine($"{t.FullName}::{m.Name} -> {s}");
                        break;
                    }
                }
            }
        }
    }
}
