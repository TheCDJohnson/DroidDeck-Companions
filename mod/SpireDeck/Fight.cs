using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using Godot;
using static SpireDeck.Entry;

namespace SpireDeck;

/// <summary>The fight: hand, piles, energy, status effects, enemies and their intents.</summary>
internal static class Fight
{
    static string _mark;
    static double _full;

    public static bool On => Game.Bool(Game.Get(Game.Static("Combat.CombatManager", "Instance"), "IsInProgress"));
    public static void Forget() => _mark = null;

    public static void Tick(double now)
    {
        var state = On ? Game.Call(Game.Static("Combat.CombatManager", "Instance"), "DebugOnlyGetState") : null;
        var player = state == null ? null : RunView.Me(state);
        var hand = Game.Get(player, "PlayerCombatState");
        if (hand == null) { _mark = null; Send("COMBAT", Map(("on", false))); return; }
        // Descriptions are costly to build, so they are only asked for when something moved, and now and then to be sure.
        var mark = Mark(state, player, hand);
        if (mark == _mark && now < _full) return;
        _mark = mark;
        _full = now + 2;
        Send("COMBAT", Whole(state, player, hand));
    }

    static string Mark(object state, object player, object hand)
    {
        var sb = new StringBuilder();
        void Add(object v) => sb.Append(v).Append('|');
        void Who(object creature)
        {
            Add(Game.Get(creature, "CurrentHp")); Add(Game.Get(creature, "Block"));
            foreach (var power in Game.List(Game.Get(creature, "Powers"))) { Add(RuntimeHelpers.GetHashCode(power)); Add(Game.Get(power, "DisplayAmount")); }
        }
        Add(Game.Get(state, "RoundNumber")); Add(Game.Get(state, "CurrentSide"));
        Add(Game.Get(hand, "Energy")); Add(Game.Get(hand, "Stars"));
        Who(Game.Get(player, "Creature"));
        foreach (var card in Game.List(Game.Get(hand, "Hand.Cards")))
        {
            Add(RuntimeHelpers.GetHashCode(card)); Add(Game.Get(card, "IsUpgraded")); Add(Game.Call(Game.Get(card, "EnergyCost"), "GetAmountToSpend"));
        }
        foreach (var pile in new[] { "DrawPile", "DiscardPile", "ExhaustPile" }) Add(Game.Count(Game.Get(hand, pile + ".Cards")));
        foreach (var orb in Game.List(Game.Get(hand, "OrbQueue.Orbs"))) Add(RuntimeHelpers.GetHashCode(orb));
        foreach (var enemy in Game.List(Game.Get(state, "Enemies"))) { Who(enemy); if (Game.Get(enemy, "Monster.NextMove", false) is { } move) Add(RuntimeHelpers.GetHashCode(move)); }
        return sb.ToString();
    }

    static Dictionary<string, object> Whole(object state, object player, object hand)
    {
        var me = Game.Get(player, "Creature");
        int incoming = 0;
        var enemies = new List<object>();
        foreach (var enemy in Game.List(Game.Get(state, "Enemies")))
            if (Game.Get(enemy, "IsAlive") is not false) enemies.Add(Enemy(state, enemy, ref incoming));
        var orbs = Game.Get(hand, "OrbQueue");
        bool stars = Game.Int(Game.Get(hand, "Stars")) > 0 || Game.Bool(Game.Get(player, "Character.ShouldAlwaysShowStarCounter"));
        return Map(
            ("on", true), ("round", Game.Int(Game.Get(state, "RoundNumber"))), ("mine", Game.Get(state, "CurrentSide")?.ToString() == "Player"),
            ("kind", Game.Get(state, "Encounter.RoomType", false)?.ToString()),
            ("hp", Game.Int(Game.Get(me, "CurrentHp"))), ("maxHp", Game.Int(Game.Get(me, "MaxHp"))), ("block", Game.Int(Game.Get(me, "Block"))),
            ("energy", Game.Int(Game.Get(hand, "Energy"))), ("maxEnergy", Game.Int(Game.Get(hand, "MaxEnergy"))),
            ("stars", stars ? Game.Int(Game.Get(hand, "Stars")) : null),
            ("incoming", incoming),
            ("powers", Describe.Powers(me)),
            ("hand", Game.List(Game.Get(hand, "Hand.Cards")).Select(c => Describe.Card(c, true)).ToList()),
            ("draw", Describe.Pile(Game.Get(hand, "DrawPile"))), ("discard", Describe.Pile(Game.Get(hand, "DiscardPile"))), ("exhaust", Describe.Pile(Game.Get(hand, "ExhaustPile"))),
            ("orbs", Describe.Orbs(orbs)), ("slots", Game.Int(Game.Get(orbs, "Capacity"))),
            ("pets", Pets(hand)), ("enemies", enemies));
    }

    static List<object> Pets(object hand) => Game.List(Game.Get(hand, "Pets", false))
        .Where(p => Game.Get(p, "IsAlive") is not false && Game.Int(Game.Get(p, "MaxHp")) > 1)
        .Select(p => (object)Map(("n", Describe.Rich(Game.Get(p, "Monster.Title"))), ("hp", Game.Int(Game.Get(p, "CurrentHp"))), ("maxHp", Game.Int(Game.Get(p, "MaxHp"))),
            ("block", Game.Int(Game.Get(p, "Block"))))).ToList();

    static Dictionary<string, object> Enemy(object state, object enemy, ref int incoming)
    {
        var targets = Game.Get(enemy, "CombatState.PlayerCreatures") ?? Game.Get(state, "PlayerCreatures");
        var intents = new List<object>();
        foreach (var intent in Game.List(Game.Get(enemy, "Monster.NextMove.Intents", false)))
        {
            int damage = 0, hits = 1;
            if (Game.IsA(intent, "AttackIntent"))
            {
                damage = Game.Int(Game.Call(intent, "GetSingleDamage", targets, enemy));
                hits = Math.Max(1, Game.Int(Game.Get(intent, "Repeats")));
                incoming += damage * hits;
            }
            var tip = Game.Call(intent, "GetHoverTip", targets, enemy);
            var type = Game.Get(intent, "IntentType")?.ToString() ?? "Unknown";
            // An attack's picture grows with its damage, so it is kept per size.
            var picture = Game.Get(tip, "Icon", false) as Texture2D ?? Game.Call(intent, "GetTexture", targets, enemy) as Texture2D;
            var id = "intent:" + type + (picture is { ResourcePath.Length: > 0 } ? ":" + picture.ResourcePath.GetFile() : "");
            intents.Add(Map(("t", type), ("dmg", damage > 0 ? damage : null), ("hits", hits > 1 ? hits : null),
                ("n", Describe.Rich(Game.Get(tip, "Title", false))), ("d", Describe.Rich(Game.Get(tip, "Description", false))),
                ("i", picture == null ? null : Pictures.Want(id, () => picture))));
        }
        return Map(("n", Describe.Rich(Game.Get(enemy, "Monster.Title"))), ("hp", Game.Int(Game.Get(enemy, "CurrentHp"))), ("maxHp", Game.Int(Game.Get(enemy, "MaxHp"))),
            ("block", Game.Int(Game.Get(enemy, "Block"))), ("powers", Describe.Powers(enemy)), ("intents", intents));
    }
}
