// node preview/advice.test.js  (made-up items, shaped like the game's data)
"use strict";
const assert = require("assert"), A = require("../page/advice.js");
const I = (id, o) => [id, Object.assign({ id, n: id.toLowerCase(), max: 8 }, o)];
const items = new Map([
  I("LASH", { into: "GRANDLASH", with: ["LOCKET"] }), I("GRANDLASH", { e: true, max: 1 }),
  I("ORB", {}), I("NOVA", { e: true, max: 1, from: ["ORB"], req: ["TOME"] }),
  I("TWINA", {}), I("TWINB", {}), I("TWINS", { e: true, max: 1, from: ["TWINA", "TWINB"] }),
  I("SABRE", { into: "MOONSABRE", with: ["MASK"] }), I("MOONSABRE", { e: true, max: 1, from: ["SABRE"], reqMax: ["MASK"] }),
  I("LOCKET", { p: true, max: 5, s: ["maxHp"] }), I("TOME", { p: true, max: 5, s: ["cooldown"] }), I("MASK", { p: true, max: 5, s: ["greed"] }), I("CLOAK", { p: true, max: 5, s: ["armor"] }),
  I("DUD", {}),
]);
const recipes = A.recipes(items), find = (r) => recipes.filter((x) => x.result === r);
const build = (weapons, passives, o) => Object.assign({ weapons: weapons.map(([id, lvl]) => ({ id, lvl, max: 8 })), passives: passives.map(([id, lvl]) => ({ id, lvl, max: 5 })), maxWeapons: 6, maxPassives: 6 }, o);
const rate = (b, ids, o) => A.rate(ids.map((id) => (typeof id === "string" ? { id } : id)), Object.assign({ items, recipes, build: b, drops: [], hp: 100, maxHp: 100 }, o));
const top = (r) => r.find((x) => x.rank === 1).id;

assert.equal(recipes.length, 4, "one recipe per evolution, whichever side describes it");
assert.deepEqual(find("GRANDLASH")[0].parts, [{ id: "LASH", max: true }, { id: "LOCKET", max: false }]);
assert(find("MOONSABRE")[0].parts.every((p) => p.max), "a passive that must be maxed is marked");
assert(find("TWINS")[0].parts.every((p) => p.max), "both weapons of a union must be maxed");

let p = A.progress(items, recipes, build([["LASH", 8], ["ORB", 3]], [["LOCKET", 1]]), []);
assert.equal(p[0].result, "GRANDLASH"); assert(p[0].ready); assert.equal(p[1].missing[0].id, "TOME");
assert.equal(A.progress(items, recipes, build([["GRANDLASH", 1]], [["LOCKET", 1]]), []).length, 0, "done is done");
assert(A.progress(items, recipes, build([["LASH", 8]], [["CLOAK", 1]], { maxPassives: 1 }), [])[0].blocked, "no slot left for the locket");
assert(!A.progress(items, recipes, build([["LASH", 8]], [["CLOAK", 1]], { maxPassives: 1 }), [{ w: "LOCKET" }])[0].blocked, "unless it lies on the stage");

let r = rate(build([["LASH", 8], ["ORB", 2]], []), ["ORB", "CLOAK", "LOCKET"]);
assert.equal(top(r), "LOCKET"); assert.equal(r[2].grade, "Evolves"); assert.match(r[2].why[0], /Completes grandlash/);
assert.equal(top(rate(build([["LASH", 7], ["ORB", 2]], [["LOCKET", 1]]), ["ORB", "TOME", "LASH"])), "LASH", "the last level before evolving");
r = rate(build([["LASH", 4]], [["CLOAK", 1]], { maxPassives: 2 }), ["TOME", "DUD"]);
assert.match(r[0].why[0], /Last slot: keep it for locket/);
r = rate(build([["LASH", 4]], []), ["LOCKET", "LASH"], { drops: [{ w: "LOCKET" }] });
assert.equal(top(r), "LASH", "no need to spend a level on what lies on the stage"); assert.match(r[0].why[0], /Lies on this stage/);
r = rate(build([["LASH", 4]], []), [{ item: "ROAST" }, "DUD"], { hp: 20 });
assert.equal(r[0].rank, 1, "food when nearly dead");
assert.equal(rate(build([["LASH", 4]], []), [{ item: "ROAST" }, "DUD"])[1].rank, 1, "but not when healthy");
assert.match(rate(build([["DUD", 2]], [["TOME", 1]]), ["ORB"])[0].why[0], /already hold/);
assert.equal(rate(build([], []), ["NEWDLC"])[0].id, "NEWDLC", "an item the data does not know is still rated");

const drops = [{ k: "COINBAG1", x: 1, y: 0 }, { k: "CHEST", x: 0, y: 5 }, { k: "BOSS", x: 0, y: 1 }], me = { x: 0, y: 0 };
assert.equal(A.nearest(drops, me, new Set(["coin"])).drop.k, "CHEST"); assert.equal(A.nearest(drops, me, new Set()).drop.k, "COINBAG1"); assert.equal(A.nearest([], me, new Set()), null);
assert.equal(A.angle(me, { x: 0, y: 5 }), 0, "up"); assert.equal(A.angle(me, { x: 5, y: 0 }), Math.PI / 2, "right");
assert.equal(A.group({ k: "RELIC_MAP" }), "special"); assert.equal(A.group({ k: "WEAPON", w: "LASH" }), "item");
console.log("advice: all checks passed");
