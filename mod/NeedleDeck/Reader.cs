using System;
using System.Collections.Generic;
using System.Linq;
using GlobalEnums;
using TeamCherry.Localization;
using UnityEngine;

namespace NeedleDeck;

/// <summary>
/// Reads what the page shows. Which of the game's lists can be read without changing them, and what each one means, was
/// learned from SilksongAndroid (MIT). In particular CollectableItemManager.GetCollectedItems() must not be called: it
/// rebuilds the list the game's own inventory uses.
/// </summary>
internal static class Reader
{
    public static bool InGame
    {
        get
        {
            var game = GameManager._instance;
            return game != null && PlayerData.HasInstance && HeroController._instance != null && game.IsGameplayScene();
        }
    }

    static Dictionary<string, object> New() => new();

    /// <summary>One broken entry should not blank the whole page.</summary>
    static T Try<T>(Func<T> read, T otherwise = default)
    {
        try { return read(); }
        catch (Exception e) { Plugin.WarnOnce("reading " + read.Method.Name, e); return otherwise; }
    }

    static string Text(LocalisedString text) => text.IsEmpty ? "" : Clean(text.ToString());
    static string Clean(string text) => (text ?? "").Replace("<br>", "\n").Replace("\r", "").Trim();

    public static Dictionary<string, object> Hud()
    {
        var hud = New();
        hud["play"] = InGame;
        if (!InGame) return hud;
        var pd = PlayerData.instance;
        hud["hp"] = pd.health;
        hud["hpMax"] = pd.CurrentMaxHealth;
        hud["blue"] = pd.healthBlue;
        hud["silk"] = pd.silk;
        hud["silkMax"] = pd.CurrentSilkMax;
        hud["geo"] = pd.geo;
        hud["shards"] = pd.ShellShards;
        hud["bench"] = pd.atBench;
        hud["area"] = Try(Area, "");
        return hud;
    }

    static string Area()
    {
        var map = GameManager._instance.gameMap;
        var zone = map != null ? map.GetCurrentMapZone() : MapZone.NONE;
        return zone == MapZone.NONE ? "" : Clean(Language.Get(zone.ToString(), "Map Zones")).Replace("\n", " ");
    }

    // ---- inventory ----

    static InventoryPaneList _panes;
    static float _nextPanes;

    /// <summary>The game's own inventory, which holds the art for Hornet's equipment. Null until the game has built it.</summary>
    static InventoryPaneList Panes
    {
        get
        {
            if (_panes == null && Time.unscaledTime >= _nextPanes)
            {
                _nextPanes = Time.unscaledTime + 3f;
                _panes = Resources.FindObjectsOfTypeAll<InventoryPaneList>().FirstOrDefault(p => p.gameObject.scene.IsValid());
            }
            return _panes;
        }
    }

    public static Dictionary<string, object> Items()
    {
        var page = New();
        var list = new List<object>();
        var manager = CollectableItemManager.Instance;
        if (manager != null)
            foreach (var item in manager.GetAllCollectables())
            {
                if (item == null || !Try(() => item.IsVisible)) continue;
                int count = Try(() => item.CollectedAmount);
                var entry = New();
                entry["id"] = item.name;
                entry["n"] = Try(() => Clean(item.GetDisplayName(CollectableItem.ReadSource.Inventory)), item.name);
                entry["d"] = Try(() => Description(item), "");
                entry["i"] = Pictures.Id(Try(() => item.GetIcon(CollectableItem.ReadSource.Inventory)));
                entry["c"] = count;
                if (Try(() => item.IsConsumable())) entry["use"] = count > 0 && Try(() => item.CanConsumeRightNow());
                list.Add(entry);
            }
        page["items"] = list;

        var pd = PlayerData.instance;
        page["needle"] = pd.nailUpgrades;
        page["needleDamage"] = pd.nailDamage;
        page["masks"] = pd.maxHealthBase;
        page["maskPieces"] = pd.heartPieces;
        page["spool"] = pd.silkMax;
        page["spoolPieces"] = pd.silkSpoolParts;
        page["hearts"] = pd.silkRegenMax;
        page["abilities"] = Try(Abilities, new List<object>());
        return page;
    }

    static string Description(CollectableItem item)
    {
        var lines = new List<string> { Clean(item.GetDescription(CollectableItem.ReadSource.Inventory)) };
        var uses = item.GetUseResponseDescriptions();
        if (uses != null) lines.AddRange(uses.Select(Clean));
        return string.Join("\n\n", lines.Where(l => l.Length > 0));
    }

    /// <summary>Swift Step, Clawline and so on, once learned: the game's own test decides.</summary>
    static List<object> Abilities()
    {
        var list = new List<object>();
        if (Panes == null) return list;
        foreach (var ability in Panes.GetComponentsInChildren<InventoryItemConditional>(true))
        {
            if (ability.transform.parent == null || ability.transform.parent.name != "Radial Layout") continue;
            if (ability.Test != null && !ability.Test.IsFulfilled) continue;
            var art = ability.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(r => r.sprite != null && r.name.IndexOf("Orb", StringComparison.OrdinalIgnoreCase) < 0)
                .OrderByDescending(r => r.sprite.bounds.size.x * r.sprite.bounds.size.y).FirstOrDefault();
            var name = Clean(ability.DisplayName);   // empty while the game's inventory is closed
            var entry = New();
            entry["n"] = name.Length > 0 ? name : ability.name;
            entry["d"] = Clean(ability.Description);
            entry["i"] = art == null ? 0 : Pictures.Id(art.sprite);
            list.Add(entry);
        }
        return list;
    }

    // ---- crests and tools ----

    public static Dictionary<string, object> Gear()
    {
        var page = New();
        var pd = PlayerData.instance;
        page["change"] = Taps.CanChange;
        page["cursed"] = Taps.Cursed;
        var crest = ToolItemManager.GetCrestByName(pd.CurrentCrestID);
        if (crest != null) page["crest"] = CrestCard(crest, true);

        var crests = new List<object>();
        foreach (var c in ToolItemManager.GetAllCrests())
            if (c != null && Try(() => c.IsVisible)) crests.Add(CrestCard(c, false));
        page["crests"] = crests;

        var extra = new List<object>();
        foreach (var slot in Taps.ExtraSlots())
        {
            var entry = New();
            entry["type"] = slot.type.ToString();
            entry["tool"] = pd.ExtraToolEquips.GetData(slot.id).EquippedTool ?? "";
            extra.Add(entry);
        }
        page["extra"] = extra;

        var tools = new List<object>();
        foreach (var tool in ToolItemManager.GetAllTools())
        {
            if (tool == null || !Try(() => tool.IsUnlockedNotHidden)) continue;
            var entry = New();
            entry["id"] = tool.name;
            entry["n"] = Try(() => Text(tool.DisplayName), tool.name);
            entry["d"] = Try(() => Text(tool.Description), "");
            entry["i"] = Pictures.Id(Try(() => tool.InventorySpriteBase));
            entry["type"] = tool.Type.ToString();
            entry["on"] = Try(() => ToolItemManager.IsToolEquipped(tool.name));
            if (Try(() => tool.IsAttackType() && tool.HasLimitedUses()))
            {
                entry["left"] = Try(() => tool.SavedData.AmountLeft);
                entry["max"] = Try(() => ToolItemManager.GetToolStorageAmount(tool));
            }
            tools.Add(entry);
        }
        page["tools"] = tools;
        var key = Try(Taps.SlotKey);
        page["keys"] = key == null ? 0 : key.CollectedAmount;
        return page;
    }

    static Dictionary<string, object> CrestCard(ToolCrest crest, bool full)
    {
        var card = New();
        card["id"] = crest.name;
        card["n"] = Try(() => Text(crest.DisplayName), crest.name);
        card["d"] = Try(() => Text(crest.Description), "");
        var art = crest.CrestSprite;
        card["i"] = Pictures.Id(art, 480);
        if (!full) return card;
        // Slot positions are in the same units as the crest's picture, from its middle.
        card["w"] = art == null ? 0f : art.bounds.size.x;
        card["h"] = art == null ? 0f : art.bounds.size.y;
        var held = ToolItemManager.GetEquippedToolsForCrest(crest.name);
        var slots = new List<object>();
        for (int i = 0; crest.Slots != null && i < crest.Slots.Length; i++)
        {
            var slot = crest.Slots[i];
            var entry = New();
            entry["x"] = slot.Position.x;
            entry["y"] = slot.Position.y;
            entry["type"] = slot.Type.ToString();
            entry["bind"] = slot.IsAttackType() ? slot.AttackBinding.ToString() : "";
            entry["locked"] = !Taps.IsOpen(crest, i);
            entry["tool"] = held != null && i < held.Count && held[i] != null ? held[i].name : "";
            slots.Add(entry);
        }
        card["slots"] = slots;
        return card;
    }

    // ---- tasks ----

    public static Dictionary<string, object> Tasks()
    {
        var page = New();
        var list = new List<object>();
        foreach (var quest in QuestManager.GetAllQuests())
        {
            // A task that was not accepted yet would be a spoiler.
            if (quest == null || !Try(() => quest.IsAccepted) || Try(() => quest.IsHidden)) continue;
            var entry = New();
            var full = quest as FullQuestBase;
            bool done = full != null && Try(() => full.IsCompleted);
            entry["id"] = quest.name;
            entry["n"] = Try(() => Text(quest.DisplayName), quest.name);
            entry["d"] = Try(() => Clean(quest.GetDescription(BasicQuestBase.ReadSource.Inventory)), "");
            entry["main"] = quest is MainQuest;
            entry["done"] = done;
            entry["ready"] = !done && full != null && Try(() => full.CanComplete);
            var type = Try(() => quest.QuestType);
            if (type != null)
            {
                entry["type"] = Clean(type.DisplayName);
                entry["color"] = "#" + ColorUtility.ToHtmlStringRGB(type.TextColor);
                entry["i"] = Pictures.Id(type.Icon);
            }
            var steps = new List<object>();
            if (full != null && !done)
                foreach (var (target, count) in Try(() => full.TargetsAndCounters.ToList(), new()))
                {
                    if (target.Count <= 0 || target.HideInCount) continue;
                    var step = New();
                    step["n"] = Try(() => !target.ItemName.IsEmpty ? Text(target.ItemName) : target.Counter != null ? Clean(target.Counter.GetUIMsgName()) : "", "");
                    step["have"] = Math.Min(count, target.Count);
                    step["need"] = target.Count;
                    steps.Add(step);
                }
            entry["steps"] = steps;
            list.Add(entry);
        }
        page["tasks"] = list;
        return page;
    }

    // ---- journal ----

    static int _journalKey = -1;

    public static void ForgetJournal() => _journalKey = -1;

    /// <summary>Null while nothing was defeated since the last time: it is by far the longest list to put together.</summary>
    public static Dictionary<string, object> Journal()
    {
        int key = 17;
        foreach (var record in EnemyJournalManager.GetAllEnemies())
            if (record != null) key = key * 31 + Try(() => record.KillCount) * 2 + (Try(() => record.IsVisible) ? 1 : 0);
        key &= int.MaxValue;
        if (key == _journalKey) return null;
        _journalKey = key;
        var page = New();
        var list = new List<object>();
        var all = EnemyJournalManager.GetRequiredEnemies();
        int complete = 0;
        foreach (var record in EnemyJournalManager.GetAllEnemies())
        {
            if (record == null || !Try(() => record.IsVisible)) continue;
            int kills = Try(() => record.KillCount), need = Try(() => record.KillsRequired);
            var entry = New();
            entry["id"] = record.name;
            entry["n"] = Try(() => Text(record.DisplayName), record.name);
            entry["d"] = Try(() => Text(record.Description), "");
            entry["notes"] = kills >= need ? Try(() => Text(record.Notes), "") : "";
            entry["i"] = Pictures.Id(Try(() => record.IconSprite) ?? record.EnemySprite, 96);
            entry["p"] = Pictures.Id(Try(() => record.EnemySprite) ?? record.IconSprite, 420);
            entry["k"] = kills;
            entry["r"] = need;
            list.Add(entry);
            if (kills >= need && all.Contains(record)) complete++;
        }
        page["list"] = list;
        page["complete"] = complete;
        page["total"] = all.Count;
        return page;
    }
}
