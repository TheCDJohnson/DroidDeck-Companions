using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace PitDeck;

/// <summary>
/// Reads the game's classes by name. The mod is built without any game files, and a game update that renames one
/// member blanks one number on the page instead of stopping the mod. Every missing name is logged once.
/// </summary>
internal static class Game
{
    const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    static Assembly _assembly;
    static readonly Dictionary<string, Type> Types = new();
    static readonly Dictionary<(Type, string), MemberInfo> Members = new();
    static readonly Dictionary<(Type, string, int), MethodInfo> Methods = new();
    static readonly HashSet<string> Warned = new();

    public static void WarnOnce(string key, string text)
    {
        if (Warned.Add(key)) Plugin.Log.LogWarning(text);
    }

    public static Type Type(string name)
    {
        if (Types.TryGetValue(name, out var hit)) return hit;
        Type found = null;
        try
        {
            _assembly ??= Assembly.Load("Assembly-CSharp");
            found = _assembly.GetType(name);
            // I2.Loc and other plugins can sit in Assembly-CSharp-firstpass.
            if (found == null)
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                    if (a.GetName().Name.StartsWith("Assembly-CSharp") && (found = a.GetType(name)) != null) break;
            if (found == null) found = Assembly.Load("Assembly-CSharp-firstpass").GetType(name);
        }
        catch { }
        if (found == null) WarnOnce("type " + name, "The game has no class " + name + " any more.");
        return Types[name] = found;
    }

    /// <summary>The game's singletons are all reached as Class.I.</summary>
    public static object I(string name)
    {
        var type = Type(name);
        if (type == null) return null;
        var value = Read(type, null, "I");
        return value is UnityEngine.Object u && !u ? null : value;   // a destroyed Unity object still has a wrapper
    }

    public static object Get(object target, string name) => target == null ? null : Read(target.GetType(), target, name);

    static object Read(Type type, object target, string name)
    {
        var key = (type, name);
        if (!Members.TryGetValue(key, out var member))
        {
            for (var t = type; t != null && member == null; t = t.BaseType)
                member = (MemberInfo)t.GetProperties(Declared).FirstOrDefault(p => p.Name == name && p.GetIndexParameters().Length == 0)
                         ?? t.GetFields(Declared).FirstOrDefault(f => f.Name == name);
            Members[key] = member;
            if (member == null) WarnOnce(type.Name + "." + name, $"The game has no {type.Name}.{name} any more.");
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
            if (method == null) WarnOnce(type.Name + "." + name + "()", $"The game has no usable {type.Name}.{name}() any more.");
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

    public static object At(object list, int index)
    {
        if (list == null || index < 0) return null;
        int i = 0;
        foreach (var e in Each(list)) if (i++ == index) return e;
        return null;
    }

    public static int Int(object v) => (int)Math.Clamp(Long(v), int.MinValue, int.MaxValue);

    public static long Long(object v)
    {
        try
        {
            return v switch
            {
                null => 0,
                float f => float.IsFinite(f) ? (long)Math.Ceiling(f) : 0,
                double d => double.IsFinite(d) ? (long)Math.Ceiling(d) : 0,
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

    public static bool Bool(object v) => v is bool b && b;
}
