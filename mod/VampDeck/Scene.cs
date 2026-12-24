using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes;

namespace VampDeck;

/// <summary>
/// Finding things in the scene. A game only carries the Unity functions it uses and the package leaves the rest out, so
/// each lookup tries the ways this game may have kept, and answers "nothing" instead of failing.
/// </summary>
internal static class Scene
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
    static readonly Assembly Core = typeof(UnityEngine.Object).Assembly;
    static readonly Dictionary<string, List<MethodInfo>> Found = new();
    static readonly Dictionary<Type, object> NativeTypes = new();

    public static Type Type(string name, string assembly = null)
    {
        try { return (assembly == null ? Core : Assembly.Load(assembly)).GetType(name); }
        catch { return null; }
    }

    /// <summary>The same object seen as another class. Unity's lookups hand everything back as its base class.</summary>
    public static object As(object obj, Type type)
    {
        if (obj is not Il2CppObjectBase o || type == null) return null;
        return type.IsInstanceOfType(obj) ? obj : Activator.CreateInstance(type, o.Pointer);
    }

    static readonly Dictionary<Type, MethodInfo> Casts = new();

    /// <summary>The object as this class if it really is one, else null. As() trusts the caller; this asks the game.</summary>
    public static object Cast(object obj, Type type)
    {
        if (obj is not Il2CppObjectBase || type == null) return null;
        if (type.IsInstanceOfType(obj)) return obj;
        if (!Casts.TryGetValue(type, out var cast))
            Casts[type] = cast = typeof(Il2CppObjectBase).GetMethod("TryCast", System.Type.EmptyTypes)?.MakeGenericMethod(type);
        try { return cast?.Invoke(obj, null); } catch { return null; }
    }

    /// <summary>Adds a component to an object of our own.</summary>
    public static object Add(object gameObject, Type type)
    {
        var native = type == null ? null : Native(type);
        return native == null ? null : As(Run(gameObject.GetType(), gameObject, "AddComponent", native), type);
    }

    /// <summary>The picture a thing in the world is drawn with: its own sprite, or that of a part just below it.</summary>
    public static object SpriteOf(object component)
    {
        var type = Type("UnityEngine.SpriteRenderer");
        var go = Game.Get(component, "gameObject");
        var own = Game.Alive(Game.Try(Component(go, type), "sprite"));
        if (own != null) return own;
        var transform = Game.Get(component, "transform");
        int n = Math.Min(Game.Int(Game.Get(transform, "childCount")), 6);
        for (int i = 0; i < n; i++)
            if (Game.Alive(Game.Try(Component(Game.Get(Game.Call(transform, "GetChild", i), "gameObject"), type), "sprite")) is object s) return s;
        return null;
    }

    /// <summary>The page of this class that is open on screen, or null.</summary>
    public static object Open(string page)
    {
        foreach (var p in FindAll(Game.Type(page))) return p;
        return null;
    }

    /// <summary>Every live component of a class; hidden ones too when asked.</summary>
    public static List<object> FindAll(Type type, bool hidden = false)
    {
        var list = new List<object>();
        if (type == null) return list;
        var native = Native(type);
        object got = null;
        if (native != null)
        {
            got = Run(typeof(UnityEngine.Object), null, "FindObjectsOfType", native, hidden);
            got ??= hidden ? null : Run(typeof(UnityEngine.Object), null, "FindObjectsOfType", native);
            got ??= Run(Type("UnityEngine.Resources"), null, "FindObjectsOfTypeAll", native);
        }
        got ??= RunGeneric(typeof(UnityEngine.Object), null, "FindObjectsOfType", type);
        if (got == null) Game.WarnOnce("find", "This game has no usable way to list objects; the map will have no markers.");
        foreach (var o in Game.Each(got))
        {
            var item = Game.Alive(As(o, type));
            if (item == null) continue;
            // Resources also returns prefabs, which are not in the scene.
            if (hidden || Game.Bool(Game.Get(Game.Get(item, "gameObject"), "activeInHierarchy"))) list.Add(item);
        }
        return list;
    }

    public static object Find(string path)
    {
        var type = Type("UnityEngine.GameObject");
        return type == null ? null : Game.Alive(Run(type, null, "Find", path));
    }

    public static object Component(object gameObject, Type type)
    {
        if (gameObject == null || type == null) return null;
        var native = Native(type);
        var got = native == null ? null : Run(gameObject.GetType(), gameObject, "GetComponent", native);
        got ??= RunGeneric(gameObject.GetType(), gameObject, "GetComponent", type);
        return Game.Alive(As(got, type));
    }

    /// <summary>The first object below a transform whose name starts like this, at most a few levels down.</summary>
    public static object Child(object transform, string name, int depth = 3)
    {
        if (transform == null || depth == 0) return null;
        int n = Math.Min(Game.Int(Game.Get(transform, "childCount")), 40);
        var next = new List<object>();
        for (int i = 0; i < n; i++)
        {
            var child = Game.Call(transform, "GetChild", i);
            if (child == null) continue;
            if ((Game.Get(child, "name") as string)?.StartsWith(name) == true) return Game.Get(child, "gameObject");
            next.Add(child);
        }
        foreach (var child in next) if (Child(child, name, depth - 1) is object hit) return hit;
        return null;
    }

    static object Native(Type type)
    {
        if (NativeTypes.TryGetValue(type, out var hit)) return hit;
        object native = null;
        try
        {
            var from = typeof(Il2CppObjectBase).Assembly.GetType("Il2CppInterop.Runtime.Il2CppType")
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(m => m.Name == "From" && !m.IsGenericMethodDefinition && m.GetParameters()[0].ParameterType == typeof(Type))
                .OrderBy(m => m.GetParameters().Length).First();
            native = from.Invoke(null, from.GetParameters().Select((p, i) => i == 0 ? type : (object)false).ToArray());
        }
        catch (Exception e) { Game.WarnOnce("native " + type.Name, $"No native type for {type.Name}: {(e.InnerException ?? e).Message}"); }
        return NativeTypes[type] = native;
    }

    static object Run(Type type, object target, string name, params object[] args) => Try(type, target, name, null, args);
    static object RunGeneric(Type type, object target, string name, Type of) => Try(type, target, name, of, Array.Empty<object>());

    static object Try(Type type, object target, string name, Type of, object[] args)
    {
        if (type == null) return null;
        var key = $"{type.Name}.{name}<{of?.FullName}>/{args.Length}";
        if (!Found.TryGetValue(key, out var methods))
        {
            methods = new List<MethodInfo>();
            for (var t = type; t != null; t = t.BaseType)
                foreach (var m in t.GetMethods(All))
                {
                    if (m.Name != name || m.IsGenericMethodDefinition != (of != null)) continue;
                    var ps = m.GetParameters();
                    if (ps.Length != args.Length || ps.Where((p, i) => !p.ParameterType.IsInstanceOfType(args[i])).Any()) continue;
                    try { methods.Add(of == null ? m : m.MakeGenericMethod(of)); } catch { }
                }
            Found[key] = methods;
        }
        for (int i = methods.Count - 1; i >= 0; i--)
        {
            try { return methods[i].Invoke(target, args); }
            catch (Exception e)
            {
                Game.WarnOnce(key, $"Unity's {name} does not work here: {(e.InnerException ?? e).Message}");
                methods.RemoveAt(i);   // it will not work next time either
            }
        }
        return null;
    }
}
