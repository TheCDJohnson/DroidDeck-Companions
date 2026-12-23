using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;

namespace SpireDeck;

/// <summary>
/// Copies pictures and lettering out of the running game for the page. Nothing is written to disk and none of it is in
/// the package. Textures are read on the game's thread, a few frames apart; shrinking and packing happen on another.
/// </summary>
internal static class Pictures
{
    const int Part = 48000;   // characters of base64 per line
    static readonly ConcurrentDictionary<string, string[]> Lines = new();   // id -> finished lines
    static readonly HashSet<string> Known = new();
    static readonly List<(string id, Func<Texture2D> from, int size)> Queue = new();
    static readonly Dictionary<ulong, (Image image, double used)> Sheets = new();
    static double _next;
    static int _packing;

    public static void SendAll() { foreach (var lines in Lines.Values) foreach (var line in lines) Entry.Link.Send(line); }

    /// <summary>Asks for a picture once and gives back its id. <paramref name="size"/> is its longest side on the page.</summary>
    public static string Want(string id, Func<Texture2D> from, int size = 96)
    {
        if (Known.Add(id)) Queue.Add((id, from, size));
        return id;
    }

    /// <summary>A picture by its path in the game, for icons inside descriptions and a few fixed ones.</summary>
    public static string WantPath(string path, int size = 64) => Want("path:" + path, () => Load(path), size);

    public static Texture2D Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (!path.StartsWith("res://")) path = "res://" + path;
        return ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as Texture2D : null;
    }

    public static void Tick(double now)
    {
        if (Queue.Count == 0)
        {
            // Whole atlases are large; let go of them once nothing needs one.
            foreach (var key in Sheets.Where(s => now - s.Value.used > 4).Select(s => s.Key).ToList()) Sheets.Remove(key);
            return;
        }
        if (now < _next || _packing > 1) return;
        _next = now + 0.05;
        var (id, from, size) = Queue[0];
        Queue.RemoveAt(0);
        try
        {
            var texture = from();
            var image = texture == null ? null : Copy(texture, now);
            if (image == null) { Game.WarnOnce("picture " + id, "No picture for " + id + "."); return; }
            Interlocked.Increment(ref _packing);
            Task.Run(() =>
            {
                try { Pack(id, image, size); }
                catch (Exception e) { Game.WarnOnce("pack " + id, $"Packing {id} failed: {e.Message}"); }
                finally { Interlocked.Decrement(ref _packing); }
            });
        }
        catch (Exception e) { Game.WarnOnce("picture " + id, $"Copying {id} failed: {(e.InnerException ?? e).Message}"); }
    }

    static Image Copy(Texture2D texture, double now)
    {
        if (texture is not AtlasTexture { Atlas: { } sheet } piece) return Plain(texture.GetImage());
        // Reading an atlas means reading all of it, so it is kept while more of its icons are waiting.
        var key = sheet.GetInstanceId();
        var whole = Sheets.TryGetValue(key, out var kept) ? kept.image : Copy(sheet, now);
        if (whole == null) return null;
        Sheets[key] = (whole, now);
        while (Sheets.Count > 2) Sheets.Remove(Sheets.MinBy(s => s.Value.used).Key);
        var region = new Rect2I((Vector2I)piece.Region.Position, (Vector2I)piece.Region.Size);
        if (region.Size.X <= 0 || region.Size.Y <= 0) region = new Rect2I(Vector2I.Zero, whole.GetSize());
        var part = whole.GetRegion(region);
        var margin = piece.Margin;
        if (margin.Size == Vector2.Zero && margin.Position == Vector2.Zero) return part;
        var framed = Image.CreateEmpty(region.Size.X + (int)margin.Size.X, region.Size.Y + (int)margin.Size.Y, false, part.GetFormat());
        framed.BlitRect(part, new Rect2I(Vector2I.Zero, part.GetSize()), (Vector2I)margin.Position);
        return framed;
    }

    static Image Plain(Image image)
    {
        if (image == null || image.IsEmpty()) return null;
        if (image.IsCompressed() && image.Decompress() != Error.Ok) return null;
        if (image.HasMipmaps()) image.ClearMipmaps();
        if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
        return image;
    }

    static void Pack(string id, Image image, int size)
    {
        int longest = Math.Max(image.GetWidth(), image.GetHeight());
        if (longest > size) image.Resize(Math.Max(1, image.GetWidth() * size / longest), Math.Max(1, image.GetHeight() * size / longest), Image.Interpolation.Lanczos);
        Finish("PIC", id, image.SaveWebpToBuffer(true, 0.86f));
    }

    static void Finish(string topic, string id, byte[] data)
    {
        if (data == null || data.Length == 0) return;
        var text = Convert.ToBase64String(data);
        int parts = (text.Length + Part - 1) / Part;
        var lines = Enumerable.Range(0, parts).Select(i => topic + "\t" + Json.Write(new Dictionary<string, object>
        {
            ["id"] = id, ["part"] = i, ["of"] = parts, ["data"] = text.Substring(i * Part, Math.Min(Part, text.Length - i * Part)),
        })).ToArray();
        Lines[id] = lines;
        foreach (var line in lines) Entry.Link.Send(line);
    }

    /// <summary>The game's own lettering, so the page reads like its menus.</summary>
    public static void Font(string id, string path)
    {
        if (!Known.Add("font:" + id)) return;
        try
        {
            var font = ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as Font : null;
            while (font is FontVariation { BaseFont: { } under }) font = under;
            if (font is FontFile file) Finish("FONT", id, file.Data);
            else Game.WarnOnce("font " + id, "No font file at " + path + ".");
        }
        catch (Exception e) { Game.WarnOnce("font " + id, "Copying a font failed: " + e.Message); }
    }
}
