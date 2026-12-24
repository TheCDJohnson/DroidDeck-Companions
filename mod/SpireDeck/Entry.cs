using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using MegaCrit.Sts2.Core.Modding;

namespace SpireDeck;

/// <summary>
/// Shows Slay the Spire 2 on DroidDeck's bottom screen. It only reads: it plays no card, picks no room and changes no
/// save. Outside DroidDeck (no token in the environment) it does nothing at all.
///
/// Lines sent, each "TOPIC&lt;tab&gt;json" with the topic's complete state:
///   RUN     character, health, gold, floor, act, relics, potions
///   COMBAT  energy, hand, piles, status effects, enemies and what they are about to do; {"on":false} outside a fight
///   DECK    the whole deck
///   VIEW    whether the game's map is open, and whether a card reward is being chosen
///   MAP     every room of the act, the paths between them and where the game draws them
///   PIC     one picture, FONT one font; base64, in numbered parts
/// Lines received: "all" (send everything again).
/// </summary>
[ModInitializer("Start")]
public static class Entry
{
    public const string Version = "0.1.3";
    internal static Link Link;
    static readonly Stopwatch Clock = Stopwatch.StartNew();
    static readonly Dictionary<string, string> Last = new();   // topic -> last line sent on this connection
    static int _generation;
    static double _nextRun, _nextFight, _nextMap;

    public static void Start()
    {
        var token = System.Environment.GetEnvironmentVariable("DROIDDECK_COMPANION_TOKEN");
        if (string.IsNullOrEmpty(token)) { GD.Print("[SpireDeck] Not started by DroidDeck; staying off."); return; }
        if (!int.TryParse(System.Environment.GetEnvironmentVariable("DROIDDECK_COMPANION_PORT"), out int port)) port = 27431;
        if (Engine.GetMainLoop() is not SceneTree tree) { GD.Print("[SpireDeck] No scene tree to follow; staying off."); return; }
        Link = new Link(port, token);
        tree.Connect(SceneTree.SignalName.ProcessFrame, Callable.From(Tick));
        GD.Print($"[SpireDeck] {Version} ready on port {port}.");
    }

    static void Tick()
    {
        if (!Link.Connected) return;
        double now = Clock.Elapsed.TotalSeconds;
        if (Link.Generation != _generation) { _generation = Link.Generation; Again(); }
        while (Link.Commands.TryDequeue(out var command)) if (command == "all") Again();
        Do("pictures", () => Pictures.Tick(now));
        if (now >= _nextFight) { _nextFight = now + 0.2; Do("combat", () => Fight.Tick(now)); Do("view", View); }
        if (now >= _nextRun) { _nextRun = now + 0.5; Do("run", RunView.Tick); }
        if (now >= _nextMap) { _nextMap = now + 0.5; Do("map", () => MapView.Tick(now)); }
    }

    /// <summary>What the game has open: its map, or the choice of a card reward. Sent after COMBAT, so it has the last word on the page shown.</summary>
    static void View()
    {
        var overlays = Game.Static("Nodes.Screens.Overlays.NOverlayStack", "Instance");
        var screen = Game.Alive(overlays) ? Game.Call(overlays, "Peek") : null;
        var map = Game.Static("Nodes.Screens.Map.NMapScreen", "Instance");
        Send("VIEW", Map(("map", Game.Alive(map) && Game.Bool(Game.Get(map, "IsOpen"))), ("pick", Game.IsA(screen, "NCardRewardSelectionScreen"))));
    }

    static void Do(string what, Action step)
    {
        try { step(); }
        catch (Exception e) { Game.WarnOnce("tick " + what + e.GetType().Name, $"Updating {what} failed: {e}"); }
    }

    static void Again()
    {
        Last.Clear();
        Pictures.SendAll();
        Pictures.Font("regular", "res://themes/kreon_regular_shared.tres");
        Pictures.Font("bold", "res://themes/kreon_bold_shared.tres");
        Fight.Forget();
        RunView.Forget();
        MapView.Forget();
        _nextRun = _nextFight = _nextMap = 0;
    }

    internal static void Send(string topic, object data)
    {
        var line = topic + "\t" + Json.Write(data);
        if (Last.TryGetValue(topic, out var before) && before == line) return;
        Last[topic] = line;
        Link.Send(line);
    }

    internal static Dictionary<string, object> Map(params (string key, object value)[] entries)
    {
        var map = new Dictionary<string, object>();
        foreach (var (key, value) in entries) if (value != null) map[key] = value;
        return map;
    }
}
