using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using static SpireDeck.Entry;

namespace SpireDeck;

/// <summary>The run outside a fight: health, gold, floor, relics, potions and the deck.</summary>
internal static class RunView
{
    static string _deck;

    public static void Forget() => _deck = null;

    public static object Current()
    {
        var manager = Game.Static("Runs.RunManager", "Instance");
        return manager == null ? null : Game.Call(manager, "DebugOnlyGetState") ?? Game.Get(manager, "State", false);
    }

    /// <summary>The player at this device; in co-op the others are left out.</summary>
    public static object Me(object state)
    {
        var players = Game.Get(state, "Players");
        var all = Game.List(players).ToList();
        if (all.Count < 2) return all.FirstOrDefault();
        return Game.CallStatic("Context.LocalContext", "GetMe", state) ?? Game.CallStatic("Context.LocalContext", "GetMe", players) ?? all[0];
    }

    public static void Tick()
    {
        var run = Current();
        var player = run == null ? null : Me(run);
        if (player == null) { _deck = null; Send("RUN", Map(("on", false))); return; }
        var me = Game.Get(player, "Creature");
        var who = Game.Get(player, "Character");
        var energy = Game.Get(who, "CardPool.EnergyColorName", false) as string;
        Send("RUN", Map(
            ("on", true), ("name", Describe.Rich(Game.Get(who, "Title"))),
            ("hp", Game.Int(Game.Get(me, "CurrentHp"))), ("maxHp", Game.Int(Game.Get(me, "MaxHp"))), ("gold", Game.Int(Game.Get(player, "Gold"))),
            ("floor", Game.Int(Game.Get(run, "TotalFloor"))), ("act", Game.Int(Game.Get(run, "CurrentActIndex"))), ("actName", Describe.Rich(Game.Get(run, "Act.Title"))),
            ("asc", Game.Int(Game.Get(run, "AscensionLevel", false))),
            ("slots", Game.Int(Game.Get(player, "MaxPotionCount"))),
            ("relics", Describe.Relics(player)), ("potions", Describe.Potions(player)),
            ("pics", Map(
                ("me", Pictures.Want("who:" + Game.Id(who), () => Game.Get(who, "IconTexture", false) as Texture2D ?? Pictures.Load(Game.Get(who, "IconTexturePath", false) as string))),
                ("energy", energy == null ? null : Pictures.WantPath("images/atlases/ui_atlas.sprites/card/energy_" + energy + ".tres", 80)),
                ("hp", TopBar("heart", "hp", "health")), ("gold", TopBar("gold")), ("floor", TopBar("floor")), ("deck", TopBar("deck")),
                ("draw", Pictures.WantPath("images/packed/combat_ui/draw_pile.png", 96)),
                ("discard", Pictures.WantPath("images/packed/combat_ui/discard_pile.png", 96)),
                ("exhaust", Pictures.WantPath("images/packed/combat_ui/exhaust_pile.png", 96))))));

        var cards = Game.List(Game.Get(player, "Deck.Cards")).ToList();
        var mark = string.Join("|", cards.Select(c => RuntimeHelpers.GetHashCode(c) + (Game.Bool(Game.Get(c, "IsUpgraded")) ? "+" : "")));
        if (mark == _deck) return;
        _deck = mark;
        Send("DECK", Map(("count", cards.Count), ("cards", Describe.Pile(Game.Get(player, "Deck")))));
    }

    static string[] _topBar;

    /// <summary>A picture from the game's top bar, found by name so a renamed file does not matter much.</summary>
    static string TopBar(params string[] words)
    {
        const string folder = "res://images/atlases/ui_atlas.sprites/top_bar/";
        _topBar ??= ResourceLoader.ListDirectory(folder) ?? Array.Empty<string>();
        foreach (var word in words)
            if (_topBar.Where(f => f.Contains(word, StringComparison.OrdinalIgnoreCase)).OrderBy(f => f.Length).FirstOrDefault() is { } file) return Pictures.WantPath(folder + file, 64);
        return null;
    }
}
