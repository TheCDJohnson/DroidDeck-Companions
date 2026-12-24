using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using UnityEngine;

namespace DeckCore;

/// <summary>
/// Copies sprites out of the running game for the page. Nothing is written to disk and none of it is in the package.
/// A sprite is drawn by its own mesh, so pieces that were packed turned or interlocked on a sheet come out whole.
/// </summary>
internal static class Pictures
{
    const int Part = 48000;   // characters of base64 per line
    static readonly ConcurrentDictionary<string, string[]> Lines = new ConcurrentDictionary<string, string[]>();
    static readonly HashSet<string> Known = new HashSet<string>();
    static readonly LinkedList<(string id, Sprite sprite, int size)> Queue = new LinkedList<(string, Sprite, int)>();
    static Material _plain;
    static double _next;
    static int _packing;

    public static void SendAll() { foreach (var lines in Lines.Values) foreach (var line in lines) Deck.Link.Send(line); }

    /// <summary>Asks for a sprite once and gives back its id, or null without a sprite.</summary>
    public static string Want(Sprite sprite, int size = 128, bool first = false)
    {
        if (!sprite) return null;
        var id = sprite.GetInstanceID().ToString("x") + "." + size;
        if (!Known.Add(id)) return id;
        if (first) Queue.AddFirst((id, sprite, size)); else Queue.AddLast((id, sprite, size));
        return id;
    }

    public static void Tick(double now)
    {
        if (Queue.Count == 0 || now < _next || _packing > 2) return;
        _next = now + 0.03;
        var (id, sprite, size) = Queue.First.Value;
        Queue.RemoveFirst();
        if (!sprite) { Known.Remove(id); return; }   // unloaded while waiting: whoever needs it asks again
        var px = Draw(sprite, size, out int w, out int h);
        Interlocked.Increment(ref _packing);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { Finish("PIC", id, null, Png(px, w, h)); }
            catch (Exception e) { Deck.Warn("pack", "Packing a picture failed: " + e.Message); }
            finally { Interlocked.Decrement(ref _packing); }
        });
    }

    static Color32[] Draw(Sprite sprite, int size, out int w, out int h)
    {
        var box = sprite.bounds;
        float pxPerUnit = Math.Min(sprite.pixelsPerUnit, size / Math.Max(box.size.x, box.size.y));
        w = Math.Max(1, Mathf.CeilToInt(box.size.x * pxPerUnit));
        h = Math.Max(1, Mathf.CeilToInt(box.size.y * pxPerUnit));
        if (!_plain)
        {
            var shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
            if (!shader) throw new InvalidOperationException("the game has no plain sprite shader");
            _plain = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
        // Twice the size and then halved, so a large sprite shrinks smoothly.
        var target = RenderTexture.GetTemporary(w * 2, h * 2, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var small = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var before = RenderTexture.active;
        GL.PushMatrix();
        try
        {
            RenderTexture.active = target;
            GL.Clear(true, true, Color.clear);
            _plain.mainTexture = sprite.texture;
            _plain.SetPass(0);
            GL.LoadOrtho();
            Vector2[] at = sprite.vertices, uv = sprite.uv;
            GL.Begin(GL.TRIANGLES);
            GL.Color(Color.white);
            foreach (var i in sprite.triangles)
            {
                GL.TexCoord2(uv[i].x, uv[i].y);
                GL.Vertex3((at[i].x - box.min.x) / box.size.x, (at[i].y - box.min.y) / box.size.y, 0f);
            }
            GL.End();
            target.filterMode = FilterMode.Bilinear;
            Graphics.Blit(target, small);
            var px = Read(small, w, h);
            // The sprite shader multiplies colour by opacity; a PNG wants them apart.
            for (int i = 0; i < px.Length; i++)
            {
                int a = px[i].a;
                if (a == 0 || a == 255) continue;
                byte U(byte v) => (byte)Math.Min(255, v * 255 / a);
                px[i] = new Color32(U(px[i].r), U(px[i].g), U(px[i].b), (byte)a);
            }
            return px;
        }
        finally
        {
            GL.PopMatrix();
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(target);
            RenderTexture.ReleaseTemporary(small);
        }
    }

    /// <summary>Pixels of a render texture, bottom row first.</summary>
    public static Color32[] Read(RenderTexture from, int w, int h)
    {
        var before = RenderTexture.active;
        var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
        try
        {
            RenderTexture.active = from;
            copy.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            return copy.GetPixels32();
        }
        finally { RenderTexture.active = before; UnityEngine.Object.Destroy(copy); }
    }

    /// <summary>Splits a finished file into lines, keeps them for a reconnect and sends them. Safe on any thread.</summary>
    public static void Finish(string topic, string id, Dictionary<string, object> head, byte[] data)
    {
        var text = Convert.ToBase64String(data);
        int parts = Math.Max(1, (text.Length + Part - 1) / Part);
        var lines = new string[parts];
        for (int i = 0; i < parts; i++)
        {
            var line = Deck.Map(("id", id), ("part", i), ("of", parts), ("data", text.Substring(i * Part, Math.Min(Part, text.Length - i * Part))));
            if (i == 0 && head != null) line["head"] = head;
            lines[i] = topic + "\t" + Json.Write(line);
        }
        Lines[topic + id] = lines;
        foreach (var line in lines) Deck.Link.Send(line);
    }

    // ---- PNG ----

    static byte[] Png(Color32[] px, int w, int h)
    {
        var rows = new byte[h * (1 + w * 4)];
        for (int y = 0, to = 0; y < h; y++)
        {
            rows[to++] = 0;
            for (int x = 0, from = (h - 1 - y) * w; x < w; x++, from++)
            {
                var c = px[from];
                rows[to++] = c.r; rows[to++] = c.g; rows[to++] = c.b; rows[to++] = c.a;
            }
        }
        using var body = new MemoryStream();
        body.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
        var head = new byte[13];
        Big(head, 0, (uint)w); Big(head, 4, (uint)h);
        head[8] = 8; head[9] = 6;   // 8 bits per channel, RGBA
        Chunk(body, "IHDR", head);
        Chunk(body, "IDAT", Zlib(rows));
        Chunk(body, "IEND", new byte[0]);
        return body.ToArray();
    }

    public static byte[] Zlib(byte[] raw)
    {
        using var packed = new MemoryStream();
        packed.WriteByte(0x78); packed.WriteByte(0x9C);
        using (var z = new DeflateStream(packed, System.IO.Compression.CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length);
        uint a = 1, b = 0;
        foreach (byte v in raw) { a = (a + v) % 65521; b = (b + a) % 65521; }
        var sum = new byte[4];
        Big(sum, 0, (b << 16) | a);
        packed.Write(sum, 0, 4);
        return packed.ToArray();
    }

    static readonly uint[] Crc = Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    static void Chunk(Stream s, string type, byte[] data)
    {
        var four = new byte[4];
        Big(four, 0, (uint)data.Length); s.Write(four, 0, 4);
        var tagged = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type, 0, 4, tagged, 0);
        data.CopyTo(tagged, 4);
        s.Write(tagged, 0, tagged.Length);
        uint crc = 0xFFFFFFFF;
        foreach (byte v in tagged) crc = Crc[(crc ^ v) & 255] ^ (crc >> 8);
        Big(four, 0, ~crc); s.Write(four, 0, 4);
    }

    static void Big(byte[] b, int at, uint v)
    {
        b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v;
    }
}
