"use strict";
// Draws a zone's terrain picture from its floor samples. Runs as a worker; app.js can also load it as a plain script.

// Land from low to high, what surrounds it, and how many cells that reaches. With "open" it fills the whole picture.
const THEMES = {
  moss: { low: [40, 40, 25], high: [132, 122, 72], around: [38, 62, 76], reach: 40, open: true },
  temple: { low: [42, 43, 32], high: [128, 122, 84], around: [36, 66, 80], reach: 5 },
  autumn: { low: [56, 36, 27], high: [140, 96, 64], around: [28, 48, 60], reach: 24, open: true },
  stone: { low: [50, 48, 44], high: [146, 138, 120], around: null, reach: 0 },
  forest: { low: [38, 42, 26], high: [118, 120, 66], around: [34, 58, 64], reach: 2 },
  swamp: { low: [52, 44, 30], high: [124, 106, 70], around: [158, 66, 24], reach: 5 },
};

function hash(x, y) {
  let n = Math.imul(x, 374761393) + Math.imul(y, 668265263);
  n = Math.imul(n ^ (n >>> 13), 1274126177);
  return ((n ^ (n >>> 16)) >>> 0) / 4294967296;
}

function blur(source, w, h) {
  const out = new Float32Array(source.length);
  for (let y = 1; y < h - 1; y++) for (let x = 1; x < w - 1; x++) {
    const i = y * w + x;
    out[i] = (source[i] * 4 + (source[i - 1] + source[i + 1] + source[i - w] + source[i + w]) * 2
      + source[i - w - 1] + source[i - w + 1] + source[i + w - 1] + source[i + w + 1]) / 16;
  }
  return out;
}

/** floor: [x, y, z, …] in cells. ceiling: cells above it are shown only where nothing is below, and darker; null shows all. */
function renderTerrain({ floor, theme, ceiling }) {
  const { low, high, around, reach, open } = THEMES[theme] || THEMES.stone;
  let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
  for (let i = 0; i < floor.length; i += 3) {
    x0 = Math.min(x0, floor[i]); x1 = Math.max(x1, floor[i]);
    y0 = Math.min(y0, floor[i + 1]); y1 = Math.max(y1, floor[i + 1]);
  }
  const margin = reach + 5;
  x0 -= margin; y0 -= margin;
  const w = x1 - x0 + margin + 1, h = y1 - y0 + margin + 1;

  let height = new Float32Array(w * h), land = new Float32Array(w * h), lit = new Float32Array(w * h).fill(1);
  const top = ceiling === null ? Infinity : ceiling;
  for (let i = 0; i < floor.length; i += 3) {
    const at = (floor[i + 1] - y0) * w + floor[i] - x0, z = floor[i + 2];
    if (z <= top) {
      if (!land[at] || lit[at] < 1 || z > height[at]) height[at] = z;
      land[at] = 1; lit[at] = 1;
    } else if (!land[at] || (lit[at] < 1 && z < height[at])) { height[at] = z; land[at] = 1; lit[at] = 0.4; }
  }
  // The samples are where objects stand, so there are holes between them: grow once, then close the gaps.
  for (const needed of [2, 3, 4, 4, 4, 4]) {
    const nextLand = land.slice(), nextHeight = height.slice(), nextLit = lit.slice();
    for (let y = 1; y < h - 1; y++) for (let x = 1; x < w - 1; x++) {
      const at = y * w + x;
      if (land[at]) continue;
      let n = 0, sum = 0, light = 0;
      for (let dy = -w; dy <= w; dy += w) for (let dx = -1; dx <= 1; dx++) {
        const k = at + dy + dx;
        if (land[k]) { n++; sum += height[k]; light += lit[k]; }
      }
      if (n >= needed) { nextLand[at] = 1; nextHeight[at] = sum / n; nextLit[at] = light / n; }
    }
    land = nextLand; height = nextHeight; lit = nextLit;
  }
  // Heights of the land only, so coasts do not slope down to an invented zero.
  const weight = blur(land, w, h);
  const weighted = blur(height.map((z, i) => z * land[i]), w, h), glow = blur(lit.map((l, i) => l * land[i]), w, h);
  let min = Infinity, max = -Infinity;
  for (let i = 0; i < weighted.length; i++) {
    if (!weight[i]) continue;
    weighted[i] /= weight[i]; glow[i] /= weight[i];
    if (land[i]) { min = Math.min(min, weighted[i]); max = Math.max(max, weighted[i]); }
  }
  let sea = !around ? null : open ? new Float32Array(w * h).fill(1) : land;
  if (sea && !open) for (let pass = 0; pass < Math.ceil(reach / 2); pass++) { // two cells a pass, as a diamond and a square in turn, which makes a rounded coast
    const next = new Float32Array(w * h);
    for (let y = 2; y < h - 2; y++) for (let x = 2; x < w - 2; x++) {
      const at = y * w + x;
      next[at] = sea[at] || sea[at - 2] || sea[at + 2] || sea[at - 2 * w] || sea[at + 2 * w] || sea[at - 1] || sea[at + 1] || sea[at - w] || sea[at + w]
        || (pass % 2 && (sea[at - 2 * w - 2] || sea[at - 2 * w + 2] || sea[at + 2 * w - 2] || sea[at + 2 * w + 2])) ? 1 : 0;
    }
    sea = next;
  }
  if (sea && !open) sea = blur(blur(sea, w, h), w, h);

  const scale = w * h * 16 <= 3e6 ? 4 : w * h * 9 <= 3e6 ? 3 : 2;
  const pw = (w - 1) * scale, ph = (h - 1) * scale;
  const pixels = new Uint8ClampedArray(pw * ph * 4);
  const span = Math.max(4, max - min);
  for (let py = 0; py < ph; py++) {
    const cy = Math.floor(py / scale), fy = (py + 0.5) / scale - cy;
    for (let px = 0; px < pw; px++) {
      const cx = Math.floor(px / scale), fx = (px + 0.5) / scale - cx;
      const a = cy * w + cx, b = a + 1, c = a + w, d = c + 1;
      const wa = (1 - fx) * (1 - fy), wb = fx * (1 - fy), wc = (1 - fx) * fy, wd = fx * fy;
      const grain = hash(px, py), patch = hash(px >> 2, py >> 2);
      const cover = weight[a] * wa + weight[b] * wb + weight[c] * wc + weight[d] * wd + (patch - 0.5) * 0.1;
      const out = (py * pw + px) * 4;
      if (cover > 0.42) {
        const va = weight[a] * wa, vb = weight[b] * wb, vc = weight[c] * wc, vd = weight[d] * wd, v = va + vb + vc + vd || 1;
        const z = (weighted[a] * va + weighted[b] * vb + weighted[c] * vc + weighted[d] * vd) / v;
        const light = (glow[a] * va + glow[b] * vb + glow[c] * vc + glow[d] * vd) / v;
        // Sun from the top left; only between land cells, so edges stay clean.
        const slopeX = weight[a] && weight[b] ? weighted[b] - weighted[a] : 0, slopeY = weight[a] && weight[c] ? weighted[c] - weighted[a] : 0;
        const shade = Math.max(0.55, Math.min(1.45, 1 + (slopeX + slopeY) * 0.12));
        const edge = cover < 0.56 ? 0.6 : 1;
        const t = Math.pow(Math.max(0, Math.min(1, (z - min) / span)), 0.8) * 0.75 + 0.15;
        const k = shade * edge * light * (0.8 + grain * 0.24 + patch * 0.16);
        for (let i = 0; i < 3; i++) pixels[out + i] = (low[i] + (high[i] - low[i]) * t) * k;
        pixels[out + 3] = 255;
      } else if (sea && sea[a] * wa + sea[b] * wb + sea[c] * wc + sea[d] * wd > 0.5) {
        const shore = cover > 0.14 ? 1.22 : 1;
        for (let i = 0; i < 3; i++) pixels[out + i] = around[i] * shore * (0.93 + (px % 3 ? grain * 0.1 : 0) + patch * 0.05);
        pixels[out + 3] = 255;
      }
    }
  }
  return { pixels, width: pw, height: ph, x: x0, y: y0, scale };
}

if (typeof WorkerGlobalScope !== "undefined") {
  self.onmessage = (event) => {
    const picture = renderTerrain(event.data);
    self.postMessage({ key: event.data.key, picture }, [picture.pixels.buffer]);
  };
}
