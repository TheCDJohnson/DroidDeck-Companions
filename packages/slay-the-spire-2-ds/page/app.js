"use strict";
(function () {
  const $ = (id) => document.getElementById(id);
  const store = {
    get(key, otherwise) { try { return JSON.parse(localStorage.getItem(key)) ?? otherwise; } catch { return otherwise; } },
    set(key, value) { try { localStorage.setItem(key, JSON.stringify(value)); } catch { /* not kept */ } },
  };
  const ROOMS = {
    Monster: ["Enemy", "E", "#c9573f"], Elite: ["Elite", "!", "#d98a2b"], RestSite: ["Rest site", "R", "#e2703a"], Shop: ["Shop", "$", "#d9b23c"],
    Treasure: ["Treasure", "T", "#c9a24a"], Unknown: ["Unknown", "?", "#6fae7b"], Ancient: ["Ancient", "A", "#8d7ad0"], Boss: ["Boss", "B", "#b03a4a"],
  };
  const pics = new Map(); // id -> loaded Image
  let status = "waiting", tab = "map", run = { on: false }, fight = { on: false }, deck = { cards: [], count: 0 }, map = { on: false, nodes: [] };

  // ---- small helpers ----

  function el(tag, cls, ...kids) {
    const node = document.createElement(tag);
    if (cls) node.className = cls;
    for (const kid of kids.flat()) if (kid !== null && kid !== undefined && kid !== false) node.append(kid);
    return node;
  }
  function button(cls, onTap, ...kids) {
    const b = el("button", cls, ...kids);
    b.type = "button";
    b.addEventListener("click", onTap);
    return b;
  }
  function picture(id, cls) {
    const have = pics.get(id);
    if (!have) return null;
    const img = el("img", cls);
    img.src = have.src; img.alt = "";
    return img;
  }
  const COLOURS = { gold: 1, red: 1, green: 1, blue: 1, purple: 1, orange: 1, pink: 1, aqua: "blue" };

  /** The game's text: colour tags become spans, [pic id] becomes the game's icon, every other tag is dropped. */
  function rich(text) {
    const out = document.createDocumentFragment(), stack = [out];
    for (const bit of String(text || "").split(/(\[[^\]]*\])/)) {
      if (!bit) continue;
      const top = stack[stack.length - 1];
      if (bit[0] !== "[" || bit[bit.length - 1] !== "]") {
        bit.split("\n").forEach((line, i) => { if (i) top.append(el("br")); top.append(line); });
        continue;
      }
      const tag = bit.slice(1, -1);
      if (tag.startsWith("pic ")) top.append(picture(tag.slice(4), "in") || (/energy/i.test(tag) ? "(E)" : /star/i.test(tag) ? "(S)" : ""));
      else if (tag[0] === "/") { if (COLOURS[tag.slice(1)] && stack.length > 1) stack.pop(); }
      else if (COLOURS[tag]) { const s = el("span", COLOURS[tag] === 1 ? tag : COLOURS[tag]); top.append(s); stack.push(s); }
    }
    return out;
  }
  const plain = (text) => String(text || "").replace(/\[[^\]]*\]/g, "");

  function icon(id, name, count, kind) {
    const img = picture(id), i = el("span", "icon" + (img ? "" : " none"), img || plain(name).slice(0, 2));
    if (count) i.append(el("b", kind || "", String(count)));
    return i;
  }
  function art(id) {
    const a = el("div", "art"), img = pics.get(id);
    if (img) a.style.backgroundImage = "url(" + img.src + ")";
    return a;
  }
  const roomIcon = (t) => icon("map:" + t, (ROOMS[t] || [t])[1]);
  function bar(now, max, cls) {
    const fill = el("i");
    fill.style.width = (max > 0 ? Math.max(0, Math.min(100, (100 * now) / max)) : 0) + "%";
    return el("div", "bar" + (cls ? " " + cls : ""), fill, el("span", "", now + "/" + max));
  }

  // ---- top ----

  function drawTop() {
    const p = run.pics || {}, now = fight.on ? fight : run;
    const item = (id, word, text, cls) => el("span", cls || "", picture(id) || el("small", "quiet", word), el("b", "", text));
    $("vitals").replaceChildren(...(run.on ? [item(p.hp, "HP", now.hp + "/" + now.maxHp, "red"), item(p.gold, "Gold", String(run.gold), "gold"), item(p.floor, "Floor", String(run.floor))] : []));
  }

  // ---- fight ----

  const PILES = { draw: "Draw pile", discard: "Discard pile", exhaust: "Exhaust pile" };
  const total = (cards) => cards.reduce((n, c) => n + (c.c || 1), 0);

  function pile(which) {
    const cards = fight[which] || [];
    const b = button("pile", () => pileSheet(which), picture((run.pics || {})[which]), el("b", "", String(total(cards))), which === "draw" ? "Draw" : which === "discard" ? "Discard" : "Exhaust");
    b.setAttribute("aria-label", PILES[which] + ", " + total(cards) + " cards");
    return b;
  }

  /** What the enemies' attacks will do through the current block. */
  function verdict() {
    if (!fight.incoming) return el("div", "verdict", el("b", "", "No attack coming"));
    const hurt = Math.max(0, fight.incoming - fight.block), dead = hurt >= fight.hp;
    const pets = (fight.pets || []).filter((p) => p.hp > 0).map((p) => plain(p.n));
    return el("div", "verdict" + (dead ? " dead" : hurt ? " bad" : ""),
      el("b", "", dead ? "Lethal: -" + hurt + " HP" : hurt ? "Taking " + hurt + " HP" : "Fully blocked"),
      el("small", "", fight.incoming + " incoming" + (hurt && pets.length ? "; " + pets.join(", ") + " may take some" : "")));
  }

  function foe(f) {
    const intents = (f.intents || []).map((i) => {
      const img = picture(i.i);
      return el("span", "intent", img, i.dmg ? el("b", i.dmg ? "red" : "", i.dmg + (i.hits ? "x" + i.hits : "")) : img ? null : el("small", "quiet", plain(i.n) || i.t));
    });
    return button("foe", () => foeSheet(f),
      el("h2", "", rich(f.n)),
      el("div", "line", intents, f.block ? el("b", "shield", "Block " + f.block) : null, el("span", "mini", (f.powers || []).map((p) => icon(p.i, p.n, p.a, p.t)))),
      bar(f.hp, f.maxHp, f.block ? "guard" : ""));
  }

  const tip = (t) => el("div", "tip", icon(t.i, t.n, t.a, t.t), el("div", "", el("b", "", rich(t.n)), el("p", "", rich(t.d))));

  /** Every status effect on screen, once each, grouped by who carries it. */
  function effects() {
    const kids = [], mine = fight.powers || [];
    kids.push(el("h3", "", "On you"));
    if (mine.length) kids.push(...mine.map((p) => tip(p))); else kids.push(el("p", "quiet", "No status effects."));
    const seen = new Map();
    for (const f of fight.enemies || []) for (const p of f.powers || []) {
      // Two enemies with the same effect at the same strength share a line.
      const key = p.id + "|" + p.d;
      if (!seen.has(key)) seen.set(key, { p, on: [] });
      seen.get(key).on.push(plain(f.n));
    }
    if (seen.size) {
      kids.push(el("h3", "", "On enemies"));
      for (const { p, on } of seen.values()) { const row = tip(p); row.lastChild.append(el("p", "quiet", [...new Set(on)].join(", "))); kids.push(row); }
    }
    const plans = new Map();
    for (const f of fight.enemies || []) for (const i of f.intents || []) if (i.d && !plans.has(i.t + i.d)) plans.set(i.t + i.d, i);
    if (plans.size) kids.push(el("h3", "", "What they plan"), ...[...plans.values()].map((i) => tip({ i: i.i, n: i.n || i.t, d: i.d })));
    return kids;
  }

  function card(c) {
    const energy = picture((run.pics || {}).energy);
    const face = button("card " + (c.t || "") + (c.up ? " up" : "") + (c.no ? " no" : fight.mine ? " ready" : ""), () => cardSheet(c),
      c.cost !== "-1" && el("span", "cost" + (energy ? "" : " none"), energy, el("b", "", c.cost)), c.stars && el("span", "stars", c.stars),
      el("div", "", el("h2", "", rich(c.n)), art(c.i), el("p", "", rich(c.d))));
    return face;
  }

  function drawFight() {
    const scrolled = $("effects").scrollTop;
    $("foes").replaceChildren(...(fight.enemies || []).map(foe));
    $("you").replaceChildren(...[
      bar(fight.hp, fight.maxHp, fight.block ? "guard" : ""),
      el("div", "line", el("b", "", "Round " + fight.round), fight.block ? el("b", "shield", "Block " + fight.block) : null),
      verdict(),
      fight.slots ? el("div", "mini", fight.orbs.map((o) => button("", () => sheet(tip(o)), icon(o.i, o.n, o.a))), el("span", "quiet", fight.orbs.length + "/" + fight.slots + " orbs")) : null,
      ...(fight.pets || []).map((p) => el("div", "", el("b", "", rich(p.n)), bar(p.hp, p.maxHp))),
      (run.potions || []).length ? el("div", "mini", run.potions.map((p) => button("", () => sheet(tip(p)), icon(p.i, p.n)))) : null,
    ].filter(Boolean));
    $("effects").replaceChildren(...effects());
    $("effects").scrollTop = scrolled;
    const energy = picture((run.pics || {}).energy);
    $("left").replaceChildren(el("div", "orb" + (energy ? "" : " none"), energy, el("b", "", fight.energy + "/" + fight.maxEnergy)),
      ...(fight.stars !== undefined ? [el("div", "quiet", "Stars " + fight.stars)] : []), pile("draw"));
    $("right").replaceChildren(pile("exhaust"), pile("discard"));
    $("hand").replaceChildren(...(fight.hand || []).map(card));
    // Up to five cards show in full. More than that go in two rows of name and picture; a tap has the text.
    const n = (fight.hand || []).length;
    $("hand").classList.toggle("many", n > 5);
    $("hand").style.setProperty("--n", Math.ceil(n / 2));
  }
  // ---- sheets ----

  function sheet(...kids) {
    const box = el("div", "", ...kids);
    $("sheet").replaceChildren(box);
    $("sheet").hidden = false;
  }
  $("sheet").addEventListener("click", (e) => { if (!e.target.closest(".row")) $("sheet").hidden = true; });

  const WHY = { EnergyCostTooHigh: "Not enough energy", StarCostTooHigh: "Not enough stars", HasUnplayableKeyword: "Cannot be played" };
  function cardSheet(c) {
    sheet(el("div", "big", art(c.i), el("div", "", el("h1", "", rich(c.n)),
      el("p", "kind", (c.cost === "-1" ? "" : "Cost " + c.cost + ", ") + [c.r, c.t].filter(Boolean).join(" ").toLowerCase()), el("p", "", rich(c.d)),
      c.no ? el("p", "red", (WHY[c.no] || "Cannot be played now") + ".") : null)));
  }
  function foeSheet(f) {
    sheet(el("h1", "", rich(f.n)), bar(f.hp, f.maxHp), ...(f.intents || []).map((i) => tip({ i: i.i, n: i.n || i.t, d: i.d })), ...(f.powers || []).map((p) => tip(p)));
  }
  const rowOf = (c, note) => button("row", () => cardSheet(c), art(c.i), el("span", "name" + (c.up ? " up" : ""), rich(c.n)), c.c > 1 ? el("b", "", "x" + c.c) : null, el("small", "", note || (c.cost === "-1" ? "" : c.cost)));

  /** Chance that at least one of k copies is among the next five of n cards. */
  function odds(k, n) {
    let none = 1;
    for (let i = 0; i < 5; i++) none *= Math.max(0, n - k - i) / (n - i || 1);
    return Math.round(100 * (1 - (n <= 5 ? 0 : none)));
  }
  const kinds = (cards) => ["Attack", "Skill", "Power", "Status", "Curse"].map((t) => [t, total(cards.filter((c) => c.t === t))]).filter(([, n]) => n)
    .map(([t, n]) => n + " " + (n === 1 ? t : t === "Status" ? "Status" : t + "s").toLowerCase()).join(", ");
  function pileSheet(which) {
    const cards = fight[which] || [], n = total(cards);
    sheet(el("h1", "", PILES[which] + ": " + n), el("p", "facts", n ? kinds(cards) + (which === "draw" ? ". The percentage is the chance to see it in the next 5 cards drawn." : "") : "Empty."),
      el("div", "rows", cards.map((c) => rowOf(c, which === "draw" ? odds(c.c || 1, n) + "%" : null))));
  }

  // ---- deck and relics ----

  function drawDeck() {
    const cards = deck.cards || [], number = cards.filter((c) => /^\d+$/.test(c.cost)), n = total(number);
    const cost = n ? number.reduce((s, c) => s + c.cost * (c.c || 1), 0) / n : 0;
    $("deck").replaceChildren(el("h2", "", "Deck: " + deck.count + " cards"), el("p", "facts", kinds(cards) + ". Average cost " + cost.toFixed(1) + "."),
      ...["Attack", "Skill", "Power", "Curse", "Status", "Quest"].flatMap((t) => { const some = cards.filter((c) => c.t === t); return some.length ? [el("h2", "", t === "Status" ? t : t + "s"), el("div", "rows", some.map((c) => rowOf(c)))] : []; }));
  }
  function drawRelics() {
    const list = (title, all, none) => [el("h2", "", title), all && all.length ? el("div", "tips", all.map((t) => tip(t))) : el("p", "facts", none)];
    $("relics").replaceChildren(...list("Potions " + (run.potions || []).length + "/" + (run.slots || 0), run.potions, "No potions."), ...list("Relics", run.relics, "No relics yet."));
  }

  // ---- map ----

  const canvas = $("canvas"), ctx = canvas.getContext("2d");
  let mode = store.get("mode", "auto"), pins = [], picked = null, plan = { best: null, choices: [] }, box = null, top = null, asked = false;
  let seen = store.get("seen", {}), before = null, lastFloor = store.get("floor", 0);
  const nodeAt = (p) => p && map.nodes.find((n) => n.c === p[0] && n.r === p[1]);
  const here = () => (map.been && map.been.length ? map.been[map.been.length - 1] : null);

  const from = () => ({ at: here(), next: map.next || [], hp: run.hp, maxHp: run.maxHp, gold: run.gold, act: map.act, seen, mode, pins });
  function replan() {
    if (!map.on || !run.on) return;
    const at = here(), low = at ? at[1] : -1;
    pins = pins.filter((p) => Number(p.split(",")[1]) > low);
    plan = Route.plan(map, from());
    if (picked && !plan.choices.some((c) => c.steps[0].c === picked[0] && c.steps[0].r === picked[1])) picked = null;
  }
  const shownWay = () => (picked && plan.choices.find((c) => c.steps[0].c === picked[0] && c.steps[0].r === picked[1])) || plan.best;

  /** Where everything goes, in the units the game drew it in; a plain grid until those are known. */
  function place() {
    const known = map.nodes.length && map.nodes.every((n) => n.x !== undefined);
    const spots = map.nodes.map((n) => [n, known ? n.x : n.c * 150, known ? n.y : -n.r * 130]);
    const xs = spots.map((s) => s[1]), ys = spots.map((s) => s[2]), l = Math.min(...xs), r = Math.max(...xs), t = Math.min(...ys), b = Math.max(...ys);
    const side = Math.max(70, (r - l) * 0.09);
    box = { spots: new Map(spots.map(([n, x, y]) => [n.c + "," + n.r, [x, y]])), l: l - side, w: r - l + 2 * side, t: t - side * 1.3, h: b - t + 2.4 * side };
    box.ground = (map.bg || []).filter((g) => g.w).map((g) => [g.i, g.x, g.y, g.w, g.h]);
    if (!box.ground.length && map.bg) { const h = box.h / (map.bg.length || 1); box.ground = map.bg.map((g, i) => [g.i, box.l, box.t + i * h, box.w, h]); }
  }

  function drawMap() {
    asked = false;
    const w = canvas.clientWidth, h = canvas.clientHeight, d = window.devicePixelRatio || 1;
    if ($("map").hidden || !w || !map.on) return;
    if (!box) place();
    if (canvas.width !== Math.round(w * d) || canvas.height !== Math.round(h * d)) { canvas.width = Math.round(w * d); canvas.height = Math.round(h * d); }
    const k = w / box.w, tall = box.h * k, at = here(), way = shownWay();
    if (top === null) { // the current room low on the screen, what is ahead above it
      const s = at && box.spots.get(at.join(","));
      top = s ? (s[1] - box.t) * k - h * 0.8 : tall - h;
    }
    top = Math.max(Math.min(0, (tall - h) / 2), Math.min(Math.max(0, tall - h), top));
    const X = (x) => (x - box.l) * k, Y = (y) => (y - box.t) * k - top, spot = (key) => { const s = box.spots.get(key); return s && [X(s[0]), Y(s[1])]; };
    ctx.setTransform(d, 0, 0, d, 0, 0);
    ctx.fillStyle = map.paper || "#a58a63"; ctx.fillRect(0, 0, w, h);
    for (const [i, x, y, gw, gh] of box.ground) if (pics.has(i)) ctx.drawImage(pics.get(i), X(x), Y(y), gw * k, gh * k);

    const size = Math.max(24, Math.min(34, w / 10.5)), line = (a, b, width, colour, dash) => {
      const p = spot(a), q = spot(b);
      if (!p || !q) return;
      const len = Math.hypot(q[0] - p[0], q[1] - p[1]) || 1, cut = Math.min(size * 0.55, len / 3), ux = (q[0] - p[0]) / len, uy = (q[1] - p[1]) / len;
      ctx.beginPath(); ctx.moveTo(p[0] + ux * cut, p[1] + uy * cut); ctx.lineTo(q[0] - ux * cut, q[1] - uy * cut);
      ctx.lineWidth = width; ctx.strokeStyle = colour; ctx.setLineDash(dash || []); ctx.lineCap = "round"; ctx.stroke(); ctx.setLineDash([]);
    };
    const ink = map.ink || "#4c4735";
    ctx.globalAlpha = 0.75;
    for (const n of map.nodes) for (const c of n.ch) line(n.c + "," + n.r, c.join(","), 2.5, ink, [1, 6]);
    ctx.globalAlpha = 1;
    const been = (map.been || []).map((p) => p.join(","));
    for (let i = 1; i < been.length; i++) line(been[i - 1], been[i], 4, map.walked || "#27221c");
    const keys = way ? [at && at.join(","), ...way.steps.map((s) => s.c + "," + s.r)].filter(Boolean) : [], on = new Set(keys);
    for (let i = 1; i < keys.length; i++) line(keys[i - 1], keys[i], 9, "#1a1206");
    for (let i = 1; i < keys.length; i++) line(keys[i - 1], keys[i], 5, "#ffd23f");

    const reach = new Set(), todo = at ? [at] : (map.next || []).slice();
    while (todo.length) { const p = todo.pop(), key = p.join(","); if (reach.has(key)) continue; reach.add(key); const n = nodeAt(p); if (n) todo.push(...n.ch); }
    for (const p of map.next || []) reach.add(p.join(","));
    for (const n of map.nodes) {
      const key = n.c + "," + n.r, [x, y] = spot(key), s = n.t === "Boss" ? size * 2 : size;
      if (y < -s || y > h + s) continue;
      const walked = been.includes(key), img = pics.get(n.i);
      ctx.globalAlpha = on.has(key) || walked || !reach.size || reach.has(key) ? 1 : 0.4;
      if (on.has(key) && !walked) { ctx.beginPath(); ctx.arc(x, y, s * 0.62, 0, 6.2832); ctx.fillStyle = "rgba(255,210,63,.9)"; ctx.fill(); ctx.lineWidth = 2; ctx.strokeStyle = "#1a1206"; ctx.stroke(); }
      if (img) { const f = s / Math.max(img.naturalWidth, img.naturalHeight); ctx.drawImage(img, x - (img.naturalWidth * f) / 2, y - (img.naturalHeight * f) / 2, img.naturalWidth * f, img.naturalHeight * f); }
      else {
        const [, letter, colour] = ROOMS[n.t] || ["", "?", "#777"];
        ctx.beginPath(); ctx.arc(x, y, s * 0.42, 0, 6.2832); ctx.fillStyle = colour; ctx.fill();
        ctx.fillStyle = "#fff"; ctx.font = "bold " + Math.round(s * 0.5) + "px serif"; ctx.textAlign = "center"; ctx.textBaseline = "middle"; ctx.fillText(letter, x, y + 1);
      }
      if (pins.includes(key)) ring(x, y, s * 0.72, "#7fd0d6");
      if (at && key === at.join(",")) ring(x, y, s * 0.72, "#ffffff");
    }
    ctx.globalAlpha = 1;
  }
  function ring(x, y, r, colour) {
    for (const [width, c] of [[6, "#1a1206"], [3, colour]]) { ctx.beginPath(); ctx.arc(x, y, r, 0, 6.2832); ctx.lineWidth = width; ctx.strokeStyle = c; ctx.stroke(); }
  }
  function redraw() { if (!asked) { asked = true; requestAnimationFrame(drawMap); } }

  const count = (way) => ["RestSite", "Elite", "Shop", "Treasure", "Unknown", "Monster"].filter((t) => way.n[t]).map((t) => way.n[t] + " " + { RestSite: "rest", Elite: "elite", Shop: "shop", Treasure: "chest", Unknown: "?", Monster: "enemy" }[t]).join(", ");
  let asked3 = null, same = "";
  /** Names the modes that lead the same way as this one, so an unchanged map is no surprise after a tap. */
  function agreed() {
    if (asked3 !== plan) {
      asked3 = plan;
      const key = (m) => { const b = Route.plan(map, Object.assign(from(), { mode: m })).best; return b && b.steps.map((s) => s.c).join(); };
      const mine = key(mode), too = [["auto", "Balanced"], ["safe", "Safe"], ["greedy", "Greedy"]].filter(([m]) => m !== mode && key(m) === mine).map(([, name]) => name);
      same = too.length ? "Same route as " + too.join(" and ") + "." : "";
    }
    return picked ? "" : same;
  }
  function drawRoute() {
    const way = shownWay(), box = $("way"), scrolled = box.scrollTop;
    const modes = el("div", "modes", [["auto", "Balanced"], ["safe", "Safe"], ["greedy", "Greedy"]].map(([key, name]) => {
      const b = button("", () => { mode = key; store.set("mode", key); picked = null; replan(); $("way").scrollTop = 0; drawRoute(); redraw(); }, name);
      b.setAttribute("aria-pressed", String(mode === key));
      return b;
    }));
    if (!way) return box.replaceChildren(el("h2", "", "Suggested route"), el("p", "quiet", "Nothing left to choose on this map."));
    const why = Route.reasons(way, from());
    box.replaceChildren(...[
      el("h2", "", way === plan.best ? "Suggested route" : "Your pick"),
      modes,
      agreed() ? el("p", "quiet", agreed()) : null,
      el("ul", "", (why.length ? why : [{ t: way.steps[0].t, s: "The best mix of rewards and health on the way to the boss." }]).map((r) => el("li", "", roomIcon(r.t), el("span", "", r.s)))),
      el("div", "steps", way.steps.map((s) => icon((nodeAt([s.c, s.r]) || {}).i, (ROOMS[s.t] || [s.t])[1]))),
      el("p", "quiet", "About " + Math.round(way.hp * 100) + "% HP at the boss, by estimate."),
      plan.choices.length > 1 ? el("h2", "", "Next room") : null,
      ...(plan.choices.length > 1 ? plan.choices.map((c) => {
        const s = c.steps[0], left = plan.choices.filter((o) => o.steps[0].c < s.c).length, side = left === 0 ? "Left" : left === plan.choices.length - 1 ? "Right" : "Middle";
        const b = button("choice" + (c === way ? " best" : ""), () => { picked = c === plan.best ? null : [s.c, s.r]; drawRoute(); redraw(); }, roomIcon(s.t),
          el("span", "", el("b", "", side + ": " + (ROOMS[s.t] || [s.t])[0]), count(c)));
        return b;
      }) : []),
    ].filter(Boolean));
    box.scrollTop = scrolled;
    $("pins").replaceChildren(...[
      pins.length ? button("clear", () => { pins = []; replan(); drawRoute(); redraw(); }, plan.pinsFit === false ? "Pins are out of reach. Clear them" : "Clear pins") : null,
      el("p", "", "Tap a room to pin it and the route will pass through it. Tap it again to unpin."),
    ].filter(Boolean));
  }

  let drag = null;
  canvas.addEventListener("pointerdown", (e) => { canvas.setPointerCapture(e.pointerId); drag = { y: e.clientY, moved: 0 }; });
  canvas.addEventListener("pointermove", (e) => { if (!drag) return; const by = e.clientY - drag.y; drag.moved += Math.abs(by); drag.y = e.clientY; if (drag.moved > 7) { top -= by; redraw(); } });
  canvas.addEventListener("pointercancel", () => { drag = null; });
  canvas.addEventListener("wheel", (e) => { top += e.deltaY; redraw(); }, { passive: true });
  canvas.addEventListener("pointerup", (e) => {
    const still = drag && drag.moved <= 7;
    drag = null;
    if (!still || !box) return;
    const b = canvas.getBoundingClientRect(), k = canvas.clientWidth / box.w, px = e.clientX - b.left, py = e.clientY - b.top + top;
    let near = null, best = 26;
    for (const [key, [x, y]] of box.spots) { const far = Math.hypot((x - box.l) * k - px, (y - box.t) * k - py); if (far < best) { best = far; near = key; } }
    if (!near) return;
    const row = near.split(",")[1], had = pins.includes(near);
    pins = pins.filter((p) => p.split(",")[1] !== row); // one room per floor
    if (!had) pins.push(near);
    picked = null;
    droiddeck.haptic(10);
    replan(); drawRoute(); redraw();
  });

  // ---- what fights cost, so the route's estimate fits this run ----

  function learn(was) {
    if (was.on && !fight.on) before = { kind: was.kind === "Elite" ? "Elite" : was.kind === "Monster" ? "Monster" : null, hp: was.first, max: was.maxHp };
    else if (!was.on && fight.on) fight.first = run.on ? run.hp : fight.hp;
    else fight.first = was.first;
  }
  function settle() { // the first health seen after a fight, healing included
    if (!before || fight.on || !run.on) return;
    const { kind, hp, max } = before;
    before = null;
    if (!kind || !(max > 0) || !(run.hp > 0)) return;
    const s = seen[kind] || { n: 0, sum: 0 };
    seen[kind] = { n: s.n + 1, sum: s.sum + Math.max(0, hp - run.hp) / max };
    store.set("seen", seen);
  }

  // ---- stone ----

  const STONE = [44, 67, 78]; // the colour of the game's top bar

  /** A drawn stand-in until the game's own top bar arrives: soft blotches, a few cracks and a chipped lower edge. */
  function drawnStone() {
    const w = 640, h = 72, c = el("canvas"), g = c.getContext("2d");
    c.width = w; c.height = h;
    let seed = 41;
    const rnd = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
    g.fillStyle = "#808080"; g.fillRect(0, 0, w, h);
    for (let i = 0; i < 260; i++) {
      g.fillStyle = rnd() < 0.5 ? "rgba(0,0,0,.05)" : "rgba(255,255,255,.045)";
      g.beginPath(); g.ellipse(rnd() * w, rnd() * h, 8 + rnd() * 46, 3 + rnd() * 12, rnd() * 3, 0, 6.2832); g.fill();
    }
    for (let i = 0; i < 16; i++) {
      let x = rnd() * w, y = rnd() * h;
      g.beginPath(); g.moveTo(x, y);
      for (let k = 0; k < 4; k++) g.lineTo((x += (rnd() - 0.4) * 34), (y += (rnd() - 0.5) * 20));
      g.strokeStyle = "rgba(0,0,0,.28)"; g.lineWidth = 1.2; g.stroke();
      g.translate(0, 1.3); g.strokeStyle = "rgba(255,255,255,.12)"; g.stroke(); g.translate(0, -1.3);
    }
    const edge = [];
    for (let x = 0; x <= w; x += 7 + rnd() * 16) edge.push([x, h - 2 - rnd() * 7]);
    g.beginPath(); edge.forEach(([x, y]) => g.lineTo(x, y)); g.strokeStyle = "rgba(0,0,0,.6)"; g.lineWidth = 5; g.stroke();
    g.globalCompositeOperation = "destination-out";
    g.beginPath(); g.moveTo(0, h); edge.forEach(([x, y]) => g.lineTo(x, y)); g.lineTo(w, edge[edge.length - 1][1]); g.lineTo(w, h); g.fill();
    return c;
  }

  /** Dresses the page in a strip of stone: the strip itself on top, and its middle, mirrored so it repeats, on the panels. */
  function stone(from) {
    const w = from.naturalWidth || from.width, h = from.naturalHeight || from.height, c = el("canvas"), g = c.getContext("2d", { willReadFrequently: true });
    c.width = w; c.height = h; g.drawImage(from, 0, 0);
    const image = g.getImageData(0, 0, w, h), px = image.data, solid = [];
    let sum = 0, n = 0, first = -1, last = -1;
    for (let y = 0; y < h; y++) {
      let full = 0;
      for (let x = 0; x < w; x++) { const i = (y * w + x) * 4; if (px[i + 3] > 240) { full++; sum += px[i] + px[i + 1] + px[i + 2]; n++; } }
      if (full > w * 0.3) { if (first < 0) first = y; last = y; }
      if (full > w * 0.995) solid.push(y);
    }
    if (!n || solid.length < 12) return false;
    // Only the grain is kept and the colour set here: the game may tint its texture while drawing it.
    const mean = sum / n;
    for (let i = 0; i < px.length; i += 4) { const k = (px[i] + px[i + 1] + px[i + 2]) / mean; for (let j = 0; j < 3; j++) px[i + j] = Math.min(255, STONE[j] * k); }
    g.putImageData(image, 0, 0);
    const url = (canvas) => "url(" + canvas.toDataURL("image/png") + ")", strip = el("canvas"), tile = el("canvas"), t = tile.getContext("2d");
    const s = strip.getContext("2d");
    strip.width = w * 2; strip.height = last - first + 1; // and its mirror image, so it can repeat without a seam
    s.drawImage(c, 0, -first); s.setTransform(-1, 0, 0, 1, w * 2, 0); s.drawImage(c, 0, -first);
    const top = solid[0] + Math.round(solid.length * 0.12), tall = Math.round(solid.length * 0.7), half = Math.min(w, 420);
    tile.width = half * 2; tile.height = tall * 2;
    for (const [sx, sy] of [[1, 1], [-1, 1], [1, -1], [-1, -1]]) { t.setTransform(sx, 0, 0, sy, sx < 0 ? half * 2 : 0, sy < 0 ? tall * 2 : 0); t.drawImage(c, Math.round((w - half) / 2), top, half, tall, 0, 0, half, tall); }
    document.documentElement.style.setProperty("--strip", url(strip));
    document.documentElement.style.setProperty("--stone", url(tile));
    return true;
  }
  stone(drawnStone());

  // ---- everything ----

  function draw() {
    const live = status === "connected" && run.on;
    drawTop();
    for (const b of document.querySelectorAll("nav button")) b.setAttribute("aria-selected", String(b.dataset.tab === tab));
    const idle = !live ? (status === "connected" ? ["Ready for a run", "Start or continue a run and it shows up here."] : ["Waiting for the game", "Start Slay the Spire 2 from DroidDeck. The first time, the game asks before it loads mods: allow them."])
      : tab === "fight" && !fight.on ? ["No fight right now", "Your hand, piles and every status effect show here once one starts."]
      : tab === "map" && !map.on ? ["No map yet", "The act's map shows here once it is drawn."] : null;
    $("empty").hidden = !idle;
    if (idle) { $("empty").firstElementChild.textContent = idle[0]; $("empty").lastElementChild.textContent = idle[1]; }
    for (const id of ["fight", "map", "deck", "relics"]) $(id).hidden = !!idle || tab !== id;
    if (idle) return;
    if (tab === "fight") drawFight();
    else if (tab === "deck") drawDeck();
    else if (tab === "relics") drawRelics();
    else { drawRoute(); redraw(); }
  }
  let waiting = false;
  function soon() { if (!waiting) { waiting = true; requestAnimationFrame(() => { waiting = false; draw(); }); } }
  function show(name) { tab = name; $("sheet").hidden = true; if (name === "map") top = null; draw(); }
  for (const b of document.querySelectorAll("nav button")) b.addEventListener("click", () => show(b.dataset.tab));

  /** Joins a picture's or font's numbered parts. */
  const parts = new Map();
  function join(d, done) {
    if (d.of === 1) return done(d.data);
    const p = parts.get(d.id) || [];
    p[d.part] = d.data;
    parts.set(d.id, p);
    if (p.filter(Boolean).length === d.of) { parts.delete(d.id); done(p.join("")); }
  }

  const topics = {
    RUN(d) {
      run = d;
      if (d.on) {
        if (d.floor < lastFloor) { seen = {}; store.set("seen", seen); pins = []; picked = null; }
        if (d.floor !== lastFloor) { lastFloor = d.floor; store.set("floor", d.floor); }
      }
      settle(); replan(); soon();
    },
    COMBAT(d) {
      const was = fight;
      fight = d;
      learn(was);
      // The page follows the game: into the fight, and back to the map after it.
      if (d.on !== was.on) { tab = d.on ? "fight" : "map"; top = null; $("sheet").hidden = true; }
      soon();
    },
    DECK(d) { deck = d; soon(); },
    MAP(d) {
      const moved = String(here()) !== String((d.been || []).slice(-1)[0] || null), other = d.act !== map.act;
      map = Object.assign({ nodes: [] }, d);
      box = null;
      if (moved || other) { top = null; picked = null; }
      if (other) pins = [];
      replan(); soon();
    },
    PIC(d) {
      join(d, (data) => {
        const img = new Image();
        img.onload = () => { pics.set(d.id, img); if (d.id === "ui:stone") stone(img); soon(); };
        img.src = "data:image/" + (data.startsWith("iVBOR") ? "png" : "webp") + ";base64," + data;
      });
    },
    FONT(d) {
      join(d, (data) => {
        const bytes = Uint8Array.from(atob(data), (c) => c.charCodeAt(0));
        new FontFace(d.id === "bold" ? "Spire Bold" : "Spire", bytes.buffer).load().then((f) => { document.fonts.add(f); if (d.id === "bold") document.body.classList.add("loaded"); soon(); }, () => {});
      });
    },
  };
  droiddeck.onMessage((line) => {
    const cut = line.indexOf("\t"), name = line.slice(0, cut);
    if (Object.prototype.hasOwnProperty.call(topics, name)) topics[name](JSON.parse(line.slice(cut + 1)));
  });
  droiddeck.onStatus((s) => {
    status = s;
    if (s !== "connected") { run = { on: false }; fight = { on: false }; map = { on: false, nodes: [] }; }
    else droiddeck.send("all"); // a page opened mid-run asks for everything it missed
    soon();
  });
  addEventListener("resize", soon);
  draw();
})();
