using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

namespace VampDeck;

/// <summary>
/// What every weapon and passive is and evolves into, from the game's own data, DLC included.
///
/// The data is taken as JSON text on purpose. The converted tables are dictionaries keyed by an enum, and touching one of
/// those closes this game under this loader ("Class::Init signatures have been exhausted").
/// </summary>
internal static class Catalog
{
    sealed class Item { public string Id, Name, Frame, Texture; public Dictionary<string, object> Row; }

    static readonly Dictionary<string, Item> Items = new();
    static Task<List<Item>> _parsing;
    static List<Item> _toName;
    static readonly List<string> Lines = new();
    static int _named;
    static double _retry;

    public static bool Ready => _toName != null && _named >= _toName.Count;

    /// <summary>A little per call: reading is one step, parsing happens in the background, names come a few at a time.</summary>
    public static void Tick(object manager, double now)
    {
        if (Ready) return;
        if (_toName == null)
        {
            if (_parsing == null)
            {
                if (now < _retry) return;
                _retry = now + 5;
                var data = Game.First(manager, "DataManager", "_dataManager");
                var text = Text(Game.First(data, "_allWeaponDataJson"));
                if (text == null) { Game.WarnOnce("catalog", "The weapon data could not be read; trying again every few seconds."); return; }
                _parsing = Task.Run(() => Parse(text));
                return;
            }
            if (!_parsing.IsCompleted) return;
            if (_parsing.IsFaulted || _parsing.Result.Count == 0)
            {
                Game.WarnOnce("parse", "The weapon data was not understood: " + _parsing.Exception?.InnerException?.Message);
                _parsing = null;
                return;
            }
            _toName = _parsing.Result;
            foreach (var item in _toName) Items[item.Id] = item;
            Plugin.Log.LogInfo($"{_toName.Count} weapons and passives read.");
        }
        const int step = 30;
        var part = _toName.Skip(_named).Take(step).ToList();
        foreach (var item in part) item.Row["n"] = Translate("weaponLang/{" + item.Id + "}name") ?? item.Name;
        _named += part.Count;
        var line = "ITEMS\t" + Json.Write(State.Map(("done", Ready), ("list", part.Select(i => i.Row).ToList())));
        Lines.Add(line);
        Plugin.Link.Send(line);
    }

    /// <summary>For a page that has just connected.</summary>
    public static void Again() { foreach (var line in Lines) Plugin.Link.Send(line); }

    public static (string frame, string texture)? Picture(string id) => Items.TryGetValue(id, out var item) && item.Frame != null ? (item.Frame, item.Texture) : null;

    /// <summary>The JSON text of one of the game's data objects. Which ToString the game kept differs.</summary>
    static string Text(object json)
    {
        if (json == null) return null;
        foreach (var m in json.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(m => m.Name == "ToString" && m.DeclaringType != typeof(object)))
        {
            var ps = m.GetParameters();
            object[] args = ps.Length == 0 ? Array.Empty<object>() : ps.Length == 2 && ps[0].ParameterType.IsEnum ? new[] { Enum.ToObject(ps[0].ParameterType, 0), null } : null;
            if (args == null) continue;
            try { if (m.Invoke(json, args) is string s && s.TrimStart().StartsWith("{")) return s; }
            catch { /* the next one may work */ }
        }
        return null;
    }

    static List<Item> Parse(string text)
    {
        var list = new List<Item>();
        using var doc = JsonDocument.Parse(text);
        foreach (var entry in doc.RootElement.EnumerateObject())
        {
            if (entry.Name == "VOID" || entry.Value.ValueKind != JsonValueKind.Array || entry.Value.GetArrayLength() == 0) continue;
            var d = entry.Value[0];
            if (d.ValueKind != JsonValueKind.Object) continue;
            string S(string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            bool B(string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
            List<string> L(string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Array
                ? v.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()).ToList() : new List<string>();
            var row = State.Map(("id", entry.Name), ("max", entry.Value.GetArrayLength()));
            void Put(string key, object value) { if (value is List<string> { Count: > 0 } or string { Length: > 0 } or true) row[key] = value; }
            Put("p", B("isPowerUp")); Put("e", B("isEvolution")); Put("into", S("evoInto")); Put("with", L("evoSynergy"));
            Put("from", L("evolvesFrom")); Put("req", L("requires")); Put("reqMax", L("requiresMax"));
            // Which stats a passive raises, for telling two otherwise equal picks apart.
            if (B("isPowerUp"))
                Put("s", new[] { "power", "area", "speed", "duration", "amount", "cooldown", "maxHp", "regen", "armor", "moveSpeed", "magnet", "luck", "growth", "greed", "curse", "revivals" }
                    .Where(n => entry.Value.EnumerateArray().Any(l => l.ValueKind == JsonValueKind.Object && l.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.GetDouble() != 0)).ToList());
            list.Add(new Item { Id = entry.Name, Name = S("name") ?? entry.Name, Frame = S("frameName"), Texture = S("texture"), Row = row });
        }
        return list;
    }

    // ---- names in the player's language ----

    static MethodInfo _translate;
    static bool _looked;

    static string Translate(string term)
    {
        if (!_looked)
        {
            _looked = true;
            foreach (var name in new[] { "I2Localization", "I2.Localization", "I2", "I2Loc", "Assembly-CSharp-firstpass", "Assembly-CSharp", "VampireSurvivors.Runtime" })
            {
                Type type = null;
                try { type = Assembly.Load(name).GetType("I2.Loc.LocalizationManager", false); } catch { }
                _translate = type?.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name == "GetTranslation" && m.ReturnType == typeof(string)
                    && m.GetParameters() is { Length: > 0 } ps && ps[0].ParameterType == typeof(string)).OrderBy(m => m.GetParameters().Length).FirstOrDefault();
                if (_translate != null) break;
            }
            if (_translate == null) Plugin.Log.LogInfo("The game's translations were not found; names stay in English.");
        }
        if (_translate == null) return null;
        try
        {
            var args = _translate.GetParameters().Select((p, i) => i == 0 ? term : p.ParameterType == typeof(bool) ? p.Name != "applyParameters" : p.ParameterType == typeof(int) ? 0 : (object)null).ToArray();
            var s = _translate.Invoke(null, args) as string;
            return string.IsNullOrWhiteSpace(s) || s.Contains("Lang/") || s.Contains('{') ? null : s.Trim();
        }
        catch (Exception e) { Game.WarnOnce("translate", "Looking up a name failed: " + (e.InnerException ?? e).Message); _translate = null; return null; }
    }
}
