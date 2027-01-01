using System;
using System.Collections.Generic;
using System.Linq;
using GlobalSettings;
using UnityEngine;

namespace NeedleDeck;

/// <summary>
/// What the page's buttons do, by the game's own rules: gear changes only on a bench (unless that cheat is on), items only
/// when they can be used. The steps follow SilksongAndroid's bottom screen (MIT). Each returns a short text when it could
/// not be done, or null.
/// </summary>
internal static class Taps
{
    const string NoBench = "Rest on a bench to change gear";
    static float _nextUse;

    public static bool Cursed => Gameplay.CursedCrest != null && Gameplay.CursedCrest.IsEquipped;
    public static bool CanChange => PlayerData.instance.atBench || Cheats.Equip;

    // ---- items ----

    public static string Use(string id)
    {
        var item = CollectableItemManager.Instance?.GetAllCollectables().FirstOrDefault(i => i != null && i.name == id);
        if (item == null || Time.unscaledTime < _nextUse) return null;
        int before = item.CollectedAmount;
        if (before <= 0 || !item.IsConsumable()) return null;
        if (!item.CanConsumeRightNow()) return "Can't use that right now";
        _nextUse = Time.unscaledTime + 1f;   // a double tap should not spend two
        if (item.TakeItemOnConsume)
        {
            item.Take(1, false);
            if (item.CollectedAmount >= before) return "Can't use that right now";   // not taken, so it must not pay out
        }
        item.ConsumeItemResponse();
        return null;
    }

    // ---- crests and tools ----

    public static string Crest(string id)
    {
        if (!CanChange) return NoBench;
        var now = ToolItemManager.GetCrestByName(PlayerData.instance.CurrentCrestID);
        if (Cursed || now != null && now.IsHidden) return "This crest can't be taken off";
        var crest = ToolItemManager.GetCrestByName(id);
        if (crest == null || !crest.IsVisible) return null;
        ToolItemManager.SetEquippedCrest(id);
        ToolItemManager.SendEquippedChangedEvent();
        return null;
    }

    public static string Unequip(string id)
    {
        if (!CanChange) return NoBench;
        if (Cursed) return "Cursed: tools can't be changed";
        var tool = ToolItemManager.GetToolByName(id);
        if (tool != null) ToolItemManager.UnequipTool(tool);
        return null;
    }

    public static string Equip(string id)
    {
        if (!CanChange) return NoBench;
        if (Cursed) return "Cursed: tools can't be changed";
        var tool = ToolItemManager.GetToolByName(id);
        if (tool == null || !tool.IsUnlockedNotHidden || ToolItemManager.IsToolEquipped(id)) return null;
        var pd = PlayerData.instance;
        var crest = ToolItemManager.GetCrestByName(pd.CurrentCrestID);
        if (crest == null || crest.Slots == null) return null;

        var held = ToolItemManager.GetEquippedToolsForCrest(crest.name);
        var names = new List<string>();
        for (int i = 0; i < crest.Slots.Length; i++) names.Add(held != null && i < held.Count && held[i] != null ? held[i].name : "");

        // The first empty slot of the tool's colour, on the crest and then beside it; with none empty, the first one is swapped.
        var fits = Enumerable.Range(0, crest.Slots.Length).Where(i => crest.Slots[i].Type == tool.Type && IsOpen(crest, i)).ToList();
        var extra = ExtraSlots().Where(s => s.type == tool.Type).ToList();
        int slot = fits.FindIndex(i => names[i] == "");
        int beside = extra.FindIndex(s => string.IsNullOrEmpty(pd.ExtraToolEquips.GetData(s.id).EquippedTool));
        if (slot < 0 && beside < 0)
        {
            if (fits.Count > 0) slot = 0;
            else if (extra.Count > 0) beside = 0;
            else return "This crest has no slot for that";
        }
        if (slot >= 0)
        {
            names[fits[slot]] = tool.name;
            ToolItemManager.SetEquippedTools(crest.name, names);
        }
        else ToolItemManager.SetExtraEquippedTool(extra[beside].id, tool);
        ToolItemManager.SendEquippedChangedEvent();
        return null;
    }

    public static bool IsOpen(ToolCrest crest, int slot)
    {
        if (!crest.Slots[slot].IsLocked) return true;
        var saved = crest.SaveData.Slots;
        return saved != null && slot < saved.Count && saved[slot].IsUnlocked;
    }

    public static string Unlock(int slot)
    {
        if (!CanChange) return NoBench;
        var crest = ToolItemManager.GetCrestByName(PlayerData.instance.CurrentCrestID);
        if (crest?.Slots == null || slot < 0 || slot >= crest.Slots.Length || IsOpen(crest, slot)) return null;
        var key = SlotKey();
        if (key == null || key.CollectedAmount <= 0) return "You have nothing to open this slot with";
        var equips = PlayerData.instance.ToolEquips;
        var data = equips.GetData(crest.name);
        data.Slots ??= new List<ToolCrestsData.SlotData>();
        while (data.Slots.Count <= slot) data.Slots.Add(default);
        var saved = data.Slots[slot];
        saved.IsUnlocked = true;
        data.Slots[slot] = saved;
        equips.SetData(crest.name, data);
        key.Take(1, false);
        ToolItemManager.SendEquippedChangedEvent(true);
        return null;
    }

    static CollectableItem _key;
    static InventoryFloatingToolSlots _floating;
    static float _nextKey, _nextFloating;

    /// <summary>The item that opens a locked slot.</summary>
    public static CollectableItem SlotKey()
    {
        if (_key == null && Time.unscaledTime >= _nextKey)
        {
            _nextKey = Time.unscaledTime + 3f;
            _key = Resources.FindObjectsOfTypeAll<InventoryItemToolManager>().Select(m => m.SlotUnlockItem).FirstOrDefault(i => i != null);
        }
        return _key;
    }

    /// <summary>The slots beside the crest that work with every crest, once earned.</summary>
    public static List<(string id, ToolItemType type)> ExtraSlots()
    {
        var list = new List<(string, ToolItemType)>();
        if (_floating == null && Time.unscaledTime >= _nextFloating)
        {
            _nextFloating = Time.unscaledTime + 3f;
            _floating = Resources.FindObjectsOfTypeAll<InventoryFloatingToolSlots>().FirstOrDefault(f => f.gameObject.scene.IsValid());
        }
        if (_floating == null || _floating.configs == null || Cursed) return list;
        var config = _floating.configs.LastOrDefault(c => c != null && (c.Condition == null || c.Condition.IsFulfilled));
        if (config?.Slots != null)
            foreach (var slot in config.Slots)
                if (slot != null && !string.IsNullOrEmpty(slot.Id)) list.Add((slot.Id, slot.Type));
        return list;
    }
}
