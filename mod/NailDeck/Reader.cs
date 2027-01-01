using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TeamCherry.Localization;
using UnityEngine;

namespace NailDeck;

/// <summary>Reads what the page shows. Nothing here changes the game or the save.</summary>
internal static class Reader
{
    public static bool InGame
    {
        get
        {
            var game = GameManager._instance;
            return game != null && PlayerData._instance != null && HeroController._instance != null && game.IsGameplayScene();
        }
    }

    static Dictionary<string, object> New() => new();

    /// <summary>One broken entry should not blank the whole page.</summary>
    static T Try<T>(Func<T> read, T otherwise = default)
    {
        try { return read(); }
        catch (Exception e) { Plugin.WarnOnce("reading " + read.Method.Name, e); return otherwise; }
    }

    /// <summary>The game's own text in the player's language, or the given English when it has none under that key.</summary>
    static string Text(string key, string sheet, string otherwise = "")
    {
        if (!Language.Has(key, sheet)) return otherwise;
        return (Language.Get(key, sheet) ?? otherwise).Replace("<br>", "\n").Replace("<page>", "\n\n").Replace("\r", "").Trim();
    }

    // Much of the save is numbered fields, such as charmCost_12. Looking one up by name is slow, so keep what was found.
    static readonly Dictionary<string, FieldInfo> Fields = new();

    static FieldInfo Field(string name)
    {
        if (!Fields.TryGetValue(name, out var field)) Fields[name] = field = typeof(PlayerData).GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        return field;
    }

    public static bool Bool(string name) => Field(name)?.GetValue(PlayerData._instance) is bool b && b;
    public static int Int(string name) => Field(name)?.GetValue(PlayerData._instance) is int i ? i : 0;

    public static Dictionary<string, object> Hud()
    {
        var hud = New();
        hud["play"] = InGame;
        if (!InGame) return hud;
        var pd = PlayerData._instance;
        hud["hp"] = pd.health;
        hud["hpMax"] = Try(() => pd.CurrentMaxHealth, pd.maxHealth);
        hud["blue"] = pd.healthBlue;
        hud["soul"] = pd.MPCharge;
        hud["soulMax"] = pd.maxMP;
        hud["spare"] = pd.MPReserve;
        hud["spareMax"] = pd.MPReserveMax;
        hud["geo"] = pd.geo;
        hud["essence"] = pd.hasDreamNail ? pd.dreamOrbs : -1;
        hud["bench"] = pd.atBench;
        hud["area"] = Try(() => Text(GameManager._instance.GetCurrentMapZone(), "Map Zones").Replace("\n", " "), "");
        return hud;
    }

    // ---- inventory ----

    static readonly Dictionary<string, Sprite> Art = new();
    static GameObject _artFrom;
    static float _nextArt;
    static int _artTries;

    /// <summary>
    /// The game's inventory is a set of objects with a picture each. Some say which part of the save they stand for, the rest
    /// can only be told apart by name.
    /// </summary>
    static void FindArt()
    {
        var inventory = GameManager._instance.inventoryFSM != null ? GameManager._instance.inventoryFSM.gameObject : null;
        if (inventory != _artFrom) { _artFrom = inventory; Art.Clear(); _artTries = 0; }
        if (inventory == null || _artTries >= 3 || Time.unscaledTime < _nextArt) return;
        _nextArt = Time.unscaledTime + 5f;
        _artTries++;
        foreach (var item in inventory.GetComponentsInChildren<InvItemDisplay>(true))
            if (item.activeSprite != null && !string.IsNullOrEmpty(item.playerDataBool)) Art["=" + item.playerDataBool] = item.activeSprite;
        foreach (var part in inventory.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (part.sprite == null) continue;
            var name = Plain(part.name);
            if (!Art.ContainsKey(name)) Art[name] = part.sprite;
            // A picture on a child called "Sprite" belongs to the item above it.
            var above = part.transform.parent == null ? "" : Plain(part.transform.parent.name);
            if (above.Length > 0 && !Art.ContainsKey(above)) Art[above] = part.sprite;
        }
        var nail = inventory.GetComponentInChildren<InvNailSprite>(true);
        if (nail != null)
        {
            var levels = new[] { nail.level1, nail.level2, nail.level3, nail.level4, nail.level5 };
            for (int i = 0; i < levels.Length; i++) Art["=nail" + i] = levels[i];
        }
    }

    static string Plain(string name) => new(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    static readonly HashSet<string> Missing = new();

    static int Picture(string field, string names)
    {
        if (Art.TryGetValue("=" + field, out var sprite) && sprite != null) return Pictures.Id(sprite);
        foreach (var name in names.Split(','))
            if (name.Length > 0 && Art.TryGetValue(name, out sprite) && sprite != null) return Pictures.Id(sprite);
        if (_artTries >= 3 && Missing.Add(field))
            Plugin.Log.LogInfo($"No picture for {field} ({names}). The inventory has: {string.Join(" ", Art.Keys.OrderBy(k => k))}");
        return 0;
    }

    /// <summary>id: the field in the save. key: its text, after INV_NAME_ and INV_DESC_. art: what its picture may be called.</summary>
    static void Add(List<object> list, string id, string key, string english, string art, int count = 1)
    {
        var entry = New();
        entry["id"] = id;
        entry["n"] = Text("INV_NAME_" + key, "UI", english);
        entry["d"] = Text("INV_DESC_" + key, "UI");
        entry["i"] = Picture(id, art);
        entry["c"] = count;
        list.Add(entry);
    }

    public static Dictionary<string, object> Items()
    {
        FindArt();
        var pd = PlayerData._instance;
        List<object> items = new(), moves = new(), spells = new();

        void Has(List<object> to, string field, string key, string english, string art) { if (Bool(field)) Add(to, field, key, english, art); }
        void Count(string field, string key, string english, string art) { if (Int(field) > 0) Add(items, field, key, english, art, Int(field)); }

        Count("ore", "ORE", "Pale Ore", "ore,paleore");
        Count("simpleKeys", "SIMPLEKEY", "Simple Key", "simplekey,simplekeys,key");
        Count("rancidEggs", "RANCIDEGG", "Rancid Egg", "rancidegg,rancideggs,egg");
        Count("trinket1", "TRINKET1", "Wanderer's Journal", "trinket1,wanderersjournal");
        Count("trinket2", "TRINKET2", "Hallownest Seal", "trinket2,hallownestseal,seal");
        Count("trinket3", "TRINKET3", "King's Idol", "trinket3,kingsidol,idol");
        Count("trinket4", "TRINKET4", "Arcane Egg", "trinket4,arcaneegg");
        Has(items, "hasLantern", "LANTERN", "Lumafly Lantern", "lantern,lumaflylantern");
        Has(items, "hasTramPass", "TRAM_PASS", "Tram Pass", "trampass,tram");
        Has(items, "hasQuill", "QUILL", "Quill", "quill,mapquill,mapandquill");
        Has(items, "hasCityKey", "CITYKEY", "City Crest", "citykey,citycrest");
        if (pd.hasSlykey && !pd.gaveSlykey) Add(items, "hasSlykey", "STOREKEY", "Shopkeeper's Key", "storekey,slykey,shopkey,shopkeeperskey");
        if (pd.hasWhiteKey && !pd.usedWhiteKey) Add(items, "hasWhiteKey", "WHITEKEY", "Elegant Key", "whitekey,elegantkey");
        if (pd.hasLoveKey && !pd.openedLoveDoor) Add(items, "hasLoveKey", "LOVEKEY", "Love Key", "lovekey");
        Has(items, "hasKingsBrand", "KINGSBRAND", "King's Brand", "kingsbrand,brand");
        if (pd.hasXunFlower) Add(items, "hasXunFlower", pd.xunFlowerBroken ? "FLOWER_BROKEN" : "FLOWER", pd.xunFlowerBroken ? "Ruined Flower" : "Delicate Flower", "xunflower,flower,delicateflower");
        Has(items, "hasGodfinder", "GODFINDER", "Godtuner", "godfinder,godtuner");
        Has(items, "hasHuntersMark", "HUNTERSMARK", "Hunter's Mark", "huntersmark,huntermark");

        if (pd.hasShadowDash) Add(moves, "hasShadowDash", "SHADOWDASH", "Shade Cloak", "shadowdash,shadecloak,shadowcloak,dash,dashcloak");
        else Has(moves, "hasDash", "DASH", "Mothwing Cloak", "dash,dashcloak,mothwingcloak");
        Has(moves, "hasWalljump", "WALLJUMP", "Mantis Claw", "walljump,mantisclaw");
        Has(moves, "hasSuperDash", "SUPERDASH", "Crystal Heart", "superdash,crystalheart");
        Has(moves, "hasDoubleJump", "DOUBLEJUMP", "Monarch Wings", "doublejump,monarchwings");
        Has(moves, "hasAcidArmour", "ACIDARMOUR", "Isma's Tear", "acidarmour,ismastear");
        if (pd.hasDreamNail) Add(moves, "hasDreamNail", pd.dreamNailUpgraded ? "DREAMNAIL_B" : "DREAMNAIL_A", "Dream Nail", "dreamnail");
        Has(moves, "hasDreamGate", "DREAMGATE", "Dreamgate", "dreamgate");

        void Spell(string field, string key, string english, string better, string art)
        {
            int level = Int(field);
            if (level > 0) Add(spells, field, key + Math.Min(level, 2), level > 1 ? better : english, art.Replace("#", Math.Min(level, 2).ToString()));
        }
        Spell("fireballLevel", "SPELL_FIREBALL", "Vengeful Spirit", "Shade Soul", "spellfireball#,fireball#,spellfireball,fireball");
        Spell("quakeLevel", "SPELL_QUAKE", "Desolate Dive", "Descending Dark", "spellquake#,quake#,spellquake,quake");
        Spell("screamLevel", "SPELL_SCREAM", "Howling Wraiths", "Abyss Shriek", "spellscream#,scream#,spellscream,scream");
        Has(spells, "hasCyclone", "ART_CYCLONE", "Cyclone Slash", "artcyclone,cyclone,cycloneslash");
        // Not a mistake: the save calls Dash Slash "upward" and Great Slash "dash", and the text keys do the same.
        Has(spells, "hasDashSlash", "ART_DASH", "Great Slash", "artdash,greatslash");
        Has(spells, "hasUpwardSlash", "ART_UPPER", "Dash Slash", "artupper,artuppercut,upwardslash");

        var page = New();
        page["items"] = items;
        page["moves"] = moves;
        page["spells"] = spells;
        page["nailDamage"] = pd.nailDamage;
        page["nail"] = pd.nailSmithUpgrades;
        page["nailArt"] = Picture("nail" + Mathf.Clamp(pd.nailSmithUpgrades, 0, 4), "nail");
        page["masks"] = pd.maxHealthBase;
        page["maskPieces"] = pd.heartPieces % 4;
        page["vessels"] = pd.MPReserveMax / 33;
        page["vesselPieces"] = pd.vesselFragments % 3;
        return page;
    }

    // ---- charms ----

    public const int Charms = 40;

    public static Dictionary<string, object> Gear()
    {
        var page = New();
        var pd = PlayerData._instance;
        page["change"] = Taps.CanChange;
        page["slots"] = pd.charmSlots;
        page["filled"] = pd.charmSlotsFilled;
        page["over"] = pd.overcharmed;
        page["owned"] = pd.charmsOwned;
        page["free"] = Cheats.Notches;
        var list = new List<object>();
        for (int id = 1; id <= Charms; id++)
        {
            if (!Bool("gotCharm_" + id)) continue;
            int n = id;
            bool broken = Bool("brokenCharm_" + id);
            string suffix = Suffix(id, broken);
            var entry = New();
            entry["id"] = id;
            entry["n"] = Text("CHARM_NAME_" + id + suffix, "UI", Text("CHARM_NAME_" + id, "UI", "Charm " + id));
            entry["d"] = Text("CHARM_DESC_" + id + suffix, "UI", Text("CHARM_DESC_" + id, "UI"));
            entry["i"] = Pictures.Id(Try(() => CharmArt(n)));
            entry["cost"] = Int("charmCost_" + id);
            entry["on"] = Bool("equippedCharm_" + id);
            if (broken) entry["broken"] = true;
            list.Add(entry);
        }
        page["charms"] = list;
        page["worn"] = (pd.equippedCharms ?? new List<int>()).Select(i => (object)i).ToList();   // in the order they were put on
        return page;
    }

    static string Suffix(int id, bool broken)
    {
        var pd = PlayerData._instance;
        if (broken) return "_BRK";
        return id switch
        {
            23 when pd.fragileHealth_unbreakable => "_G",
            24 when pd.fragileGreed_unbreakable => "_G",
            25 when pd.fragileStrength_unbreakable => "_G",
            36 => pd.royalCharmState >= 4 ? "_C" : pd.royalCharmState == 3 ? "_B" : "_A",
            40 when pd.grimmChildLevel == 5 => "_N",
            _ => "",
        };
    }

    static CharmDisplay _royal;

    static Sprite CharmArt(int id)
    {
        if (id == 36)
        {
            if (_royal == null) _royal = Resources.FindObjectsOfTypeAll<CharmDisplay>().FirstOrDefault(c => c.id == 36 && c.whiteCharm != null);
            int state = PlayerData._instance.royalCharmState;
            if (_royal != null && state >= 3) return state == 3 ? _royal.whiteCharm : _royal.blackCharm;
        }
        return CharmIconList.Instance == null ? null : CharmIconList.Instance.GetSprite(id);
    }

    // ---- progress ----

    static readonly int[] EssenceRewards = { 100, 200, 500, 700, 900, 1200, 1500, 1800, 2400 };

    /// <summary>
    /// Hollow Knight keeps no list of tasks, so this is what there is to collect and finish. Each only shows once the player
    /// has come across it, to give nothing away.
    /// </summary>
    public static Dictionary<string, object> Tasks()
    {
        FindArt();
        var pd = PlayerData._instance;
        var list = new List<object>();

        void Row(string id, string type, string color, string name, string about, bool main, int icon, params (string n, int have, int need)[] steps)
        {
            var entry = New();
            entry["id"] = id;
            entry["n"] = name;
            entry["d"] = about;
            entry["type"] = type;
            entry["color"] = color;
            entry["main"] = main;
            entry["done"] = steps.Length > 0 && steps.All(s => s.have >= s.need);
            entry["i"] = icon;
            entry["steps"] = steps.Select(s => (object)new Dictionary<string, object> { ["n"] = s.n, ["have"] = Math.Min(s.have, s.need), ["need"] = s.need }).ToList();
            list.Add(entry);
        }
        static int One(bool done) => done ? 1 : 0;
        const string Story = "#E8E0CF", Collect = "#C9A46B", Fight = "#C75B57", Self = "#7FA6CC";

        if (pd.dreamerScene1 || pd.hasDreamNail || pd.guardiansDefeated > 0)
            Row("dreamers", "Story", Story, "The Dreamers", "Three sleepers hold the seal on the Black Egg.", true, Picture("hasDreamNail", "dreamnail"),
                ("Lurien the Watcher", One(pd.lurienDefeated), 1), ("Monomon the Teacher", One(pd.monomonDefeated), 1), ("Herrah the Beast", One(pd.hegemolDefeated), 1));
        if (pd.troupeInTown || pd.metGrimm)
        {
            if (pd.defeatedNightmareGrimm || pd.destroyedNightmareLantern) Row("troupe", "Story", Story, "The Grimm Troupe", "The ritual has ended.", false, 0, ("Ritual", 1, 1));
            else Row("troupe", "Story", Story, "The Grimm Troupe", "Gather flames for the ritual with Grimmchild equipped.", false, 0, ("Flames", pd.flamesCollected, Math.Max(1, pd.flamesRequired)));
        }
        if (pd.metXun) Row("flower", "Story", Story, "The Delicate Flower", "Carry the flower across Hallownest without being hit.", false, Picture("hasXunFlower", "xunflower,flower"), ("Delivered", One(pd.xunFlowerGiven), 1));
        if (pd.grubsCollected > 0) Row("grubs", "Collect", Collect, "Lost Grubs", "Free the grubs and visit their father for a reward.", false, 0, ("Grubs", pd.grubsCollected, 46), ("Rewards", pd.grubRewards, 46));
        if (pd.hasDreamNail)
        {
            int next = EssenceRewards.FirstOrDefault(r => r > pd.dreamOrbs);
            Row("essence", "Collect", Collect, "Essence", next > 0 ? "Bring enough to the Seer for the next reward." : "Enough for every reward of the Seer.", false, Picture("hasDreamNail", "dreamnail"),
                next > 0 ? ("Next reward", pd.dreamOrbs, next) : ("Essence", 2400, 2400));
        }
        Row("nail", "Strength", Self, "The Nail", "The Nailsmith hones it for geo and Pale Ore.", false, Picture("nail" + Mathf.Clamp(pd.nailSmithUpgrades, 0, 4), "nail"), ("Upgrades", pd.nailSmithUpgrades, 4));
        Row("masks", "Strength", Self, "Mask Shards", "Four shards make another mask.", false, 0, ("Shards", (pd.maxHealthBase - 5) * 4 + pd.heartPieces % 4, 16));
        Row("vessels", "Strength", Self, "Vessel Fragments", "Three fragments make another Soul Vessel.", false, 0, ("Fragments", pd.MPReserveMax / 33 * 3 + pd.vesselFragments % 3, 9));
        if (pd.hasCharm) Row("charms", "Collect", Collect, "Charms", "Found, bought and earned all over Hallownest.", false, 0, ("Charms", pd.charmsOwned, Charms), ("Notches", pd.charmSlots, 11));
        if (pd.hasMap) Row("maps", "Collect", Collect, "Maps", "Listen for Cornifer's humming, or buy what you missed from Iselda.", false, Picture("hasQuill", "quill,mapquill"), ("Areas", MapPicture.Owned.Values.Count(Bool), MapPicture.Owned.Count));
        if (pd.colosseumBronzeOpened || pd.seenColosseumTitle)
            Row("colosseum", "Battle", Fight, "Colosseum of Fools", "Three trials, each harder than the last.", false, 0,
                ("Trial of the Warrior", One(pd.colosseumBronzeCompleted), 1), ("Trial of the Conqueror", One(pd.colosseumSilverCompleted), 1), ("Trial of the Fool", One(pd.colosseumGoldCompleted), 1));
        if (pd.godseekerUnlocked || pd.enteredGGAtrium)
        {
            var doors = new[] { pd.bossDoorStateTier1, pd.bossDoorStateTier2, pd.bossDoorStateTier3, pd.bossDoorStateTier4, pd.bossDoorStateTier5 };
            Row("pantheons", "Battle", Fight, "Pantheons", "The gods of Godhome.", false, Picture("hasGodfinder", "godfinder"), doors.Select((d, i) => ("Pantheon " + (i + 1), One(d.completed), 1)).ToArray());
        }
        var page = New();
        page["tasks"] = list;
        page["percent"] = pd.unlockedCompletionRate ? Mathf.RoundToInt(pd.completionPercentage) : -1;   // the game keeps it hidden until then
        return page;
    }

    // ---- journal ----

    static JournalList _journal;
    static float _nextJournal;
    static int _journalKey = -1;

    public static void ForgetJournal() => _journalKey = -1;

    /// <summary>Null while nothing was defeated since the last time: it is by far the longest list to put together.</summary>
    public static Dictionary<string, object> Journal()
    {
        var pd = PlayerData._instance;
        if (_journal == null && Time.unscaledTime >= _nextJournal)
        {
            _nextJournal = Time.unscaledTime + 3f;
            _journal = Resources.FindObjectsOfTypeAll<JournalList>().FirstOrDefault(j => j.gameObject.scene.IsValid() && j.list != null && j.list.Length > 0);
        }
        var entries = _journal == null ? new List<JournalEntryStats>() : _journal.list.Where(o => o != null).Select(o => o.GetComponent<JournalEntryStats>()).Where(e => e != null).ToList();

        int key = 17 + entries.Count;
        foreach (var e in entries) key = key * 31 + Int("kills" + e.playerDataName) * 2 + (Bool("killed" + e.playerDataName) ? 1 : 0);
        key &= int.MaxValue;
        if (key == _journalKey) return null;
        _journalKey = key;

        var list = new List<object>();
        int complete = 0;
        foreach (var e in entries)
        {
            if (!Bool("killed" + e.playerDataName)) continue;
            int left = Mathf.Max(0, Int("kills" + e.playerDataName));   // the save counts down to the hunter's notes
            var icon = Try(() => e.portrait != null && e.portrait.GetComponent<SpriteRenderer>() is { } r ? r.sprite : null);
            var entry = New();
            entry["id"] = e.playerDataName;
            entry["n"] = Text("NAME_" + e.convoName, "Journal", e.convoName);
            entry["d"] = Text("DESC_" + e.convoName, "Journal");
            entry["notes"] = left == 0 ? Text("NOTE_" + e.convoName, "Journal") : "";
            entry["i"] = Pictures.Id(icon != null ? icon : e.sprite, 96);
            entry["p"] = Pictures.Id(e.sprite != null ? e.sprite : icon, 420);
            entry["left"] = left;
            list.Add(entry);
            if (left == 0) complete++;
        }
        var page = New();
        page["list"] = list;
        page["complete"] = complete;
        page["total"] = pd.journalEntriesTotal > 0 ? pd.journalEntriesTotal : entries.Count;
        page["has"] = pd.hasJournal;
        return page;
    }
}
