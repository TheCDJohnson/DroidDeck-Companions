using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;

namespace SpireDeck;

/// <summary>
/// Reads the game's objects by member name. Slay the Spire 2 is in Early Access: a member that moved gives null and one
/// line in the log, and the rest of the page keeps working.
/// </summary>
internal static class Game
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    static readonly ConcurrentDictionary<string, byte> Warned = new();
    static readonly Dictionary<string, Type> Types = new();
    static readonly Dictionary<(Type, string), MemberInfo> Members = new();
    static readonly Dictionary<(Type, string), MethodInfo[]> Methods = new();
    static Assembly _game;

    public static void WarnOnce(string key, string message)
    {
        if (Warned.TryAdd(key, 0)) GD.Print("[SpireDeck] " + message);
    }

    /// <summary>A game class by its name without "MegaCrit.Sts2.Core.".</summary>
    public static Type Type(string name)
    {
        if (Types.TryGetValue(name, out var type)) return type;
        _game ??= AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "sts2" && a.GetType("MegaCrit.Sts2.Core.Runs.RunManager") != null);
        type = _game?.GetType("MegaCrit.Sts2.Core." + name);
        if (type == null) WarnOnce("type " + name, "The game has no class " + name + ".");
        return Types[name] = type;
    }

    public static object Static(string type, string member) => Type(type) is { } t ? Read(t, null, member, true) : null;

    /// <summary>Follows "A.B.C" from an object; null as soon as one of them is.</summary>
    public static object Get(object from, string path, bool warn = true)
    {
        foreach (var name in path.Split('.'))
        {
            if (from == null) return null;
            from = Read(from.GetType(), from, name, warn);
        }
        return from;
    }

    static object Read(Type type, object target, string name, bool warn)
    {
        if (!Members.TryGetValue((type, name), out var member))
        {
            for (var t = type; t != null && member == null; t = t.BaseType)
                member = (MemberInfo)t.GetProperties(All).FirstOrDefault(p => p.Name == name && p.CanRead && p.GetIndexParameters().Length == 0) ?? t.GetField(name, All);
            Members[(type, name)] = member;
        }
        if (member == null)
        {
            if (warn) WarnOnce(type.Name + "." + name, $"{type.Name} has no {name}.");
            return null;
        }
        try { return member is PropertyInfo p ? p.GetValue(target) : ((FieldInfo)member).GetValue(target); }
        catch (Exception e)
        {
            if (warn) WarnOnce(type.Name + "." + name, $"Reading {type.Name}.{name} failed: {(e.InnerException ?? e).Message}");
            return null;
        }
    }

    public static object Call(object target, string name, params object[] args) => target == null ? null : Invoke(target.GetType(), target, name, args, out _);
    public static object CallStatic(string type, string name, params object[] args) => Type(type) is { } t ? Invoke(t, null, name, args, out _) : null;

    /// <summary>Calls the first overload that takes these arguments. Parameters left over get their default; out parameters come back in <paramref name="passed"/>.</summary>
    public static object Invoke(Type type, object target, string name, object[] args, out object[] passed, bool wantsOut = false)
    {
        passed = null;
        if (!Methods.TryGetValue((type, name), out var candidates))
        {
            var found = new List<MethodInfo>();
            for (var t = type; t != null; t = t.BaseType) found.AddRange(t.GetMethods(All).Where(m => m.Name == name && !m.IsGenericMethodDefinition));
            Methods[(type, name)] = candidates = found.OrderBy(m => m.GetParameters().Length).ToArray();
        }
        foreach (var method in candidates)
        {
            var ps = method.GetParameters();
            if (ps.Length < args.Length || wantsOut && !ps.Any(p => p.IsOut)) continue;
            bool fits = true;
            for (int i = 0; i < ps.Length && fits; i++)
                fits = i < args.Length ? args[i] == null ? !ps[i].ParameterType.IsValueType : ps[i].ParameterType.IsInstanceOfType(args[i]) : ps[i].IsOut || ps[i].HasDefaultValue;
            if (!fits) continue;
            var full = ps.Select((p, i) => i < args.Length ? args[i] : p.IsOut ? null : p.DefaultValue).ToArray();
            try { var result = method.Invoke(target, full); passed = full; return result; }
            catch (Exception e)
            {
                WarnOnce(type.Name + "." + name + "()", $"{type.Name}.{name}() failed: {(e.InnerException ?? e).Message}");
                return null;
            }
        }
        WarnOnce(type.Name + "." + name + "()", $"{type.Name} has no {name}() taking these {args.Length} arguments.");
        return null;
    }

    public static int Int(object v) { try { return v == null ? 0 : v is Enum ? Convert.ToInt32(v) : (int)Convert.ToDouble(v); } catch { return 0; } }
    public static bool Bool(object v) => v is true;
    public static IEnumerable<object> List(object v) => v is IEnumerable e and not string ? e.Cast<object>().Where(x => x != null).ToList() : Array.Empty<object>();
    public static int Count(object v) => v is ICollection c ? c.Count : List(v).Count();
    public static string Id(object model) => Get(model, "Id.Entry") as string ?? "";

    /// <summary>The text of a string or of the game's localized string, with its [tags] still in.</summary>
    public static string Text(object v) => v switch
    {
        null => "",
        string s => s,
        _ => v.GetType().Name == "LocString" ? Call(v, "GetFormattedText") as string ?? "" : v.ToString(),
    };

    public static bool Alive(object node) => node is GodotObject g && GodotObject.IsInstanceValid(g) && !(node is Node n && n.IsQueuedForDeletion());

    public static bool IsA(object o, string typeName)
    {
        for (var t = o?.GetType(); t != null; t = t.BaseType) if (t.Name == typeName) return true;
        return false;
    }

    public static IEnumerable<Node> Tree(Node root)
    {
        var todo = new Stack<Node>();
        todo.Push(root);
        while (todo.Count > 0)
        {
            var node = todo.Pop();
            yield return node;
            for (int i = node.GetChildCount() - 1; i >= 0; i--) todo.Push(node.GetChild(i));
        }
    }
}
