using System;
using System.Collections.Generic;
using System.Linq;

namespace VampDeck;

/// <summary>
/// What is lying around: chests, items, relics, food and coins, wherever they are on the stage, and living bosses.
/// Experience gems are left out, as on the game's own map.
/// </summary>
internal static class Drops
{
    sealed class Thing { public object Obj; public string Kind, Weapon, Icon; }

    static readonly Dictionary<IntPtr, Thing> Things = new();
    static readonly HashSet<IntPtr> Gems = new();
    static double _nextScan;

    public static void Reset() { Things.Clear(); Gems.Clear(); _nextScan = 0; }

    public static List<object> Read(object manager, double now)
    {
        foreach (var p in Game.Each(Game.Try(manager, "StagePickups"))) Note(p, null);   // what the stage started with
        foreach (var c in Scene.FindAll(Game.Type("TreasureChest"))) Note(c, "CHEST");
        if (now >= _nextScan)
        {
            _nextScan = now + 3;   // this looks through the whole scene
            Gems.Clear();          // the game reuses its objects, so a gem's place may hold something else by now
            foreach (var p in Scene.FindAll(Game.Type("Pickup"))) Note(p, null);
        }

        var list = new List<object>();
        foreach (var (key, t) in Things.ToList())
        {
            if (Game.Alive(t.Obj) == null || !Game.Bool(Game.Get(Game.Get(t.Obj, "gameObject"), "activeInHierarchy"))) { Things.Remove(key); continue; }
            if (Game.Place(t.Obj) is not (float x, float y)) continue;
            list.Add(State.Map(("k", t.Kind), ("w", t.Weapon), ("i", t.Icon), ("x", MathF.Round(x, 1)), ("y", MathF.Round(y, 1))));
        }
        return list.Take(200).Concat(Bosses(manager)).ToList();
    }

    static void Note(object thing, string kind)
    {
        var key = Game.Key(thing);
        if (key == IntPtr.Zero || Things.ContainsKey(key) || Gems.Contains(key) || Game.Alive(thing) == null) return;
        kind ??= (Game.Try(thing, "PickupType") ?? Game.Try(thing, "_pickupType") ?? Game.Try(thing, "ItemType"))?.ToString() ?? "ITEM";
        if (kind == "GEM") { Gems.Add(key); return; }
        var t = new Thing { Obj = thing, Kind = kind };
        if (Scene.Cast(thing, Game.Type("PickupWeapon")) is object weapon) t.Weapon = Game.Try(weapon, "WeaponType")?.ToString();
        t.Icon = "map:" + (t.Weapon ?? kind);
        if (!State.KnowsIcon(t.Icon)) State.QueueIcon(t.Icon, () => Token(thing) ?? Scene.SpriteOf(thing));
        Things[key] = t;
    }

    /// <summary>The symbol the game's own map uses for this thing, where it has one.</summary>
    static object Token(object thing) =>
        Game.Bool(Game.Try(thing, "HasMapTokenData")) && Game.Try(thing, "MapTokenFrameName") is string { Length: > 0 } frame
            ? Sprites.Find(frame, Game.Try(thing, "MapTokenTexture") as string) : null;

    static IEnumerable<object> Bosses(object manager)
    {
        var enemies = Game.First(Game.First(manager, "Stage", "_stage"), "SpawnedEnemies", "_spawnedEnemies");
        foreach (var e in Game.Each(enemies))
        {
            if (Game.Alive(e) == null || !Game.Bool(Game.Try(e, "IsBoss")) || Game.Bool(Game.Try(e, "IsDead"))) continue;
            if (Game.Place(e) is not (float x, float y)) continue;
            var icon = "boss:" + Game.Try(e, "EnemyType");
            if (!State.KnowsIcon(icon)) State.QueueIcon(icon, () => Scene.SpriteOf(e));
            yield return State.Map(("k", "BOSS"), ("w", null), ("i", icon), ("x", MathF.Round(x, 1)), ("y", MathF.Round(y, 1)));
        }
    }
}

/// <summary>The game's sprite store: every picture by frame name and sheet.</summary>
internal static class Sprites
{
    public static object Find(string frame, string texture) =>
        Game.Alive(Game.CallStatic("SpriteManager", "GetSpriteFast", frame, texture ?? "")) ?? Game.Alive(Game.CallStatic("SpriteManager", "GetSprite", frame, texture ?? "", true));
}
