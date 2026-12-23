using System;
using System.Collections.Generic;
using System.Diagnostics;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace BonkDeck;

/// <summary>
/// Shows Megabonk on DroidDeck's bottom screen. It only reads: no stat, enemy, score or save is changed. The one thing it
/// touches is the map icons, hidden for a few frames per stage while the map is copied.
/// Outside DroidDeck (no token in the environment) it does nothing at all.
///
/// Lines sent, each "TOPIC&lt;tab&gt;json" with the topic's complete state:
///   POS    where the player is, up to 10 times a second
///   RUN    health, XP, gold, kills, time: up to 4 times a second, only when something changed
///   DPS    the damage meter, once a second
///   BUILD  character, stats, weapons, tomes, items: once a second, only when something changed
///   OBJ    everything on the map that can still be used
///   MAP    the game's map picture as base64 PNG, in numbered parts
///   ICON   one icon as a PNG
/// Lines received: "all" (send everything again), "map" (copy the map again).
/// </summary>
[BepInPlugin(Id, "BonkDeck", Version)]
public class Plugin : BasePlugin
{
    public const string Id = "cdsretrocorner.megabonk.bonkdeck";
    public const string Version = "0.1.2";
    internal static new ManualLogSource Log;
    internal static Link Link;

    public override void Load()
    {
        Log = base.Log;
        var token = Environment.GetEnvironmentVariable("DROIDDECK_COMPANION_TOKEN");
        if (string.IsNullOrEmpty(token))
        {
            Log.LogInfo("Not started by DroidDeck; staying off.");
            return;
        }
        if (!int.TryParse(Environment.GetEnvironmentVariable("DROIDDECK_COMPANION_PORT"), out int port)) port = 27421;
        Link = new Link(port, token);
        try { AddComponent<Pump>(); }
        catch (Exception e)
        {
            Log.LogInfo("No component of its own (" + (e.InnerException ?? e).Message + "); following the game's event system instead.");
            FollowEventSystem();
        }
        Log.LogInfo($"BonkDeck {Version} ready on port {port}.");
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
    static readonly Queue<(string id, object picture, object tint)> IconQueue = new();
    static readonly Dictionary<string, (string name, string icon)> Sources = new();   // damage source -> what to call it
    static int _generation, _level = -1, _stage = -1, _levelFrom, _levelTo;
    static double _before, _nextPos, _nextRun, _nextBuild, _nextObjects, _nextScan;
    static float _runTime, _stageTime;
    static IntPtr _player;
    static bool _inRun;

    public static void Tick()
    {
        var link = Plugin.Link;
        if (link == null) return;
        double now = Clock.Elapsed.TotalSeconds, passed = now - _before;
        _before = now;
        try
        {
            if (link.Generation != _generation) { _generation = link.Generation; Again(); }
            while (link.Commands.TryDequeue(out var command))
            {
                if (command == "all") Again();
                else if (command == "map" && _inRun) MapView.Again(now);
            }
            Run(now, passed);
            for (int i = 0; i < 2 && IconQueue.Count > 0; i++) SendIcon();
        }
        catch (Exception e) { Game.WarnOnce("tick " + e.GetType().Name + e.TargetSite?.Name, "Update failed: " + e); }
    }

    static void Again()
    {
        Last.Clear();
        foreach (var line in IconLines.Values) if (line != null) Plugin.Link.Send(line);
        if (MapView.Lines is { } map) foreach (var line in map) Plugin.Link.Send(line);
        _nextPos = _nextRun = _nextBuild = _nextObjects = 0;
        if (_inRun) Send("DPS", Meter.Report(Known));
    }

    static void Send(string topic, object data)
    {
        if (data == null || !Plugin.Link.Connected) return;
        var line = topic + "\t" + Json.Write(data);
        if (Last.TryGetValue(topic, out var before) && before == line) return;
        Last[topic] = line;
        Plugin.Link.Send(line);
    }

    static void Run(double now, double passed)
    {
        var player = Game.Static("MyPlayer", "Instance");
        var inventory = Game.Get(player, "inventory");
        if (inventory == null)
        {
            if (_inRun || !Last.ContainsKey("RUN")) Send("RUN", Map(("on", false)));
            _inRun = false;
            return;
        }

        float runTime = Game.Float(Game.Static("MyTime", "runTimer")), stageTime = Game.Float(Game.Static("MyTime", "stageTimer"));
        int level = Game.Int(Game.Get(Game.Get(inventory, "playerXp"), "level")), stage = Game.Int(Game.Static("MapController", "index"));
        var pointer = ((Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase)player).Pointer;
        bool newRun = !_inRun && runTime < 5 || runTime < _runTime - 1 || level < _level;
        if (newRun) Meter.Reset();
        if (newRun || !_inRun || stage != _stage || pointer != _player || stageTime < _stageTime - 5)
        {
            Meter.Listen();
            Learn();
            MapView.NewStage(now);
            Send("OBJ", new List<object>());
            Last.Remove("OBJ");
            Last.Remove("BUILD");
            if (Plugin.Link.Connected) Plugin.Link.Send("STAGE\t{}");   // the page drops the old map
        }
        _inRun = true;
        _runTime = runTime; _stageTime = stageTime; _level = level; _stage = stage; _player = pointer;

        bool paused = Game.Bool(Game.Static("MyTime", "paused"));
        var health = Game.Get(inventory, "playerHealth");
        int hp = Game.Int(Game.Get(health, "hp"));
        if (Meter.Advance(passed, !paused && hp > 0)) Send("DPS", Meter.Report(Known));

        MapView.Tick(now);
        if (now >= _nextScan) { _nextScan = now + (MapView.FirstScanDone ? 0.6 : 0.1); MapView.Scan(); }
        if (now >= _nextObjects) { _nextObjects = now + 1; Send("OBJ", MapView.Markers()); }
        if (now >= _nextPos && Game.Place(player) is (float x, float z))
        {
            _nextPos = now + 0.1;
            Send("POS", Map(("x", MathF.Round(x, 1)), ("z", MathF.Round(z, 1))));
        }
        if (now >= _nextRun)
        {
            _nextRun = now + 0.25;
            Send("RUN", Vitals(inventory, health, hp, level, stage, paused));
        }
        if (now >= _nextBuild) { _nextBuild = now + 1; Send("BUILD", Build(inventory)); }
    }

    static Dictionary<string, object> Vitals(object inventory, object health, int hp, int level, int stage, bool paused)
    {
        var map = Game.Static("MapController", "currentMap");
        int tier = Game.Int(Game.Get(Game.Static("MapController", "runConfig"), "mapTierIndex")) + 1;
        long xp = Game.Long(Game.Get(Game.Get(inventory, "playerXp"), "xp"));
        LevelBounds(level, xp);
        return Map(
            ("on", true), ("paused", paused),
            ("hp", hp), ("maxHp", Game.Int(Game.Get(health, "maxHp"))),
            ("shield", Game.Int(Game.Get(health, "shield"))), ("maxShield", Game.Int(Game.Get(health, "maxShield"))),
            ("over", Game.Int(Game.Get(health, "overheal"))),
            ("lvl", level), ("xp", xp - _levelFrom), ("maxXp", _levelTo - _levelFrom),
            ("gold", Game.Int(Game.Get(inventory, "goldInt"))), ("kills", Meter.Kills),
            ("time", (int)_runTime), ("stageTime", (int)_stageTime),
            ("map", map == null ? "" : Text(map, "GetName")), ("stage", stage + 1), ("tier", tier));
    }

    static int _boundsFor = -1;

    // The game only answers "which level is this much XP", so the start and end of a level are searched for.
    static void LevelBounds(int level, long xp)
    {
        if (level == _boundsFor) return;
        _boundsFor = level;
        int First(int wanted)
        {
            int low = 0, high = int.MaxValue / 2;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (Game.Int(Game.CallStatic("XpUtility", "XpToLevel", mid)) >= wanted) high = mid; else low = mid + 1;
            }
            return low;
        }
        _levelFrom = First(level);
        _levelTo = First(level + 1);
        if (_levelFrom > xp || _levelTo <= xp || _levelTo <= _levelFrom || _levelTo >= int.MaxValue / 2) _levelFrom = _levelTo = 0;   // no bar rather than a wrong one
    }

    // ---- the character ----

    static object Data() => Game.Static("DataManager", "Instance") ?? Game.Alive(Game.Get(Game.Static("AlwaysManager", "Instance"), "dataManager"));

    static Dictionary<string, object> Build(object inventory)
    {
        var who = Game.Get(inventory, "characterData");
        var passive = Game.Get(who, "passive");
        var data = Data();

        var stats = Map();
        foreach (var (key, value) in Game.Entries(Game.Get(Game.Get(inventory, "playerStats"), "stats"))) stats[key.ToString()] = Game.Float(value);

        var weapons = new List<object>();
        foreach (var (key, weapon) in Game.Entries(Game.Get(Game.Get(inventory, "weaponInventory"), "weapons")))
        {
            var info = Game.Get(weapon, "weaponData");
            weapons.Add(Map(("n", Text(info, "GetName", key)), ("d", Text(info, "GetDescription", "")), ("i", Icon("weapon:" + key, info)), ("lvl", Game.Int(Game.Get(weapon, "level")))));
        }
        var tomes = new List<object>();
        var tomeData = Game.Get(data, "tomeData");
        foreach (var (key, level) in Game.Entries(Game.Get(Game.Get(inventory, "tomeInventory"), "tomeLevels")))
        {
            var info = Game.Call(tomeData, "get_Item", key);
            tomes.Add(Map(("n", Text(info, "GetName", key)), ("d", Text(info, "GetDescription", "")), ("i", Icon("tome:" + key, info)), ("lvl", Game.Int(level))));
        }
        var items = new List<object>();
        var owned = Game.Get(inventory, "itemInventory");
        foreach (var (key, info) in ItemList(data))
        {
            int count = Game.Int(Game.Call(owned, "GetAmount", key));
            if (count > 0) items.Add(Map(("n", Text(info, "GetName", key)), ("d", Text(info, "GetDescription", "")), ("i", Icon("item:" + key, info)), ("c", count), ("r", Game.Try(info, "rarity")?.ToString())));
        }
        return Map(
            ("name", Text(who, "GetName", Game.Get(who, "eCharacter"))), ("desc", Text(who, "GetDescription", "")),
            ("icon", Icon("char:" + Game.Get(who, "eCharacter"), who)),
            ("passive", passive == null ? null : Map(("n", Text(passive, "GetName", Game.Get(passive, "ePassive"))), ("d", Text(passive, "GetDescription", "")),
                ("i", Icon("passive:" + Game.Get(passive, "ePassive"), passive)))),
            ("stats", stats), ("weapons", weapons), ("tomes", tomes), ("items", items));
    }

    static List<(object key, object value)> _items;
    static List<(object key, object value)> ItemList(object data)
    {
        if (_items == null || _items.Count == 0) _items = new List<(object, object)>(Game.Entries(Game.Get(data, "itemData")));
        return _items;
    }

    static readonly Dictionary<(IntPtr, string), string> Texts = new();

    /// <summary>A name or description in the player's language, from the game's own lookup.</summary>
    static string Text(object of, string method, object otherwise = null)
    {
        if (of is not Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase o) return otherwise?.ToString() ?? "";
        if (Texts.TryGetValue((o.Pointer, method), out var hit)) return hit;
        var text = Game.Call(of, method) as string;
        return Texts[(o.Pointer, method)] = string.IsNullOrEmpty(text) ? otherwise?.ToString() ?? "" : text;
    }

    /// <summary>What the damage event calls things, matched to the game's names and icons.</summary>
    static void Learn()
    {
        Texts.Clear();   // the language may have changed between runs
        Sources.Clear();
        var data = Data();
        foreach (var (key, info) in Game.Entries(Game.Get(data, "weapons")))
        {
            var entry = (Text(info, "GetName", key), "weapon:" + key);
            Sources[key.ToString()] = entry;
            if (Game.Get(info, "damageSourceName") is string { Length: > 0 } called) Sources[called] = entry;
        }
        foreach (var (key, info) in ItemList(data)) Sources.TryAdd(key.ToString(), (Text(info, "GetName", key), "item:" + key));
    }

    static (string name, string icon) Known(string source)
    {
        if (!Sources.TryGetValue(source, out var known)) return (source.Length == 0 ? "Other" : source, null);
        if (!KnowsIcon(known.icon))
        {
            bool weapon = known.icon.StartsWith("weapon:");
            foreach (var (key, info) in weapon ? Game.Entries(Game.Get(Data(), "weapons")) : ItemList(Data()))
                if (known.icon == (weapon ? "weapon:" : "item:") + key) { Icon(known.icon, info); break; }
        }
        return known;
    }

    // ---- icons ----

    public static bool KnowsIcon(string id) => IconLines.ContainsKey(id);

    static string Icon(string id, object info)
    {
        if (KnowsIcon(id) || info == null) return id;
        if (Game.Get(info, "icon") is object picture) QueueIcon(id, picture, null);
        else IconLines[id] = null;   // it has none; do not look again
        return id;
    }

    public static void QueueIcon(string id, object picture, object tint)
    {
        if (IconLines.TryAdd(id, null)) IconQueue.Enqueue((id, picture, tint));
    }

    static void SendIcon()
    {
        var (id, picture, tint) = IconQueue.Dequeue();
        try
        {
            var png = Pictures.Icon(picture, tint);
            if (png == null) return;
            IconLines[id] = "ICON\t" + Json.Write(Map(("id", id), ("png", png)));
            Plugin.Link.Send(IconLines[id]);
        }
        catch (Exception e) { Game.WarnOnce("icon", $"Copying the icon {id} failed: {(e.InnerException ?? e).Message}"); }
    }

    public static Dictionary<string, object> Map(params (string key, object value)[] entries)
    {
        var map = new Dictionary<string, object>();
        foreach (var (key, value) in entries) map[key] = value;
        return map;
    }
}
