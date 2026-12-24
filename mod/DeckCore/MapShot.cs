using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DeckCore;

/// <summary>Collects what the game's map shows, in the map's own units, as rows for the page.</summary>
internal sealed class MapShot
{
    readonly Matrix4x4 _toMap;
    readonly Transform _root;
    public readonly List<object> Rooms = new List<object>(), Pins = new List<object>(), Names = new List<object>();
    static readonly System.Type Text = Peek.Type("TMProOld.TMP_Text", "TMPro.TMP_Text");

    public MapShot(Transform root) { _root = root; _toMap = root.worldToLocalMatrix; }

    public void Room(string scene, string area, SpriteRenderer at, Sprite sprite, Color color) =>
        Rooms.Add(Row(at.transform, sprite, color, at.flipX, at.flipY, 256, null, ("s", scene), ("z", area)));

    /// <summary>A pin at its own place, or at <paramref name="where"/> in map units.</summary>
    public void Pin(string kind, SpriteRenderer at, Vector2? where = null)
    {
        if (at && at.sprite) Pins.Add(Row(at.transform, at.sprite, at.color, at.flipX, at.flipY, 96, where, ("k", kind)));
    }

    Dictionary<string, object> Row(Transform t, Sprite sprite, Color color, bool flipX, bool flipY, int size, Vector2? where, params (string, object)[] more)
    {
        var m = _toMap * t.localToWorldMatrix;
        var box = sprite.bounds;
        var middle = new Vector3(flipX ? -box.center.x : box.center.x, flipY ? -box.center.y : box.center.y, 0f);
        Vector2 at = m.MultiplyPoint3x4(middle);
        if (where is Vector2 given) at = given + (Vector2)m.MultiplyVector(middle);
        Vector3 across = m.MultiplyVector(new Vector3(box.size.x, 0f)), up = m.MultiplyVector(new Vector3(0f, box.size.y));
        var row = Deck.Map(("i", Pictures.Want(sprite, size)), ("x", Deck.R(at.x)), ("y", Deck.R(at.y)),
            ("w", Deck.R(across.magnitude)), ("h", Deck.R(up.magnitude)), ("c", Deck.Hex(color)));
        // Turned and mirrored pieces: the angle of the sprite's own "right", and whether it is mirrored.
        float turn = Mathf.Atan2(across.y, across.x) * Mathf.Rad2Deg;
        bool mirrored = across.x * up.y - across.y * up.x < 0f;
        if (mirrored) turn = Mathf.Atan2(-up.x, up.y) * Mathf.Rad2Deg;
        if (Mathf.Abs(turn) > 0.5f) row["r"] = Deck.R(turn, 1);
        if (mirrored != flipX) row["fx"] = true;
        if (flipY) row["fy"] = true;
        if (color.a < 0.98f) row["a"] = Deck.R(color.a, 2);
        foreach (var (key, value) in more) if (value != null) row[key] = value;
        return row;
    }

    /// <summary>The place names under an area that the game itself would show.</summary>
    public void Labels(Transform area, System.Func<Component, bool> show)
    {
        if (Text == null) return;
        foreach (var label in area.GetComponentsInChildren(Text, true))
        {
            if (!(Peek.Get(label, "text") is string text) || text.Trim().Length == 0 || !On(label.transform, area) || !show(label)) continue;
            var middle = label.transform is RectTransform r ? r.rect.center : Vector2.zero;
            if (Peek.Get(label, "textBounds") is Bounds b && b.size.x > 0f && b.size.x < 1000f) middle = b.center;
            var m = _toMap * label.transform.localToWorldMatrix;
            Vector2 at = m.MultiplyPoint3x4(middle);
            float size = Peek.Float(label, "fontSize") * 0.1f * m.MultiplyVector(Vector3.up).magnitude;
            var color = Peek.Get(label, "color") is Color c ? c : Color.white;
            Names.Add(Deck.Map(("t", text.Trim()), ("x", Deck.R(at.x)), ("y", Deck.R(at.y)), ("s", Deck.R(size)), ("c", Deck.Hex(color))));
        }
    }

    /// <summary>Switched on itself and in every parent below the area; the area is off while the map is closed.</summary>
    public static bool On(Transform t, Transform area)
    {
        for (; t && t != area; t = t.parent) if (!t.gameObject.activeSelf) return false;
        return true;
    }

    public Vector2 Local(Vector3 world) => _toMap.MultiplyPoint3x4(world);

    public Dictionary<string, object> Done(string save) => Deck.Map(("save", save), ("rooms", Rooms), ("pins", Pins), ("names", Names));
}
