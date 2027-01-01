using System.Collections.Generic;

namespace NailDeck;

/// <summary>What the page's buttons do, by the game's own rules. Each returns a short text when it could not be done, or null.</summary>
internal static class Taps
{
    public static bool CanChange => (PlayerData._instance.atBench || Cheats.Equip) && !BossSequenceController.BoundCharms;

    static string Why => BossSequenceController.BoundCharms ? "Your charms are bound" : "Rest on a bench to change charms";

    public static string Equip(int id)
    {
        if (!CanChange) return Why;
        var pd = PlayerData._instance;
        if (id < 1 || id > Reader.Charms || !Reader.Bool("gotCharm_" + id) || Reader.Bool("equippedCharm_" + id)) return null;
        if (Reader.Bool("brokenCharm_" + id)) return "This charm is broken";
        if (id == 36 && pd.royalCharmState < 3) return "Only half of this charm is here";
        int cost = Reader.Int("charmCost_" + id), free = pd.charmSlots - pd.charmSlotsFilled;
        // One free notch is enough for any charm once the player has found out about overcharming.
        if (cost > free && !Cheats.Notches && (free <= 0 || !pd.canOvercharm)) return "Not enough notches";
        pd.SetBool("equippedCharm_" + id, true);
        pd.EquipCharm(id);
        Settle();
        return null;
    }

    public static string Unequip(int id)
    {
        if (!CanChange) return Why;
        var pd = PlayerData._instance;
        if (id < 1 || id > Reader.Charms || !Reader.Bool("equippedCharm_" + id)) return null;
        if (id == 36 && pd.royalCharmState >= 4) return "This charm can't be taken off";
        pd.SetBool("equippedCharm_" + id, false);
        pd.UnequipCharm(id);
        Settle();
        return null;
    }

    static void Settle()
    {
        var pd = PlayerData._instance;
        pd.equippedCharms ??= new List<int>();
        int used = 0;
        foreach (int id in pd.equippedCharms) used += Reader.Int("charmCost_" + id);
        pd.charmSlotsFilled = used;
        SetOvercharm();
        HeroController._instance.CharmUpdate();
        // The charms' effects and the health bar listen for these, as after a change in the game's own menu.
        PlayMakerFSM.BroadcastEvent("CHARM INDICATOR CHECK");
        PlayMakerFSM.BroadcastEvent("CHARM EQUIP CHECK");
    }

    /// <summary>Overcharmed means double damage, unless the cheat for notches is on.</summary>
    public static void SetOvercharm()
    {
        var pd = PlayerData._instance;
        pd.overcharmed = pd.charmSlotsFilled > pd.charmSlots && !Cheats.Notches;
    }
}
