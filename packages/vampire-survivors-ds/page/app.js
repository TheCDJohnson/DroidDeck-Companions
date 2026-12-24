"use strict";
(function () {
  const GROUPS = { chest: ["Chests", "#ffd866"], item: ["Weapons and items", "#7fd0ff"], special: ["Relics and specials", "#c79bff"], power: ["Power pickups", "#7be495"], food: ["Food", "#ff9d8a"], coin: ["Coins", "#c9a04e"], boss: ["Bosses", "#ff5566"] };
  const ONE = { chest: "Chest", special: "Special", power: "Power pickup", food: "Food", coin: "Coins", boss: "Boss" };
  const STATS = { MaxHp: ["Max health", "n"], Regen: ["Recovery", "n"], Armor: ["Armor", "n"], MoveSpeed: ["Move speed", "%"], Power: ["Might", "%"], Area: ["Area", "%"], Speed: ["Speed", "%"], Duration: ["Duration", "%"], Amount: ["Amount", "+"],
    Cooldown: ["Cooldown", "%"], Luck: ["Luck", "%"], Growth: ["Growth", "%"], Greed: ["Greed", "%"], Curse: ["Curse", "%"], Magnet: ["Magnet", "%"], Revivals: ["Revivals", "n"], ReRolls: ["Rerolls", "n"], Skips: ["Skips", "n"], Banish: ["Banishes", "n"] };
  const $ = (id) => document.getElementById(id);
  const store = {
    get(k, or) { try { return JSON.parse(localStorage.getItem(k)) ?? or; } catch { return or; } },
    set(k, v) { try { localStorage.setItem(k, JSON.stringify(v)); } catch { /* not kept */ } },
  };
  const items = new Map(), icons = new Map(), asked = new Map(), off = new Set(store.get("off", ["coin"]));
  const NOPICK = { kind: null, cards: [] };
  let recipes = [], status = "waiting", tab = store.get("tab", "map"), run = { on: false }, build = null, drops = [], me = null, pick = NOPICK;

  function el(tag, cls, ...kids) {
    const n = document.createElement(tag);
    if (cls) n.className = cls;
    for (const k of kids.flat(Infinity)) if (k !== null && k !== undefined && k !== false) n.append(k);
    return n;
  }
  const name = (id) => (items.get(id) || {}).n || String(id).replace(/^[A-Z0-9]{2,3}_/, "").replace(/_/g, " ").toLowerCase().replace(/^./, (c) => c.toUpperCase());
  const short = (n) => (n < 1000 ? String(Math.round(n || 0)) : n < 1e6 ? (n / 1e3).toFixed(n < 1e4 ? 1 : 0) + "K" : n < 1e9 ? (n / 1e6).toFixed(1) + "M" : (n / 1e9).toFixed(1) + "B");

  /** An icon, asked for the first time it is needed. A sheet may still be loading in the game, so it is asked for again. */
  function icon(id) {
    if (icons.has(id)) return icons.get(id);
    const a = asked.get(id) || { n: 0, at: 0 };
    if (items.has(id) && a.n < 4 && Date.now() - a.at > 4000) { asked.set(id, { n: a.n + 1, at: Date.now() }); droiddeck.send("icon " + id); }
    return null;
  }
  function slot(id, cls, badge) {
    const s = el("span", "slot " + (cls || "")), img = icon(id);
    if (img) { const i = el("img"); i.src = img.src; i.alt = ""; s.append(i); } else s.append(name(id).slice(0, 2));
    if (badge) s.append(el("b", "", String(badge)));
    s.title = name(id);
    return s;
  }

  // ---- top ----

  function drawTop() {
    $("vitals").hidden = !run.on;
    $("clock").replaceChildren(...(run.on ? [run.time || "", el("small", "", short(run.kills) + " kills, " + short(run.gold) + " gold")] : []));
    if (!run.on) return;
    const set = (cls, part, text) => { const b = document.querySelector("#vitals ." + cls); b.firstElementChild.style.width = Math.max(0, Math.min(1, part || 0)) * 100 + "%"; b.lastElementChild.textContent = text; };
    set("hp", run.maxHp > 0 ? run.hp / run.maxHp : 0, "HP " + run.hp + "/" + run.maxHp);
    set("xp", run.xp, "Level " + run.lvl);
  }

  // ---- map ----

  const canvas = $("canvas"), ctx = canvas.getContext("2d"), dial = el("canvas"), hint = el("div");
  dial.width = dial.height = 128;
  $("compass").append(dial, hint);
  let ground = [], loading = {}, scale = store.get("scale", 9), pan = null, chosen = null, queued = false;
  const same = (a, b) => a && b && a.k === b.k && a.w === b.w && Math.hypot(a.x - b.x, a.y - b.y) < 1;
  const shown = () => drops.filter((d) => !off.has(Advice.group(d)));
  const title = (d) => (d.w ? name(d.w) : ONE[Advice.group(d)]);
  /** Distance in the unit a player can see: widths of the top screen. */
  const away = (d) => { const s = Math.hypot(d.x - me.x, d.y - me.y) / (2 * (run.viewW || 15)); return s < 0.5 ? "on screen" : s.toFixed(1) + " screens"; };
  function target() {
    if (!me) return null;
    if (chosen) return chosen;
    const n = Advice.nearest(drops, me, off);
    return n && n.drop;
  }

  function arrow(c, x, y, r, turn, color) {
    c.save(); c.translate(x, y); c.rotate(turn);
    c.beginPath(); c.moveTo(0, -r); c.lineTo(r * 0.62, r * 0.6); c.lineTo(0, r * 0.25); c.lineTo(-r * 0.62, r * 0.6); c.closePath();
    c.lineJoin = "round"; c.lineWidth = r * 0.36; c.strokeStyle = "#0a0810"; c.stroke(); c.fillStyle = color; c.fill(); c.restore();
  }
  function stamp(c, d, x, y, size) {
    const img = icons.get(d.i) || (d.w && icon(d.w)), color = GROUPS[Advice.group(d)][1];
    if (img && img.naturalWidth) {
      const f = size / Math.max(img.naturalWidth, img.naturalHeight), w = img.naturalWidth * f, h = img.naturalHeight * f;
      c.imageSmoothingEnabled = f < 1;
      c.fillStyle = "rgba(10,8,16,.55)"; c.beginPath(); c.arc(x, y, size * 0.62, 0, 7); c.fill();
      c.strokeStyle = color; c.lineWidth = 2; c.stroke();
      c.drawImage(img, x - w / 2, y - h / 2, w, h);
      return;
    }
    const r = size * 0.32;
    c.fillStyle = "#0a0810"; c.fillRect(x - r - 2, y - r - 2, 2 * r + 4, 2 * r + 4);
    c.fillStyle = color; c.fillRect(x - r, y - r, 2 * r, 2 * r);
  }

  function drawMap() {
    queued = false;
    if ($("map").hidden) return;
    const w = canvas.clientWidth, h = canvas.clientHeight, d = devicePixelRatio || 1;
    if (!w || !h) return;
    if (canvas.width !== Math.round(w * d) || canvas.height !== Math.round(h * d)) { canvas.width = Math.round(w * d); canvas.height = Math.round(h * d); }
    ctx.setTransform(d, 0, 0, d, 0, 0);
    ctx.clearRect(0, 0, w, h);
    const at = pan || me || { x: 0, y: 0 }, X = (x) => (x - at.x) * scale + w / 2, Y = (y) => (at.y - y) * scale + h / 2;
    ctx.imageSmoothingEnabled = true;
    for (const g of ground) {
      const s = 2 * g.half * scale, x = X(g.x - g.half), y = Y(g.y + g.half);
      if (x < w && y < h && x + s > 0 && y + s > 0) ctx.drawImage(g.image, x, y, s + 0.5, s + 0.5);
    }
    if (ground.length) { ctx.fillStyle = "rgba(20,16,28,.28)"; ctx.fillRect(0, 0, w, h); }
    else {
      const step = 5 * scale, mod = (a) => ((a % step) + step) % step;
      ctx.strokeStyle = "#2c2540"; ctx.lineWidth = 1; ctx.beginPath();
      for (let x = mod(X(0)); x < w; x += step) { ctx.moveTo(x, 0); ctx.lineTo(x, h); }
      for (let y = mod(Y(0)); y < h; y += step) { ctx.moveTo(0, y); ctx.lineTo(w, y); }
      ctx.stroke();
    }
    if (!me) return;
    if (run.viewW) { ctx.strokeStyle = "rgba(244,239,228,.4)"; ctx.lineWidth = 1; ctx.strokeRect(X(me.x - run.viewW), Y(me.y + run.viewH), 2 * run.viewW * scale, 2 * run.viewH * scale); }

    const goal = target(), size = Math.max(22, Math.min(38, 14 + scale * 1.6)), pad = 20;
    if (goal) {
      ctx.setLineDash([7, 6]); ctx.lineWidth = 2; ctx.strokeStyle = "#ffd866"; ctx.beginPath(); ctx.moveTo(X(me.x), Y(me.y)); ctx.lineTo(X(goal.x), Y(goal.y)); ctx.stroke(); ctx.setLineDash([]);
    }
    const outside = [];
    for (const o of shown()) {
      const x = X(o.x), y = Y(o.y);
      if (x < pad || y < pad || x > w - pad || y > h - pad) outside.push(o); else stamp(ctx, o, x, y, Advice.group(o) === "boss" ? size * 1.3 : size);
    }
    // Beyond the edge: coins and food are not worth pointing at, the rest sits on the rim in its direction.
    for (const o of outside) {
      if (["coin", "food"].includes(Advice.group(o)) && !same(o, goal)) continue;
      const dx = X(o.x) - w / 2, dy = Y(o.y) - h / 2, f = Math.min((w / 2 - pad) / Math.abs(dx || 1e-6), (h / 2 - pad) / Math.abs(dy || 1e-6));
      arrow(ctx, w / 2 + dx * f, h / 2 + dy * f, same(o, goal) ? 13 : 8, Math.atan2(dx, -dy), GROUPS[Advice.group(o)][1]);
    }
    const mx = X(me.x), my = Y(me.y);
    ctx.fillStyle = "#0a0810"; ctx.beginPath(); ctx.arc(mx, my, 8, 0, 7); ctx.fill();
    ctx.fillStyle = "#f4efe4"; ctx.beginPath(); ctx.arc(mx, my, 5, 0, 7); ctx.fill();
    if (goal) { const a = Advice.angle(me, goal); arrow(ctx, mx + Math.sin(a) * 24, my - Math.cos(a) * 24, 9, a, "#ffd866"); }
  }
  function drawCompass() {
    const goal = target(), c = dial.getContext("2d");
    $("compass").hidden = !me || !$("legend").hidden;
    c.clearRect(0, 0, 128, 128);
    c.lineWidth = 5; c.strokeStyle = "#6d5226"; c.fillStyle = "#0a0810"; c.beginPath(); c.arc(64, 64, 58, 0, 7); c.fill(); c.stroke();
    c.fillStyle = "#c9a04e"; for (let i = 0; i < 8; i++) { c.save(); c.translate(64, 64); c.rotate((i * Math.PI) / 4); c.fillRect(-2, -58, 4, i % 2 ? 6 : 12); c.restore(); }
    if (goal) { arrow(c, 64, 64, 40, Advice.angle(me, goal), "#ffd866"); hint.replaceChildren(el("b", "", title(goal)), away(goal), el("small", "", el("br"), chosen ? "Tap to clear" : "Nearest drop")); }
    else hint.replaceChildren(el("b", "", "No drops"), el("small", "", "Nothing lying around"));
  }
  function redraw() { if (!queued) { queued = true; requestAnimationFrame(() => { drawMap(); if (tab === "map" && run.on) drawCompass(); }); } }

  function legend() {
    const n = {};
    for (const d of drops) n[Advice.group(d)] = (n[Advice.group(d)] || 0) + 1;
    $("legend").replaceChildren(...Object.entries(GROUPS).map(([g, [label, color]]) => {
      const dot = el("i"); dot.style.background = color;
      const b = el("button", "", dot, el("span", "", label), String(n[g] || 0));
      b.setAttribute("aria-pressed", String(!off.has(g)));
      b.onclick = () => { if (!off.delete(g)) off.add(g); store.set("off", [...off]); if (chosen && off.has(Advice.group(chosen))) chosen = null; legend(); redraw(); };
      return b;
    }));
  }
  const zoom = (by) => { scale = Math.max(1.5, Math.min(40, scale * by)); store.set("scale", scale); redraw(); };
  const follow = () => { $("center").classList.toggle("on", !pan); redraw(); };
  $("in").onclick = () => zoom(1.4);
  $("out").onclick = () => zoom(1 / 1.4);
  $("center").onclick = () => { pan = null; follow(); };
  $("filter").onclick = () => { const l = $("legend"); l.hidden = !l.hidden; $("filter").classList.toggle("on", !l.hidden); legend(); redraw(); };
  $("compass").onclick = () => { chosen = null; redraw(); };

  const fingers = new Map();
  let moved = 0;
  const spot = (e) => { const b = canvas.getBoundingClientRect(); return { x: e.clientX - b.left, y: e.clientY - b.top }; };
  canvas.addEventListener("pointerdown", (e) => { canvas.setPointerCapture(e.pointerId); moved = fingers.size ? 99 : 0; fingers.set(e.pointerId, spot(e)); });
  canvas.addEventListener("pointermove", (e) => {
    const was = fingers.get(e.pointerId), now = spot(e);
    if (!was) return;
    if (fingers.size === 1) {
      moved += Math.hypot(now.x - was.x, now.y - was.y);
      if (moved > 8) { const at = pan || me || { x: 0, y: 0 }; pan = { x: at.x - (now.x - was.x) / scale, y: at.y + (now.y - was.y) / scale }; follow(); }
    } else {
      const other = [...fingers].find(([id]) => id !== e.pointerId)[1], a = Math.hypot(was.x - other.x, was.y - other.y), b = Math.hypot(now.x - other.x, now.y - other.y);
      if (a > 10) zoom(b / a);
    }
    fingers.set(e.pointerId, now);
  });
  canvas.addEventListener("pointercancel", (e) => fingers.delete(e.pointerId));
  canvas.addEventListener("pointerup", (e) => {
    if (!fingers.delete(e.pointerId) || moved > 8) return;
    const t = spot(e), at = pan || me || { x: 0, y: 0 }, far = (d) => Math.hypot((d.x - at.x) * scale + canvas.clientWidth / 2 - t.x, (at.y - d.y) * scale + canvas.clientHeight / 2 - t.y);
    const hit = shown().sort((a, b) => far(a) - far(b))[0];
    chosen = hit && far(hit) < 28 && !same(hit, chosen) ? hit : null;
    droiddeck.haptic(10); redraw();
  });

  // ---- evolutions ----

  const progress = () => (build ? Advice.progress(items, recipes, build, drops) : []);
  function advise(e) {
    if (e.ready) return "Ready. Open a chest from a boss, usually from 10:00 on.";
    if (e.blocked) return "No slot left for " + e.missing.map((p) => name(p.id)).join(" and ") + ".";
    const todo = e.missing.map((p) => (p.floor ? "pick up " : "find ") + name(p.id) + (p.floor ? " on this stage" : ""));
    for (const p of e.parts) if (p.needMax && p.lvl < p.max && p.have) todo.push(p.max - p.lvl + (p.max - p.lvl === 1 ? " more level" : " more levels") + " of " + name(p.id));
    const s = todo.join(", then ");
    return s.charAt(0).toUpperCase() + s.slice(1) + ".";
  }
  function drawReady() { const n = progress().filter((e) => e.ready).length; $("ready").hidden = !n; $("ready").textContent = n; }
  function drawEvolve() {
    const list = progress();
    $("evolve").replaceChildren(...(list.length ? list.map((e) => el("div", "box evo" + (e.ready ? " ready" : e.blocked ? " blocked" : ""),
      el("div", "chain", e.parts.flatMap((p, i) => [i ? "+" : null, slot(p.id, p.ok ? "ok" : p.have ? "" : "missing", p.have ? p.lvl + (p.needMax ? "/" + p.max : "") : p.needMax ? "max" : "")]), "=", slot(e.result, "big")),
      el("div", "", el("h2", "", name(e.result)), el("p", "", advise(e))))) : [el("p", "dim", items.size ? "None of your weapons has an evolution to work toward yet." : "Reading the game's weapon list.")]));
  }

  // ---- the pick ----

  function drawPick() {
    if (!build) return;
    const rated = Advice.rate(pick.cards, { items, recipes, build, drops, hp: run.hp, maxHp: run.maxHp }), best = rated.find((r) => r.rank === 1), s = build.stats || {};
    const left = [["ReRolls", "reroll"], ["Skips", "skip"], ["Banish", "banish"]].filter(([k]) => s[k] >= 1).map(([k, n]) => Math.floor(s[k]) + " " + n + (s[k] >= 2 ? (n === "banish" ? "es" : "s") : ""));
    const poor = pick.kind === "level" && best && best.score < 14 && left.length;
    const list = pick.kind === "any" ? [...rated].sort((a, b) => a.rank - b.rank).slice(0, 8) : [...rated].sort((a, b) => a.rank - b.rank);
    $("pick").replaceChildren(
      el("h3", "", pick.kind === "found" ? "Found item" : poor ? "Nothing here helps much. You have " + left.join(", ") + "." : "Suggested pick"),
      ...list.map((r) => el("div", "box card" + (r.rank === 1 && !poor ? " best" : ""),
        r.id ? slot(r.id, "big", r.isNew ? "" : r.next) : el("span", "slot big", "-"),
        el("div", "", el("h2", "", r.id ? name(r.id) : ONE[Advice.group({ k: r.item || "" })]),
          el("ul", "", r.why.slice(0, 2).map((w) => el("li", "", w))),
          r.evolves.length ? el("div", "into", "Becomes", [...new Set(r.evolves)].slice(0, 3).map((e) => [slot(e), pick.cards.length < 5 ? name(e) : null])) : null),
        el("div", "grade", r.grade, el("br"), el("small", "", pick.kind === "level" ? "card " + (r.index + 1) : r.isNew ? "new" : "")))));
  }

  // ---- build ----

  function drawBuild() {
    if (!build) return;
    const w = [...build.weapons].sort((a, b) => b.dmg - a.dmg), top = Math.max(1, ...w.map((x) => x.dmg)), all = w.reduce((n, x) => n + x.dmg, 0) || 1, free = Advice.room(build);
    const fmt = (v, how) => (how === "%" ? Math.round(v * 100) + "%" : how === "+" ? "+" + v : String(v));
    $("build").replaceChildren(
      el("h3", "", (build.name ? build.name + ": " : "") + "weapons " + build.weapons.length + "/" + build.maxWeapons),
      ...w.map((x) => {
        const fill = el("i"); fill.style.width = (100 * x.dmg) / top + "%";
        return el("div", "row", slot(x.id, x.lvl >= x.max ? "full" : "", x.lvl), el("div", "", name(x.id), el("div", "bar", fill)),
          el("div", "num", short(x.dmg), el("small", "", Math.round((100 * x.dmg) / all) + "%, " + (x.life > 0 ? short(x.dmg / x.life) : 0) + " DPS")));
      }),
      el("h3", "", "Passives " + build.passives.length + "/" + build.maxPassives + (free.passives ? ", " + free.passives + " free" : "")),
      el("div", "slots", build.passives.map((x) => slot(x.id, x.lvl >= x.max ? "full" : "", x.lvl))),
      el("h3", "", "Stats"),
      el("div", "stats", Object.entries(STATS).filter(([k]) => k in build.stats).map(([k, [label, how]]) => el("p", "", el("span", "", label), fmt(build.stats[k], how)))));
  }

  // ---- what is on screen ----

  const PAGES = { map: redraw, evolve: drawEvolve, build: drawBuild, pick: drawPick };
  function draw() {
    if (tab === "pick" && !pick.kind) tab = store.get("tab", "map");
    drawTop(); drawReady();
    $("picktab").hidden = !pick.kind || !run.on;
    for (const id of Object.keys(PAGES)) $(id).hidden = !run.on || id !== tab;
    for (const b of document.querySelectorAll("nav button")) b.setAttribute("aria-selected", String(b.dataset.tab === tab));
    $("empty").hidden = run.on;
    if (run.on) { follow(); PAGES[tab](); return; }
    const wait = status !== "connected";
    $("empty").querySelector("h1").textContent = wait ? "Waiting for the game" : "No run yet";
    $("empty").querySelector("p").textContent = wait ? "Start Vampire Survivors from DroidDeck. The first launch with the mod takes a few minutes and needs internet." : "Pick a survivor and a stage. The map, your evolutions and pick advice show up here.";
  }
  document.querySelector("nav").onclick = (e) => {
    const b = e.target.closest("button");
    if (!b) return;
    tab = b.dataset.tab;
    if (tab !== "pick") store.set("tab", tab);
    droiddeck.haptic(10); draw();
  };
  new ResizeObserver(redraw).observe(document.querySelector("main"));
  // Lists are rebuilt at most a few times a second, however many icons arrive at once.
  let soon = 0;
  const refresh = (...tabs) => { if (run.on && tabs.includes(tab) && !soon) soon = setTimeout(() => { soon = 0; if (run.on) PAGES[tab](); drawReady(); }, 120); };
  setInterval(() => { if (run.on && tab !== "map") refresh(tab); }, 5000);   // asks again for icons that did not come

  const topics = {
    ITEMS(m) { for (const i of m.list) items.set(i.id, i); if (m.done) recipes = Advice.recipes(items); refresh("evolve", "build", "pick"); },
    STAGE() { ground = []; loading = {}; drops = []; chosen = pan = null; redraw(); },
    RUN(r) { const turned = r.on !== run.on; run = r; if (!r.on) { build = me = null; pick = NOPICK; topics.STAGE(); } if (turned) draw(); else drawTop(); },
    POS(p) { me = p; if (tab === "map") redraw(); },
    BUILD(b) { build = b; drawReady(); refresh("evolve", "build", "pick"); },
    PICK(p) { const had = pick.kind; pick = p; if (p.kind && (!had || tab === "pick")) tab = "pick"; draw(); if (!had) $("pick").scrollTop = 0; },
    DROPS(list) { drops = list; if (chosen) chosen = list.find((d) => same(d, chosen)) || null; if (!$("legend").hidden) legend(); redraw(); },
    GROUND(m) {
      const l = (loading[m.id] = loading[m.id] || { parts: [], left: m.of }), mine = loading;
      if (l.parts[m.part] === undefined) { l.parts[m.part] = m.png; l.left--; }
      if (l.left) return;
      delete loading[m.id];
      const image = new Image();
      image.onload = () => { if (mine !== loading) return; ground.push({ image, x: m.x, y: m.y, half: m.half }); if (ground.length > 60) ground.shift(); redraw(); };
      image.src = "data:image/png;base64," + l.parts.join("");
    },
    ICON(i) { const image = new Image(); image.onload = () => { icons.set(i.id, image); redraw(); refresh("evolve", "build", "pick"); }; image.src = "data:image/png;base64," + i.png; },
  };
  droiddeck.onMessage((line) => { const cut = line.indexOf("\t"), f = topics[line.slice(0, cut)]; if (typeof f === "function") f(JSON.parse(line.slice(cut + 1))); });
  droiddeck.onStatus((s) => { status = s; if (s !== "connected") { run = { on: false }; me = null; pick = NOPICK; } draw(); });
  draw();
})();
