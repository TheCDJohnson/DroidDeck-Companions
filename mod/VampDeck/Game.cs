using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace VampDeck;

/// <summary>
/// Reads the game's classes by name. The mod is built without any game files, and a game update that renames one
/// member blanks one number on the page instead of stopping the mod. Every missing name is logged once.
/// </summary>
internal static class Game
{
    const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    static Dictionary<string, Type> _byName;
    static readonly Dictionary<string, Type> Types = new();
    static readonly Dictionary<(Type, string), MemberInfo> Members = new();
    static readonly Dictionary<(Type, string, int), MethodInfo> Methods = new();
    static readonly HashSet<string> Warned = new();

    public static void WarnOnce(string key, string text)
    {
        if (Warned.Add(key)) Plugin.Log.LogWarning(text);
    }

    // Asking for a class by its full name loads just that one; the search through the whole game is the second choice.
    static readonly string[] Spaces = { "VampireSurvivors.Framework", "VampireSurvivors.UI", "VampireSurvivors", "VampireSurvivors.Graphics",
        "VampireSurvivors.Objects.Items", "VampireSurvivors.Objects.Pickups", "VampireSurvivors.Objects", "VampireSurvivors.Data" };

    static Assembly _game;
    static Assembly Assembly_() => _game ??= Assembly.Load("VampireSurvivors.Runtime");

    /// <summary>Finds a game class by its short name, whichever namespace it lives in.</summary>
    public static Type Type(string name)
    {
        if (Types.TryGetValue(name, out var hit)) return hit;
        Type found = null;
        foreach (var space in Spaces)
        {
            try { found = Assembly_().GetType(space + "." + name, false); } catch (TypeLoadException) { }
            if (found != null) return Types[name] = found;
        }
        if (_byName == null)
        {
            Type[] list;
            try { list = Assembly_().GetTypes(); }
            catch (ReflectionTypeLoadException e) { list = e.Types; }   // some classes need libraries this setup leaves out
            var index = new Dictionary<string, Type>();
            foreach (var t in list) if (t != null && !t.IsNested) index.TryAdd(t.Name, t);
            _byName = index;
        }
        if (!_byName.TryGetValue(name, out found)) WarnOnce("type " + name, "The game has no class " + name + ".");
        return Types[name] = found;
    }

    /// <summary>A static field or property, or null once the Unity object in it has been destroyed.</summary>
    public static object Static(string type, string name)
    {
        var t = Type(type);
        return t == null ? null : Alive(Read(t, null, name, true));
    }

    public static object Alive(object value) => value is UnityEngine.Object u && !u ? null : value;

    /// <summary>Like Get, for members only some classes have: a missing one is not worth a line in the log.</summary>
    public static object Try(object target, string name) => target == null ? null : Read(target.GetType(), target, name, false);

    public static object Get(object target, string name) => target == null ? null : Read(target.GetType(), target, name, true);

    static object Read(Type type, object target, string name, bool warn)
    {
        var key = (type, name);
        if (!Members.TryGetValue(key, out var member))
        {
            for (var t = type; t != null && member == null; t = t.BaseType)
                member = (MemberInfo)t.GetProperties(Declared).FirstOrDefault(p => p.Name == name && p.GetIndexParameters().Length == 0)
                         ?? t.GetFields(Declared).FirstOrDefault(f => f.Name == name);
            Members[key] = member;
            if (member == null && warn) WarnOnce(type.Name + "." + name, $"The game has no {type.Name}.{name}.");
        }
        try
        {
            return member switch
            {
                PropertyInfo p => p.GetValue(target),
                FieldInfo f => f.GetValue(target),
                _ => null,
            };
        }
        catch (Exception e)
        {
            WarnOnce("read " + type.Name + "." + name, $"Reading {type.Name}.{name} failed: {(e.InnerException ?? e).Message}");
            return null;
        }
    }

    public static object Call(object target, string name, params object[] args) =>
        target == null ? null : Invoke(target.GetType(), target, name, args);

    public static object CallStatic(string type, string name, params object[] args)
    {
        var t = Type(type);
        return t == null ? null : Invoke(t, null, name, args);
    }

    static object Invoke(Type type, object target, string name, object[] args)
    {
        var key = (type, name, args.Length);
        if (!Methods.TryGetValue(key, out var method))
        {
            // The shortest overload whose first parameters take these arguments; the rest must have defaults.
            for (var t = type; t != null && method == null; t = t.BaseType)
                method = t.GetMethods(Declared)
                    .Where(m => m.Name == name && !m.IsGenericMethodDefinition && Fits(m.GetParameters(), args))
                    .OrderBy(m => m.GetParameters().Length).FirstOrDefault();
            Methods[key] = method;
            if (method == null) WarnOnce(type.Name + "." + name + "()", $"The game has no usable {type.Name}.{name}().");
        }
        if (method == null) return null;
        try
        {
            var full = method.GetParameters().Select((p, i) => i < args.Length ? args[i] : p.DefaultValue).ToArray();
            return method.Invoke(target, full);
        }
        catch (Exception e)
        {
            WarnOnce("call " + type.Name + "." + name, $"Calling {type.Name}.{name}() failed: {(e.InnerException ?? e).Message}");
            return null;
        }
    }

    static bool Fits(ParameterInfo[] ps, object[] args)
    {
        if (ps.Length < args.Length) return false;
        for (int i = 0; i < ps.Length; i++)
        {
            if (i >= args.Length) { if (!ps[i].HasDefaultValue) return false; }
            else if (args[i] != null && !ps[i].ParameterType.IsInstanceOfType(args[i])) return false;
        }
        return true;
    }

    /// <summary>Walks an IL2CPP array or List, neither of which is reliably a .NET IEnumerable. Null entries are kept.</summary>
    public static IEnumerable<object> Each(object list)
    {
        if (list == null) yield break;
        if (list is IEnumerable plain)
        {
            foreach (var e in plain) yield return e;
            yield break;
        }
        int n = Int(Get(list, "Count"));
        for (int i = 0; i < n; i++) yield return Call(list, "get_Item", i);
    }

    public static int Int(object v) => (int)Math.Clamp(Long(v), int.MinValue, int.MaxValue);

    public static long Long(object v)
    {
        try
        {
            return v switch
            {
                null => 0,
                float f => float.IsFinite(f) ? (long)f : 0,
                double d => double.IsFinite(d) ? (long)d : 0,
                _ => Convert.ToInt64(v),
            };
        }
        catch { return 0; }
    }

    public static float Float(object v)
    {
        try { return v == null ? 0f : Convert.ToSingle(v); }
        catch { return 0f; }
    }

    /// <summary>The first of these members that this game version has and that holds something.</summary>
    public static object First(object target, params string[] names)
    {
        foreach (var name in names) if (Alive(Try(target, name)) is object hit) return hit;
        if (target != null) WarnOnce(target.GetType().Name + " " + names[0], $"The game has nothing in {target.GetType().Name}.{string.Join("/", names)}.");
        return null;
    }

    /// <summary>A number the game wraps in a class of its own (EggFloat), or a plain one.</summary>
    public static float Stat(object v) => v is null or float or double or int ? Float(v) : Float(Call(v, "GetValue"));

    public static IntPtr Key(object o) => o is Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase b ? b.Pointer : IntPtr.Zero;

    /// <summary>Where a component stands. The game is flat: x to the right, y up.</summary>
    public static (float x, float y)? Place(object component)
    {
        var at = Get(Get(component, "transform"), "position");
        return at == null ? null : (Float(Get(at, "x")), Float(Get(at, "y")));
    }

    public static bool Bool(object v) => v is bool b && b;
}
