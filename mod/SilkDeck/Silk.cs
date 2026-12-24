using System;
using System.Collections.Generic;
using System.Linq;
using DeckCore;
using GlobalEnums;
using HutongGames.PlayMaker;
using UnityEngine;

namespace SilkDeck;

internal sealed class Silk : IGame
{
    string _wanted, _item;   // the inventory page to open, and what to put the cursor on there
    float _until;
    bool _firstMap = true, _opened;

    public void Tick(double now)
    {
        var gm = GameManager.SilentInstance;
        // On the title screen the managers are half built and the save is a blank one, so nothing is read there.
        if (!gm || !PlayerData.HasInstance || !gm.gameMap || !HeroController.SilentInstance || !gm.IsGameplayScene())
        {
            Deck.Send("STATE", Deck.Map(("on", false)));
            _firstMap = true;
            return;
        }
        var pd = PlayerData.instance;
        if (Deck.Every("state", 0.25, now)) Deck.Try("state", () => State(gm, pd));
        if (Deck.Every("me", 0.1, now)) Deck.Try("me", () => MapView.Me(gm));
        if (Deck.Every("gear", 1, now)) Deck.Try("gear", () => Gear.Send(pd));
        if (Deck.Every("map", _firstMap ? 0.5 : 2, now)) Deck.Try("map", () => { MapView.Send(gm, pd); _firstMap = false; });
        if (_wanted != null) Deck.Try("open", () => Open(gm, pd, now));
    }

    static void State(GameManager gm, PlayerData pd) => Deck.Send("STATE", Deck.Map(("on", true),
        ("zone", Deck.Get("the area's name", () => gm.GetFormattedMapZoneString(gm.gameMap.GetCurrentMapZone())) ?? ""),
        ("hp", pd.health), ("maxHp", pd.maxHealth), ("blue", pd.healthBlue), ("power", pd.silk), ("maxPower", pd.silkMax),
        ("money", pd.geo), ("shards", pd.ShellShards), ("bench", pd.atBench), ("menu", pd.isInventoryOpen),
        ("compass", Deck.Get("the compass", () => GlobalSettings.Gameplay.CompassTool && GlobalSettings.Gameplay.CompassTool.IsEquipped)), ("hasMap", pd.HasAnyMap)));

    // ---- opening the game's menu ----

    public void Command(string verb, string rest)
    {
        if (verb != "open") return;
        int cut = rest.IndexOf(' ');
        _wanted = cut < 0 ? rest : rest.Substring(0, cut);
        _item = cut < 0 ? null : rest.Substring(cut + 1);
        _until = Time.unscaledTime + 4;
        _opened = false;
    }

    void Open(GameManager gm, PlayerData pd, double now)
    {
        var list = InventoryPaneList._instance;
        if (!list || Time.unscaledTime > _until)
        {
            if (!_opened) Deck.Say("The menu can't be opened right now.");
            _wanted = null;
            return;
        }
        if (!Enum.TryParse(_wanted, out InventoryPaneList.PaneTypes type)) { _wanted = null; return; }
        if (gm.GameState != GameState.PLAYING || gm.IsInSceneTransition || !Deck.Every("open", 0.25, now)) return;
        var fsm = PlayMakerFSM.FindFsmOnGameObject(list.gameObject, "Inventory Control");
        var pane = list.GetPane(type);
        if (!fsm || !pane) { _wanted = null; return; }

        if (pd.isInventoryOpen)
        {
            if (pane.IsPaneActive) { if (_item == null || Point(pane)) _wanted = null; return; }
            if (_opened || !list.CanSwitchPanes) return;
            // What the shoulder buttons do, straight to the page asked for.
            if (fsm.FsmVariables.FindFsmInt("Target Pane Index") is FsmInt target) { target.Value = list.GetPaneIndex(pane); fsm.SendEvent("MOVE PANE TO"); }
            _opened = true;
            return;
        }
        if (_opened || !HeroController.instance.CanOpenInventory()) return;
        InventoryPaneList.SetNextOpen(_wanted);
        _opened = Menu.Press(fsm, listener =>
        {
            // The listener notes which page's own button was pressed.
            if (Peek.Get(listener, "StoreShortcut") is FsmEnum shortcut) shortcut.Value = type;
            if (Peek.Get(listener, "CurrentPaneIndex") is FsmInt index) index.Value = list.GetPaneIndex(pane);
        });
        if (!_opened) { _wanted = null; Deck.Say("The menu can't be opened right now."); }
    }

    /// <summary>Puts the game's cursor on the tapped tool's slot, or on the tool in the list.</summary>
    bool Point(InventoryPane pane)
    {
        var manager = pane.GetComponentInChildren<InventoryItemToolManager>();
        if (!manager) return true;
        InventoryItemSelectable spot = manager.GetComponentsInChildren<InventoryToolCrestSlot>().FirstOrDefault(s => s.EquippedItem && s.EquippedItem.name == _item);
        if (!spot) spot = manager.GetComponentsInChildren<InventoryItemTool>().FirstOrDefault(t => t.ItemData && t.ItemData.name == _item);
        if (!spot) return Time.unscaledTime > _until - 1;
        manager.SetSelected(spot, null);
        return true;
    }
}

internal static class Gear
{
    static readonly string[] Types = { "red", "blue", "yellow", "skill" };

    public static void Send(PlayerData pd)
    {
        var crest = ToolItemManager.GetCrestByName(pd.CurrentCrestID);
        var on = new List<object>();
        var worn = new HashSet<string>();
        if (crest)
        {
            var tools = ToolItemManager.GetEquippedToolsForCrest(crest.name);
            var saved = crest.SaveData.Slots;
            for (int i = 0; i < crest.Slots.Length; i++)
            {
                var slot = crest.Slots[i];
                bool locked = slot.IsLocked && (saved == null || i >= saved.Count || !saved[i].IsUnlocked);
                on.Add(Slot(tools != null && i < tools.Count ? tools[i] : null, slot.Type, locked, slot.Position, worn));
            }
        }
        foreach (var extra in pd.ExtraToolEquips.Enumerate())
        {
            var tool = string.IsNullOrEmpty(extra.Value.EquippedTool) ? null : ToolItemManager.GetToolByName(extra.Value.EquippedTool);
            if (tool) on.Add(Slot(tool, tool.Type, false, null, worn));
        }

        var items = new List<object>();
        foreach (var tool in ToolItemManager.GetAllTools())
            if (tool && tool.IsUnlockedNotHidden && !worn.Contains(tool.name)) items.Add(Row(tool, false));

        var look = crest ? crest.CrestSprite : null;
        Deck.Send("GEAR", Deck.Map(("weapon", Needle(pd)), ("slots", on), ("items", items),
            ("crest", crest ? Deck.Map(("id", crest.name), ("open", "Tools"), ("n", (string)crest.DisplayName), ("d", (string)crest.Description),
                ("i", Pictures.Want(look, 384, true)), ("w", look ? Deck.R(look.bounds.size.x) : 1f), ("h", look ? Deck.R(look.bounds.size.y) : 1f)) : null),
            ("colors", Enumerable.Range(0, 4).ToDictionary(i => Types[i], i => (object)Deck.Hex(GlobalSettings.UI.GetToolTypeColor((ToolItemType)i)))),
            ("canOpen", items.Count + worn.Count > 0 || crest)));
    }

    static object Slot(ToolItem tool, ToolItemType type, bool locked, Vector2? at, HashSet<string> worn)
    {
        var row = tool ? Row(tool, true) : Deck.Map(("open", "Tools"), ("type", Types[(int)type]));
        if (tool) worn.Add(tool.name);
        row["slot"] = Types[(int)type];
        if (locked) row["locked"] = true;
        if (at is Vector2 p) { row["x"] = Deck.R(p.x); row["y"] = Deck.R(p.y); }
        return row;
    }

    static Dictionary<string, object> Row(ToolItem tool, bool first)
    {
        var row = Deck.Map(("id", tool.name), ("open", "Tools"), ("n", (string)tool.DisplayName), ("d", (string)tool.Description),
            ("i", Pictures.Want(tool.InventorySpriteBase, 128, first)), ("type", Types[(int)tool.Type]));
        if (tool.IsAttackType() && tool.Type != ToolItemType.Skill && tool.BaseStorageAmount > 0)
        {
            row["left"] = tool.SavedData.AmountLeft;
            row["max"] = ToolItemManager.GetToolStorageAmount(tool);
        }
        return row;
    }

    static InventoryItemNail _nail;

    static object Needle(PlayerData pd)
    {
        if (!_nail) _nail = Resources.FindObjectsOfTypeAll<InventoryItemNail>().FirstOrDefault(n => n.gameObject.scene.IsValid());
        // The pane holds one drawing per upgrade and switches the right one on when it opens.
        var looks = _nail ? _nail.GetComponentsInChildren<SpriteRenderer>(true).Where(s => s.sprite).ToList() : new List<SpriteRenderer>();
        string name = "Nail" + (pd.nailUpgrades + 1);
        var look = looks.FirstOrDefault(s => s.name.Replace(" ", "") == name || s.transform.parent && s.transform.parent.name.Replace(" ", "") == name)
            ?? looks.Where(s => MapShot.On(s.transform, _nail.transform)).OrderByDescending(s => s.sprite.bounds.size.sqrMagnitude).FirstOrDefault();
        return Deck.Map(("id", "needle"), ("open", "Inv"), ("n", _nail ? Deck.Get("the needle's name", () => _nail.DisplayName) ?? "Needle" : "Needle"),
            ("d", _nail ? Deck.Get("the needle's text", () => _nail.Description) : null), ("i", look ? Pictures.Want(look.sprite, 256, true) : null), ("note", pd.nailDamage + " damage"));
    }
}
