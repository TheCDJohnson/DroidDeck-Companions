using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace NeedleDeck;

/// <summary>
/// Shows Silksong's map, gear, tasks and journal on DroidDeck's bottom screen and takes its taps.
///
/// Every line is TOPIC, a tab, then JSON. To the page:
///   HUD      health, silk, money, area: up to 5 times a second, only when something changed
///   POS      where Hornet is on the map: up to 5 times a second
///   PAGE     what the open tab shows (map markers, inventory, gear, tasks, journal): every second or three, only when changed
///   MAP      the game's map as JPEG tiles, in numbered parts
///   IMG      a picture the page asked for
///   CHEATS   which cheats are on
///   SAY      a short answer to a tap that could not be carried out
/// From the page: a word and its arguments, see Command().
/// </summary>
[BepInPlugin("retrocorner.needledeck", "NeedleDeck", "0.1.1")]
public class Plugin : BaseUnityPlugin
{
    const int Port = 27431;

    internal static ManualLogSource Log;
    static readonly HashSet<string> Warned = new();

    Link _link;
    MapPicture _map;
    readonly Dictionary<string, string> _sent = new();
    readonly Queue<int> _pictures = new();
    int _generation;
    string _tab = "map";
    float _nextHud, _nextPos, _nextPage, _nextCheat, _lastInGame = -10;
    bool _wasInGame;

    internal static void WarnOnce(string key, Exception e)
    {
        if (Warned.Add(key)) Log.LogWarning(key + ": " + e);
    }

    void Awake()
    {
        Log = Logger;
        Cheats.Load(Config);
        var harmony = new Harmony("retrocorner.needledeck");
        foreach (var patch in Cheats.Patches)   // one at a time: a renamed method costs one cheat, not all of them
        {
            try { harmony.CreateClassProcessor(patch).Patch(); }
            catch (Exception e) { Log.LogError("Cheat hook " + patch.Name + " does not fit this game version: " + e.Message); }
        }
        _map = new MapPicture(this, Config.Bind("Map", "LongestSide", 3072, "Size in pixels of the map picture's longer side (1024 to 4096).").Value);
        var token = Environment.GetEnvironmentVariable("DROIDDECK_COMPANION_TOKEN");
        if (string.IsNullOrEmpty(token)) Log.LogInfo("Not started by DroidDeck, so there is no bottom screen. Cheats that were left on still work.");
        else _link = new Link(Port, token);
    }

    void Update()
    {
        float now = Time.unscaledTime;
        if (now >= _nextCheat)
        {
            _nextCheat = now + 0.25f;
            Guard("cheats", Cheats.Tick);
        }
        if (_link == null || !_link.Connected) return;

        if (_link.Generation != _generation)
        {
            _generation = _link.Generation;
            StartOver();
        }
        while (_link.Commands.TryDequeue(out var line)) { var l = line; Guard("command " + l.Split(' ')[0], () => Command(l)); }

        if (now >= _nextHud)
        {
            _nextHud = now + 0.2f;
            // Between two rooms the world is gone for a moment; that is not worth a "load a save" screen.
            if (Reader.InGame) _lastInGame = now;
            if (_lastInGame == now || now > _lastInGame + 2f) Guard("hud", () => Send("HUD", Reader.Hud()));
            Guard("cheat list", () => Send("CHEATS", Cheats.State()));
        }
        // One picture a frame at most: each is a small drawing job for the graphics card and a copy back.
        if (_pictures.Count > 0) Guard("picture", () => SendPicture(_pictures.Dequeue()));
        while (_map.Ready.TryDequeue(out var part)) _link.Send("MAP\t" + part);

        if (Reader.InGame != _wasInGame)
        {
            _wasInGame = !_wasInGame;
            if (_wasInGame) StartOver();   // it may be another save
        }
        if (!_wasInGame) return;
        if (now >= _nextPos && _tab == "map")
        {
            _nextPos = now + 0.2f;
            Guard("position", () => Send("POS", _map.Position()));
        }
        if (now >= _nextPage)
        {
            _nextPage = now + (_tab == "journal" || _tab == "tasks" ? 3f : 1f);   // long lists that rarely change
            Guard("page " + _tab, () => Send("PAGE", Page()));
            Guard("map picture", _map.Tick);
        }
    }

    void StartOver()
    {
        _sent.Clear();
        Reader.ForgetJournal();
        _nextHud = _nextPos = _nextPage = 0;
    }

    Dictionary<string, object> Page()
    {
        var page = _tab switch
        {
            "map" => _map.Markers(),
            "items" => Reader.Items(),
            "gear" => Reader.Gear(),
            "tasks" => Reader.Tasks(),
            "journal" => Reader.Journal(),
            _ => new Dictionary<string, object>(),
        };
        if (page == null) return null;
        page["tab"] = _tab;
        return page;
    }

    /// <summary>Topics carry their whole state, so a line equal to the last one says nothing new.</summary>
    void Send(string topic, object value)
    {
        if (value == null) return;
        var line = Json.Write(value);
        var key = topic == "PAGE" ? topic + _tab : topic;
        if (_sent.TryGetValue(key, out var last) && last == line) return;
        _sent[key] = line;
        _link.Send(topic + "\t" + line);
    }

    void SendPicture(int id)
    {
        var png = Pictures.Png(id);
        _link.Send("IMG\t" + Json.Write(new Dictionary<string, object> { ["id"] = id, ["png"] = png == null ? "" : Convert.ToBase64String(png) }));
    }

    static void Guard(string what, Action action)
    {
        try { action(); }
        catch (Exception e) { WarnOnce(what, e); }
    }

    // ---- taps ----

    void Command(string line)
    {
        int cut = line.IndexOf(' ');
        string word = cut < 0 ? line : line.Substring(0, cut), rest = cut < 0 ? "" : line.Substring(cut + 1);
        switch (word)
        {
            case "hello": StartOver(); _pictures.Clear(); _map.SendAgain(); return;   // a page has just opened
            case "tab": _tab = rest; _sent.Remove("PAGE" + rest); Reader.ForgetJournal(); _nextPage = 0; return;
            case "img": if (int.TryParse(rest, out int id)) _pictures.Enqueue(id); return;
            case "cheat":
                var pair = rest.Split(' ');
                if (pair.Length == 2 && int.TryParse(pair[1], out int value)) Cheats.Set(pair[0], value);
                _nextHud = 0;
                return;
        }

        // Everything below touches the save, so only while Hornet is standing in a loaded world.
        if (!Reader.InGame) return;
        string answer = null;
        switch (word)
        {
            case "give": answer = Cheats.Give(rest); break;
            case "use": answer = Taps.Use(rest); break;
            case "equip": answer = Taps.Equip(rest); break;
            case "unequip": answer = Taps.Unequip(rest); break;
            case "crest": answer = Taps.Crest(rest); break;
            case "unlock": answer = int.TryParse(rest, out int slot) ? Taps.Unlock(slot) : null; break;
            case "mark":
            case "unmark":
                var a = rest.Split(' ');
                if (word == "mark" && a.Length == 3) answer = _map.Mark(int.Parse(a[0]), Number(a[1]), Number(a[2]));
                if (word == "unmark" && a.Length == 2) _map.Unmark(int.Parse(a[0]), int.Parse(a[1]));
                break;
        }
        if (answer != null) _link.Send("SAY\t" + Json.Write(answer));
        _nextPage = _nextHud = 0;
    }

    static float Number(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
}
