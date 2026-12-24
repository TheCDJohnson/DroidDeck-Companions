using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DeckCore;
using GlobalEnums;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace HollowDeck;

internal sealed class Hollow : IGame
{
    string _wanted;          // the inventory page to open once the menu is closed
    double _wantedUntil;
    bool _firstMap = true;

    static GameManager Gm => GameManager.UnsafeInstance;

    public void Tick(double now)
    {
        var gm = Gm;
        var pd = gm ? gm.playerData : null;
        // gameMap exists from the moment a save is loaded until the title screen.
        if (pd == null || !gm.gameMap || !HeroController.UnsafeInstance || gm.IsNonGameplayScene())
        {
            Deck.Send("STATE", Deck.Map(("on", false)));
            _firstMap = true;
            return;
        }
        if (Deck.Every("state", 0.25, now)) Deck.Try("state", () => State(gm, pd));
        if (Deck.Every("me", 0.1, now)) Deck.Try("me", () => MapView.Me(gm));
        if (Deck.Every("gear", 1, now)) Deck.Try("gear", () => Gear(pd));
        // The map only changes at a bench, with a new map or pin, or when a marker is placed.
        if (Deck.Every("map", _firstMap ? 0.5 : 2, now)) Deck.Try("map", () => { MapView.Send(gm, pd); _firstMap = false; });
        if (_wanted != null) Deck.Try("open", () => Open(gm, now));
    }

    static void State(GameManager gm, PlayerData pd)
    {
        string zone = gm.GetCurrentMapZone();
        Deck.Send("STATE", Deck.Map(("on", true), ("zone", Words.Get(zone, "Map Zones") ?? ""),
            ("hp", pd.GetInt("health")), ("maxHp", pd.GetInt("maxHealth")), ("blue", pd.GetInt("healthBlue")),
            ("power", pd.GetInt("MPCharge") + pd.GetInt("MPReserve")), ("maxPower", pd.GetInt("maxMP") + pd.GetInt("MPReserveMax")),
            ("money", pd.GetInt("geo")), ("bench", pd.GetBool("atBench")), ("menu", MenuOpen(gm)),
            ("compass", pd.GetBool("equippedCharm_2")), ("hasMap", pd.GetBool("hasMap"))));
    }

    static bool MenuOpen(GameManager gm) => gm.inventoryFSM && gm.inventoryFSM.FsmVariables.FindFsmBool("Open") is FsmBool open && open.Value;

    // ---- what is equipped ----

    static readonly string[] NailField = { "level1", "level2", "level3", "level4", "level5" };

    static void Gear(PlayerData pd)
    {
        int level = Mathf.Clamp(pd.GetInt("nailSmithUpgrades"), 0, 4);
        var art = Resources.FindObjectsOfTypeAll<InvNailSprite>().FirstOrDefault();
        var nail = Deck.Map(("id", "nail"), ("open", "Inv"), ("n", Words.Get("INV_NAME_NAIL" + (level + 1), "UI") ?? "Nail"), ("d", Words.Get("INV_DESC_NAIL" + (level + 1), "UI")),
            ("i", art ? Pictures.Want(Peek.Get(art, NailField[level]) as Sprite, 256, true) : null), ("note", pd.GetInt("nailDamage") + " damage"));

        var charms = new List<object>();
        var list = CharmIconList.Instance;
        var worn = pd.GetVariable<List<int>>("equippedCharms") ?? new List<int>();
        for (int id = 1; id <= 40; id++)
        {
            if (!pd.GetBool("gotCharm_" + id)) continue;
            string suffix = Suffix(pd, id);
            charms.Add(Deck.Map(("id", id), ("open", "Charms"),
                ("n", Words.Get("CHARM_NAME_" + id + suffix, "UI") ?? Words.Get("CHARM_NAME_" + id, "UI")),
                ("d", Words.Get("CHARM_DESC_" + id + suffix, "UI") ?? Words.Get("CHARM_DESC_" + id, "UI")),
                ("i", list ? Pictures.Want(list.GetSprite(id), 128, worn.Contains(id)) : null),
                ("cost", pd.GetInt("charmCost_" + id)), ("on", worn.IndexOf(id) + 1), ("broken", suffix == "_BRK" ? (object)true : null)));
        }
        Deck.Send("GEAR", Deck.Map(("weapon", nail), ("items", charms),
            ("slots", pd.GetInt("charmSlots")), ("used", pd.GetInt("charmSlotsFilled")), ("over", pd.GetBool("overcharmed")), ("canOpen", pd.GetBool("hasCharm"))));
    }

    /// <summary>A few charms change their name and text with what happened to them.</summary>
    static string Suffix(PlayerData pd, int id)
    {
        switch (id)
        {
            case 23: case 24: case 25:
                string fragile = id == 23 ? "fragileHealth_unbreakable" : id == 24 ? "fragileGreed_unbreakable" : "fragileStrength_unbreakable";
                return pd.GetBool("brokenCharm_" + id) ? "_BRK" : pd.GetBool(fragile) ? "_G" : "";
            case 36: int royal = pd.GetInt("royalCharmState"); return royal > 3 ? "_C" : royal == 3 ? "_B" : "_A";
            case 40: return pd.GetInt("grimmChildLevel") == 5 ? "_N" : "_F";
            default: return "";
        }
    }

    // ---- opening the game's menu ----

    public void Command(string verb, string rest)
    {
        if (verb != "open") return;
        _wanted = rest.Split(' ')[0];
        _wantedUntil = Time.unscaledTime + 4;
    }

    void Open(GameManager gm, double now)
    {
        var fsm = gm.inventoryFSM;
        if (!fsm || Time.unscaledTime > _wantedUntil) { _wanted = null; Deck.Say("The menu can't be opened right now."); return; }
        if (gm.gameState != GameState.PLAYING || gm.IsInSceneTransition || !Deck.Every("open", 0.3, now)) return;
        if (MenuOpen(gm))
        {
            // Already on that page: done. On another one: close it, and open again on the right one.
            if (Choice(fsm, _wanted) is (FsmInt page, int number) && page.Value == number) { _wanted = null; return; }
            fsm.SendEvent("INVENTORY CANCEL");
            return;
        }
        if (!HeroController.UnsafeInstance.CanOpenInventory()) return;   // mid-air, mid-attack: wait for a calm moment
        if (Choice(fsm, _wanted) is (FsmInt current, int wanted)) current.Value = wanted;
        else Deck.Warn("page " + _wanted, "Found no inventory page called " + _wanted + "; opening the last one used.");
        if (!Menu.Press(fsm) && _wanted == "Map") fsm.SendEvent("OPEN INVENTORY MAP");
        _wanted = null;
    }

    /// <summary>
    /// The machine remembers the last page as a number and has a switch from numbers to its "Open ..." states. This reads
    /// that switch backwards, so the numbers are the running game's own.
    /// </summary>
    static (FsmInt, int)? Choice(PlayMakerFSM fsm, string page)
    {
        var state = fsm.FsmStates.FirstOrDefault(s => s.Name == "Check Current Pane");
        if (state == null) return null;
        foreach (var pick in state.Actions.OfType<IntSwitch>())
            for (int i = 0; i < pick.sendEvent.Length && i < pick.compareTo.Length; i++)
            {
                var next = state.Transitions.FirstOrDefault(t => pick.sendEvent[i] != null && t.EventName == pick.sendEvent[i].Name);
                if (next == null || next.ToState.IndexOf(page, StringComparison.OrdinalIgnoreCase) < 0) continue;
                return (fsm.FsmVariables.FindFsmInt(pick.intVariable.Name) ?? pick.intVariable, pick.compareTo[i].Value);
            }
        return null;
    }
}

/// <summary>The game's own words. The class that holds them moved between versions.</summary>
internal static class Words
{
    static readonly Type Home = Peek.Type("TeamCherry.Localization.Language", "Language.Language");
    static readonly MethodInfo Read = Peek.Method(Home, "Get", typeof(string), typeof(string)), Has = Peek.Method(Home, "Has", typeof(string), typeof(string));

    public static string Get(string key, string sheet)
    {
        if (Read == null || Has == null || !(Has.Invoke(null, new object[] { key, sheet }) is true)) return null;
        var text = Read.Invoke(null, new object[] { key, sheet }) as string;
        return string.IsNullOrEmpty(text) ? null : text.Replace("<br>", "\n").Replace("<page>", "\n");
    }
}
