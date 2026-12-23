using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using static SpireDeck.Entry;

namespace SpireDeck;

/// <summary>Turns the game's cards, status effects, relics and potions into what the page shows, in the player's language.</summary>
internal static class Describe
{
    static readonly Regex Picture = new(@"\[img[^\]]*\](.*?)\[/img\]", RegexOptions.Compiled | RegexOptions.Singleline);

    /// <summary>Game text with its colour tags kept and each inline picture replaced by [pic id].</summary>
    public static string Rich(object text)
    {
        var s = Game.Text(text);
        return s.Contains("[img") ? Picture.Replace(s, m => "[pic " + Pictures.WantPath(m.Groups[1].Value.Trim(), 40) + "]") : s;
    }

    static Texture2D Texture(object of, string texture, string path) =>
        (texture == null ? null : Game.Get(of, texture, false) as Texture2D) ?? Pictures.Load(Game.Get(of, path, false) as string);

    // ---- cards ----

    static object _handPile;

    public static Dictionary<string, object> Card(object card, bool inHand)
    {
        var cost = Game.Get(card, "EnergyCost");
        var id = Game.Id(card);
        string stars = Game.Bool(Game.Get(card, "HasStarCostX", false)) ? "X"
            : Game.Get(card, "CurrentStarCost", false) is int s && s >= 0 ? Game.Int(Game.Call(card, "GetStarCostWithModifiers")).ToString() : null;
        _handPile ??= Game.Type("Entities.Cards.PileType") is { } piles ? Enum.Parse(piles, "Hand") : null;
        var text = Game.Call(card, "GetDescriptionForPile", _handPile) as string;
        return Map(
            ("id", id), ("n", Rich(Game.Get(card, "Title"))),
            ("t", Game.Get(card, "Type")?.ToString()), ("r", Game.Get(card, "Rarity")?.ToString()),
            ("cost", Game.Bool(Game.Get(cost, "CostsX")) ? "X" : Game.Int(Game.Call(cost, "GetAmountToSpend")).ToString()), ("stars", stars),
            ("up", Game.Bool(Game.Get(card, "IsUpgraded")) ? true : null),
            ("d", Rich(text ?? Game.Get(card, "Description"))),
            ("no", inHand ? Unplayable(card) : null),
            ("col", Colour(card)),
            ("i", Pictures.Want("card:" + id, () => Texture(card, "Portrait", "PortraitPath"), 260)));
    }

    /// <summary>Why a card in hand cannot be played now, or null when it can.</summary>
    static string Unplayable(object card)
    {
        Game.Invoke(card.GetType(), card, "CanPlay", Array.Empty<object>(), out var passed, wantsOut: true);   // the overload that says why
        var why = passed?.FirstOrDefault(p => p is Enum)?.ToString();
        return why is null or "None" ? null : why;
    }

    static string Colour(object card) => Game.Get(card, "Pool.DeckEntryCardColor", false) is Color c ? "#" + c.ToHtml(false) : null;

    /// <summary>Cards that read the same, counted. Sorted by name, so a draw pile never gives away its order.</summary>
    public static List<object> Pile(object pile) => Game.List(Game.Get(pile, "Cards"))
        .Select(c => Card(c, false)).GroupBy(c => Json.Write(c))
        .Select(g => { var card = g.First(); card["c"] = g.Count(); return card; })
        .OrderBy(c => c["n"] as string, StringComparer.Ordinal).ToList<object>();

    // ---- everything with an icon and a line of text ----

    public static List<object> Powers(object creature)
    {
        var all = new List<object>();
        foreach (var power in Game.List(Game.Get(creature, "Powers")))
        {
            if (Game.Get(power, "IsVisible") is false) continue;
            var id = Game.Id(power);
            all.Add(Map(("id", id), ("n", Rich(Game.Get(power, "Title"))), ("a", Game.Int(Game.Get(power, "DisplayAmount"))),
                ("t", Game.Get(power, "Type")?.ToString()), ("d", PowerText(power)),
                ("i", Pictures.Want("power:" + id, () => Texture(power, "Icon", "PackedIconPath")))));
        }
        return all;
    }

    /// <summary>The text of the game's own hover tip, with its numbers filled in.</summary>
    static string PowerText(object power)
    {
        var own = Game.Get(power, "Id")?.ToString();
        foreach (var tip in Game.List(Game.Get(power, "HoverTips")))
            if (Game.Get(tip, "Id", false)?.ToString() == own && Game.Get(tip, "Description", false) is { } text) return Rich(text);
        return Rich(Game.Get(power, "SmartDescription"));
    }

    public static List<object> Relics(object player) => Game.List(Game.Get(player, "Relics")).Select(relic =>
    {
        var id = Game.Id(relic);
        return (object)Map(("id", id), ("n", Rich(Game.Get(relic, "Title"))), ("d", Rich(Game.Get(relic, "DynamicDescription"))),
            ("a", Game.Bool(Game.Get(relic, "ShowCounter")) ? Game.Int(Game.Get(relic, "DisplayAmount")) : null),
            ("i", Pictures.Want("relic:" + id, () => Texture(relic, "Icon", "PackedIconPath"))));
    }).ToList();

    public static List<object> Potions(object player) => Game.List(Game.Get(player, "PotionSlots")).Select(potion =>
    {
        var id = Game.Id(potion);
        return (object)Map(("id", id), ("n", Rich(Game.Get(potion, "Title"))), ("d", Rich(Game.Get(potion, "DynamicDescription"))),
            ("i", Pictures.Want("potion:" + id, () => Texture(potion, "Image", "ImagePath") ?? Pictures.Load("images/atlases/potion_atlas.sprites/" + id.ToLowerInvariant() + ".tres"))));
    }).ToList();

    public static List<object> Orbs(object queue) => Game.List(Game.Get(queue, "Orbs")).Select(orb =>
    {
        var id = Game.Id(orb);
        int passive = Game.Int(Game.Get(orb, "PassiveVal")), evoke = Game.Int(Game.Get(orb, "EvokeVal"));
        return (object)Map(("id", id), ("n", Rich(Game.Get(orb, "Title"))), ("a", passive), ("d", $"Passive {passive}, Evoke {evoke}."),
            ("i", Pictures.Want("orb:" + id, () => Texture(orb, "Icon", "IconPath"))));
    }).ToList();
}
