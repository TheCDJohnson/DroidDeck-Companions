using System.Collections.Generic;
using System.Linq;
using DeckCore;
using GlobalEnums;
using HutongGames.PlayMaker;
using UnityEngine;

namespace HollowDeck;

/// <summary>
/// The map as the game would draw it now: areas whose map is owned, rooms that were sketched or charted, pins that were
/// bought. The rules are the game's; nothing the player has not mapped is sent.
/// </summary>
internal static class MapView
{
    static readonly (string field, string owned, string[] zones)[] Areas =
    {
        ("areaDirtmouth", null, new[] { "TOWN", "KINGS_PASS" }),
        ("areaCrossroads", "mapCrossroads", new[] { "CROSSROADS", "SHAMAN_TEMPLE" }),
        ("areaGreenpath", "mapGreenpath", new[] { "GREEN_PATH" }),
        ("areaFogCanyon", "mapFogCanyon", new[] { "FOG_CANYON", "MONOMON_ARCHIVE" }),
        ("areaFungalWastes", "mapFungalWastes", new[] { "WASTES", "QUEENS_STATION" }),
        ("areaCity", "mapCity", new[] { "CITY", "KINGS_STATION", "SOUL_SOCIETY", "LURIENS_TOWER" }),
        ("areaCrystalPeak", "mapMines", new[] { "MINES" }),
        ("areaRestingGrounds", "mapRestingGrounds", new[] { "RESTING_GROUNDS" }),
        ("areaCliffs", "mapCliffs", new[] { "CLIFFS" }),
        ("areaDeepnest", "mapDeepnest", new[] { "DEEPNEST", "BEASTS_DEN" }),
        ("areaQueensGardens", "mapRoyalGardens", new[] { "ROYAL_GARDENS" }),
        ("areaKingdomsEdge", "mapOutskirts", new[] { "OUTSKIRTS", "HIVE", "COLOSSEUM" }),
        ("areaWaterways", "mapWaterways", new[] { "WATERWAYS", "GODSEEKER_WASTE" }),
        ("areaAncientBasin", "mapAbyss", new[] { "ABYSS" }),
    };
    static readonly (string field, string placed)[] Markers =
        { ("mapMarkersBlue", "placedMarkers_b"), ("mapMarkersRed", "placedMarkers_r"), ("mapMarkersYellow", "placedMarkers_y"), ("mapMarkersWhite", "placedMarkers_w") };

    static readonly Dictionary<string, (SpriteRenderer room, Transform area)> Seen = new Dictionary<string, (SpriteRenderer, Transform)>();

    static GameMap Map(GameManager gm) => gm.gameMap.GetComponent<GameMap>();

    public static void Send(GameManager gm, PlayerData pd)
    {
        var map = Map(gm);
        var shot = new MapShot(map.transform);
        Seen.Clear();
        if (pd.GetBool("hasMap"))
        {
            var mapped = new HashSet<string>(pd.GetVariable<List<string>>("scenesMapped"));
            var freed = pd.GetVariable<List<string>>("scenesGrubRescued");
            bool all = pd.GetBool("mapAllRooms"), quill = pd.GetBool("hasQuill"), grubs = pd.GetBool("hasPinGrub");
            foreach (var (field, owned, _) in Areas)
            {
                if (!(Peek.Get(map, field) is GameObject area) || !area || owned != null && !pd.GetBool(owned)) continue;
                foreach (Transform room in area.transform)
                {
                    var look = room.GetComponent<SpriteRenderer>();
                    if (!look) continue;
                    bool charted = all || mapped.Contains(room.name);
                    // Rooms sketched on the bought map are on from the start; the rest appear once charted with the quill.
                    if (!room.gameObject.activeSelf && !(charted && quill)) continue;
                    var rough = room.GetComponent<RoughMapRoom>();
                    var sprite = Changed(room, pd) ?? (charted && rough && rough.fullSprite ? rough.fullSprite : look.sprite);
                    if (!sprite) continue;
                    shot.Room(room.name, field, look, sprite, look.color);
                    Seen[room.name] = (look, area.transform);
                    foreach (Transform pin in room)
                        if (pin.name.StartsWith("pin", System.StringComparison.OrdinalIgnoreCase) && PinOn(pin, pd)) shot.Pin(Kind(pin.name), pin.GetComponent<SpriteRenderer>());
                }
                if (grubs)
                    foreach (var grub in area.GetComponentsInChildren<GrubPin>(true))
                        if (!freed.Contains(grub.name)) shot.Pin("grub", grub.GetComponent<SpriteRenderer>());
                shot.Labels(area.transform, _ => true);
            }
            foreach (var (field, placed) in Markers)
                if (Peek.Get(map, field) is GameObject[] pins && pd.GetVariable<List<Vector3>>(placed) is List<Vector3> at)
                    for (int i = 0; i < pins.Length && i < at.Count; i++)
                        if (pins[i]) shot.Pin("marker", pins[i].GetComponentInChildren<SpriteRenderer>(true), shot.Local(pins[i].transform.parent.TransformPoint(at[i])));
            if (pd.GetBool("soulLimited") && Peek.Get(map, "shadeMarker") is GameObject shade && shade)
                shot.Pin("shade", shade.GetComponentInChildren<SpriteRenderer>(true), shot.Local(shade.transform.position));
        }
        Deck.Send("MAP", shot.Done(gm.profileID.ToString()));
        if (Me0 == null && Peek.Get(map, "compassIcon") is GameObject icon && icon)
        {
            var look = icon.GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault(s => s.sprite);
            if (look) Me0 = Pictures.Want(look.sprite, 128, true);
        }
    }

    static string Me0;   // the picture of the player's marker

    /// <summary>
    /// The room's sprite covers the whole scene, so the place in the scene, as a fraction, is the place on the sprite.
    /// Indoors the game shows the door that was used instead.
    /// </summary>
    public static void Me(GameManager gm)
    {
        var map = Map(gm);
        bool inside = map.inRoom;
        string scene = inside ? map.doorScene : gm.sceneName;
        if (scene == null || !Seen.TryGetValue(scene, out var place) || !place.room || !place.room.sprite || gm.IsInSceneTransition)
        {
            if (!gm.IsInSceneTransition) Deck.Send("ME", Deck.Map(("on", false), ("s", scene)));
            return;
        }
        float x, y, w, h;
        if (inside)
        {
            x = map.doorX + map.doorOriginOffsetX; y = map.doorY + map.doorOriginOffsetY;
            w = map.doorSceneWidth; h = map.doorSceneHeight;
        }
        else
        {
            var at = HeroController.UnsafeInstance.transform.position;
            x = at.x + Peek.Float(map, "originOffsetX"); y = at.y + Peek.Float(map, "originOffsetY");
            w = Peek.Float(map, "sceneWidth"); h = Peek.Float(map, "sceneHeight");
        }
        if (w <= 0f || h <= 0f) return;
        var size = place.room.sprite.bounds.size;
        Vector2 spot = (Vector2)place.room.transform.localPosition + (Vector2)place.area.localPosition + new Vector2((x / w - 0.5f) * size.x, (y / h - 0.5f) * size.y);
        Deck.Send("ME", Deck.Map(("on", true), ("s", scene), ("x", Deck.R(spot.x)), ("y", Deck.R(spot.y)), ("i", Me0)));
    }

    // ---- small state machines on the map ----

    static string Text(PlayMakerFSM fsm, string name)
    {
        var v = fsm.FsmVariables.StringVariables.FirstOrDefault(s => s.Name == name);
        return v == null || string.IsNullOrEmpty(v.Value) ? null : v.Value;
    }

    static bool PinOn(Transform pin, PlayerData pd)
    {
        if (!pin.gameObject.activeSelf || !pin.GetComponent<SpriteRenderer>()) return false;
        if (pin.name == "Pin_Black_Egg" && !pd.GetBool("hasPinBlackEgg")) return false;
        foreach (var fsm in pin.GetComponents<PlayMakerFSM>())
        {
            if (Text(fsm, "Completed Bool") is string done && pd.GetBool(done)) return false;
            if (Text(fsm, "Pin Type Bool") is string type && !pd.GetBool(type)) return false;
            if (Text(fsm, "Specific Bool") is string only && !pd.GetBool(only)) return false;
        }
        return true;
    }

    static string Kind(string name)
    {
        name = name.ToLowerInvariant();
        foreach (var k in new[] { "bench", "stag", "shop", "tram", "spa", "cocoon", "egg", "guardian", "ghost" }) if (name.Contains(k)) return k;
        return "pin";
    }

    /// <summary>Some rooms look different after something happened in them.</summary>
    static Sprite Changed(Transform room, PlayerData pd)
    {
        var fsm = room.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "map_altsprite");
        if (!fsm) return null;
        bool changed = Text(fsm, "PD Bool") is string flag && pd.GetBool(flag)
            || Text(fsm, "Other Scene Visited") is string scene && pd.GetVariable<List<string>>("scenesVisited").Contains(scene);
        return changed ? fsm.FsmVariables.ObjectVariables.FirstOrDefault(o => o.Name == "Sprite")?.Value as Sprite : null;
    }
}
