using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace NailDeck;

/// <summary>Cheats, all off until turned on from the page. The choice is kept in BepInEx/config, not in the save.</summary>
internal static class Cheats
{
    static readonly Dictionary<string, ConfigEntry<int>> All = new();

    static ConfigEntry<int> _health, _soul, _notches, _jump, _equip, _compass, _damage;

    public static bool Health => _health.Value > 0;
    public static bool Soul => _soul.Value > 0;
    public static bool Notches => _notches.Value > 0;
    public static bool Jump => _jump.Value > 0;
    public static bool Equip => _equip.Value > 0;
    public static bool Compass => _compass.Value > 0;
    public static int Damage => Mathf.Clamp(_damage.Value, 1, 10);

    static bool? _notchesApplied;

    public static readonly Type[] Patches = { typeof(KeepHealth), typeof(KeepSoul), typeof(AirJump), typeof(MoreDamage) };

    public static void Load(ConfigFile config)
    {
        ConfigEntry<int> Add(string name, int off, string text) => All[name] = config.Bind("Cheats", name, off, text);
        _health = Add("health", 0, "1: hits take no health.");
        _soul = Add("soul", 0, "1: soul stays full, so Focus can always heal.");
        _notches = Add("notches", 0, "1: charms fit without enough notches, and too many do no harm.");
        _jump = Add("jump", 0, "1: jump again in mid-air without limit.");
        _equip = Add("equip", 0, "1: change charms on the bottom screen without a bench.");
        _compass = Add("compass", 0, "1: the bottom screen shows where you are without the Wayward Compass.");
        _damage = Add("damage", 1, "Damage dealt is multiplied by this, 1 to 10.");
    }

    public static Dictionary<string, object> State()
    {
        var state = new Dictionary<string, object>();
        foreach (var e in All) state[e.Key] = e.Value.Value;
        return state;
    }

    public static void Set(string name, int value)
    {
        if (All.TryGetValue(name, out var entry)) entry.Value = Mathf.Clamp(value, 0, 10);
    }

    /// <summary>Four times a second.</summary>
    public static void Tick()
    {
        if (!Reader.InGame) return;
        var hero = HeroController._instance;
        var pd = PlayerData._instance;
        if (_notchesApplied != Notches)
        {
            if (Notches || _notchesApplied != null) Taps.SetOvercharm();
            _notchesApplied = Notches;
        }
        if (!hero.acceptingInput || hero.cState.dead) return;   // not during cutscenes, benches or a death
        if (Health && pd.health > 0 && pd.health < pd.CurrentMaxHealth) hero.MaxHealthKeepBlue();
        if (Soul) FillSoul(hero, pd);
    }

    static void FillSoul(HeroController hero, PlayerData pd)
    {
        int room = pd.maxMP - pd.MPCharge + pd.MPReserveMax - pd.MPReserve;
        if (room > 0) hero.AddMPCharge(room);
    }

    public static string Give(string what)
    {
        var hero = HeroController._instance;
        var pd = PlayerData._instance;
        if (hero.cState.dead) return null;
        switch (what)
        {
            case "health": hero.MaxHealthKeepBlue(); return "Healed";
            case "soul": FillSoul(hero, pd); return "Soul refilled";
            case "geo": hero.AddGeo(500); return "+500 geo";
            case "essence":
                if (!pd.hasDreamNail) return "You need the Dream Nail first";
                pd.dreamOrbs += 100;
                return "+100 essence";
            default: return null;
        }
    }

    // Every hit, hazard and curse takes health and soul through these two methods, so the game still reacts to a hit:
    // the Knight flinches, and spikes lead back to safe ground.

    [HarmonyPatch(typeof(PlayerData), nameof(PlayerData.TakeHealth))]
    static class KeepHealth
    {
        static bool Prefix() => !Health;
    }

    [HarmonyPatch(typeof(PlayerData), nameof(PlayerData.TakeMP))]
    static class KeepSoul
    {
        static bool Prefix() => !Soul;
    }

    [HarmonyPatch(typeof(HeroController), nameof(HeroController.CanInfiniteAirJump))]
    static class AirJump
    {
        // The game has this ability in the save data. It is lent for the length of the question, so it never gets saved
        // and the game's own rule still decides when a jump is possible.
        static void Prefix(out bool __state)
        {
            __state = PlayerData._instance.infiniteAirJump;
            if (Jump) PlayerData._instance.infiniteAirJump = true;
        }

        static void Postfix(bool __state) => PlayerData._instance.infiniteAirJump = __state;
    }

    [HarmonyPatch(typeof(HealthManager), nameof(HealthManager.Hit))]
    static class MoreDamage
    {
        static void Prefix(ref HitInstance hitInstance)
        {
            // Not acid and other hazards of the world.
            if (Damage > 1 && hitInstance.AttackType is (AttackTypes.Nail or AttackTypes.Spell or AttackTypes.SharpShadow or AttackTypes.NailBeam or AttackTypes.Generic))
                hitInstance.DamageDealt *= Damage;
        }
    }
}
