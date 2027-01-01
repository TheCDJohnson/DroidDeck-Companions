using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using GlobalSettings;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Camera = UnityEngine.Camera;

namespace NeedleDeck;

/// <summary>
/// Photographs the game's own map, only the parts Hornet has mapped, whenever it grows. The page then moves and zooms the
/// picture by itself, so the game has nothing to draw while it is being looked at. How the map is opened, which cameras
/// draw it and what must be hidden was learned from SilksongAndroid (MIT).
///
/// All places are in the map's own units: x to the right, y up.
/// </summary>
internal sealed class MapPicture
{
    const int MarkerKinds = 5, MarkersEach = 9;
    const int PartLength = 48000;

    readonly MonoBehaviour _host;
    readonly int _side;
    readonly List<string> _kept = new();   // the last picture, as sent
    public readonly ConcurrentQueue<string> Ready = new();

    GameMap _map;
    Camera _far, _near;       // the game's two map cameras: rooms, then what is drawn over them
    float _nextCameras;
    string _taken = "", _seen = "";
    float _seenAt;
    bool _busy;
    int _id;
    Transform _shotRig;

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

    bool Bind()
    {
        var live = GameManager._instance != null ? GameManager._instance.gameMap : null;
        if (live != _map) { _map = live; _far = _near = null; _taken = ""; }
        if (_map == null) return false;
        if ((_far == null || _near == null) && Time.unscaledTime >= _nextCameras)
        {
            _nextCameras = Time.unscaledTime + 3f;
            var all = Resources.FindObjectsOfTypeAll<CameraRenderToMesh>().Where(c => c.gameObject.scene.IsValid()).ToList();
            var tagged = all.Where(c => c.activeSource == CameraRenderToMesh.ActiveSources.GameMap).ToList();
            var cameras = (tagged.Count > 1 ? tagged : all).Select(c => c.GetComponent<Camera>() ?? c.sourceCamera).Where(c => c != null).Distinct()
                .OrderByDescending(c => c.farClipPlane).ToList();
            if (cameras.Count > 0) { _far = cameras[0]; _near = cameras.Count > 1 ? cameras[1] : cameras[0]; }
        }
        return _far != null;
    }

    bool GameShowsMap => _far != null && _far.enabled && _far.gameObject.activeInHierarchy;

    bool Free
    {
        get
        {
            var game = GameManager._instance;
            var hero = HeroController._instance;
            return game != null && hero != null && _map != null && !GameShowsMap && !PlayerData.instance.isInventoryOpen
                && game.GameState == GlobalEnums.GameState.PLAYING && !hero.cState.transitioning && !hero.cState.dead;
        }
    }

    // ---- the picture ----

    /// <summary>Once a second: take a new picture when the map has changed and then held still for two seconds.</summary>
    public void Tick()
    {
        if (_busy || !Bind()) return;
        var pd = PlayerData.instance;
        string now = pd.HasAnyMap ? pd.profileID + "/" + pd.scenesMapped.Count + "/" + pd.mapAllRooms + "/" + MapsOwned(pd) : "none";
        if (now != _seen) { _seen = now; _seenAt = Time.unscaledTime; }
        if (now == _taken || Time.unscaledTime < _seenAt + 2f) return;
        if (now == "none")
        {
            _taken = now;
            lock (_kept) _kept.Clear();
            Hand(Json.Write(new Dictionary<string, object> { ["id"] = ++_id, ["of"] = 0 }));
            return;
        }
        if (!Free) return;
        _busy = true;
        _host.StartCoroutine(Safely(Take(now)));
    }

    static readonly System.Reflection.FieldInfo[] MapFields = typeof(PlayerData).GetFields()
        .Where(f => f.FieldType == typeof(bool) && (f.Name.StartsWith("Has") && f.Name.EndsWith("Map") || f.Name.StartsWith("hasPin"))).ToArray();

    static int MapsOwned(PlayerData pd) => MapFields.Count(f => (bool)f.GetValue(pd));

    /// <summary>Runs a coroutine so that an error ends it cleanly and the map is put away again.</summary>
    IEnumerator Safely(IEnumerator steps)
    {
        var hidden = _hidden;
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
            foreach (var thing in hidden) if (thing != null) thing.SetActive(true);
            hidden.Clear();
            if (_shotRig != null) UnityEngine.Object.Destroy(_shotRig.gameObject);
            _shotRig = null;
            if (_opened && _map != null && !GameShowsMap) _map.CloseQuickMap();
        }
        catch (Exception e) { Plugin.WarnOnce("closing the map", e); }
        _opened = false;
        _busy = false;
    }

    readonly List<GameObject> _hidden = new();
    bool _opened;

    void Hide(GameObject thing)
    {
        if (thing == null || !thing.activeSelf) return;
        thing.SetActive(false);
        if (!_hidden.Contains(thing)) _hidden.Add(thing);
    }

    void HideExtras()
    {
        // The page draws these itself, as they move or change on their own.
        Hide(_map.compassIcon);
        var markers = _map.transform.Find("Map Markers");
        if (markers != null) Hide(markers.gameObject);
        // Arrows to the next area belong to the quick map and overlap on the full one. The game switches them on by itself.
        foreach (var arrow in _map.GetComponentsInChildren<MapNextAreaDisplay>(false)) arrow.gameObject.SetActive(false);
    }

    IEnumerator Take(string state)
    {
        _opened = true;
        _map.WorldMap();
        CameraRenderToMesh.SetActive(CameraRenderToMesh.ActiveSources.GameMap, false);   // opening it also turns on the game's own view of it
        HideExtras();
        // Rooms set their colours and labels in their first frames.
        for (int i = 0; i < 3; i++) yield return null;
        if (!Free) yield break;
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
                if (!Free) yield break;   // the player opened the map or left the room: try again later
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
        float nearest = Mathf.Min(_far.nearClipPlane, _near.nearClipPlane), farthest = Mathf.Max(_far.farClipPlane, _near.farClipPlane);
        foreach (var part in _map.GetComponentsInChildren<SpriteRenderer>(false))
        {
            if (!part.enabled || part.sprite == null) continue;
            float depth = _far.transform.InverseTransformPoint(part.bounds.center).z;
            if (depth < nearest || depth > farthest) continue;   // outside what the game's map cameras draw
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
        if (_shotRig == null) _shotRig = new GameObject("NeedleDeck map cameras") { hideFlags = HideFlags.HideAndDontSave }.transform;
        var target = RenderTexture.GetTemporary(pw, ph, 24, RenderTextureFormat.ARGB32);
        var before = RenderTexture.active;
        try
        {
            Draw(_far, CameraClearFlags.SolidColor);
            if (_near != _far) Draw(_near, CameraClearFlags.Depth);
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

        void Draw(Camera like, CameraClearFlags clear)
        {
            var holder = _shotRig.Find(like.name);
            var camera = holder != null ? holder.GetComponent<Camera>() : null;
            if (camera == null)
            {
                holder = new GameObject(like.name).transform;
                holder.SetParent(_shotRig, false);
                camera = holder.gameObject.AddComponent<Camera>();
                camera.enabled = false;   // only draws when told to
            }
            var middle = _map.transform.TransformPoint(corner + new Vector2(w, h) / 2);
            holder.rotation = like.transform.rotation;
            holder.position = new Vector3(middle.x, middle.y, like.transform.position.z);
            camera.orthographic = true;
            camera.orthographicSize = h / 2 * Mathf.Abs(_map.transform.lossyScale.y);
            camera.nearClipPlane = like.nearClipPlane;
            camera.farClipPlane = like.farClipPlane;
            camera.cullingMask = like.cullingMask;
            camera.clearFlags = clear;
            camera.backgroundColor = Color.black;
            camera.allowHDR = camera.allowMSAA = false;
            camera.targetTexture = target;
            camera.aspect = (float)pw / ph;
            camera.Render();
            camera.targetTexture = null;
        }
    }

    // ---- Hornet and the player's own markers ----

    /// <summary>x and y while the game's map would show her: with the Compass equipped, or that cheat on. Null: no news.</summary>
    public Dictionary<string, object> Position()
    {
        var at = new Dictionary<string, object>();
        var hero = HeroController._instance;
        if (_map == null || hero == null || hero.cState.transitioning) return at;
        bool compass = Gameplay.CompassTool != null && Gameplay.CompassTool.IsEquipped;
        at["compass"] = compass || Cheats.Compass;
        if (!compass && !Cheats.Compass) return at;
        if (_busy) return null;
        // This is how the game places its own compass. Without the Compass it hides it, and the place is worked out here.
        _map.PositionCompassAndCorpse();
        if (_map.currentSceneObj == null) return at;   // a room that is not on any map
        Vector2 place = compass && _map.compassIcon != null && _map.compassIcon.activeSelf
            ? _map.compassIcon.transform.localPosition
            : _map.GetMapPosition(((Component)hero).transform.position, _map.currentScene, _map.currentSceneObj, _map.currentScenePos, _map.currentSceneSize);
        if (float.IsNaN(place.x) || float.IsNaN(place.y)) return at;
        at["x"] = place.x;
        at["y"] = place.y;
        at["left"] = !hero.cState.facingRight;
        return at;
    }

    static List<Vector2> Placed(int kind)
    {
        var all = PlayerData.instance.placedMarkers;
        if (all == null || kind < 0 || kind >= all.Length) return null;
        all[kind] ??= new WrappedVector2List();
        return all[kind].List;
    }

    static bool Owned(int kind)
    {
        var pd = PlayerData.instance;
        return kind switch { 0 => pd.hasMarker_a, 1 => pd.hasMarker_b, 2 => pd.hasMarker_c, 3 => pd.hasMarker_d, 4 => pd.hasMarker_e, _ => false };
    }

    public Dictionary<string, object> Markers()
    {
        var kinds = new List<object>();
        var templates = _map != null ? _map.mapMarkerTemplates : null;
        for (int kind = 0; kind < MarkerKinds; kind++)
        {
            var placed = Placed(kind);
            if (placed == null || !Owned(kind) && placed.Count == 0) continue;
            var art = templates != null && kind < templates.Length && templates[kind] != null ? templates[kind].GetComponentInChildren<SpriteRenderer>(true) : null;
            kinds.Add(new Dictionary<string, object>
            {
                ["k"] = kind, ["i"] = art == null ? 0 : Pictures.Id(art.sprite, 72), ["left"] = Mathf.Max(0, MarkersEach - placed.Count),
                ["at"] = placed.Select(p => (object)new List<object> { p.x, p.y }).ToList(),
            });
        }
        return new Dictionary<string, object> { ["markers"] = kinds };
    }

    public string Mark(int kind, float x, float y)
    {
        var placed = Placed(kind);
        if (placed == null || !Owned(kind) || float.IsNaN(x) || float.IsNaN(y)) return null;
        if (placed.Count >= MarkersEach) return "No markers of this kind left";
        placed.Add(new Vector2(x, y));
        ShowMarkers();
        return null;
    }

    public void Unmark(int kind, int index)
    {
        var placed = Placed(kind);
        if (placed == null || index < 0 || index >= placed.Count) return;
        placed.RemoveAt(index);
        ShowMarkers();
    }

    void ShowMarkers()
    {
        if (_map != null && GameShowsMap) _map.SetupMapMarkers();   // otherwise the game does it when the map is opened
    }
}
