using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace DeckCore;

/// <summary>Fields, properties and types whose name or home differs between versions of a game.</summary>
internal static class Peek
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
    static readonly Dictionary<string, MemberInfo> Found = new Dictionary<string, MemberInfo>();

    public static object Get(object from, string name)
    {
        if (from == null) return null;
        var type = from as Type ?? from.GetType();
        var key = type.FullName + "." + name;
        if (!Found.TryGetValue(key, out var member))
        {
            for (var t = type; t != null && member == null; t = t.BaseType) member = (MemberInfo)t.GetField(name, All) ?? t.GetProperty(name, All);
            Found[key] = member;
            if (member == null) Deck.Warn(key, "This game version has no " + key + ".");
        }
        var target = from is Type ? null : from;
        return member is FieldInfo f ? f.GetValue(target) : member is PropertyInfo p ? p.GetValue(target, null) : null;
    }

    public static float Float(object from, string name) => Get(from, name) is object v ? Convert.ToSingle(v) : 0f;

    /// <summary>The first of these types that exists in the game.</summary>
    public static Type Type(params string[] names)
    {
        foreach (var name in names)
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetType(name, false) is Type t) return t;
        return null;
    }

    public static MethodInfo Method(Type type, string name, params Type[] args) =>
        type?.GetMethods(All & ~BindingFlags.DeclaredOnly).FirstOrDefault(m => m.Name == name && m.GetParameters().Select(p => p.ParameterType).SequenceEqual(args));
}
