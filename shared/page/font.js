"use strict";
/** Turns letters stored as distance fields back into outlines and packs them as a TrueType font the browser can use. */
(function (root) {
  const UPM = 2048;

  /** Outlines of one letter: closed lists of [x, y] in pixels of its field, edges where the field crosses the middle. */
  function trace(field, w, h) {
    const at = (x, y) => (x < 0 || y < 0 || x >= w || y >= h ? 0 : field[y * w + x]), next = new Map(), spot = new Map(), row = 2 * (w + 2);
    for (let y = -1; y < h; y++) for (let x = -1; x < w; x++) {
      // Corners clockwise from the top left; edge i runs from corner i to the next.
      const c = [at(x, y), at(x + 1, y), at(x + 1, y + 1), at(x, y + 1)], inside = c.map((v) => v >= 128);
      if (inside.every((v) => v === inside[0])) continue;
      const base = (y + 1) * row + 2 * (x + 1), ids = [base, base + 3, base + row, base + 1];
      const xy = [[x, y], [x + 1, y], [x + 1, y + 1], [x, y + 1]];
      for (let i = 0; i < 4; i++) {
        const j = (i + 1) % 4;
        if (inside[i] === inside[j]) continue;
        if (!spot.has(ids[i])) { const t = (127.5 - c[i]) / (c[j] - c[i]); spot.set(ids[i], [xy[i][0] + t * (xy[j][0] - xy[i][0]) + 0.5, xy[i][1] + t * (xy[j][1] - xy[i][1]) + 0.5]); }
        if (inside[i]) continue;
        let k = j;                                  // entering the letter here: walk on to where the cell leaves it
        while (inside[(k + 1) % 4]) k = (k + 1) % 4;
        next.set(ids[i], ids[k]);
      }
    }
    const loops = [];
    while (next.size) {
      const start = next.keys().next().value, loop = [];
      for (let e = start; next.has(e);) { loop.push(spot.get(e)); const to = next.get(e); next.delete(e); e = to; }
      const slim = simplify(loop, 0.06);
      if (slim.length > 2) loops.push(slim);
    }
    return loops;
  }

  function simplify(p, tol) {
    if (p.length < 5) return p;
    let far = 0, d = 0;
    p.forEach((q, i) => { const e = Math.hypot(q[0] - p[0][0], q[1] - p[0][1]); if (e > d) { d = e; far = i; } });
    const ring = [...p, p[0]], keep = new Set([0, far]), todo = [[0, far], [far, p.length]];
    while (todo.length) {
      const [a, b] = todo.pop(), [ax, ay] = ring[a], dx = ring[b][0] - ax, dy = ring[b][1] - ay, len = Math.hypot(dx, dy) || 1;
      let at = -1, most = tol;
      for (let i = a + 1; i < b; i++) { const e = Math.abs((ring[i][0] - ax) * dy - (ring[i][1] - ay) * dx) / len; if (e > most) { most = e; at = i; } }
      if (at > 0) { keep.add(at); todo.push([a, at], [at, b]); }
    }
    return [...keep].sort((a, b) => a - b).map((i) => p[i]);
  }

  /** head: {em, up, down, glyphs: [[code, w, h, left, top, advance]...]}; bytes: the fields one after another. */
  function build(head, bytes) {
    const k = UPM / head.em, glyphs = [{ code: 0, adv: Math.round(UPM / 2), loops: [] }];
    let from = 0;
    for (const [code, w, h, left, top, adv] of head.glyphs) {
      const loops = w ? trace(bytes.subarray(from, from + w * h), w, h) : [];
      from += w * h;
      glyphs.push({ code, adv: Math.max(0, Math.round(adv * k)), loops: loops.map((l) => l.map(([x, y]) => [Math.round((left + x) * k), Math.round((top - y) * k)])) });
    }
    if (!glyphs.some((g) => g.code === 32)) glyphs.push({ code: 32, adv: Math.round(UPM / 4), loops: [] });
    glyphs.sort((a, b) => a.code - b.code);

    const W = () => { const b = []; const o = { b, u8: (v) => (b.push(v & 255), o), u16: (...v) => (v.forEach((n) => b.push((n >> 8) & 255, n & 255)), o), u32: (...v) => (v.forEach((n) => b.push((n >>> 24) & 255, (n >>> 16) & 255, (n >>> 8) & 255, n & 255)), o) }; return o; };
    const glyf = [], loca = [0], box = [1e5, 1e5, -1e5, -1e5];
    let maxP = 0, maxC = 0;
    for (const g of glyphs) {
      const pts = g.loops.flat();
      g.xMin = 0;
      if (pts.length) {
        const xs = pts.map((p) => p[0]), ys = pts.map((p) => p[1]), b = [Math.min(...xs), Math.min(...ys), Math.max(...xs), Math.max(...ys)], o = W();
        g.xMin = b[0];
        box[0] = Math.min(box[0], b[0]); box[1] = Math.min(box[1], b[1]); box[2] = Math.max(box[2], b[2]); box[3] = Math.max(box[3], b[3]);
        maxP = Math.max(maxP, pts.length); maxC = Math.max(maxC, g.loops.length);
        o.u16(g.loops.length, ...b);
        let end = -1;
        for (const l of g.loops) o.u16((end += l.length));
        o.u16(0);
        for (let i = 0; i < pts.length; i++) o.u8(1);                     // every point on the curve, 16-bit steps
        for (const c of [0, 1]) { let last = 0; for (const p of pts) { o.u16(p[c] - last); last = p[c]; } }
        while (o.b.length % 4) o.u8(0);
        for (const v of o.b) glyf.push(v);
      }
      loca.push(glyf.length);
    }
    if (box[0] > box[2]) box.fill(0);
    const up = Math.round(head.up * k), down = Math.round(Math.abs(head.down) * k), mapped = glyphs.map((g, i) => [g.code, i]).filter(([c]) => c && c < 0xffff);
    const runs = [];
    for (const [c, i] of mapped) { const r = runs[runs.length - 1]; if (r && r.end + 1 === c && r.gid + c - r.start === i) r.end = c; else runs.push({ start: c, end: c, gid: i }); }
    runs.push({ start: 0xffff, end: 0xffff, gid: 0 });
    const n = runs.length, pow = 2 ** Math.floor(Math.log2(n)), cmap = W();
    cmap.u16(0, 1, 3, 1).u32(12).u16(4, 16 + 8 * n, 0, 2 * n, 2 * pow, Math.log2(pow), 2 * (n - pow));
    cmap.u16(...runs.map((r) => r.end), 0, ...runs.map((r) => r.start), ...runs.map((r) => (r.gid - r.start) & 0xffff), ...runs.map(() => 0));
    const text = [..."Deck"].map((c) => c.charCodeAt(0)), name = W().u16(0, 4, 6 + 48);
    for (const id of [1, 2, 4, 6]) name.u16(3, 1, 0x409, id, 2 * text.length, 0);
    name.u16(...text);
    const widest = Math.max(...glyphs.map((g) => g.adv));
    const tables = {
      "OS/2": W().u16(4, widest >> 1, 400, 5, 0, 1331, 1331, 0, 287, 1331, 1331, 0, 975, 102, 512, 0)
        .u16(0, 0, 0, 0, 0).u32(0, 0, 0, 0).u32(0x20202020)   // panose, Unicode ranges, vendor
        .u16(0x40, mapped[0][0], mapped[mapped.length - 1][0], up, -down, 0, up, down).u32(1, 0).u16(up >> 1, (up * 3) >> 2, 0, 32, 1),
      cmap, glyf: { b: glyf },
      head: W().u32(0x10000, 0x10000, 0, 0x5f0f3cf5).u16(3, UPM).u32(0, 0, 0, 0).u16(...box, 0, 8, 2, 1, 0),
      hhea: W().u32(0x10000).u16(up, -down, 0, widest, 0, 0, box[2], 1, 0, 0, 0, 0, 0, 0, 0, glyphs.length),
      hmtx: W().u16(...glyphs.flatMap((g) => [g.adv, g.xMin])), loca: W().u32(...loca),
      maxp: W().u32(0x10000).u16(glyphs.length, maxP, maxC, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0), name, post: W().u32(0x30000, 0, 0, 0, 0, 0, 0, 0),
    };
    const tags = Object.keys(tables).sort(), p2 = 2 ** Math.floor(Math.log2(tags.length)), dir = W().u32(0x10000).u16(tags.length, 16 * p2, Math.log2(p2), 16 * (tags.length - p2));
    const sum = (b) => { let s = 0; for (let i = 0; i < b.length; i += 4) s = (s + (((b[i] << 24) | ((b[i + 1] || 0) << 16) | ((b[i + 2] || 0) << 8) | (b[i + 3] || 0)) >>> 0)) >>> 0; return s; };
    let off = 12 + 16 * tags.length;
    for (const t of tags) { const b = tables[t].b; dir.u8(t.charCodeAt(0)).u8(t.charCodeAt(1)).u8(t.charCodeAt(2)).u8(t.charCodeAt(3)).u32(sum(b), off, b.length); off += (b.length + 3) & ~3; }
    const out = new Uint8Array(off);
    out.set(dir.b);
    let to = dir.b.length, headAt = 0;
    for (const t of tags) { if (t === "head") headAt = to; out.set(tables[t].b, to); to += (tables[t].b.length + 3) & ~3; }
    new DataView(out.buffer).setUint32(headAt + 8, (0xb1b0afba - sum(out)) >>> 0);
    return out;
  }
  const api = { trace, build };
  if (typeof module !== "undefined") module.exports = api; else root.DeckFont = api;
})(this);
