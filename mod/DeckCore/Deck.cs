using System;
using System.Collections.Generic;
using System.Diagnostics;
using BepInEx.Logging;
using UnityEngine;

namespace DeckCore;

/// <summary>What a game's own part supplies: it looks at the game and sends lines through <see cref="Deck.Send"/>.</summary>
internal interface IGame
{
    void Tick(double now);
    /// <summary>A line from the page, already split at the first space.</summary>
    void Command(string verb, string rest);
}

/// <summary>
/// The part both mods share. Lines sent, each "TOPIC&lt;tab&gt;json":
///   STATE  health, money, bench, menu: up to 4 times a second, only when something changed
///   ME     where the player is on the map: up to 10 times a second
///   GEAR   what is equipped and owned: once a second, only when something changed
///   MAP    rooms, pins and names on the map: once a second, only when something changed
///   PIC    one picture as a PNG, in numbered parts
///   FONT   one of the game's typefaces, in numbered parts
///   SAY    a short message for the player
/// Lines received: "all" (send everything again) and "open PANE [ITEM]" (open the game's own menu there).
/// Outside DroidDeck (no token in the environment) nothing starts.
/// </summary>
internal static class Deck
{
    static readonly Stopwatch Clock = Stopwatch.StartNew();
    static readonly Dictionary<string, string> Last = new Dictionary<string, string>();
    static readonly HashSet<string> Warned = new HashSet<string>();
    static readonly Dictionary<string, double> Due = new Dictionary<string, double>();
    static IGame _game;
    static int _generation;
    public static ManualLogSource Log;
    public static Link Link;

    public static void Start(ManualLogSource log, int port, IGame game)
    {
        Log = log;
        var token = Environment.GetEnvironmentVariable("DROIDDECK_COMPANION_TOKEN");
        if (string.IsNullOrEmpty(token)) { log.LogInfo("Not started by DroidDeck; staying off."); return; }
        if (int.TryParse(Environment.GetEnvironmentVariable("DROIDDECK_COMPANION_PORT"), out int given)) port = given;
        _game = game;
        Link = new Link(port, token);
        // An object of our own: both games clear away objects they do not know when returning to the title.
        var home = new GameObject("DroidDeck companion") { hideFlags = HideFlags.HideAndDontSave };
        UnityEngine.Object.DontDestroyOnLoad(home);
        home.AddComponent<Pump>();
        log.LogInfo("Ready on port " + port + ".");
    }

    internal static void Tick()
    {
        if (Link == null || !Link.Connected) return;
        double now = Clock.Elapsed.TotalSeconds;
        if (Link.Generation != _generation) { _generation = Link.Generation; Again(); }
        while (Link.Commands.TryDequeue(out var line))
        {
            int cut = line.IndexOf(' ');
            string verb = cut < 0 ? line : line.Substring(0, cut), rest = cut < 0 ? "" : line.Substring(cut + 1);
            if (verb == "all") Again();
            else Try("command " + verb, () => _game.Command(verb, rest));
        }
        Try("tick", () => _game.Tick(now));
        Try("pictures", () => Pictures.Tick(now));
        Try("fonts", () => Fonts.Tick(now));
    }

    static void Again()
    {
        Last.Clear();
        Due.Clear();
        Fonts.SendAll();
        Pictures.SendAll();
    }

    /// <summary>True once per <paramref name="every"/> seconds for each name.</summary>
    public static bool Every(string name, double every, double now)
    {
        if (Due.TryGetValue(name, out double at) && now < at) return false;
        Due[name] = now + every;
        return true;
    }

    public static void Soon(string name) => Due.Remove(name);

    public static void Send(string topic, object data)
    {
        var line = topic + "\t" + Json.Write(data);
        if (Last.TryGetValue(topic, out var before) && before == line) return;
        Last[topic] = line;
        Link.Send(line);
    }

    public static void Say(string text) => Link.Send("SAY\t" + Json.Write(Map(("t", text))));

    /// <summary>One failing part must not take the others with it, and must not fill the log.</summary>
    public static void Try(string what, Action act)
    {
        try { act(); }
        catch (Exception e) { Warn(what + e.GetType().Name, what + " failed: " + e); }
    }

    public static T Get<T>(string what, Func<T> read, T otherwise = default)
    {
        try { return read(); }
        catch (Exception e) { Warn(what, what + " could not be read: " + (e.InnerException ?? e).Message); return otherwise; }
    }

    public static void Warn(string key, string text)
    {
        lock (Warned) if (!Warned.Add(key)) return;
        Log.LogWarning(text);
    }

    public static Dictionary<string, object> Map(params (string key, object value)[] entries)
    {
        var map = new Dictionary<string, object>();
        foreach (var (key, value) in entries) if (value != null) map[key] = value;
        return map;
    }

    public static string Hex(Color c)
    {
        int B(float v) => Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
        return "#" + ((B(c.r) << 16) | (B(c.g) << 8) | B(c.b)).ToString("x6");
    }

    public static float R(float v, int digits = 3) => (float)Math.Round(v, digits);
}

internal class Pump : MonoBehaviour
{
    void Update() => Deck.Tick();
}
