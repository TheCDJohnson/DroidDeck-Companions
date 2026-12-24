"use strict";
// A round letter with a hole, as the game's font sheets hold one, must come back as two outlines turning opposite ways.
const assert = require("assert"), { trace, build } = require("./page/font.js");
const n = 40, field = new Uint8Array(n * n);
for (let y = 0; y < n; y++) for (let x = 0; x < n; x++) { const r = Math.hypot(x + 0.5 - 20, y + 0.5 - 20); field[y * n + x] = Math.max(0, Math.min(255, 127.5 + 25 * Math.min(15 - r, r - 7))); }
const area = (p) => p.reduce((s, q, i) => { const r = p[(i + 1) % p.length]; return s + (q[0] * r[1] - r[0] * q[1]) / 2; }, 0);
const loops = trace(field, n, n).map(area).sort((a, b) => Math.abs(b) - Math.abs(a));
assert.strictEqual(loops.length, 2);
assert(loops[0] * loops[1] < 0, "the hole must turn the other way");
assert(Math.abs(Math.abs(loops[0]) - Math.PI * 225) < 8 && Math.abs(Math.abs(loops[1]) - Math.PI * 49) < 6, "sizes " + loops);
assert.strictEqual(new DataView(build({ em: 40, up: 30, down: -10, glyphs: [[79, n, n, 0, 30, 40]] }, field).buffer).getUint32(0), 0x10000);
console.log("font.js: outlines and file are sound");
