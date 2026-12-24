using System.Collections.Generic;

namespace VampDeck;

/// <summary>The choice the game is asking for right now: level-up cards, a found item, or a pick-any-one grid.</summary>
internal static class Picks
{
    public static Dictionary<string, object> Read(object manager)
    {
        if (Game.Bool(Game.Try(manager, "IsLevelUpPageOpen")) && Scene.Open("LevelUpPage") is object page)
        {
            var cards = new List<object>();
            foreach (var card in Game.Each(Game.First(page, "LevelUpItems", "_spawnedItems")))
            {
                if (Game.Alive(card) == null) continue;
                var type = (Game.Try(card, "_type") ?? Game.Try(card, "Type"))?.ToString();
                bool item = type is null or "VOID";
                cards.Add(State.Map(("id", item ? null : type), ("item", item ? Game.Try(card, "_itemType")?.ToString() : null), ("limit", Game.Bool(Game.Try(card, "_isLimitBreak")))));
            }
            return cards.Count == 0 ? None : State.Map(("kind", "level"), ("cards", cards));
        }
        // The other screens stop the game, so there is no need to look for them while it runs.
        if (!Game.Bool(Game.Try(manager, "IsPaused")) || Game.Bool(Game.Try(manager, "IsInPauseGameState"))) return None;
        if (Scene.Open("ItemFoundPage") is object found && (Game.Try(found, "_displayType") as string)?.ToLowerInvariant().Contains("weapon") == true
            && Game.Try(found, "_weapon")?.ToString() is string { Length: > 0 } id && id != "VOID")
            return State.Map(("kind", "found"), ("cards", new List<object> { State.Map(("id", id), ("item", null), ("limit", false)) }));
        if (Scene.Open("WeaponSelectionPage") is object grid)
        {
            var cards = new List<object>();
            foreach (var cell in Game.Each(Game.Try(grid, "_spawned")))
                if (Game.Alive(cell) != null && Game.Call(cell, "GetWeaponType")?.ToString() is string type && type != "VOID")
                    cards.Add(State.Map(("id", type), ("item", null), ("limit", false)));
            if (cards.Count > 0) return State.Map(("kind", "any"), ("cards", cards));
        }
        return None;
    }

    static readonly Dictionary<string, object> None = State.Map(("kind", null), ("cards", new List<object>()));
}
