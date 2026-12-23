using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace BonkDeck;

/// <summary>
/// The game's own full map, and what stands on it. The game keeps a picture of the whole stage for its map screen; it is
/// copied once per stage, with the icons on it switched off for that moment so the page can draw live ones instead.
/// </summary>
internal static class MapView
{
    // Later entries of a kind win, so special versions come after the class they build on.
    static readonly (string type, string kind)[] Kinds =
    {
        ("InteractableChest", "chest"), ("OpenChest", "loot"), ("ChargeShrine", "charge"), ("InteractableShrineMoai", "moai"),
        ("InteractableShrineCursed", "cursed"), ("InteractableShrineGreed", "greed"), ("InteractableShrineMagnet", "magnet"),
        ("InteractableShrineChallenge", "challenge"), ("InteractableShrineBalance", "balance"), ("InteractableShadyGuy", "shady"),
        ("InteractableMicrowave", "microwave"), ("InteractableBossSpawner", "boss"), ("InteractableBossSpawnerFinal", "boss"),
        ("InteractablePortal", "portal"), ("InteractablePortalFinal", "portal"), ("InteractableCoffin", "coffin"),
        ("InteractableDesertGrave", "grave"), ("InteractableCrypt", "crypt"),
    };

    sealed class Thing { public object Obj, IconObject; public string Kind, Detail, Icon; public float X, Z; public bool Seen; }

    static readonly Dictionary<IntPtr, Thing> Things = new();
    static readonly List<object> Hidden = new();
    static int _next, _scanned, _step, _tries;
    static double _due;

    /// <summary>The picture, already cut into lines to send.</summary>
    public static volatile List<string> Lines;

    public static void NewStage(double now)
    {
        Show();
        Things.Clear();
        Lines = null;
        _next = _scanned = 0;
        Again(now + 2.5);   // the stage finishes placing its objects first
    }

    public static void Again(double when) { Show(); _tries = 0; _step = 1; _due = when; }

    /// <summary>One class of objects per call: looking through the whole scene is slow, so the work is spread out.</summary>
    public static void Scan()
    {
        if (Hidden.Count > 0) return;
        var (name, kind) = Kinds[_next];
        _next = (_next + 1) % Kinds.Length;
        _scanned++;
        foreach (var obj in Scene.FindAll(Game.Type(name)))
        {
            var key = ((Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase)obj).Pointer;
            if (Things.TryGetValue(key, out var known) && known.Kind == kind) continue;
            if (Game.Place(obj) is not (float x, float z)) continue;
            var detail = (Game.Try(obj, "chestType") ?? Game.Try(obj, "rarity"))?.ToString();
            if (kind == "charge" && Game.Bool(Game.Try(obj, "isGolden"))) detail = "Golden";
            var transform = Game.Get(obj, "transform");
            var icon = Game.Alive(Game.Try(obj, "minimapIcon")) ?? Scene.Child(transform, "MinimapIcon")
                ?? Scene.Child(Game.Get(transform, "parent"), "MinimapIcon", 1);
            icon = AsGameObject(icon);
            var thing = Things[key] = new Thing { Obj = obj, Kind = kind, Detail = detail, X = x, Z = z, IconObject = icon };
            thing.Icon = IconOf(icon, "map:" + kind + (detail == null ? "" : "/" + detail));
        }
    }

    public static bool FirstScanDone => _scanned >= Kinds.Length;

    static object AsGameObject(object o) => o == null ? null : o.GetType().Name == "GameObject" ? o : Game.Try(o, "gameObject");

    static string IconOf(object icon, string id)
    {
        if (icon == null) return null;
        if (State.KnowsIcon(id)) return id;
        var material = Material(icon);
        var picture = Game.Try(material, "mainTexture");
        if (picture == null) return null;
        State.QueueIcon(id, picture, Game.Try(material, "color"));
        return id;
    }

    static object Material(object gameObject)
    {
        var renderer = Scene.Component(gameObject, Scene.Type("UnityEngine.Renderer"));
        return Game.Alive(Game.Try(renderer, "sharedMaterial")) ?? Game.Alive(Game.Try(renderer, "material"));
    }

    /// <summary>What is still there to use. The game removes or hides an object's map icon once it is spent.</summary>
    public static List<object> Markers()
    {
        if (Hidden.Count > 0) return null;
        var list = new List<object>();
        foreach (var (key, t) in Things.ToList())
        {
            if (Game.Alive(t.Obj) == null) { Things.Remove(key); continue; }
            if (Game.Bool(Game.Try(t.Obj, "completed")) || Game.Bool(Game.Try(t.Obj, "done"))) continue;
            if (!Game.Bool(Game.Get(Game.Get(t.Obj, "gameObject"), "activeInHierarchy"))) continue;
            bool lit = Game.Alive(t.IconObject) == null || Game.Bool(Game.Get(t.IconObject, "activeSelf"));
            t.Seen |= lit;
            if (t.Seen && !lit) continue;
            list.Add(State.Map(("k", t.Kind), ("d", t.Detail), ("i", t.Icon), ("x", (int)t.X), ("z", (int)t.Z)));
        }
        foreach (var boss in Game.Each(Game.Get(Game.Static("EnemyManager", "Instance"), "stageBosses")))
            if (Game.Alive(boss) != null && Game.Float(Game.Get(boss, "hp")) > 0 && Game.Place(boss) is (float x, float z))
                list.Add(State.Map(("k", "bossalive"), ("d", null), ("i", null), ("x", (int)x), ("z", (int)z)));
        return list;
    }

    // ---- the picture ----

    public static void Tick(double now)
    {
        if (_step == 0 || now < _due) return;
        try
        {
            if (_step == 1)
            {
                if (!FirstScanDone && _tries == 0 && now < _due + 15) return;   // hiding icons needs to know them
                _tries++;
                Hide();
                _step = 2;
            }
            else if (_step < 4) _step++;   // the map camera redraws in these frames
            else
            {
                _step = 0;
                try { Capture(now); }
                finally { Show(); }
            }
        }
        catch (Exception e)
        {
            _step = 0;
            Show();
            Game.WarnOnce("map", "Copying the map failed: " + (e.InnerException ?? e).Message);
        }
    }

    static void Hide()
    {
        var icons = Things.Values.Select(t => t.IconObject).ToList();
        foreach (var camera in Cameras()) icons.Add(AsGameObject(Game.Alive(Game.Try(camera, "playerIcon"))));
        foreach (var icon in icons)
        {
            if (Game.Alive(icon) == null || !Game.Bool(Game.Get(icon, "activeSelf"))) continue;
            Hidden.Add(icon);
            Game.Call(icon, "SetActive", false);
        }
    }

    static void Show()
    {
        foreach (var icon in Hidden) if (Game.Alive(icon) != null) Game.Call(icon, "SetActive", true);
        Hidden.Clear();
    }

    static List<object> Cameras() => Scene.FindAll(Game.Type("MinimapCamera"), true);

    static void Capture(double now)
    {
        var camera = Cameras().Select(c => Game.Alive(Game.Get(c, "minimapCamera"))).Where(c => c != null)
            .OrderByDescending(c => Game.Int(Game.Get(Game.Alive(Game.Get(c, "targetTexture")), "width"))).FirstOrDefault();
        // The picture on the game's map screen; the camera that paints it is the second choice.
        var screen = Scene.Component(Scene.Find("GameUI/Map/FullMapUi/MapRender"), Scene.Type("UnityEngine.UI.RawImage", "UnityEngine.UI"));
        var texture = Game.Alive(Game.Try(screen, "texture")) ?? Game.Alive(Game.Try(screen, "mainTexture")) ?? Game.Alive(Game.Get(camera, "targetTexture"));
        var picture = Pictures.Copy(texture as UnityEngine.Texture, 1024);
        if (picture == null || Blank(picture.Rgba))
        {
            if (_tries < 6) { _step = 1; _due = now + 3; }
            else Game.WarnOnce("map blank", "The game's map picture stayed empty.");
            return;
        }

        var (cx, cz) = Game.Place(camera) ?? (0f, 0f);
        float half = Game.Float(Game.Get(camera, "orthographicSize"));
        // Measured sizes, for a game version without that value: the Desert is larger than the other maps.
        if (half < 50) half = Game.Get(Game.Static("MapController", "currentMap"), "eMap")?.ToString() == "Desert" ? 486 : 300;
        Plugin.Log.LogInfo($"Map copied: {picture.Width}x{picture.Height}, {half * 2:0} units across.");
        Task.Run(() =>
        {
            try
            {
                var png = Convert.ToBase64String(Pictures.Png(picture, true));
                const int size = 32000;
                int parts = (png.Length + size - 1) / size;
                var id = Environment.TickCount;
                var lines = Enumerable.Range(0, parts).Select(i => "MAP\t" + Json.Write(State.Map(("id", id), ("part", i), ("of", parts),
                    ("x", cx), ("z", cz), ("half", half), ("png", png.Substring(i * size, Math.Min(size, png.Length - i * size)))))).ToList();
                Lines = lines;
                foreach (var line in lines) Plugin.Link.Send(line);
            }
            catch (Exception e) { Plugin.Log.LogWarning("Packing the map failed: " + e.Message); }
        });
    }

    static bool Blank(byte[] px)
    {
        for (int i = 0; i + 3 < px.Length; i += 4 * 97)
            if (Math.Abs(px[i] - px[0]) + Math.Abs(px[i + 1] - px[1]) + Math.Abs(px[i + 2] - px[2]) > 12) return false;
        return true;
    }
}
