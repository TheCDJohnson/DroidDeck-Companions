// Prints the members of the game classes the mods use: Names <folder of reference DLLs> <class>...
using System; using System.IO; using System.Linq; using System.Collections.Generic;
using Mono.Cecil;
foreach (var file in Directory.GetFiles(args[0], "*.dll"))
{
    ModuleDefinition module;
    try { module = ModuleDefinition.ReadModule(file); } catch (BadImageFormatException) { continue; }
    foreach (var type in module.GetTypes().Where(t => args.Skip(1).Contains(t.FullName) || args.Skip(1).Contains(t.Name)))
    {
        Console.WriteLine($"@@ {Path.GetFileName(file)} {type.FullName} : {type.BaseType?.Name}");
        if (type.IsEnum) { Console.WriteLine("  " + string.Join(",", type.Fields.Where(f => f.IsStatic).Select(f => f.Name + "=" + f.Constant))); continue; }
        foreach (var f in type.Fields) Console.WriteLine($"  F {(f.IsStatic ? "static " : "")}{f.FieldType.Name} {f.Name}");
        foreach (var p in type.Properties) Console.WriteLine($"  P {p.PropertyType.Name} {p.Name}");
        foreach (var m in type.Methods.Where(m => !m.IsGetter && !m.IsSetter && !m.IsConstructor)) Console.WriteLine($"  M {(m.IsStatic ? "static " : "")}{m.ReturnType.Name} {m.Name}({string.Join(", ", m.Parameters.Select(p => p.ParameterType.Name + " " + p.Name))})");
    }
}
