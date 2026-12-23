using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace PitDeck;

/// <summary>
/// Shows BALL x PIT on DroidDeck's bottom screen. It only reads: nothing in the game or its save is changed.
/// Outside DroidDeck (no token in the environment) it does nothing at all.
///
/// Lines sent, each "TOPIC&lt;tab&gt;json" with the topic's complete state:
///   DB     every ball and passive: id, name, kind, DLC, recipes
///   SEEN   how often each was obtained (the encyclopedia)
///   CHARS  characters and whether they are unlocked
///   RUN    the current run, up to 4 times a second, only when something changed
///   ICON   one icon as a PNG, a few per frame until all are sent
/// Line received: "all" (send everything again).
/// </summary>
[BepInPlugin("cdsretrocorner.ballxpit.pitdeck", "PitDeck", Version)]
public class Plugin : BasePlugin
{
    public const string Version = "0.1.4";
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
        if (!int.TryParse(Environment.GetEnvironmentVariable("DROIDDECK_COMPANION_PORT"), out int port)) port = 27420;
        Link = new Link(port, token);
        try { AddComponent<Pump>(); }
        catch (Exception e)
        {
            Log.LogInfo("No component of its own (" + (e.InnerException ?? e).Message + "); following the game's event system instead.");
            FollowEventSystem();
        }
        Log.LogInfo($"PitDeck {Version} ready on port {port}.");
    }

    // Unity's UI runs EventSystem.Update every frame in every scene that has a menu or a HUD.
    static void FollowEventSystem()
    {
        var update = System.Reflection.Assembly.Load("UnityEngine.UI").GetType("UnityEngine.EventSystems.EventSystem")
            ?.GetMethod("Update", HarmonyLib.AccessTools.all, null, Type.EmptyTypes, null);
        if (update == null) { Log.LogError("Found nothing to run on; the companion page will stay empty."); return; }
        new HarmonyLib.Harmony("cdsretrocorner.ballxpit.pitdeck")
            .Patch(update, postfix: new HarmonyLib.HarmonyMethod(typeof(State), nameof(State.Tick)));
    }
}

public class Pump : MonoBehaviour
{
    public Pump(IntPtr ptr) : base(ptr) { }

    void Update() => State.Tick();
}

internal static class State
{
    const long RunEveryMs = 250, SlowEveryMs = 5000;
    const int IconsPerFrame = 2;

    static readonly Stopwatch Clock = Stopwatch.StartNew();
    static readonly Dictionary<string, string> Last = new();        // topic -> last line sent on this connection
    static readonly Dictionary<string, string> IconLines = new();   // id -> finished ICON line, or null if it has none
    static readonly Queue<(string id, object info)> IconQueue = new();
    static readonly Queue<(float t, Dictionary<string, long> dmg)> Samples = new();
    static int _generation;
    static long _nextRun, _nextSlow;
    static string _dbKey;
    static int _goldIndex = -1;

    public static void Tick()
    {
        var link = Plugin.Link;
        if (link == null || !link.Connected) return;
        try
        {
            if (link.Generation != _generation) { _generation = link.Generation; Reset(); }
            while (link.Commands.TryDequeue(out var command)) if (command == "all") Reset();

            long now = Clock.ElapsedMilliseconds;
            if (now >= _nextSlow) { _nextSlow = now + SlowEveryMs; Slow(); }
            if (now >= _nextRun) { _nextRun = now + RunEveryMs; Send("RUN", Run()); }
            for (int i = 0; i < IconsPerFrame && IconQueue.Count > 0; i++) SendIcon();
        }
        catch (Exception e) { Game.WarnOnce("tick " + e.GetType().Name + e.TargetSite?.Name, "Update failed: " + e); }
    }

    static void Reset()
    {
        Last.Clear();
        IconQueue.Clear();
        _dbKey = null;
        _nextRun = _nextSlow = 0;
    }

    static void Send(string topic, object data)
    {
        if (data == null) return;
        var line = topic + "\t" + Json.Write(data);
        if (Last.TryGetValue(topic, out var before) && before == line) return;
        Last[topic] = line;
        Plugin.Link.Send(line);
    }

    // ---- what changes rarely: recipes, the encyclopedia, characters ----

    static void Slow()
    {
        var db = Game.I("InfoDB");
        if (db == null) return;

        var lang = Game.Type("I2.Loc.LocalizationManager") == null ? "" : Language();
        if (_dbKey != lang)
        {
            var items = new List<object>();
            Items(items, Game.Get(db, "Heroes"), "ball");
            Items(items, Game.Get(db, "Passives"), "passive");
            if (items.Count == 0) return;   // not loaded yet
            _dbKey = lang;
            Send("DB", Map(("mod", Plugin.Version), ("items", items)));
        }

        var meta = Game.Get(Game.I("SaveMgr"), "MetaSave");
        if (meta != null)
        {
            var seen = Map();
            Seen(seen, Game.Get(db, "Heroes"), Game.Get(meta, "HeroStats"));
            Seen(seen, Game.Get(db, "Passives"), Game.Get(meta, "PassiveStats"));
            Send("SEEN", seen);
        }
        Characters();
    }

    static string Language() =>
        Game.Type("I2.Loc.LocalizationManager").GetProperty("CurrentLanguage")?.GetValue(null) as string ?? "";

    static void Items(List<object> items, object infos, string kind)
    {
        foreach (var inf in Game.Each(infos))
        {
            if (inf == null || !Game.Bool(Game.Get(inf, "IsInGame"))) continue;
            var id = Slug(inf);
            if (id == null) continue;
            var recipes = new List<object>();
            foreach (var set in Game.Each(Game.Get(inf, "MergeComponents")))
            {
                var parts = Game.Each(set).Where(c => c != null).Select(Slug).Where(s => s != null).ToList();
                if (parts.Count > 1) recipes.Add(parts);
            }
            items.Add(Map(("id", id), ("n", Name(inf)), ("k", kind), ("dlc", Game.Int(Game.Get(inf, "DLCVersion"))), ("r", recipes)));
            QueueIcon(id, inf);
        }
    }

    static void Seen(Dictionary<string, object> seen, object infos, object stats)
    {
        if (stats == null) return;
        var all = Game.Each(stats).ToList();
        foreach (var inf in Game.Each(infos))
        {
            if (inf == null) continue;
            int i = Game.Int(Game.Call(inf, "GetIdx"));
            if (i < 0 || i >= all.Count) continue;
            int n = Game.Int(Game.Get(all[i], "NumObtained"));
            if (n > 0 && Slug(inf) is string id) seen[id] = n;
        }
    }

    static void Characters()
    {
        var chars = Game.Get(Game.I("MetaSaveData"), "Chars");
        if (chars == null) return;
        var list = new List<object>();
        foreach (var c in Game.Each(chars))
        {
            var inf = Game.Call(c, "GetInfo");
            if (inf == null || !Game.Bool(Game.Get(inf, "IsInGame"))) continue;
            var id = CharId(inf);
            bool unlocked = Game.Bool(Game.Get(c, "IsUnlocked"));
            list.Add(Map(("id", id), ("n", Game.Get(inf, "Name") as string ?? ""), ("u", unlocked),
                ("lvl", unlocked ? Game.Int(Game.Get(c, "Lvl")) : 0), ("dlc", Game.Int(Game.Get(inf, "DLCVersion")))));
            QueueIcon(id, inf);
        }
        Send("CHARS", list);
    }

    // ---- the run ----

    static Dictionary<string, object> Run()
    {
        var battle = Game.I("BattleSaveData");
        bool inRun = battle != null && Game.CallStatic("SceneMgr", "GetCurScene")?.ToString() == "kGame";
        if (!inRun)
        {
            Samples.Clear();
            return Map(("on", false));
        }

        var upgrades = Game.I("UpgradeMgr");
        var items = new List<Dictionary<string, object>>();
        var damage = new Dictionary<string, long>();
        foreach (var h in Game.Each(Game.Get(battle, "Heroes"))) Equip(items, damage, h, "ball", BallDamage);
        foreach (var p in Game.Each(Game.Get(battle, "Passives"))) Equip(items, damage, p, "passive", PassiveDamage);

        float time = Game.Float(Game.Get(battle, "ElapsedTime"));
        Sample(time, damage);
        long total = 0;
        foreach (var item in items)
        {
            long rate = Rate((string)item["id"]);
            item["dps"] = rate;
            if ((string)item["k"] == "ball") total += rate;
        }

        var hud = Game.I("InGameUI");
        long xp = hud != null ? (long)Math.Floor(Math.Max(0f, Game.Float(Game.Get(hud, "_displayedXP")))) : Game.Long(Game.Get(battle, "CurXP"));
        return Map(
            ("on", true),
            ("state", Game.Get(Game.I("GameMgr"), "CurState")?.ToString() ?? ""),
            ("chars", Team(Game.Get(battle, "CurChar"))),
            ("place", Name(Game.Get(Game.I("LevelMgr"), "CurLevelInfo"))),
            ("hp", Game.Int(Game.Get(battle, "CurHealth"))),
            ("maxHp", Game.Int(Game.Get(upgrades, "MaxHealth"))),
            ("xp", xp),
            ("maxXp", Game.Int(Game.Get(upgrades, "TgtXP"))),
            ("lvl", Game.Int(Game.Get(battle, "UpgradeLvl")) + 1),
            ("time", (int)time),
            ("kills", Game.Int(Game.Get(battle, "NumKills"))),
            ("gold", Gold(battle)),
            ("dps", total),
            ("items", items));
    }

    /// <summary>Who is playing: one character, or the two the Matchmaker pairs up.</summary>
    static List<object> Team(object current)
    {
        var infos = new List<object> { Game.Call(current, "GetInfo") };
        foreach (var type in Game.Each(Game.Get(current, "CombinedTypes")))
            infos.Add(Game.Each(Game.Get(Game.I("InfoDB"), "Chars")).FirstOrDefault(c => c != null && Equals(Game.Get(c, "Type"), type)));

        var team = new List<object>();
        var ids = new HashSet<string>();   // the list may name the first character again
        foreach (var inf in infos)
        {
            if (inf == null || !ids.Add(CharId(inf))) continue;
            team.Add(Map(("id", CharId(inf)), ("n", Game.Get(inf, "Name") as string ?? "")));
            QueueIcon(CharId(inf), inf);
        }
        return team;
    }

    static void Equip(List<Dictionary<string, object>> items, Dictionary<string, long> damage, object inst, string kind, Func<object, long> dealt)
    {
        var id = Slug(Game.Call(inst, "GetInfo"));
        if (id == null) return;
        long dmg = dealt(inst);
        damage[id] = dmg;
        items.Add(Map(("id", id), ("k", kind), ("lvl", Game.Int(Game.Get(inst, "Lvl")) + 1), ("dmg", dmg)));
    }

    // The game opens a new stats entry each time an item levels up, so the total is their sum.
    static long BallDamage(object ball)
    {
        long sum = 0;
        foreach (var s in Game.Each(Game.Get(ball, "StatData")))
            if (s != null)
                sum += Game.Long(Game.Get(s, "BounceDmgDealt")) + Game.Long(Game.Get(s, "StatusEffectDmgDealt"))
                     + Game.Long(Game.Get(s, "AltDmgDealt")) + Game.Long(Game.Get(s, "AOEDmgDealt"));
        return sum;
    }

    static long PassiveDamage(object passive)
    {
        long sum = 0;
        foreach (var s in Game.Each(Game.Get(passive, "StatData"))) if (s != null) sum += Game.Long(Game.Get(s, "BonusDamage"));
        return sum;
    }

    // Damage per second over the last 10 seconds of run time, which stands still while the game is paused.
    static void Sample(float now, Dictionary<string, long> damage)
    {
        if (Samples.Count > 0 && now < Samples.Last().t) Samples.Clear();   // a new run
        if (Samples.Count > 0 && now <= Samples.Last().t) return;
        Samples.Enqueue((now, damage));
        while (Samples.Count > 2 && now - Samples.Peek().t > 10f) Samples.Dequeue();
    }

    static long Rate(string id)
    {
        if (Samples.Count < 2) return 0;
        var last = Samples.Last();
        foreach (var s in Samples)
        {
            if (!s.dmg.TryGetValue(id, out long from)) continue;   // picked up partway through the window
            float dt = last.t - s.t;
            return dt > 0.5f && last.dmg.TryGetValue(id, out long to) ? Math.Max(0, (long)((to - from) / dt)) : 0;
        }
        return 0;
    }

    static long Gold(object battle)
    {
        if (_goldIndex < 0)
        {
            var type = Game.Type("ResourceType");
            if (type == null || !Enum.IsDefined(type, "kGold")) return 0;
            _goldIndex = Convert.ToInt32(Enum.Parse(type, "kGold"));
        }
        return Game.Long(Game.At(Game.Get(Game.Get(battle, "NumResources"), "Num"), _goldIndex));
    }

    // ---- names and icons ----

    static string Slug(object inf)
    {
        var slug = Game.Get(inf, "Slug") as string;
        return string.IsNullOrEmpty(slug) ? null : slug;
    }

    static string CharId(object inf) => "char:" + Game.Get(inf, "Type");

    /// <summary>The name in the player's language, as the game's own panels look it up.</summary>
    static string Name(object inf)
    {
        if (inf == null) return "";
        var slug = Game.Call(inf, "GetNameSlug") as string;
        var text = string.IsNullOrEmpty(slug) ? null
            : Game.CallStatic("I2.Loc.LocalizationManager", "GetTranslation", slug) as string;
        return !string.IsNullOrEmpty(text) ? text : Game.Get(inf, "Name") as string ?? "";
    }

    static void QueueIcon(string id, object inf)
    {
        if (Last.TryAdd("ICON " + id, "")) IconQueue.Enqueue((id, inf));
    }

    static void SendIcon()
    {
        var (id, inf) = IconQueue.Dequeue();
        if (!IconLines.TryGetValue(id, out var line))
        {
            try
            {
                var sprite = (id.StartsWith("char:") ? Game.Call(inf, "GetIconSprite") : Game.Get(inf, "Icon")) as Sprite;
                var png = sprite ? Icons.Base64(sprite) : null;
                if (png != null) line = "ICON\t" + Json.Write(Map(("id", id), ("png", png)));
            }
            catch (Exception e) { Game.WarnOnce("icon", $"Copying the icon of {id} failed: {(e.InnerException ?? e).Message}"); }
            IconLines[id] = line;
        }
        if (line != null) Plugin.Link.Send(line);
    }

    static Dictionary<string, object> Map(params (string key, object value)[] entries)
    {
        var map = new Dictionary<string, object>();
        foreach (var (key, value) in entries) map[key] = value;
        return map;
    }
}
