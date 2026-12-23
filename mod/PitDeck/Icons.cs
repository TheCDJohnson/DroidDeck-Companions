using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

namespace PitDeck;

/// <summary>
/// Copies a sprite out of the running game as a PNG. The game's textures cannot be read by the CPU, so the sprite's
/// part of its atlas is drawn to a small render texture and read back from there.
/// </summary>
internal static class Icons
{
    const int MaxSide = 96;

    public static string Base64(Sprite sprite)
    {
        var tex = sprite.texture;
        if (!tex) return null;
        Rect r;
        try { r = sprite.textureRect; }
        catch { r = sprite.rect; }   // tightly packed sprites have no textureRect
        if (r.width < 1 || r.height < 1) return null;

        float shrink = Math.Min(1f, MaxSide / Math.Max(r.width, r.height));
        int w = Math.Max(1, (int)Math.Round(r.width * shrink)), h = Math.Max(1, (int)Math.Round(r.height * shrink));

        RenderTexture target = null, before = RenderTexture.active;
        Texture2D copy = null;
        try
        {
            target = RenderTexture.GetTemporary(w, h, 0);
            Graphics.Blit(tex, target,
                new Vector2(r.width / tex.width, r.height / tex.height),
                new Vector2(r.x / tex.width, r.y / tex.height));
            RenderTexture.active = target;
            copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            var px = copy.GetPixels32();
            var rows = new byte[h * (1 + w * 4)];
            int o = 0;
            for (int y = h - 1; y >= 0; y--)   // Unity's first row is the bottom one
            {
                rows[o++] = 0;
                for (int x = 0; x < w; x++)
                {
                    var c = px[y * w + x];
                    rows[o++] = c.r; rows[o++] = c.g; rows[o++] = c.b; rows[o++] = c.a;
                }
            }
            return Convert.ToBase64String(Png(w, h, rows));
        }
        finally
        {
            RenderTexture.active = before;
            if (target != null) RenderTexture.ReleaseTemporary(target);
            if (copy != null) UnityEngine.Object.Destroy(copy);
        }
    }

    static byte[] Png(int w, int h, byte[] rows)
    {
        using var body = new MemoryStream();
        body.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var head = new byte[13];
        Big(head, 0, (uint)w); Big(head, 4, (uint)h);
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
