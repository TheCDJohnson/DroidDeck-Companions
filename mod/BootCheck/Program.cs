// Run by the build, on the .NET version BepInEx ships: does BonkBoot really hold Parallel loops to one thread, and does
// the pinned BepInEx still have the entry point it hands over to?
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

int Threads()
{
    var seen = new ConcurrentDictionary<int, bool>();
    Parallel.ForEach(Enumerable.Range(0, 200).Where(i => i >= 0), i => { seen[Environment.CurrentManagedThreadId] = true; Thread.Sleep(2); });
    return seen.Count;
}

Console.WriteLine($".NET {Environment.Version}");
int before = Threads();
bool changed = Doorstop.Entrypoint.OneThread();
int after = Threads();
Console.WriteLine($"threads before: {before}, after: {after}");

var core = Path.GetFullPath(args[0]);
AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
{
    var file = Path.Combine(core, new AssemblyName(e.Name).Name + ".dll");
    return File.Exists(file) ? Assembly.LoadFrom(file) : null;
};
var start = Doorstop.Entrypoint.LoaderStart(Assembly.LoadFrom(Path.Combine(core, "BepInEx.Unity.IL2CPP.dll")));
Console.WriteLine($"hands over to: {start}");
return changed && before > 1 && after == 1 && start != null && start.GetParameters().Length == 0 ? 0 : 1;
