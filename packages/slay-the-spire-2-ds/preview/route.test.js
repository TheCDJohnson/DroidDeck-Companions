// node preview/route.test.js
"use strict";
const assert = require("assert");
const Route = require("../page/route.js");
const N = (c, r, t, ...ch) => ({ c, r, t, ch });
const types = (p) => p.best.steps.map((s) => s.t).join(">");

// Two lanes that never meet before the boss: a rest lane and an elite lane.
const lanes = { nodes: [N(3, 0, "Ancient", [1, 1], [5, 1]),
  N(1, 1, "Monster", [1, 2]), N(1, 2, "RestSite", [1, 3]), N(1, 3, "Monster", [3, 4]),
  N(5, 1, "Monster", [5, 2]), N(5, 2, "Elite", [5, 3]), N(5, 3, "Elite", [3, 4]), N(3, 4, "Boss")] };
const at = (o) => Object.assign({ at: [3, 0], next: [], hp: 80, maxHp: 80, gold: 20, act: 0 }, o);
assert.match(types(Route.plan(lanes, at({ hp: 20 }))), /RestSite/, "hurt: takes the rest site");
assert.match(types(Route.plan(lanes, at({ hp: 80 }))), /Elite/, "healthy: takes the elites");
assert.match(types(Route.plan(lanes, at({ hp: 80, mode: "safe" }))), /RestSite/, "safe mode avoids double elites");

assert.match(types(Route.plan(lanes, at({ hp: 40, mode: "greedy" }))), /Elite/, "greedy mode goes for elites at half health");

// Shop lane or plain fights.
const shops = { nodes: [N(3, 0, "Ancient", [1, 1], [5, 1]), N(1, 1, "Shop", [3, 2]), N(5, 1, "Monster", [3, 2]), N(3, 2, "Boss")] };
assert.match(types(Route.plan(shops, at({ gold: 200 }))), /Shop/, "rich: takes the shop");
assert.doesNotMatch(types(Route.plan(shops, at({ gold: 10 }))), /Shop/, "broke: skips the shop");

// A pin is obeyed when it can be reached and dropped when it cannot.
let p = Route.plan(lanes, at({ hp: 80, pins: ["1,2"] }));
assert(p.pinsFit && /RestSite/.test(types(p)), "goes through the pin");
p = Route.plan(lanes, at({ at: [5, 1], pins: ["1,2"] }));
assert(!p.pinsFit && p.best, "still suggests a route when a pin is out of reach");
assert.strictEqual(Route.plan(lanes, at({})).choices.length, 2, "one way per next room");

// What fights cost this run moves the estimate.
assert(Route.loss("Monster", 1, false, { Monster: { n: 6, sum: 0 } }) < Route.loss("Monster", 1, false));
assert.strictEqual(Route.plan({ nodes: [N(3, 4, "Boss")] }, at({ at: [3, 4] })).best, null, "nothing after the boss");
assert(Route.reasons(Route.plan(lanes, at({ hp: 20 })).best, at({ hp: 20 }))[0].s.startsWith("You are at 25% HP"));

// Random full-size maps: always a connected way to the boss, quickly.
let seed = 7; const rnd = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
let slow = 0;
for (let i = 0; i < 200; i++) {
  const nodes = new Map(), kinds = ["Monster", "Monster", "Unknown", "Elite", "RestSite", "Shop"];
  const get = (c, r, t) => nodes.get(c + "," + r) || (nodes.set(c + "," + r, N(c, r, t)), nodes.get(c + "," + r));
  get(3, 0, "Ancient"); get(3, 17, "Boss");
  for (let k = 0; k < 7; k++) {
    let before = get(3, 0), c = Math.floor(rnd() * 7);
    for (let r = 1; r <= 16; r++) {
      const n = get(c, r, r === 16 ? "RestSite" : r === 9 ? "Treasure" : r === 1 ? "Monster" : kinds[Math.floor(rnd() * 6)]);
      if (!before.ch.some((q) => q[0] === c && q[1] === r)) before.ch.push([c, r]);
      before = n; c = Math.max(0, Math.min(6, c + Math.floor(rnd() * 3) - 1));
    }
    if (!before.ch.length) before.ch.push([3, 17]);
  }
  const t = process.hrtime.bigint(), map = { nodes: [...nodes.values()] };
  const best = Route.plan(map, at({ hp: 10 + rnd() * 70, gold: rnd() * 300 })).best;
  slow = Math.max(slow, Number(process.hrtime.bigint() - t) / 1e6);
  let here = nodes.get("3,0");
  for (const s of best.steps) { assert(here.ch.some((q) => q[0] === s.c && q[1] === s.r)); here = nodes.get(s.c + "," + s.r); }
  assert.strictEqual(here.t, "Boss");
}
console.log("route tests pass; slowest plan " + slow.toFixed(1) + " ms");
