using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using static SpireDeck.Entry;

namespace SpireDeck;

/// <summary>The act's map: rooms, paths, the game's parchment and its room icons, placed where the game places them.</summary>
internal static class MapView
{
    static string _mark;
    static double _full;
    static int _drawnFor;
    static readonly Dictionary<string, Control> Drawn = new();   // "col,row" -> the scene's node for that room
    static Node _ground;

    public static void Forget() => _mark = null;

    static List<int> At(object coord) => new() { Game.Int(Game.Get(coord, "col")), Game.Int(Game.Get(coord, "row")) };
    static string Key(object coord) => string.Join(",", At(coord));

    public static void Tick(double now)
    {
        var run = RunView.Current();
        var map = Game.Get(run, "Map");
        if (map == null) { if (_mark != "") { _mark = ""; Send("MAP", Map(("on", false))); } return; }
        var been = Game.List(Game.Get(run, "VisitedMapCoords")).ToList();
        var screen = Game.Static("Nodes.Screens.Map.NMapScreen", "Instance") as Control;
        if (!Game.Alive(screen)) screen = null;
        var mark = string.Join("|", System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(map), been.Count, screen != null, Game.Get(screen, "IsOpen"));
        if (mark == _mark && (now < _full || Fight.On)) return;
        _mark = mark;
        _full = now + 3;

        var act = Game.Get(run, "Act");
        // The scene holds one node per room; it knows the room's place, picture and whether it can be entered now.
        Find(screen, System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(map));
        var home = (Drawn.Values.FirstOrDefault()?.GetParent() as Control)?.GetGlobalTransform().AffineInverse() ?? Transform2D.Identity;

        var rooms = new Dictionary<string, object>();
        foreach (var p in Game.List(Game.Call(map, "GetAllMapPoints"))) rooms[Key(Game.Get(p, "coord"))] = p;
        foreach (var name in new[] { "StartingMapPoint", "BossMapPoint", "SecondBossMapPoint" })
            if (Game.Get(map, name) is { } p) rooms[Key(Game.Get(p, "coord"))] = p;

        var nodes = new List<object>();
        var next = new List<object>();
        var second = Game.Get(map, "SecondBossMapPoint");
        foreach (var (key, room) in rooms)
        {
            var type = Game.Get(room, "PointType")?.ToString() ?? "Unknown";
            Drawn.TryGetValue(key, out var control);
            var at = control == null ? (Vector2?)null : home * (control.GetGlobalTransform() * (control.Size / 2));
            if (control != null && Game.Get(control, "State")?.ToString() == "Travelable") next.Add(At(Game.Get(room, "coord")));
            var boss = type != "Boss" ? null : Game.Get(act, ReferenceEquals(room, second) ? "SecondBossEncounter" : "BossEncounter");
            nodes.Add(Map(("c", Game.Int(Game.Get(room, "coord.col"))), ("r", Game.Int(Game.Get(room, "coord.row"))), ("t", type),
                ("x", at is { } a ? (int)a.X : null), ("y", at is { } b ? (int)b.Y : null),
                ("ch", Game.List(Game.Get(room, "Children")).Select(child => (object)At(Game.Get(child, "coord"))).ToList()),
                ("n", boss == null ? null : Describe.Rich(Game.Get(boss, "Title"))),
                ("i", Icon(type, room, control, boss))));
        }
        Send("MAP", Map(("on", true), ("act", Game.Int(Game.Get(run, "CurrentActIndex"))), ("nodes", nodes),
            ("been", been.Select(c => (object)At(c)).ToList()), ("next", next),
            ("bg", Ground(home, act)),
            ("paper", Hex(act, "MapBgColor")), ("ink", Hex(act, "MapUntraveledColor")), ("walked", Hex(act, "MapTraveledColor"))));
    }

    /// <summary>Looks through the map's scene once per map; it holds thousands of nodes, most of them dots on the paths.</summary>
    static void Find(Control screen, int map)
    {
        if (screen == null) { Drawn.Clear(); _ground = null; _drawnFor = 0; return; }
        if (_drawnFor == map && Drawn.Count > 0 && Drawn.Values.All(Game.Alive)) return;
        Drawn.Clear();
        _ground = null;
        foreach (var node in Game.Tree(screen))
        {
            if (node is not Control c) continue;
            if (Game.IsA(c, "NMapPoint")) { if (Game.Get(c, "Point") is { } point) Drawn[Key(Game.Get(point, "coord"))] = c; }
            else if (Game.IsA(c, "NMapBg")) _ground = c;
        }
        _drawnFor = map;
    }

    static string Hex(object act, string name) => Game.Get(act, name) is Color c ? "#" + c.ToHtml(false) : null;

    static string Icon(string type, object room, Control control, object boss)
    {
        if (boss != null) return Pictures.Want("map:boss:" + Game.Id(boss), () => RoomIcon("Boss", "Boss", boss) ?? Shown(control), 160);
        return Pictures.Want("map:" + type, () => Shown(control) ?? RoomIcon(type, type, null), 96);
    }

    /// <summary>The picture a room's node shows on the game's map.</summary>
    static Texture2D Shown(Control control)
    {
        if (!Game.Alive(control)) return null;
        var pictures = Game.Tree(control).OfType<TextureRect>().Where(t => t.Texture != null).ToList();
        return (pictures.FirstOrDefault(t => t.Name.ToString() == "Icon") ?? pictures.FirstOrDefault(t => t.Name.ToString().Contains("Icon")) ?? pictures.FirstOrDefault())?.Texture;
    }

    /// <summary>The smaller icon the game keeps for the same room in its top bar and run history.</summary>
    static Texture2D RoomIcon(string point, string roomType, object encounter)
    {
        var method = Game.Type("Helpers.ImageHelper")?.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).FirstOrDefault(m => m.Name == "GetRoomIconPath");
        if (method == null) return null;
        try
        {
            var args = method.GetParameters().Select(p =>
            {
                var type = Nullable.GetUnderlyingType(p.ParameterType) ?? p.ParameterType;
                if (type.IsEnum) return Enum.TryParse(type, type.Name == "MapPointType" ? point : roomType, out var value) ? value : Enum.ToObject(type, 0);
                return type.Name == "ModelId" ? Game.Get(encounter, "Id") : p.HasDefaultValue ? p.DefaultValue : null;
            }).ToArray();
            return Pictures.Load(method.Invoke(null, args) as string);
        }
        catch { return null; }
    }

    /// <summary>The map's background pieces, placed as on the game's own screen, or without a place if they were not found there.</summary>
    static List<object> Ground(Transform2D home, object act)
    {
        var pieces = new List<object>();
        var id = "ground:" + Game.Id(act) + ":";
        if (Game.Alive(_ground))
            foreach (var rect in Game.Tree(_ground).OfType<TextureRect>().Where(t => t.Texture != null && t.Visible && t.Size.X > 200))
            {
                var from = home * (rect.GetGlobalTransform() * Vector2.Zero);
                var to = home * (rect.GetGlobalTransform() * rect.Size);
                var texture = rect.Texture;
                pieces.Add(Map(("x", (int)from.X), ("y", (int)from.Y), ("w", (int)(to.X - from.X)), ("h", (int)(to.Y - from.Y)),
                    ("i", Pictures.Want(id + pieces.Count, () => texture, 1000))));
            }
        if (pieces.Count == 0)
            foreach (var name in new[] { "MapTopBgPath", "MapMidBgPath", "MapBotBgPath" })
                if (Game.Get(act, name) is string path) pieces.Add(Map(("i", Pictures.Want(id + name, () => Pictures.Load(path), 1000))));
        return pieces;
    }
}
