using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace DeckCore;

/// <summary>
/// Reads the typefaces the game's menus are set in. The game holds each as a sheet of distance fields (how far every pixel
/// is from the edge of its letter) with a table of positions; the page turns those back into outlines and sets its own
/// text with them. Nothing is stored: without the game running, the page falls back to an ordinary serif.
/// </summary>
internal static class Fonts
{
    static readonly (string id, string[] names)[] Faces =
    {
        ("title", new[] { "trajan" }),
        ("body", new[] { "perpetua" }),
    };
    static readonly HashSet<string> Done = new HashSet<string>();
    static double _next, _since = -1;

    public static void SendAll() { }   // finished fonts are kept and sent again with the pictures

    public static void Tick(double now)
    {
        if (Done.Count == Faces.Length || now < _next) return;
        _next = now + 3;
        if (_since < 0) _since = now;
        var type = Peek.Type("TMProOld.TMP_FontAsset", "TMPro.TMP_FontAsset");
        if (type == null) { Deck.Warn("fonts", "Found no text component; the page keeps its own typeface."); return; }
        var all = Resources.FindObjectsOfTypeAll(type);
        foreach (var (id, names) in Faces)
        {
            if (Done.Contains(id)) continue;
            // The game has several cuts of each face, some with only a few letters.
            var best = all.Where(f => f && names.Any(n => f.name.ToLowerInvariant().Contains(n))).OrderByDescending(Letters).FirstOrDefault();
            if (!best || Letters(best) < 60 && now - _since < 60) continue;
            Done.Add(id);
            Deck.Try("font " + id, () => Send(id, best));
        }
        if (now - _since > 180) foreach (var (id, _) in Faces) if (Done.Add(id)) Deck.Warn("font " + id, "Found no '" + id + "' typeface.");
    }

    static bool Wanted(int c) => c > 32 && c < 0x250 || c >= 0x2010 && c <= 0x2026;

    static int Letters(UnityEngine.Object font) =>
        Peek.Get(font, "characterDictionary") is IDictionary table ? table.Keys.Cast<object>().Count(k => Wanted(Convert.ToInt32(k))) : 0;

    static void Send(string id, UnityEngine.Object font)
    {
        var info = Peek.Get(font, "fontInfo");
        var atlas = Peek.Get(font, "atlas") as Texture;
        var table = Peek.Get(font, "characterDictionary") as IDictionary;
        if (info == null || !atlas || table == null) return;

        int w = atlas.width, h = atlas.height;
        var target = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        Color32[] px;
        try { Graphics.Blit(atlas, target); px = Pictures.Read(target, w, h); }
        finally { RenderTexture.ReleaseTemporary(target); }

        // One strip after another: every letter's own square of distances, with a two pixel margin.
        const int Margin = 2;
        var glyphs = new List<object>();
        var bytes = new MemoryStream();
        foreach (DictionaryEntry e in table)
        {
            int code = Convert.ToInt32(e.Key);
            if (!Wanted(code) && code != 32) continue;
            float F(string n) => Peek.Float(e.Value, n);
            int gx = Mathf.RoundToInt(F("x")) - Margin, gy = Mathf.RoundToInt(F("y")) - Margin;
            int gw = Mathf.CeilToInt(F("width")) + 2 * Margin, gh = Mathf.CeilToInt(F("height")) + 2 * Margin;
            if (code == 32 || gw <= 2 * Margin || gh <= 2 * Margin) { gw = 0; gh = 0; }
            glyphs.Add(new object[] { code, gw, gh, Deck.R(F("xOffset") - Margin), Deck.R(F("yOffset") + Margin), Deck.R(F("xAdvance")) });
            for (int y = 0; y < gh; y++)
                for (int x = 0; x < gw; x++)
                {
                    int sx = gx + x, sy = h - 1 - (gy + y);   // the table counts from the top, Unity from the bottom
                    bytes.WriteByte(sx < 0 || sy < 0 || sx >= w || sy >= h ? (byte)0 : px[sy * w + sx].a);
                }
        }
        var head = Deck.Map(("name", font.name), ("em", Peek.Float(info, "PointSize")), ("up", Peek.Float(info, "Ascender")),
            ("down", Peek.Float(info, "Descender")), ("glyphs", glyphs));
        var raw = bytes.ToArray();
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { Pictures.Finish("FONT", id, head, Pictures.Zlib(raw)); }
            catch (Exception e) { Deck.Warn("pack font", "Packing a font failed: " + e.Message); }
        });
        Deck.Log.LogInfo("Using the game's typeface " + font.name + " for " + id + " text.");
    }
}
