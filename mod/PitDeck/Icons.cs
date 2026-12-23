using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace PitDeck;

/// <summary>
/// Copies a sprite out of the running game as a PNG. The game's textures cannot be read by the CPU, so the texture is
/// drawn to a render texture and the sprite's part of it is read back from there.
///
/// A game only carries the Unity functions it uses, and the package leaves the others out to keep the first launch
/// small. So every Unity call here looks for whichever overload this game has, and says which one is missing if none.
/// </summary>
internal static class Icons
{
    const int MaxSide = 96;
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    public static string Base64(Sprite sprite)
    {
        var tex = Prop(sprite, "texture") as Texture;
        if (tex == null) return null;
        int tw = Convert.ToInt32(Prop(tex, "width")), th = Convert.ToInt32(Prop(tex, "height"));
        var (x, y, w, h) = Area(sprite, tw, th);
        if (w < 1 || h < 1) return null;

        object target = null, copy = null;
        var active = Property(typeof(RenderTexture), "active");
        var before = active.GetValue(null);
        try
        {
            target = Call(typeof(RenderTexture), null, "GetTemporary", tw, th, 0);
            Call(typeof(Graphics), null, "Blit", tex, target);
            active.SetValue(null, target);
            copy = NewTexture(w, h);
            Call(typeof(Texture2D), copy, "ReadPixels", NewRect(x, y, w, h), 0, 0);
            return Convert.ToBase64String(Encode(Pixels(copy), w, h));
        }
        finally
        {
            active.SetValue(null, before);
            if (target != null) Call(typeof(RenderTexture), null, "ReleaseTemporary", target);
            if (copy != null) Call(typeof(UnityEngine.Object), null, "Destroy", copy);
        }
    }

    // ---- Unity, by whatever overload the game kept ----

    static readonly Dictionary<string, MethodInfo> Found = new();

    static PropertyInfo Property(Type type, string name)
    {
        for (var t = type; t != null; t = t.BaseType)
        {
            var p = t.GetProperty(name, All | BindingFlags.DeclaredOnly);
            if (p != null) return p;
        }
        throw new MissingMemberException("this game has no Unity " + type.Name + "." + name);
    }

    static object Prop(object target, string name) => Property(target.GetType(), name).GetValue(target);

    static object Call(Type type, object target, string name, params object[] args)
    {
        var key = type.Name + "." + name + "/" + args.Length;
        if (!Found.TryGetValue(key, out var method))
        {
            for (var t = type; t != null && method == null; t = t.BaseType)
                method = t.GetMethods(All | BindingFlags.DeclaredOnly)
                    .Where(m => m.Name == name && !m.IsGenericMethodDefinition && Fits(m.GetParameters(), args))
                    .OrderBy(m => m.GetParameters().Length).FirstOrDefault();
            Found[key] = method;
        }
        if (method == null) throw new MissingMethodException("this game has no usable Unity " + type.Name + "." + name);
        var ps = method.GetParameters();
        return method.Invoke(target, ps.Select((p, i) => i < args.Length ? args[i] : Filler(p.ParameterType)).ToArray());
    }

    /// <summary>The arguments fit the first parameters, and the rest are settings with a harmless value.</summary>
    static bool Fits(ParameterInfo[] ps, object[] args)
    {
        if (ps.Length < args.Length) return false;
        for (int i = 0; i < ps.Length; i++)
        {
            var type = ps[i].ParameterType;
            if (i < args.Length ? !type.IsInstanceOfType(args[i]) : !(type.IsEnum || type == typeof(int) || type == typeof(float) || type == typeof(bool)))
                return false;
        }
        return true;
    }

    // Enums: 0 is the default colour format and conversion. Integers after the depth are the sample count, so 1.
    static object Filler(Type type) =>
        type.IsEnum ? Enum.ToObject(type, 0) : type == typeof(int) ? 1 : type == typeof(float) ? 0f : (object)false;

    static object NewTexture(int w, int h)
    {
        foreach (var c in typeof(Texture2D).GetConstructors(BindingFlags.Public | BindingFlags.Instance).OrderBy(c => c.GetParameters().Length))
        {
            var ps = c.GetParameters();
            if (ps.Length < 2 || ps[0].ParameterType != typeof(int) || ps[1].ParameterType != typeof(int)) continue;
            if (ps.Skip(2).Any(p => p.ParameterType != typeof(bool) && p.ParameterType.Name != "TextureFormat")) continue;
            return c.Invoke(ps.Select((p, i) => i == 0 ? w : i == 1 ? h
                : p.ParameterType == typeof(bool) ? false : Enum.ToObject(p.ParameterType, 4)).ToArray());   // 4 = RGBA32
        }
        throw new MissingMethodException("this game has no usable Unity Texture2D constructor");
    }

    static object NewRect(float x, float y, float w, float h)
    {
        object rect = new Rect();
        foreach (var (field, value) in new[] { ("m_XMin", x), ("m_YMin", y), ("m_Width", w), ("m_Height", h) })
            (typeof(Rect).GetField(field, All) ?? throw new MissingFieldException("Unity Rect." + field)).SetValue(rect, value);
        return rect;
    }

    /// <summary>Where the sprite sits in its texture, in pixels from the bottom left.</summary>
    static (int x, int y, int w, int h) Area(Sprite sprite, int tw, int th)
    {
        // Every on-screen image in Unity's UI is placed with GetOuterUV, so the game is sure to have it.
        var util = typeof(Sprite).Assembly.GetType("UnityEngine.Sprites.DataUtility");
        if (util?.GetMethod("GetOuterUV", All) is MethodInfo outer)
        {
            var uv = outer.Invoke(null, new object[] { sprite });
            float F(string n) => Convert.ToSingle(uv.GetType().GetField(n, All).GetValue(uv));
            int x0 = (int)Math.Round(F("x") * tw), y0 = (int)Math.Round(F("y") * th);
            return (x0, y0, (int)Math.Round(F("z") * tw) - x0, (int)Math.Round(F("w") * th) - y0);
        }
        var r = Prop(sprite, "textureRect");
        float R(string n) => Convert.ToSingle(r.GetType().GetField(n, All).GetValue(r));
        return ((int)R("m_XMin"), (int)R("m_YMin"), (int)R("m_Width"), (int)R("m_Height"));
    }

    static Color32[] Pixels(object texture)
    {
        foreach (var name in new[] { "GetPixels32", "GetRawTextureData" })
            foreach (var m in typeof(Texture2D).GetMethods(All).Where(m => m.Name == name && !m.IsGenericMethodDefinition).OrderBy(m => m.GetParameters().Length))
            {
                var ps = m.GetParameters();
                if (ps.Length > 1 || ps.Length == 1 && ps[0].ParameterType != typeof(int)) continue;
                var got = m.Invoke(texture, ps.Length == 0 ? null : new object[] { 0 });
                if (got is Il2CppStructArray<Color32> colours)
                {
                    var px = new Color32[colours.Length];
                    for (int i = 0; i < px.Length; i++) px[i] = colours[i];
                    return px;
                }
                if (got is Il2CppStructArray<byte> raw)
                {
                    var px = new Color32[raw.Length / 4];
                    for (int i = 0; i < px.Length; i++)
                        px[i] = new Color32 { r = raw[i * 4], g = raw[i * 4 + 1], b = raw[i * 4 + 2], a = raw[i * 4 + 3] };
                    return px;
                }
            }
        throw new MissingMethodException("this game has no usable Unity Texture2D.GetPixels32");
    }

    // ---- PNG ----

    static byte[] Encode(Color32[] px, int w, int h)
    {
        int step = Math.Max(1, (int)Math.Ceiling(Math.Max(w, h) / (double)MaxSide));   // keep every n-th pixel of a large sprite
        int ow = (w + step - 1) / step, oh = (h + step - 1) / step;
        var rows = new byte[oh * (1 + ow * 4)];
        int o = 0;
        for (int row = 0; row < oh; row++)
        {
            int y = h - 1 - row * step;   // Unity's first row is the bottom one
            rows[o++] = 0;
            for (int x = 0; x < w; x += step)
            {
                var c = px[y * w + x];
                rows[o++] = c.r; rows[o++] = c.g; rows[o++] = c.b; rows[o++] = c.a;
            }
        }

        using var body = new MemoryStream();
        body.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var head = new byte[13];
        Big(head, 0, (uint)ow); Big(head, 4, (uint)oh);
        head[8] = 8; head[9] = 6;   // 8 bits per channel, RGBA
        Chunk(body, "IHDR", head);
        using (var packed = new MemoryStream())
        {
            using (var z = new ZLibStream(packed, CompressionLevel.Fastest, true)) z.Write(rows, 0, rows.Length);
            Chunk(body, "IDAT", packed.ToArray());
        }
        Chunk(body, "IEND", Array.Empty<byte>());
        return body.ToArray();
    }

    static void Chunk(Stream s, string type, byte[] data)
    {
        var four = new byte[4];
        Big(four, 0, (uint)data.Length); s.Write(four);
        var tagged = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type, 0, 4, tagged, 0);
        data.CopyTo(tagged, 4);
        s.Write(tagged);
        uint crc = 0xFFFFFFFF;
        foreach (byte b in tagged)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        }
        Big(four, 0, ~crc); s.Write(four);
    }

    static void Big(byte[] b, int at, uint v)
    {
        b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v;
    }
}
