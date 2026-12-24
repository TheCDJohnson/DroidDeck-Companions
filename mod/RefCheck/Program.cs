// RefCheck <mod.dll> <folder of game DLLs>...: every game class, field and method the mod uses must exist in that game build.
using System; using System.IO; using System.Linq; using System.Collections.Generic;
using Mono.Cecil;

var resolver = new DefaultAssemblyResolver();
foreach (var folder in args.Skip(1)) resolver.AddSearchDirectory(folder);
var mod = ModuleDefinition.ReadModule(args[0], new ReaderParameters { AssemblyResolver = resolver });
string[] game = { "Assembly-CSharp", "PlayMaker" };
bool Ours(TypeReference t) { while (t is TypeSpecification s && t is not GenericInstanceType) t = s.ElementType; return game.Any(g => t.GetElementType().Scope?.Name.StartsWith(g) == true); }
int seen = 0, missing = 0;
void Check(string what, Func<object> find)
{
    seen++;
    object found = null; string why = "";
    try { found = find(); } catch (Exception e) { why = " (" + e.Message + ")"; }
    if (found != null) return;
    missing++; Console.WriteLine("::error::missing: " + what + why);
}
foreach (var t in mod.GetTypeReferences().Where(Ours)) Check(t.FullName, () => t.Resolve());
foreach (var m in mod.GetMemberReferences().Where(m => Ours(m.DeclaringType))) Check(m.FullName, () => m is FieldReference f ? f.Resolve() : m is MethodReference r ? r.Resolve() : m);
Console.WriteLine($"{Path.GetFileName(args[0])}: {seen} game names checked, {missing} missing");
return missing == 0 ? 0 : 1;
