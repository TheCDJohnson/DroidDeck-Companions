using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Camera = UnityEngine.Camera;

namespace NailDeck;

/// <summary>
/// Photographs the game's own map, only the parts the player has mapped, whenever it grows. The page then moves and zooms
/// the picture by itself, so the game has nothing to draw while it is being looked at.
///
/// The game draws its map with the same camera as the health bar. So that nobody sees it being photographed, the map is
/// moved far away for those few frames, where only a camera of ours looks.
///
/// All places are in the map's own units: x to the right, y up.
/// </summary>
internal sealed class MapPicture
{
    const int MarkerKinds = 4;
    const float Away = 2000;
    const int PartLength = 48000;

    readonly MonoBehaviour _host;
    readonly int _side;
    readonly List<string> _kept = new();   // the last picture, as sent
    public readonly ConcurrentQueue<string> Ready = new();

    GameMap _map;
    Vector3 _home;
    Camera _camera;
    string _taken = "", _seen = "";
    float _seenAt;
    bool _busy;
    int _id;

    public MapPicture(MonoBehaviour host, int side)
    {
        _host = host;
        _side = Mathf.Clamp(side, 1024, 4096);
    }

    /// <summary>For a page that has just opened: the last picture once more.</summary>
    public void SendAgain()
    {
        lock (_kept) foreach (var part in _kept) Ready.Enqueue(part);
    }

    void Hand(string part)
    {
        lock (_kept) _kept.Add(part);
        Ready.Enqueue(part);
    }

    /// <summary>The areas of the map, by their field in GameMap, and the field in the save that says the map was bought.</summary>
    public static readonly Dictionary<string, string> Owned = new()
    {
        ["areaDirtmouth"] = "mapDirtmouth", ["areaCrossroads"] = "mapCrossroads", ["areaGreenpath"] = "mapGreenpath", ["areaFogCanyon"] = "mapFogCanyon",
        ["areaQueensGardens"] = "mapRoyalGardens", ["areaFungalWastes"] = "mapFungalWastes", ["areaCity"] = "mapCity", ["areaWaterways"] = "mapWaterways",
        ["areaCrystalPeak"] = "mapMines", ["areaDeepnest"] = "mapDeepnest", ["areaCliffs"] = "mapCliffs", ["areaKingdomsEdge"] = "mapOutskirts",
        ["areaRestingGrounds"] = "mapRestingGrounds", ["areaAncientBasin"] = "mapAbyss",
    };

    readonly List<(GameObject area, string owned)> _areas = new();

    bool Bind()
    {
        var game = GameManager._instance;
        var live = game != null && game.gameMap != null ? game.gameMap.GetComponent<GameMap>() : null;
        if (live != _map)
        {
            _map = live;
            _taken = "";
            _roomName = null;
            _areas.Clear();
            if (_map != null)
                foreach (var pair in Owned)
                    if (typeof(GameMap).GetField(pair.Key, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(_map) is GameObject area && area != null)
                        _areas.Add((area, pair.Value));
        }
        return _map != null;
    }

    /// <summary>True while a camera of the game has the map in view: the quick map or the one in the inventory.</summary>
    bool GameShowsMap => _map != null && _map.GetComponentsInChildren<SpriteRenderer>(false).Any(r => r.enabled && r.isVisible && r.color.a > 0.05f);

    /// <summary>Dreams, the White Palace and Godhome are on no map.</summary>
    static bool OffTheMap => GameManager._instance.GetCurrentMapZone() is "DREAM_WORLD" or "WHITE_PALACE" or "GODS_GLORY";

    static bool Free
    {
        get
        {
            var game = GameManager._instance;
            var hero = HeroController._instance;
            // The game pauses in its inventory, and takes no input while a map, a shop or a bench is open.
            return game != null && hero != null && game.gameState == GlobalEnums.GameState.PLAYING && Time.timeScale > 0
                && hero.acceptingInput && !hero.cState.transitioning && !hero.cState.dead && !OffTheMap;
        }
    }

    /// <summary>The game puts the map in its place when it opens it, so a map that moved is in use.</summary>
    bool Ours => Free && _map != null && Mathf.Abs(_map.transform.position.y - Away) < 1;

    // ---- the picture ----

    /// <summary>Once a second: take a new picture when the map has changed and then held still for two seconds.</summary>
    public void Tick()
    {
        if (_busy || !Bind()) return;
        var pd = PlayerData._instance;
        string now = pd.hasMap ? State(pd) : "none";
        if (now != _seen) { _seen = now; _seenAt = Time.unscaledTime; }
        if (now == _taken || Time.unscaledTime < _seenAt + 2f) return;
        if (now == "none")
        {
            _taken = now;
            lock (_kept) _kept.Clear();
            Hand(Json.Write(new Dictionary<string, object> { ["id"] = ++_id, ["of"] = 0 }));
            return;
        }
        if (!Free || GameShowsMap) return;
        _busy = true;
        _host.StartCoroutine(Safely(Take(now)));
    }

    static readonly System.Reflection.FieldInfo[] MapFields = typeof(PlayerData).GetFields()
        .Where(f => f.FieldType == typeof(bool) && (Owned.ContainsValue(f.Name) || f.Name.StartsWith("hasPin") || f.Name.StartsWith("maskBroken") || f.Name.EndsWith("Pinned"))).ToArray();

    /// <summary>Everything that changes what is drawn on the map.</summary>
    static string State(PlayerData pd) => string.Join("/", new object[]
    {
        pd.profileID, pd.scenesMapped.Count, pd.mapAllRooms, string.Concat(MapFields.Select(f => (bool)f.GetValue(pd) ? '1' : '0')),
        pd.scenesEncounteredBench.Count, pd.scenesEncounteredCocoon.Count, pd.scenesEncounteredDreamPlant.Count, pd.scenesEncounteredDreamPlantC.Count,
        pd.scenesGrubRescued.Count, pd.scenesFlameCollected.Count, pd.shadeScene, pd.dreamGateScene, pd.stationsOpened, pd.guardiansDefeated,
    });

    /// <summary>Runs a coroutine so that an error ends it cleanly and the map is put away again.</summary>
    IEnumerator Safely(IEnumerator steps)
    {
        while (true)
        {
            object step;
            try
            {
                if (!steps.MoveNext()) break;
                step = steps.Current;
            }
            catch (Exception e)
            {
                Plugin.WarnOnce("map picture", e);
                _taken = _seen;   // not again until the map changes
                break;
            }
            yield return step;
        }
        try
        {
            if (_map != null && _opened)
            {
                bool ours = Mathf.Abs(_map.transform.position.y - Away) < 1;
                _map.canPan = false;
                if (ours) { _map.CloseQuickMap(); _map.transform.position = _home; }
            }
        }
        catch (Exception e) { Plugin.WarnOnce("closing the map", e); }
        _opened = false;
        _busy = false;
    }

    bool _opened;

    void HideExtras()
    {
        // The page draws these itself, as they move or change on their own.
        if (_map.compassIcon != null) _map.compassIcon.SetActive(false);
        _map.displayingCompass = false;
        _map.DisableMarkers();
        // Arrows to the next area belong to the quick map and overlap on the full one. The game decides again each time it opens a map.
        foreach (var arrow in _map.GetComponentsInChildren<MapNextAreaDisplay>(false)) arrow.DeactivateChildren();
    }

    IEnumerator Take(string state)
    {
        _home = _map.transform.position;
        _opened = true;
        var away = new Vector3(0, Away, _home.z);
        _map.transform.position = away;
        _map.SetupMap(false);
        _map.WorldMap();
        _map.transform.position = away;
        HideExtras();
        // Rooms set their pictures and labels in their first frames.
        for (int i = 0; i < 3; i++) yield return null;
        if (!Ours) yield break;
        HideExtras();

        if (!Measure(out var from, out var to)) { _taken = state; yield break; }
        float width = to.x - from.x, height = to.y - from.y, perPixel = Mathf.Max(width, height) / _side;
        int columns = Mathf.CeilToInt(width / perPixel / 1024f), rows = Mathf.CeilToInt(height / perPixel / 1024f);
        int tileW = Mathf.CeilToInt(width / perPixel / columns), tileH = Mathf.CeilToInt(height / perPixel / rows);
        int id = ++_id, total = columns * rows;
        lock (_kept) _kept.Clear();
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                if (!Ours) yield break;   // the player opened the map or left the room: try again later
                HideExtras();
                var corner = new Vector2(from.x + column * tileW * perPixel, from.y + row * tileH * perPixel);
                var pixels = Shoot(corner, tileW * perPixel, tileH * perPixel, tileW, tileH);
                var tile = new Dictionary<string, object>
                {
                    ["id"] = id, ["tile"] = row * columns + column, ["tiles"] = total,
                    ["x"] = corner.x, ["y"] = corner.y, ["w"] = tileW * perPixel, ["h"] = tileH * perPixel,
                };
                ThreadPool.QueueUserWorkItem(_ => Encode(pixels, tileW, tileH, tile));
                yield return null;
            }
        _taken = state;
        Plugin.Log.LogInfo($"Map picture {id}: {columns}x{rows} tiles, {width:0.0} by {height:0.0} map units");
    }

    void Encode(byte[] pixels, int w, int h, Dictionary<string, object> tile)
    {
        try
        {
            // Worth knowing if it ever happens: the map was there, but nothing of it could be seen.
            bool dark = true;
            for (int i = 0; i < pixels.Length && dark; i += 4) dark = pixels[i] + pixels[i + 1] + pixels[i + 2] < 24;
            if (dark) Plugin.Log.LogInfo($"Map tile {tile["tile"]} of picture {tile["id"]} is all black");
            var jpg = ImageConversion.EncodeArrayToJPG(pixels, GraphicsFormat.R8G8B8A8_SRGB, (uint)w, (uint)h, 0, 88);
            var text = Convert.ToBase64String(jpg);
            int parts = (text.Length + PartLength - 1) / PartLength;
            for (int i = 0; i < parts; i++)
            {
                tile["part"] = i;
                tile["of"] = parts;
                tile["jpg"] = text.Substring(i * PartLength, Math.Min(PartLength, text.Length - i * PartLength));
                Hand(Json.Write(tile));
            }
        }
        catch (Exception e) { Plugin.WarnOnce("map tile", e); }
    }

    bool Measure(out Vector2 from, out Vector2 to)
    {
        from = Vector2.positiveInfinity;
        to = Vector2.negativeInfinity;
        foreach (var part in _map.GetComponentsInChildren<SpriteRenderer>(false))
        {
            if (!part.enabled || part.sprite == null) continue;
            Vector2 a = _map.transform.InverseTransformPoint(part.bounds.min), b = _map.transform.InverseTransformPoint(part.bounds.max);
            from = Vector2.Min(from, Vector2.Min(a, b));
            to = Vector2.Max(to, Vector2.Max(a, b));
        }
        if (from.x >= to.x || from.y >= to.y) return false;
        var margin = Vector2.one * Mathf.Max(to.x - from.x, to.y - from.y) * 0.02f;
        from -= margin;
        to += margin;
        return true;
    }

    byte[] Shoot(Vector2 corner, float w, float h, int pw, int ph)
    {
        if (_camera == null)
        {
            _camera = new GameObject("NailDeck map camera") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Camera>();
            _camera.enabled = false;   // only draws when told to
            _camera.orthographic = true;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.black;
            _camera.allowHDR = _camera.allowMSAA = false;
            _camera.nearClipPlane = 1;
            _camera.farClipPlane = 200;
        }
        int layers = 0;
        foreach (var part in _map.GetComponentsInChildren<Renderer>(false)) layers |= 1 << part.gameObject.layer;
        var target = RenderTexture.GetTemporary(pw, ph, 24, RenderTextureFormat.ARGB32);
        var before = RenderTexture.active;
        try
        {
            var middle = _map.transform.TransformPoint(corner + new Vector2(w, h) / 2);
            _camera.transform.position = new Vector3(middle.x, middle.y, _map.transform.position.z - 100);
            _camera.orthographicSize = h / 2 * Mathf.Abs(_map.transform.lossyScale.y);
            _camera.cullingMask = layers;
            _camera.targetTexture = target;
            _camera.aspect = (float)pw / ph;
            _camera.Render();
            _camera.targetTexture = null;
            RenderTexture.active = target;
            var copy = new Texture2D(pw, ph, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, pw, ph), 0, 0, false);
            var pixels = copy.GetRawTextureData();
            UnityEngine.Object.Destroy(copy);
            return pixels;
        }
        finally
        {
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(target);
        }
    }

    // ---- the Knight and the player's own markers ----

    string _roomName;
    Transform _room;
    string _roomOwned;

    /// <summary>x and y while the game's map would show the Knight: with Wayward Compass equipped, or that cheat on. Null: no news.</summary>
    public Dictionary<string, object> Position()
    {
        var at = new Dictionary<string, object>();
        var game = GameManager._instance;
        var hero = HeroController._instance;
        if (!Bind() || hero == null || hero.cState.transitioning) return null;
        bool compass = PlayerData._instance.equippedCharm_2;
        at["compass"] = compass || Cheats.Compass;
        if (!compass && !Cheats.Compass || OffTheMap) return at;

        // Small rooms are not on the map; there the game shows the door that leads to them.
        bool indoors = _map.inRoom;
        string scene = indoors ? _map.doorScene : GameManager.GetBaseSceneName(game.sceneName);
        if (scene != _roomName)
        {
            _roomName = scene;
            _room = null;
            foreach (var (area, owned) in _areas)
            {
                _room = area.transform.Cast<Transform>().FirstOrDefault(t => t.name == scene);
                _roomOwned = owned;
                if (_room != null) break;
            }
        }
        var art = _room == null ? null : _room.GetComponent<SpriteRenderer>();
        if (art == null || art.sprite == null) return at;
        if (!Cheats.Compass && !Reader.Bool(_roomOwned)) return at;   // no map of this area yet

        // The same sum as the game's own compass: how far through the room, on the room's picture.
        float x = indoors ? _map.doorX : ((Component)hero).transform.position.x, y = indoors ? _map.doorY : ((Component)hero).transform.position.y;
        float offsetX = indoors ? _map.doorOriginOffsetX : _map.originOffsetX, offsetY = indoors ? _map.doorOriginOffsetY : _map.originOffsetY;
        float width = indoors ? _map.doorSceneWidth : _map.sceneWidth, height = indoors ? _map.doorSceneHeight : _map.sceneHeight;
        if (width <= 0 || height <= 0) return at;
        Vector2 size = art.sprite.bounds.size, middle = _room.parent.localPosition + _room.localPosition;
        at["x"] = middle.x - size.x / 2 + (x + offsetX) / width * size.x;
        at["y"] = middle.y - size.y / 2 + (y + offsetY) / height * size.y;
        at["left"] = !hero.cState.facingRight;
        return at;
    }

    // The save has a list, a count of spare ones and a "bought" switch for each colour.
    static List<Vector3> Placed(int kind)
    {
        var pd = PlayerData._instance;
        return kind switch
        {
            0 => pd.placedMarkers_r ??= new(), 1 => pd.placedMarkers_b ??= new(), 2 => pd.placedMarkers_y ??= new(), 3 => pd.placedMarkers_w ??= new(), _ => null,
        };
    }

    static bool Bought(int kind)
    {
        var pd = PlayerData._instance;
        return kind switch { 0 => pd.hasMarker_r, 1 => pd.hasMarker_b, 2 => pd.hasMarker_y, 3 => pd.hasMarker_w, _ => false };
    }

    static ref int Spare(int kind)
    {
        var pd = PlayerData._instance;
        switch (kind)
        {
            case 0: return ref pd.spareMarkers_r;
            case 1: return ref pd.spareMarkers_b;
            case 2: return ref pd.spareMarkers_y;
            default: return ref pd.spareMarkers_w;
        }
    }

    GameObject[] Pins(int kind) => _map == null ? null : kind switch { 0 => _map.mapMarkersRed, 1 => _map.mapMarkersBlue, 2 => _map.mapMarkersYellow, _ => _map.mapMarkersWhite };

    /// <summary>Markers may sit in a folder of their own on the map, and are saved in its units.</summary>
    Transform Folder(int kind)
    {
        var pins = Pins(kind);
        return pins != null && pins.Length > 0 && pins[0] != null && pins[0].transform.parent != null ? pins[0].transform.parent : _map.transform;
    }

    public Dictionary<string, object> Markers()
    {
        var kinds = new List<object>();
        for (int kind = 0; kind < MarkerKinds && Bind(); kind++)
        {
            var placed = Placed(kind);
            if (!Bought(kind) && placed.Count == 0) continue;
            var pins = Pins(kind);
            var art = pins != null && pins.Length > 0 && pins[0] != null ? pins[0].GetComponentInChildren<SpriteRenderer>(true) : null;
            var folder = Folder(kind);
            var at = new List<object>();
            foreach (var p in placed)
            {
                Vector2 q = _map.transform.InverseTransformPoint(folder.TransformPoint(p));
                at.Add(new List<object> { q.x, q.y });
            }
            kinds.Add(new Dictionary<string, object> { ["k"] = kind, ["i"] = art == null ? 0 : Pictures.Id(art.sprite, 72), ["left"] = Mathf.Max(0, Spare(kind)), ["at"] = at });
        }
        return new Dictionary<string, object> { ["markers"] = kinds };
    }

    public string Mark(int kind, float x, float y)
    {
        var placed = Placed(kind);
        if (placed == null || !Bind() || !Bought(kind) || float.IsNaN(x) || float.IsNaN(y)) return null;
        if (Spare(kind) <= 0) return "No markers of this kind left";
        Vector2 p = Folder(kind).InverseTransformPoint(_map.transform.TransformPoint(new Vector3(x, y, 0)));
        placed.Add(new Vector3(p.x, p.y, placed.Count > 0 ? placed[0].z : -0.1f));
        Spare(kind)--;
        if (GameShowsMap) _map.SetupMapMarkers();   // otherwise the game does it when the map is opened
        return null;
    }

    public void Unmark(int kind, int index)
    {
        var placed = Placed(kind);
        if (placed == null || index < 0 || index >= placed.Count) return;
        placed.RemoveAt(index);
        Spare(kind)++;
        if (Bind() && GameShowsMap) { _map.DisableMarkers(); _map.SetupMapMarkers(); }
    }
}
