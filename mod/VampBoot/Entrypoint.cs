using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace Doorstop;

/// <summary>
/// Starts BepInEx, after one change: Parallel loops run on one thread. On a handheld the first launch froze at "Writing
/// assemblies...", the first step BepInEx runs on several threads at once, and BepInEx has no setting for it.
/// Doorstop looks for this class and method by name.
/// </summary>
public static class Entrypoint
{
    public static void Start()
    {
        string note;
        try { note = OneThread() ? "Parallel loops run on one thread." : "This .NET has no shared Parallel options; nothing changed."; }
        catch (Exception e) { note = "Nothing changed: " + e; }
        try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "BepInEx", "VampBoot.log"), note + Environment.NewLine); }
        catch { /* only a note */ }
        Console.WriteLine("[VampBoot] " + note);

        LoaderStart(Assembly.Load("BepInEx.Unity.IL2CPP")).Invoke(null, null);
    }

    public static MethodInfo LoaderStart(Assembly loader) =>
        loader.GetType("Doorstop.Entrypoint", true).GetMethod("Start", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

    /// <summary>Parallel calls made without options share one options object; this limits that object.</summary>
    public static bool OneThread()
    {
        var shared = typeof(Parallel).GetFields(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.FieldType == typeof(ParallelOptions)).Select(f => (ParallelOptions)f.GetValue(null)).Where(o => o != null).ToList();
        foreach (var options in shared) options.MaxDegreeOfParallelism = 1;
        return shared.Count > 0;
    }
}
