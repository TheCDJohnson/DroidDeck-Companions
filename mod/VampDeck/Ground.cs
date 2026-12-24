using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace VampDeck;

/// <summary>
/// The ground of the stage, as the game draws it. A second camera of our own takes a wide square picture around the player
/// for one frame, each time you have walked into something new, and the page lays the pictures together into a map.
/// Most stages have no map picture and many repeat without end, so there is nothing ready-made to copy.
/// </summary>
internal static class Ground
{
    const int Side = 384;
    static object _object, _camera, _target;
    static int _step, _failed, _id;
    static double _next;
    static float _x, _y, _half;
    static readonly List<(float x, float y)> Taken = new();

    public static void Reset(double now) { Taken.Clear(); Stop(); _next = now + 1.5; }

    public static void Tick(double now, object main, float px, float py, bool playing)
    {
        if (_failed >= 3) return;
        try
        {
            if (_step > 0)
            {
                if (_step++ < 2) return;   // the camera draws at the end of the frame it was switched on in
                Put(_camera, "enabled", false);
                _step = 0;
                Send();
                _failed = 0;
                return;
            }
            if (!playing || now < _next || main == null) return;
            float screen = Game.Float(Game.Get(main, "orthographicSize"));
            if (screen <= 0) return;
            float half = screen * 2;
            if (Taken.Any(t => Math.Abs(t.x - px) < half * 0.45f && Math.Abs(t.y - py) < half * 0.45f)) return;
            _next = now + 1.5;
            Aim(main, px, py, half);
        }
        catch (Exception e)
        {
            Stop();
            _next = now + 5;
            if (++_failed == 3) Plugin.Log.LogWarning("No ground on the map in this game version: " + (e.InnerException ?? e).Message);
        }
    }

    static void Stop()
    {
        _step = 0;
        if (Game.Alive(_camera) != null) Put(_camera, "enabled", false);
    }

    static void Aim(object main, float px, float py, float half)
    {
        if (Game.Alive(_camera) == null)
        {
            _object = Activator.CreateInstance(Scene.Type("UnityEngine.GameObject"), "VampDeckGround");
            _camera = Scene.Add(_object, Scene.Type("UnityEngine.Camera")) ?? throw new MissingMethodException("no way to add a camera");
            Put(_camera, "enabled", false);
            Put(_camera, "orthographic", true);
            Put(_camera, "aspect", 1f, false);
            if (Game.Try(main, "cullingMask") is object mask) Put(_camera, "cullingMask", mask, false);
            _target = null;
        }
        if (Game.Alive(_target) == null) _target = Pictures.Target(Side, Side);
        Put(_camera, "targetTexture", _target);
        Put(_camera, "orthographicSize", half);
        var transform = Game.Get(_camera, "transform");
        var at = Game.Get(Game.Get(main, "transform"), "position");   // a copy: only its depth is kept
        at.GetType().GetField("x").SetValue(at, px);
        at.GetType().GetField("y").SetValue(at, py);
        Put(transform, "position", at);
        (_x, _y, _half) = (px, py, half);
        Put(_camera, "enabled", true);
        _step = 1;
    }

    static void Put(object target, string name, object value, bool must = true)
    {
        for (var t = target.GetType(); t != null; t = t.BaseType)
            if (t.GetProperty(name)?.SetMethod is { } set) { set.Invoke(target, new[] { value }); return; }
        if (must) throw new MissingMemberException("Unity's " + name + " cannot be set");
    }

    static void Send()
    {
        var picture = Pictures.Copy(_target as UnityEngine.Texture, Side);
        if (picture == null || Pictures.Flat(picture)) throw new InvalidOperationException("the picture stayed empty");
        Taken.Add((_x, _y));
        if (Taken.Count > 400) Taken.RemoveAt(0);
        var (x, y, half, id) = (_x, _y, _half, ++_id);
        Task.Run(() =>
        {
            try
            {
                var png = Convert.ToBase64String(Pictures.Png(picture, true));
                const int size = 32000;
                int parts = (png.Length + size - 1) / size;
                for (int i = 0; i < parts; i++)
                    Plugin.Link.Send("GROUND\t" + Json.Write(State.Map(("id", id), ("part", i), ("of", parts), ("x", x), ("y", y), ("half", half),
                        ("png", png.Substring(i * size, Math.Min(size, png.Length - i * size))))));
            }
            catch (Exception e) { Plugin.Log.LogWarning("Packing the ground failed: " + e.Message); }
        });
    }
}
