using System.Collections.Generic;
using System.Linq;
using DeckCore;
using GlobalEnums;
using UnityEngine;

namespace SilkDeck;

/// <summary>The map as the game would draw it now: areas whose map is owned, rooms sketched or charted, pins that are switched on.</summary>
internal static class MapView
{
    static readonly HashSet<GameMapScene> Seen = new HashSet<GameMapScene>();
    static string _marker;

    public static void Send(GameManager gm, PlayerData pd)
    {
        var map = gm.gameMap;
        var shot = new MapShot(map.transform);
        Seen.Clear();
        // The game hides the whole map in these places.
        bool hidden = map.IsLostInAbyssPreMap(), onlyHere = map.IsLostInAbyssPostMap() || CollectableItemManager.IsInHiddenMode();
        var here = map.GetCurrentMapZone();
        if (!hidden)
            for (int z = 1; z < map.mapZoneInfo.Length; z++)
            {
                var zone = (MapZone)z;
                if (onlyHere && zone != here) continue;
                foreach (var part in map.mapZoneInfo[z].Parents)
                    if (part.Parent && part.IsUnlocked) Area(shot, map, part.Parent.transform, zone, pd);
            }
        if (!hidden && !onlyHere) Deck.Try("map markers", () => Markers(shot, map, pd));
        if (map.mainQuestPins) Deck.Try("quest pins", () => Quests(shot, map.mainQuestPins.transform, here));
        Deck.Send("MAP", shot.Done(gm.profileID.ToString()));
        if (_marker == null && map.compassIcon)
        {
            var look = map.compassIcon.GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault(s => s.sprite);
            if (look) _marker = Pictures.Want(look.sprite, 128, true);
        }
    }

    static void Area(MapShot shot, GameMap map, Transform area, MapZone zone, PlayerData pd)
    {
        foreach (var scene in area.GetComponentsInChildren<GameMapScene>(true))
        {
            var look = scene.GetComponent<SpriteRenderer>();
            bool charted = scene.IsMapped || pd.scenesMapped.Contains(scene.Name);
            if (!charted && scene.InitialState == GameMapScene.States.Hidden) continue;
            Seen.Add(scene);
            if (!look) continue;
            Sprite sprite;
            Color color;
            if (charted)
            {
                sprite = look.sprite && look.sprite != scene.initialSprite || !scene.fullSprite ? look.sprite : scene.fullSprite;
                color = scene.GetColor();
            }
            else
            {
                sprite = scene.initialSprite ? scene.initialSprite : look.sprite;
                color = scene.initialSprite ? scene.initialColor : look.color;
            }
            if (sprite) shot.Room(scene.Name, zone.ToString(), look, sprite, color);
        }
        Deck.Try("pins", () =>
        {
            foreach (var pin in area.GetComponentsInChildren<MapPin>(true))
            {
                var scene = pin.GetComponentInParent<GameMapScene>(true);
                if (scene && !Seen.Contains(scene) || !pin.CanBeActive()) continue;
                if (pin.TryGetComponent<MapPinConditional>(out var only) && only.visibleCondition != null && !only.visibleCondition.IsFulfilled) continue;
                shot.Pin(Kind(pin.name), pin.GetComponentInChildren<SpriteRenderer>(true));
            }
        });
        Deck.Try("quest pins", () => Quests(shot, area, map.GetCurrentMapZone()));
        shot.Labels(area, label => !label.GetComponentInParent<MapNextAreaDisplay>(true));
    }

    static void Quests(MapShot shot, Transform under, MapZone here)
    {
        foreach (var quest in under.GetComponentsInChildren<QuestMapMarker>(true))
            if (quest.IsActive(false, here)) shot.Pin("quest", quest.GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault(s => s.sprite));
    }

    static void Markers(MapShot shot, GameMap map, PlayerData pd)
    {
        if (map.spawnedMapMarkers != null && pd.placedMarkers != null)
            for (int c = 0; c < map.spawnedMapMarkers.GetLength(0) && c < pd.placedMarkers.Length; c++)
            {
                var from = map.spawnedMapMarkers[c, 0];
                var at = pd.placedMarkers[c]?.List;
                if (!from || at == null) continue;
                foreach (var spot in at) shot.Pin("marker", from.GetComponentInChildren<SpriteRenderer>(true), shot.Local(from.transform.parent.TransformPoint(spot)));
            }
        if (!string.IsNullOrEmpty(pd.HeroCorpseScene) && map.shadeMarker)
            shot.Pin("shade", map.shadeMarker.GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault(s => s.sprite), map.GetCorpsePosition());
    }

    static string Kind(string name)
    {
        name = name.ToLowerInvariant();
        foreach (var k in new[] { "bench", "shop", "bell", "stag", "tube", "flea", "cocoon", "boss" }) if (name.Contains(k)) return k;
        return "pin";
    }

    public static void Me(GameManager gm)
    {
        var map = gm.gameMap;
        if (gm.IsInSceneTransition) return;
        string name = string.IsNullOrEmpty(map.overriddenSceneName) ? gm.sceneName : map.overriddenSceneName;
        var zone = string.IsNullOrEmpty(map.overriddenSceneName) ? map.currentSceneMapZone : map.overriddenSceneRegion;
        map.GetSceneInfo(name, zone, out var scene, out var thing, out var at);
        var size = map.currentSceneSize;
        if (!scene || !Seen.Contains(scene) || size.x <= 0f || size.y <= 0f || size.x > 1e6f) { Deck.Send("ME", Deck.Map(("on", false), ("s", name))); return; }
        var spot = map.GetMapPosition(HeroController.instance.transform.position, scene, thing, at, size);
        if (float.IsNaN(spot.x) || float.IsInfinity(spot.x) || float.IsNaN(spot.y) || float.IsInfinity(spot.y)) return;
        Deck.Send("ME", Deck.Map(("on", true), ("s", scene.Name), ("x", Deck.R(spot.x)), ("y", Deck.R(spot.y)), ("i", _marker)));
    }
}
