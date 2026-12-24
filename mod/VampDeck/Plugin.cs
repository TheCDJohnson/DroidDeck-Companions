using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace VampDeck;

/// <summary>
/// Shows Vampire Survivors on DroidDeck's bottom screen. It only reads: no weapon, stat, drop or save is changed. The one
/// thing it adds to the scene is a camera of its own that photographs the ground (see Ground).
/// Outside DroidDeck (no token in the environment) it does nothing at all.
///
/// Lines sent, each "TOPIC&lt;tab&gt;json":
///   ITEMS   what weapons and passives exist and evolve into, in parts, once
///   RUN     health, level, time, kills, gold: up to 4 times a second, only when something changed
///   POS     where the player is, up to 10 times a second
///   BUILD   weapons and passives with levels and damage, slots, stats: once a second, only when something changed
///   PICK    the choice on screen, only when it changed
///   DROPS   what is lying on the stage, and bosses: once a second
///   STAGE   a new run: forget the old map
///   GROUND  a picture of the ground as base64 PNG, in numbered parts
///   ICON    one icon as a PNG
/// Lines received: "all" (send everything again), "icon ID" (send this weapon's icon).
/// </summary>
[BepInPlugin(Id, "VampDeck", Version)]
public class Plugin : BasePlugin
{
    public const string Id = "cdsretrocorner.vampiresurvivors.vampdeck";
    public const string Version = "0.1.0";
    internal static new ManualLogSource Log;
    internal static Link Link;

    public override void Load()
    {
        Log = base.Log;
        var token = Environment.GetEnvironmentVariable("DROIDDECK_COMPANION_TOKEN");
        if (string.IsNullOrEmpty(token)) { Log.LogInfo("Not started by DroidDeck; staying off."); return; }
        if (!int.TryParse(Environment.GetEnvironmentVariable("DROIDDECK_COMPANION_PORT"), out int port)) port = 27424;
        Link = new Link(port, token);
        try { AddComponent<Pump>(); }
        catch (Exception e)
        {
            Log.LogInfo("No component of its own (" + (e.InnerException ?? e).Message + "); following the game's event system instead.");
            FollowEventSystem();
        }
        Log.LogInfo($"VampDeck {Version} ready on port {port}.");
    }

    // Unity's UI runs EventSystem.Update every frame in every scene that has a menu or a HUD.
    static void FollowEventSystem()
    {
        var update = System.Reflection.Assembly.Load("UnityEngine.UI").GetType("UnityEngine.EventSystems.EventSystem")
            ?.GetMethod("Update", HarmonyLib.AccessTools.all, null, Type.EmptyTypes, null);
        if (update == null) { Log.LogError("Found nothing to run on; the companion page will stay empty."); return; }
        new HarmonyLib.Harmony(Id).Patch(update, postfix: new HarmonyLib.HarmonyMethod(typeof(State), nameof(State.Tick)));
    }
}

public class Pump : MonoBehaviour
{
    public Pump(IntPtr ptr) : base(ptr) { }

    void Update() => State.Tick();
}

internal static class State
{
    static readonly Stopwatch Clock = Stopwatch.StartNew();
    static readonly Dictionary<string, string> Last = new();         // topic -> last line sent on this connection
    static readonly Dictionary<string, string> IconLines = new();    // id -> finished ICON line, or null if it has none
    static readonly Queue<(string id, Func<object> picture)> IconQueue = new();
    static readonly Dictionary<string, int> IconTries = new();
    static int _generation;
    static double _nextLook, _nextPos, _nextRun, _nextBuild, _nextDrops, _nextPick;
    static IntPtr _player;
    static object _manager, _hero;

    public static void Tick()
    {
        var link = Plugin.Link;
        if (link == null || !link.Connected) return;
        double now = Clock.Elapsed.TotalSeconds;
        try
        {
            if (link.Generation != _generation) { _generation = link.Generation; Again(now); }
            while (link.Commands.TryDequeue(out var command))
            {
                if (command == "all") Again(now);
                else if (command.StartsWith("icon ")) Wanted(command[5..]);
            }
            Run(now);
            if (IconQueue.Count > 0) SendIcon();
        }
        catch (Exception e) { Game.WarnOnce("tick " + e.GetType().Name + e.TargetSite?.Name, "Update failed: " + e); }
    }

    static void Again(double now)
    {
        Last.Clear();
        Catalog.Again();
        foreach (var line in IconLines.Values) if (line != null) Plugin.Link.Send(line);
        Ground.Reset(now);
    }

    static void Send(string topic, object data)
    {
        var line = topic + "\t" + Json.Write(data);
        if (Last.TryGetValue(topic, out var before) && before == line) return;
        Last[topic] = line;
        Plugin.Link.Send(line);
    }

    static void Run(double now)
    {
        if (now >= _nextLook)
        {
            _nextLook = now + 0.25;
            _manager = Game.Static("GM", "Core");   // there is none in the menus
            _hero = _manager == null ? null : Game.Alive(Game.Each(Game.Try(_manager, "MainPlayers")).FirstOrDefault()) ?? Game.First(_manager, "Player", "PlayerOne");
        }
        if (_manager == null || Game.Alive(_hero) == null || Game.Try(_hero, "WeaponsManager") == null)
        {
            Send("RUN", Map(("on", false)));
            _player = IntPtr.Zero;
            return;
        }
        if (Game.Key(_hero) != _player)
        {
            _player = Game.Key(_hero);
            Drops.Reset();
            Ground.Reset(now);
            foreach (var topic in new[] { "BUILD", "DROPS", "PICK" }) Last.Remove(topic);
            Plugin.Link.Send("STAGE\t{}");
        }

        Catalog.Tick(_manager, now);
        bool paused = Game.Bool(Game.Try(_manager, "IsPaused"));
        var place = Game.Place(_hero);
        var camera = Game.Alive(Main());
        if (place is (float x, float y))
        {
            if (now >= _nextPos) { _nextPos = now + 0.1; Send("POS", Map(("x", MathF.Round(x, 2)), ("y", MathF.Round(y, 2)))); }
            Ground.Tick(now, camera, x, y, !paused);
        }
        if (now >= _nextRun) { _nextRun = now + 0.25; Send("RUN", Vitals(camera, paused)); }
        if (now >= _nextPick) { _nextPick = now + 0.25; Send("PICK", Picks.Read(_manager)); }
        if (now >= _nextBuild) { _nextBuild = now + 1; Send("BUILD", Build()); }
        if (now >= _nextDrops) { _nextDrops = now + 1; Send("DROPS", Drops.Read(_manager, now)); }
    }

    static object Main() => Scene.Type("UnityEngine.Camera")?.GetProperty("main")?.GetValue(null);

    static Dictionary<string, object> Vitals(object camera, bool paused)
    {
        var hud = Game.First(_manager, "MainUI");
        var saved = Game.Try(Game.First(_manager, "PlayerOptions", "_playerOptions"), "Config");
        var stats = Game.First(_hero, "PlayerStats");
        var stage = Game.First(_manager, "Stage", "_stage");
        float tall = Game.Float(Game.Get(camera, "orthographicSize")), aspect = Game.Float(Game.Get(camera, "aspect"));
        return Map(("on", true), ("paused", paused),
            ("hp", (int)Math.Ceiling(Game.Float(Game.Try(_hero, "_currentHp") ?? Game.Try(_hero, "CurrentHp")))), ("maxHp", (int)Game.Stat(Game.Get(stats, "MaxHp"))),
            ("lvl", Game.Int(Game.Try(_hero, "Level") ?? Game.Try(_hero, "_level"))),
            ("xp", MathF.Round(Game.Float(Game.Try(Game.Try(hud, "_ExperienceProgress"), "fillAmount")), 2)),
            ("time", Game.Try(Game.Try(hud, "_TimeText"), "text") as string ?? ""),
            ("kills", Game.Int(Game.Try(saved, "RunEnemies"))), ("gold", Game.Int(Game.Try(saved, "RunCoins"))),
            ("stage", Game.Try(Game.Try(stage, "ActiveStageData"), "stageName") as string ?? Game.Try(stage, "StageType")?.ToString() ?? ""),
            ("viewW", MathF.Round(tall * aspect, 1)), ("viewH", MathF.Round(tall, 1)));
    }

    // ---- the build ----

    static readonly string[] Stats = { "MaxHp", "Regen", "Armor", "MoveSpeed", "Power", "Area", "Speed", "Duration", "Amount", "Cooldown", "Luck", "Growth", "Greed", "Curse", "Magnet", "Revivals", "ReRolls", "Skips", "Banish" };

    static Dictionary<string, object> Build()
    {
        var data = Game.Try(_hero, "CurrentCharacterData");
        var from = Game.First(_hero, "PlayerStats");
        var stats = Map();
        foreach (var name in Stats) if (Game.Try(from, name) is object value) stats[name] = MathF.Round(Game.Stat(value), 2);
        // The property may leave out slots a character adds, so the larger of the two counts.
        int Slots(string kind) => Math.Max(Game.Int(Game.Try(_hero, "Max" + kind + "Count")), Game.Int(Game.Try(_hero, "_max" + kind + "Count")) + Game.Int(Game.Try(_hero, "Max" + kind + "Bonus")));
        return Map(("name", Game.Try(data, "charName") as string ?? ""), ("stats", stats),
            ("weapons", Held("WeaponsManager", true)), ("passives", Held("AccessoriesManager", false)),
            ("maxWeapons", Slots("Weapon") is > 0 and var w ? w : 6), ("maxPassives", Slots("Accessory") is > 0 and var p ? p : 6));
    }

    static List<object> Held(string manager, bool weapons)
    {
        var list = new List<object>();
        foreach (var e in Game.Each(Game.First(Game.Try(_hero, manager), "ActiveEquipment")))
        {
            if (Game.Alive(e) == null || (Game.Try(e, "Type") ?? Game.Try(e, "_equipmentType"))?.ToString() is not string id || id == "VOID") continue;
            var row = Map(("id", id), ("lvl", Game.Int(Game.Try(e, "Level"))), ("max", Game.Int(Game.Try(e, "LevelsNumber"))));
            if (weapons)
            {
                var real = Scene.Cast(e, Game.Type("Weapon")) ?? e;
                row["dmg"] = MathF.Round(Game.Float(Game.Try(real, "StatsInflictedDamage")));
                row["life"] = (int)Game.Float(Game.Try(real, "StatsLifetime"));
            }
            list.Add(row);
        }
        return list;
    }

    // ---- icons ----

    public static bool KnowsIcon(string id) => IconLines.ContainsKey(id);

    public static void QueueIcon(string id, Func<object> picture)
    {
        if (IconLines.TryAdd(id, null)) IconQueue.Enqueue((id, picture));
    }

    static void Wanted(string id)
    {
        if (IconLines.TryGetValue(id, out var line)) { if (line != null) Plugin.Link.Send(line); return; }
        if (Catalog.Picture(id) is (string frame, string texture)) QueueIcon(id, () => Sprites.Find(frame, texture));
    }

    static void SendIcon()
    {
        var (id, find) = IconQueue.Dequeue();
        try
        {
            if (find() is object picture && Pictures.Icon(picture) is string png)
            {
                IconLines[id] = "ICON\t" + Json.Write(Map(("id", id), ("png", png)));
                Plugin.Link.Send(IconLines[id]);
                return;
            }
        }
        catch (Exception e) { Game.WarnOnce("icon", $"Copying the icon {id} failed: {(e.InnerException ?? e).Message}"); }
        // The sheet it is on may still be loading: forget it a few times, so whoever needs it asks again.
        IconTries.TryGetValue(id, out int tries);
        if ((IconTries[id] = tries + 1) < 4) IconLines.Remove(id);
    }

    public static Dictionary<string, object> Map(params (string key, object value)[] entries)
    {
        var map = new Dictionary<string, object>();
        foreach (var (key, value) in entries) map[key] = value;
        return map;
    }
}
