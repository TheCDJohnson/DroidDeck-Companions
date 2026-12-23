using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;

namespace BonkDeck;

/// <summary>
/// The damage meter. It listens to the game's own "an enemy was damaged" event, the one its items use, so every source
/// counts: weapons, items, thorns and burning. Time stands still while the game is paused or offering upgrades.
/// </summary>
internal static class Meter
{
    public const int Window = 60;

    sealed class Source { public string Name; public double Total; public readonly double[] Second = new double[Window + 1]; }

    static readonly Dictionary<ulong, Source> ByHash = new();
    static double _clock;          // seconds played and not paused, in this run
    static int _second;            // the second being filled
    static bool _running, _listening, _logged;
    static int _damageAt = -1, _sourceAt = -1;
    public static int Kills { get; private set; }

    public static void Reset()
    {
        ByHash.Clear();
        _clock = 0;
        _second = 0;
        Kills = 0;
    }

    /// <summary>Called every frame of a run. Returns true when a full second has been added.</summary>
    public static bool Advance(double seconds, bool running)
    {
        _running = running;
        if (!running) return false;
        _clock += Math.Clamp(seconds, 0, 0.5);   // a long gap is a loading screen, not play
        int now = (int)_clock;
        if (now == _second) return false;
        while (_second < now)
        {
            _second++;
            foreach (var s in ByHash.Values) s.Second[_second % (Window + 1)] = 0;
        }
        return true;
    }

    /// <summary>Averages over the last 60 finished seconds, or the whole run while it is younger than that.</summary>
    public static Dictionary<string, object> Report(Func<string, (string name, string icon)> known)
    {
        int full = Math.Min(Window, _second);
        double Sum(Source s, int seconds)
        {
            double sum = 0;
            for (int i = 1; i <= Math.Min(seconds, full); i++) sum += s.Second[(_second - i) % (Window + 1)];
            return sum;
        }
        var line = new double[full];   // oldest first
        for (int i = 0; i < full; i++)
            foreach (var s in ByHash.Values) line[i] += s.Second[(_second - full + i) % (Window + 1)];

        var sources = new List<object>();
        foreach (var s in ByHash.Values.OrderByDescending(q => Sum(q, Window)).ThenByDescending(q => q.Total))
        {
            var (name, icon) = known(s.Name);
            sources.Add(State.Map(("n", name), ("icon", icon), ("avg", full > 0 ? Sum(s, Window) / full : 0), ("total", s.Total)));
        }
        return State.Map(
            ("secs", full),
            ("avg", full > 0 ? line.Sum() / full : 0),
            ("now", full > 0 ? line.Skip(full - Math.Min(3, full)).Average() : 0),
            ("best", full > 0 ? line.Max() : 0),
            ("total", ByHash.Values.Sum(s => s.Total)),
            ("time", _second),
            ("line", line),
            ("src", sources));
    }

    // ---- the game's events ----

    /// <summary>Safe to call at every stage: it only subscribes when nothing of ours is attached.</summary>
    public static void Listen()
    {
        if (_listening && Game.Static("Enemy", "A_Damage") != null) return;
        _listening = Subscribe("Enemy", "A_Damage", nameof(OnDamage));
        if (_listening) Subscribe("Enemy", "A_EnemyDied", nameof(OnDied));
        else PatchInstead();
        if (!_logged) Plugin.Log.LogInfo(_listening ? "Damage meter: listening to the game's damage event." : "Damage meter: following weapon hits only.");
        _logged = true;
    }

    static bool Subscribe(string type, string name, string handler)
    {
        try
        {
            var property = Game.Type(type)?.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            var action = property?.PropertyType;
            var args = action?.GetGenericArguments();
            if (args == null || args.Length is < 1 or > 3) throw new MissingMemberException($"no event {type}.{name}");

            var method = typeof(Meter).GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
                .First(m => m.Name == handler && m.GetGenericArguments().Length == args.Length).MakeGenericMethod(args);
            var managed = Delegate.CreateDelegate(System.Linq.Expressions.Expression.GetActionType(args), method);
            var native = typeof(DelegateSupport).GetMethod(nameof(DelegateSupport.ConvertDelegate)).MakeGenericMethod(action)
                .Invoke(null, new object[] { managed });
            var current = property.GetValue(null);
            property.SetValue(null, current == null ? native : Combine(action, current, native));
            return true;
        }
        catch (Exception e)
        {
            Game.WarnOnce("event " + name, $"Listening to {type}.{name} failed: {(e.InnerException ?? e).Message}");
            return false;
        }
    }

    static object Combine(Type action, object current, object added)
    {
        for (var t = action; t != null; t = t.BaseType)
            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                var ps = m.GetParameters();
                if (m.Name is "op_Addition" or "Combine" && ps.Length == 2 && ps[0].ParameterType.IsInstanceOfType(current) && ps[1].ParameterType.IsInstanceOfType(added))
                    return Scene.As(m.Invoke(null, new[] { current, added }), action);
            }
        throw new MissingMethodException("no way to add a listener");   // never replace the game's own listeners
    }

    static void PatchInstead()
    {
        try
        {
            var hit = HarmonyLib.AccessTools.Method(Game.Type("Enemy"), "DamageFromPlayerWeapon");
            if (hit == null) return;
            new HarmonyLib.Harmony(Plugin.Id + ".meter").Patch(hit, postfix: new HarmonyLib.HarmonyMethod(typeof(Meter), nameof(AfterHit)));
            _listening = true;
        }
        catch (Exception e) { Game.WarnOnce("patch", "The damage meter found nothing to follow: " + e.Message); }
    }

    static void AfterHit(Il2CppObjectBase __0) => Hit(__0);

    static void OnDamage<TA>(TA a) => Hit(a as object);
    static void OnDamage<TA, TB>(TA a, TB b) => Hit(b as object);
    static void OnDamage<TA, TB, TC>(TA a, TB b, TC c) => Hit(b as object);
    static void OnDied<TA>(TA a) => Kills++;
    static void OnDied<TA, TB>(TA a, TB b) => Kills++;
    static void OnDied<TA, TB, TC>(TA a, TB b, TC c) => Kills++;

    // Hundreds of hits a second late in a run, so the two values are read straight from memory without making strings.
    static void Hit(object container)
    {
        try
        {
            if (container is not Il2CppObjectBase dc) return;
            var at = dc.Pointer;
            if (at == IntPtr.Zero) return;
            if (_damageAt < 0)
            {
                var type = IL2CPP.il2cpp_object_get_class(at);
                var damageField = IL2CPP.GetIl2CppField(type, "damage");
                var sourceField = IL2CPP.GetIl2CppField(type, "damageSource");
                if (damageField == IntPtr.Zero || sourceField == IntPtr.Zero) throw new MissingFieldException("damage container");
                _sourceAt = (int)IL2CPP.il2cpp_field_get_offset(sourceField);
                _damageAt = (int)IL2CPP.il2cpp_field_get_offset(damageField);
            }
            float damage = BitConverter.Int32BitsToSingle(Marshal.ReadInt32(at, _damageAt));
            if (!(damage > 0) || float.IsInfinity(damage)) return;

            var text = Marshal.ReadIntPtr(at, _sourceAt);
            int length = text == IntPtr.Zero ? 0 : Math.Min(Marshal.ReadInt32(text, 2 * IntPtr.Size), 64);
            int chars = 2 * IntPtr.Size + 4;
            ulong hash = 14695981039346656037;
            for (int i = 0; i < length; i++) hash = (hash ^ (ushort)Marshal.ReadInt16(text, chars + 2 * i)) * 1099511628211;
            if (!ByHash.TryGetValue(hash, out var source))
                ByHash[hash] = source = new Source { Name = length == 0 ? "" : Marshal.PtrToStringUni(text + chars, length) };
            source.Total += damage;
            source.Second[_second % (Window + 1)] += damage;
        }
        catch (Exception e) { Game.WarnOnce("hit", "Reading a hit failed: " + e.Message); }
    }
}
