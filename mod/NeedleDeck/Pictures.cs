using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeedleDeck;

/// <summary>Turns the game's sprites into PNGs. A sprite gets a number when it is first listed and is only drawn when the page asks.</summary>
internal static class Pictures
{
    static readonly Dictionary<(int, int), int> Ids = new();
    static readonly List<(Sprite sprite, int size)> Known = new();
    static Material _material;
    static bool? _upsideDown;

    /// <summary>A sprite's number, or 0 for none. size: the longer side in pixels at most.</summary>
    public static int Id(Sprite sprite, int size = 112)
    {
        if (sprite == null || sprite.texture == null) return 0;
        var key = (sprite.GetInstanceID(), size);
        if (Ids.TryGetValue(key, out int id)) return id;
        Known.Add((sprite, size));
        return Ids[key] = Known.Count;
    }

    public static byte[] Png(int id)
    {
        if (id < 1 || id > Known.Count) return null;
        var (sprite, size) = Known[id - 1];
        if (sprite == null || sprite.texture == null) return null;   // unloaded since it was listed
        var bounds = sprite.bounds;
        float longest = Mathf.Max(bounds.size.x, bounds.size.y);
        if (longest <= 0) return null;
        float scale = Mathf.Min(size / longest, sprite.pixelsPerUnit);
        int w = Mathf.Clamp(Mathf.CeilToInt(bounds.size.x * scale), 1, 1024), h = Mathf.Clamp(Mathf.CeilToInt(bounds.size.y * scale), 1, 1024);
        // Drawn from the sprite's own mesh: atlases pack their neighbours into the same rectangle.
        var at = sprite.vertices;
        var points = new Vector2[at.Length];
        for (int i = 0; i < at.Length; i++)
            points[i] = new Vector2((at[i].x - bounds.min.x) / bounds.size.x, (at[i].y - bounds.min.y) / bounds.size.y);
        var pixels = Draw(sprite.texture, points, sprite.uv, sprite.triangles, w, h);
        var picture = new Texture2D(w, h, TextureFormat.RGBA32, false);
        picture.SetPixels32(pixels);
        var png = ImageConversion.EncodeToPNG(picture);
        UnityEngine.Object.Destroy(picture);
        return png;
    }

    static Color32[] Draw(Texture texture, Vector2[] points, Vector2[] uv, ushort[] triangles, int w, int h)
    {
        if (_upsideDown == null)
        {
            _upsideDown = false;
            _upsideDown = DrawsUpsideDown();
        }
        if (_material == null)
        {
            var shader = Shader.Find("Sprites/Default") ?? throw new MissingMemberException("the game has no Sprites/Default shader");
            _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
        var target = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
        var before = RenderTexture.active;
        RenderTexture.active = target;
        GL.Clear(true, true, Color.clear);
        GL.PushMatrix();
        GL.LoadOrtho();
        _material.mainTexture = texture;
        _material.SetPass(0);
        GL.Begin(GL.TRIANGLES);
        GL.Color(Color.white);
        foreach (var i in triangles)
        {
            GL.TexCoord2(uv[i].x, uv[i].y);
            GL.Vertex3(points[i].x, _upsideDown == true ? 1 - points[i].y : points[i].y, 0);
        }
        GL.End();
        GL.PopMatrix();
        var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
        copy.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
        RenderTexture.active = before;
        RenderTexture.ReleaseTemporary(target);
        var pixels = copy.GetPixels32();
        UnityEngine.Object.Destroy(copy);
        // The sprite shader leaves colours multiplied by their alpha; PNG wants them whole.
        for (int i = 0; i < pixels.Length; i++)
        {
            var p = pixels[i];
            if (p.a == 0 || p.a == 255) continue;
            pixels[i] = new Color32((byte)Math.Min(255, p.r * 255 / p.a), (byte)Math.Min(255, p.g * 255 / p.a), (byte)Math.Min(255, p.b * 255 / p.a), p.a);
        }
        return pixels;
    }

    /// <summary>Graphics systems disagree on which way up a texture is drawn into, so draw one with a known top and look.</summary>
    static bool DrawsUpsideDown()
    {
        var probe = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        probe.SetPixels32(new[] { new Color32(0, 0, 0, 255), new Color32(0, 0, 0, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255) });
        probe.Apply();
        var corners = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        var got = Draw(probe, corners, corners, new ushort[] { 0, 1, 2, 0, 2, 3 }, 8, 8);
        UnityEngine.Object.Destroy(probe);
        return got[0].r > got[63].r;   // the first pixel is the bottom left one, which should be black
    }
}
