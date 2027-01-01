using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace NeedleDeck;

/// <summary>Cheats, all off until turned on from the page. The choice is kept in BepInEx/config, not in the save.</summary>
internal static class Cheats
{
    static readonly Dictionary<string, ConfigEntry<int>> All = new();

    static ConfigEntry<int> _health, _silk, _tools, _jump, _equip, _compass, _damage;

    public static bool Health => _health.Value > 0;
    public static bool Silk => _silk.Value > 0;
    public static bool Jump => _jump.Value > 0;
    public static bool Equip => _equip.Value > 0;
    public static bool Compass => _compass.Value > 0;
    public static int Damage => Mathf.Clamp(_damage.Value, 1, 10);

    static bool _toolsApplied, _equipApplied;

    public static readonly Type[] Patches = { typeof(KeepHealth), typeof(KeepSilk), typeof(AirJump), typeof(MoreDamage) };

    public static void Load(ConfigFile config)
    {
        ConfigEntry<int> Add(string name, int off, string text) => All[name] = config.Bind("Cheats", name, off, text);
        _health = Add("health", 0, "1: hits take no health.");
        _silk = Add("silk", 0, "1: silk stays full, so Bind can always heal.");
        _tools = Add("tools", 0, "1: tools never run out.");
        _jump = Add("jump", 0, "1: jump again in mid-air without limit.");
        _equip = Add("equip", 0, "1: change crests and tools without a bench.");
        _compass = Add("compass", 0, "1: the bottom screen shows where you are without the Compass.");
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
        // The game has its own switches for these two. They are only touched when ours change, in case another mod uses them.
        bool tools = _tools.Value > 0;
        if (tools != _toolsApplied) { ToolItemManager.IsInfiniteToolUseEnabled = tools; _toolsApplied = tools; }
        if (Equip != _equipApplied) { CheatManager.CanChangeEquipsAnywhere = Equip; _equipApplied = Equip; }

        if (!Reader.InGame) return;
        var hero = HeroController._instance;
        var pd = PlayerData.instance;
        if (!hero.acceptingInput || hero.cState.dead) return;   // not during cutscenes, benches or a death
        if (Health && pd.health > 0 && pd.health < pd.CurrentMaxHealth) hero.RefillHealthToMax();
        if (Silk && pd.silk < pd.CurrentSilkMax) hero.RefillSilkToMaxSilent();
        if (tools) RefillTools();
    }

    static void RefillTools()
    {
        foreach (var tool in ToolItemManager.GetCurrentEquippedTools())
        {
            if (tool == null || !tool.IsAttackType() || !tool.HasLimitedUses()) continue;
            int full = ToolItemManager.GetToolStorageAmount(tool);
            var data = tool.SavedData;
            if (data.AmountLeft >= full) continue;
            data.AmountLeft = full;
            tool.SavedData = data;
            var binding = ToolItemManager.GetAttackToolBinding(tool);
            if (binding.HasValue) ToolItemManager.ReportBoundAttackToolUpdated(binding.Value);
        }
    }

    public static string Give(string what)
    {
        var hero = HeroController._instance;
        if (hero.cState.dead) return null;
        switch (what)
        {
            case "health": hero.RefillHealthToMax(); return "Healed";
            case "silk": hero.RefillSilkToMax(); return "Silk refilled";
            case "rosaries": hero.AddGeo(500); return "+500 rosaries";
            case "shards": hero.AddShards(100); return "+100 shell shards";
            default: return null;
        }
    }

    // Every hit, hazard and curse takes health and silk through these two methods, so the game still reacts to a hit:
    // Hornet flinches, and spikes put her back on safe ground.

    [HarmonyPatch(typeof(PlayerData), nameof(PlayerData.TakeHealth))]
    static class KeepHealth
    {
        static bool Prefix() => !Health;
    }

    [HarmonyPatch(typeof(PlayerData), nameof(PlayerData.TakeSilk))]
    static class KeepSilk
    {
        static bool Prefix() => !Silk;
    }

    [HarmonyPatch(typeof(HeroController), nameof(HeroController.CanInfiniteAirJump))]
    static class AirJump
    {
        // The game has this ability in the save data. It is lent for the length of the question, so it never gets saved
        // and the game's own rule still decides when a jump is possible.
        static void Prefix(out bool __state)
        {
            __state = PlayerData.instance.infiniteAirJump;
            if (Jump) PlayerData.instance.infiniteAirJump = true;
        }

        static void Postfix(bool __state) => PlayerData.instance.infiniteAirJump = __state;
    }

    [HarmonyPatch(typeof(HealthManager), nameof(HealthManager.Hit))]
    static class MoreDamage
    {
        static void Prefix(ref HitInstance hitInstance)
        {
            if (Damage > 1 && (hitInstance.IsHeroDamage || hitInstance.IsNailDamage || hitInstance.RepresentingTool != null))
                hitInstance.DamageDealt *= Damage;
        }
    }
}
