using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using static SpireDeck.Entry;

namespace SpireDeck;

/// <summary>The run outside a fight: health, gold, floor, relics, potions and the deck.</summary>
internal static class RunView
{
    static string _deck, _belongings;
    static object _relics, _potions;
    static int _turns;

    public static void Forget() => _deck = _belongings = null;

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
        // Texts take time to build, so relics and potions are read again when one changed, and every few seconds.
        var belongings = string.Join("|", Game.List(Game.Get(player, "Relics")).Select(r => RuntimeHelpers.GetHashCode(r) + ":" + Game.Get(r, "DisplayAmount"))
            .Concat(Game.List(Game.Get(player, "PotionSlots")).Select(p => RuntimeHelpers.GetHashCode(p).ToString())));
        if (belongings != _belongings || ++_turns >= 12)
        {
            _belongings = belongings;
            _turns = 0;
            _relics = Describe.Relics(player);
            _potions = Describe.Potions(player);
        }
        var energy = Game.Get(who, "CardPool.EnergyColorName", false) as string;
        Send("RUN", Map(
            ("on", true), ("name", Describe.Rich(Game.Get(who, "Title"))),
            ("hp", Game.Int(Game.Get(me, "CurrentHp"))), ("maxHp", Game.Int(Game.Get(me, "MaxHp"))), ("gold", Game.Int(Game.Get(player, "Gold"))),
            ("floor", Game.Int(Game.Get(run, "TotalFloor"))), ("act", Game.Int(Game.Get(run, "CurrentActIndex"))), ("actName", Describe.Rich(Game.Get(run, "Act.Title"))),
            ("asc", Game.Int(Game.Get(run, "AscensionLevel", false))),
            ("slots", Game.Int(Game.Get(player, "MaxPotionCount"))),
            ("relics", _relics), ("potions", _potions),
            ("pics", Map(
                ("me", Pictures.Want("who:" + Game.Id(who), () => Game.Get(who, "IconTexture", false) as Texture2D ?? Pictures.Load(Game.Get(who, "IconTexturePath", false) as string))),
                ("energy", energy == null ? null : Pictures.WantPath("images/atlases/ui_atlas.sprites/card/energy_" + energy + ".tres", 80)),
                ("hp", TopBar("heart", "hp", "health")), ("gold", TopBar("gold")), ("floor", TopBar("floor")), ("deck", TopBar("deck")),
                ("stone", Stone()),
                ("draw", Pictures.WantPath("images/packed/combat_ui/draw_pile.png", 96)),
                ("discard", Pictures.WantPath("images/packed/combat_ui/discard_pile.png", 96)),
                ("exhaust", Pictures.WantPath("images/packed/combat_ui/exhaust_pile.png", 96))))));

        var cards = Game.List(Game.Get(player, "Deck.Cards")).ToList();
        var mark = string.Join("|", cards.Select(c => RuntimeHelpers.GetHashCode(c) + (Game.Bool(Game.Get(c, "IsUpgraded")) ? "+" : "")));
        if (mark == _deck) return;
        _deck = mark;
        Send("DECK", Map(("count", cards.Count), ("cards", Describe.Pile(Game.Get(player, "Deck")))));
    }

    static string _stone;

    /// <summary>The stone strip behind the game's top bar: the widest picture in it.</summary>
    static string Stone()
    {
        if (_stone != null) return _stone;
        if (Game.Get(Game.Static("Nodes.NRun", "Instance"), "GlobalUi.TopBar") is not Control bar || !Game.Alive(bar)) return null;
        Texture2D widest = null;
        float width = 0;
        foreach (var node in Game.Tree(bar))
        {
            var texture = node switch
            {
                TextureRect t => t.Texture,
                NinePatchRect n => n.Texture,
                Panel p => (p.GetThemeStylebox("panel") as StyleBoxTexture)?.Texture,
                PanelContainer p => (p.GetThemeStylebox("panel") as StyleBoxTexture)?.Texture,
                _ => null,
            };
            if (texture == null || ((Control)node).Size.X <= width) continue;
            width = ((Control)node).Size.X;
            widest = texture;
        }
        // An icon is not the bar; the strip spans most of the screen.
        if (widest == null || width < 600) { Game.WarnOnce("stone", "The top bar has no wide picture; the page keeps its drawn stone."); return null; }
        return _stone = Pictures.Want("ui:stone", () => widest, 1400);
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
