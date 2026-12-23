"use strict";
(function () {
  // What the map can show. The game's own map icon is used for each; the letter and colour stand in until it arrives.
  const KINDS = {
    chest: ["Chest", "#ffc21f", "C"], loot: ["Dropped chest", "#ffe27a", "D"], shady: ["Shady Guy", "#b05cf0", "S"], microwave: ["Microwave", "#5fd3e0", "W"],
    charge: ["Charge Shrine", "#35b6f2", "H"], moai: ["Moai", "#b9b9b5", "M"], greed: ["Greed Shrine", "#f08a24", "G"], cursed: ["Boss Curse", "#e0302d", "B"],
    challenge: ["Challenge", "#ff6b5a", "!"], magnet: ["Magnet Shrine", "#f05c9e", "U"], balance: ["Balance Shrine", "#e8e2c8", "="],
    boss: ["Boss portal", "#ff3b30", "X"], bossalive: ["Boss", "#ff3b30", "X"], portal: ["Portal", "#4aa3ff", "P"],
    coffin: ["Coffin", "#9c8b6e", "O"], grave: ["Grave", "#9c8b6e", "V"], crypt: ["Crypt", "#8fa08f", "Y"],
  };
  // The game's stat names, grouped as a player reads them. x = multiplier, % = share, n = plain number.
  const STATS = [
    ["Offense", [["DamageMultiplier", "Damage", "x"], ["AttackSpeed", "Attack Speed", "%"], ["CritChance", "Crit Chance", "%"], ["CritDamage", "Crit Damage", "c"],
      ["Projectiles", "Projectiles", "n"], ["ProjectileBounces", "Bounces", "n"], ["SizeMultiplier", "Size", "x"], ["ProjectileSpeedMultiplier", "Projectile Speed", "x"],
      ["DurationMultiplier", "Duration", "x"], ["EliteDamageMultiplier", "Damage to Elites", "x"], ["KnockbackMultiplier", "Knockback", "x"]]],
    ["Defense", [["MaxHealth", "Max HP", "n"], ["HealthRegen", "HP Regen", "n"], ["Shield", "Shield", "n"], ["Overheal", "Overheal", "x"], ["Armor", "Armor", "%"],
      ["Evasion", "Evasion", "%"], ["Lifesteal", "Lifesteal", "%"], ["Thorns", "Thorns", "n"]]],
    ["Movement and luck", [["MoveSpeedMultiplier", "Move Speed", "x"], ["JumpHeight", "Jump Height", "n"], ["ExtraJumps", "Extra Jumps", "n"], ["PickupRange", "Pickup Range", "n"],
      ["Luck", "Luck", "%"], ["Difficulty", "Difficulty", "%"], ["XpIncreaseMultiplier", "XP Gain", "x"], ["GoldIncreaseMultiplier", "Gold Gain", "x"],
      ["SilverIncreaseMultiplier", "Silver Gain", "x"], ["EliteSpawnIncrease", "Elite Spawns", "x"], ["PowerupBoostMultiplier", "Powerup Boost", "x"], ["PowerupChance", "Powerup Chance", "x"]]],
  ];

  const $ = (id) => document.getElementById(id);
  const store = {
    get(key, otherwise) { try { return JSON.parse(localStorage.getItem(key)) ?? otherwise; } catch { return otherwise; } },
    set(key, value) { try { localStorage.setItem(key, JSON.stringify(value)); } catch { /* not kept */ } },
  };
  const icons = new Map(); // id -> Image, already decoded
  let status = "waiting", tab = store.get("tab", "map"), run = { on: false }, dps = null, build = null, objects = [], me = null, facing = null;

  // One art pixel is always a whole number of screen pixels, or the lettering and frames would come out uneven.
  function grid() {
    const d = window.devicePixelRatio || 1, big = Math.max(1, Math.round(1.3 * d));
    document.documentElement.style.setProperty("--px", big / d + "px");
    document.documentElement.style.setProperty("--sm", Math.max(1, big - 1) / d + "px");
  }
  grid();
  addEventListener("resize", grid);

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
  const UNITS = ["", "K", "M", "B", "T", "Qa", "Qi", "Sx", "Sp", "Oc", "No"];
  function short(n) {
    if (!(n >= 1000)) return String(n < 10 && n % 1 ? Math.round(n * 10) / 10 : Math.round(n || 0));
    let u = 0;
    while (n >= 999.5 && u < UNITS.length - 1) { n /= 1000; u++; }
    if (n >= 999.5) return (n * Math.pow(1000, u)).toExponential(1).replace("+", "");
    return (n < 10 ? n.toFixed(2) : n < 100 ? n.toFixed(1) : Math.round(n)) + UNITS[u];
  }
  const time = (s) => Math.floor(s / 60) + ":" + String(Math.floor(s % 60)).padStart(2, "0");
  // Descriptions can carry the game's text markup.
  const plain = (s) => String(s || "").replace(/<[^>]*>/g, "").trim();

  function slot(icon, name, badge, cls) {
    const s = el("span", "slot" + (cls ? " " + cls : ""));
    const img = icons.get(icon);
    if (img) { const i = el("img"); i.src = img.src; i.alt = ""; s.append(i); } else s.append(plain(name).slice(0, 2));
    if (badge) s.append(el("b", "", badge));
    return s;
  }

  // ---- top of the screen ----

  function drawTop() {
    const on = run.on;
    $("vitals").hidden = !on;
    $("clock").replaceChildren(...(on ? [el("span", "", time(run.time)), el("small", "small", el("br"), (run.map || "Stage") + " " + run.stage + (run.tier ? ", tier " + run.tier : ""))] : []));
    if (!on) return;
    const set = (cls, now, max, text) => {
      const bar = document.querySelector("#vitals ." + cls);
      bar.hidden = text === null;
      bar.firstElementChild.style.width = (max > 0 ? Math.max(0, Math.min(100, (100 * now) / max)) : 0) + "%";
      bar.lastElementChild.textContent = text;
    };
    set("hp", run.hp, run.maxHp, short(run.hp) + "/" + short(run.maxHp) + (run.over ? " +" + short(run.over) : ""));
    set("shield", run.shield, run.maxShield, run.maxShield > 0 ? "Shield " + short(run.shield) : null);
    set("xp", run.xp, run.maxXp, "Level " + run.lvl);
  }

  // ---- map ----

  const canvas = $("canvas"), ctx = canvas.getContext("2d");
  let picture = null; // { image, x, z, half } in the game's units; north (+z) is up
  let loading = null;
  let scale = store.get("scale", 1.6), pan = null, chosen = null, pin = null, frameAsked = false;
  const off = new Set(store.get("off", []));
  const shown = () => objects.filter((o) => !off.has(o.k));
  const label = (o) => (o.d && !["Normal", "New", "Common"].includes(o.d) ? o.d + " " : "") + (KINDS[o.k] || [o.k])[0];
  const same = (a, b) => a && b && a.k === b.k && a.x === b.x && a.z === b.z;
  const far = (o) => Math.round(Math.hypot(o.x - me.x, o.z - me.z));
  const iconSize = () => Math.max(20, Math.min(40, 15 + 9 * scale));

  function wholeScale() {
    const half = picture ? picture.half : 300;
    return Math.min(canvas.clientWidth, canvas.clientHeight) / (2 * half);
  }
  const limits = () => [wholeScale() * 0.9, 8];
  function middle() {
    return pan || me || (picture ? { x: picture.x, z: picture.z } : { x: 0, z: 0 });
  }

  function marker(c, o, x, y, size) {
    const [, color, letter] = KINDS[o.k] || ["", "#fff", "?"], img = icons.get(o.i);
    if (img) {
      const f = size / Math.max(img.naturalWidth, img.naturalHeight);
      c.imageSmoothingEnabled = f < 1;
      c.drawImage(img, Math.round(x - (img.naturalWidth * f) / 2), Math.round(y - (img.naturalHeight * f) / 2), img.naturalWidth * f, img.naturalHeight * f);
      return;
    }
    const r = Math.round(size * 0.36);
    c.fillStyle = "#0c0c0c"; c.fillRect(x - r - 2, y - r - 2, 2 * r + 4, 2 * r + 4);
    c.fillStyle = color; c.fillRect(x - r, y - r, 2 * r, 2 * r);
    c.fillStyle = "#0c0c0c"; c.font = "16px Bonk"; c.textAlign = "center"; c.textBaseline = "alphabetic";
    c.fillText(letter, x + 0.5, y + 5);
  }

  function drawMap() {
    frameAsked = false;
    if ($("map").hidden) return;
    const w = canvas.clientWidth, h = canvas.clientHeight, d = window.devicePixelRatio || 1;
    if (!w || !h) return;
    if (canvas.width !== Math.round(w * d) || canvas.height !== Math.round(h * d)) { canvas.width = Math.round(w * d); canvas.height = Math.round(h * d); }
    ctx.setTransform(d, 0, 0, d, 0, 0);
    ctx.clearRect(0, 0, w, h);
    scale = Math.max(limits()[0], Math.min(limits()[1], scale));
    const at = middle(), X = (x) => (x - at.x) * scale + w / 2, Y = (z) => (at.z - z) * scale + h / 2;

    if (picture) {
      const side = 2 * picture.half * scale;
      ctx.imageSmoothingEnabled = side < picture.image.naturalWidth;
      ctx.drawImage(picture.image, X(picture.x - picture.half), Y(picture.z + picture.half), side, side);
    } else {
      ctx.strokeStyle = "#2b3231"; ctx.lineWidth = 1; ctx.beginPath();
      const step = 50 * scale;
      for (let x = (((w / 2 - at.x * scale) % step) + step) % step; x < w; x += step) { ctx.moveTo(x, 0); ctx.lineTo(x, h); }
      for (let y = (((h / 2 + at.z * scale) % step) + step) % step; y < h; y += step) { ctx.moveTo(0, y); ctx.lineTo(w, y); }
      ctx.stroke();
    }

    const size = iconSize(), goal = pin || chosen;
    if (goal && me) {
      ctx.setLineDash([6, 6]); ctx.lineWidth = 5; ctx.strokeStyle = "#0c0c0c";
      for (let i = 0; i < 2; i++) {
        ctx.beginPath(); ctx.moveTo(X(me.x), Y(me.z)); ctx.lineTo(X(goal.x), Y(goal.z)); ctx.stroke();
        ctx.lineWidth = 2; ctx.strokeStyle = "#ffff00";
      }
      ctx.setLineDash([]);
    }
    for (const o of shown()) {
      const x = X(o.x), y = Y(o.z);
      if (x > -30 && y > -30 && x < w + 30 && y < h + 30) marker(ctx, o, x, y, o.k === "boss" || o.k === "bossalive" ? size * 1.25 : size);
    }
    if (goal) corners(X(goal.x), Y(goal.z), size / 2 + 5);

    if (me) {
      ctx.save();
      ctx.translate(X(me.x), Y(me.z));
      ctx.beginPath();
      if (facing === null) ctx.arc(0, 0, 8, 0, 6.2832);
      else { ctx.rotate(facing); ctx.moveTo(0, -13); ctx.lineTo(10, 10); ctx.lineTo(0, 5); ctx.lineTo(-10, 10); ctx.closePath(); }
      ctx.lineJoin = "round"; ctx.lineWidth = 6; ctx.strokeStyle = "#0c0c0c"; ctx.stroke();
      ctx.lineWidth = 2; ctx.strokeStyle = "#fff"; ctx.stroke();
      ctx.fillStyle = "#2d7dbf"; ctx.fill();
      ctx.restore();
    }
  }
  /** The white corner marks the game puts around a selected button. */
  function corners(x, y, r) {
    for (const [width, color] of [[5, "#0c0c0c"], [2, "#fff"]]) {
      ctx.lineWidth = width; ctx.strokeStyle = color; ctx.beginPath();
      for (const [sx, sy] of [[-1, -1], [1, -1], [1, 1], [-1, 1]]) { ctx.moveTo(x + sx * (r - 7), y + sy * r); ctx.lineTo(x + sx * r, y + sy * r); ctx.lineTo(x + sx * r, y + sy * (r - 7)); }
      ctx.stroke();
    }
  }
  function redraw() { if (!frameAsked) { frameAsked = true; requestAnimationFrame(drawMap); } }

  let spotKey = "";
  function drawSpot() {
    const list = me ? shown().filter((o) => o.k !== "bossalive") : [];
    let what = pin || chosen, head = "";
    if (!what && list.length) { what = list.reduce((a, b) => (far(b) < far(a) ? b : a)); head = "Nearest: "; }
    const text = what ? (what === pin ? "My pin" : head + label(what)) : "", away = what && me ? far(what) + " m" + dir(what) : "";
    const key = text + away + (what && icons.has(what.i));
    if (key === spotKey) return;
    spotKey = key;
    $("spot").hidden = !what;
    if (!what) return;
    const img = icons.get(what.i), pic = img ? el("img") : null;
    if (pic) { pic.src = img.src; pic.alt = ""; }
    $("spot").replaceChildren(...[pic, el("div", "", el("h2", "", text), el("p", "", away))].filter(Boolean));
  }
  function dir(o) {
    const a = Math.atan2(o.x - me.x, o.z - me.z);
    return " " + ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"][(Math.round(a / 0.7854) + 8) % 8];
  }

  function drawLegend() {
    const counts = {};
    for (const o of objects) counts[o.k] = (counts[o.k] || 0) + 1;
    const list = Object.keys(KINDS).filter((k) => counts[k]);
    $("legend").replaceChildren(...(list.length ? list.map((k) => {
      const pic = el("canvas"); pic.width = pic.height = 52;
      const c = pic.getContext("2d"); c.scale(2, 2);
      const some = objects.find((o) => o.k === k && icons.has(o.i)) || objects.find((o) => o.k === k);
      marker(c, some, 13, 13, 26);
      const b = button("", () => { if (!off.delete(k)) off.add(k); store.set("off", [...off]); drawLegend(); drawSpot(); redraw(); }, pic, el("span", "", KINDS[k][0]), el("em", "", String(counts[k])));
      b.setAttribute("aria-pressed", String(!off.has(k)));
      return b;
    }) : [el("p", "small", "Nothing found on this map yet.")]),
      button("copy", () => { droiddeck.send("map"); $("legend").hidden = true; $("filter").classList.remove("on"); }, el("span", "", "Copy the map again")));
  }

  function zoom(by, around) {
    const [low, high] = limits(), next = Math.max(low, Math.min(high, scale * by));
    if (around) { // keep the point under the fingers where it is
      const at = middle(), dx = around.x - canvas.clientWidth / 2, dy = around.y - canvas.clientHeight / 2;
      pan = { x: at.x + dx / scale - dx / next, z: at.z - dy / scale + dy / next };
    }
    scale = next;
    store.set("scale", scale);
    follow();
  }
  function follow() { $("center").classList.toggle("on", !pan); redraw(); }
  $("in").addEventListener("click", () => zoom(1.5));
  $("out").addEventListener("click", () => zoom(1 / 1.5));
  $("center").addEventListener("click", () => { pan = null; if (scale < wholeScale() * 1.5) scale = 1.6; follow(); });
  $("whole").addEventListener("click", () => { pan = picture ? { x: picture.x, z: picture.z } : { x: 0, z: 0 }; scale = wholeScale(); follow(); });
  $("filter").addEventListener("click", () => { $("legend").hidden = !$("legend").hidden; $("filter").classList.toggle("on", !$("legend").hidden); drawLegend(); });
  $("dpschip").addEventListener("click", () => show("damage"));

  const touches = new Map();
  let moved = 0;
  const spotOf = (e) => { const b = canvas.getBoundingClientRect(); return { x: e.clientX - b.left, y: e.clientY - b.top }; };
  canvas.addEventListener("pointerdown", (e) => { canvas.setPointerCapture(e.pointerId); if (!touches.size) moved = 0; else moved = 99; touches.set(e.pointerId, spotOf(e)); });
  canvas.addEventListener("pointermove", (e) => {
    const before = touches.get(e.pointerId);
    if (!before) return;
    const now = spotOf(e);
    if (touches.size === 1) {
      moved += Math.hypot(now.x - before.x, now.y - before.y);
      if (moved > 8) { const at = middle(); pan = { x: at.x - (now.x - before.x) / scale, z: at.z + (now.y - before.y) / scale }; follow(); }
    } else if (touches.size === 2) {
      const other = [...touches].find(([id]) => id !== e.pointerId)[1];
      const was = Math.hypot(before.x - other.x, before.y - other.y), is = Math.hypot(now.x - other.x, now.y - other.y);
      if (was > 10) zoom(is / was, { x: (now.x + other.x) / 2, y: (now.y + other.y) / 2 });
    }
    touches.set(e.pointerId, now);
  });
  canvas.addEventListener("pointerup", (e) => { const t = spotOf(e); if (touches.delete(e.pointerId) && moved <= 8) tap(t); });
  canvas.addEventListener("pointercancel", (e) => touches.delete(e.pointerId));
  canvas.addEventListener("wheel", (e) => { e.preventDefault(); zoom(e.deltaY < 0 ? 1.2 : 1 / 1.2, spotOf(e)); }, { passive: false });

  /** A marker: point the way to it. Open ground: drop a pin there. The same spot again: clear it. */
  function tap(t) {
    const at = middle(), px = (o) => Math.hypot((o.x - at.x) * scale + canvas.clientWidth / 2 - t.x, (at.z - o.z) * scale + canvas.clientHeight / 2 - t.y);
    const near = shown().map((o) => [px(o), o]).sort((a, b) => a[0] - b[0])[0], reach = Math.max(22, iconSize() * 0.7);
    if (pin && px(pin) < 24) pin = null;
    else if (near && near[0] < reach) { chosen = same(chosen, near[1]) ? null : near[1]; pin = null; }
    else if (chosen || pin) chosen = pin = null;
    else pin = { x: at.x + (t.x - canvas.clientWidth / 2) / scale, z: at.z - (t.y - canvas.clientHeight / 2) / scale };
    droiddeck.haptic(10);
    drawSpot();
    redraw();
  }

  // ---- damage ----

  function drawChip() {
    const chip = $("dpschip");
    chip.replaceChildren(short(dps ? dps.avg : 0), el("small", "", "DPS, " + (dps && dps.secs < 60 ? dps.secs + " s" : "60 s")));
  }

  let bars = null; // the graph's canvas, kept between updates
  function drawDamage() {
    const d = dps || { secs: 0, avg: 0, now: 0, best: 0, total: 0, line: [], src: [] };
    const side = (cap, value) => el("div", "side", el("b", "", value), el("p", "cap", cap));
    bars = bars || el("canvas");
    const top = d.src.length ? Math.max(1, d.src[0].avg) : 1;
    $("damage").replaceChildren(
      el("div", "big",
        el("div", "", el("p", "cap", d.secs < 60 ? "Average DPS, first " + d.secs + " seconds" : "Average DPS, last 60 seconds"), el("b", "", short(d.avg))),
        side("Now", short(d.now)), side("Best second", short(d.best)), side("This run", short(d.total)), side("Kills", short(run.kills || 0))),
      el("div", "chart", bars),
      el("div", "axis", el("span", "", "60 s ago"), el("span", "", "now")),
      el("h3", "", "Where it comes from"),
      ...(d.src.length ? d.src.map((s) => {
        const fill = el("i"), sum = d.src.reduce((a, b) => a + b.avg, 0);
        fill.style.width = (100 * s.avg) / top + "%";
        return el("div", "row", slot(s.icon, s.n), el("div", "name", s.n), el("div", "num", short(s.avg), el("small", "", (sum > 0 ? Math.round((100 * s.avg) / sum) : 0) + "%, " + short(s.total) + " total")), el("div", "bar", fill));
      }) : [el("p", "desc", "Hit something and it shows up here.")]));
    drawBars(d);
  }
  function drawBars(d) {
    const w = bars.clientWidth, h = bars.clientHeight, r = window.devicePixelRatio || 1, c = bars.getContext("2d");
    if (!w) return;
    bars.width = Math.round(w * r); bars.height = Math.round(h * r);
    const step = bars.width / 60, high = Math.max(1, d.best) * 1.05, Y = (v) => Math.round(bars.height * (1 - v / high));
    d.line.forEach((v, i) => {
      const x = Math.round((60 - d.line.length + i) * step), next = Math.round((61 - d.line.length + i) * step), y = Y(v);
      c.fillStyle = "#2d7dbf"; c.fillRect(x, y, Math.max(1, next - x - Math.ceil(r)), bars.height - y);
      c.fillStyle = "#7fc0f2"; if (v > 0) c.fillRect(x, y, Math.max(1, next - x - Math.ceil(r)), Math.ceil(2 * r));
    });
    if (d.avg > 0) { c.fillStyle = "#0c0c0c"; c.fillRect(0, Y(d.avg) - Math.ceil(r), bars.width, Math.ceil(4 * r)); c.fillStyle = "#ffff00"; c.fillRect(0, Y(d.avg), bars.width, Math.ceil(2 * r)); }
  }

  // ---- character ----

  function stat(v, how) {
    const cut = (n, p) => String(Math.round(n * p) / p);
    return how === "x" ? cut(v, 100) + "x" : how === "%" ? Math.round(v * 100) + "%" : how === "c" ? cut(v * 2, 100) + "x" : cut(v, 10);
  }
  function drawHero() {
    if (!build) return $("hero").replaceChildren(el("p", "desc", "Reading your character."));
    const b = build, thing = (t, badge, cls) => {
      const s = button("", () => sheet(t, badge), slot(t.i, t.n, badge, cls));
      s.setAttribute("aria-label", t.n + " " + badge);
      return s;
    };
    const group = (title, list) => [el("h3", "", title), list.length ? el("div", "slots", list) : el("p", "desc", "None yet.")];
    const facts = [["Level", run.lvl], ["Gold", short(run.gold || 0)], ["Kills", short(run.kills || 0)]];
    const left = el("div", "",
      b.passive && el("div", "passive", slot(b.passive.i, b.passive.n), el("div", "", el("h2", "", b.passive.n), el("p", "desc", plain(b.passive.d)))),
      group("Weapons", b.weapons.map((w) => thing(w, String(w.lvl)))),
      group("Tomes", b.tomes.map((t) => thing(t, String(t.lvl)))),
      group("Items", b.items.map((i) => thing(i, i.c > 1 ? "x" + i.c : "", i.r ? "r-" + i.r : ""))));
    const right = el("div", "", STATS.map(([title, rows]) => {
      const have = rows.filter(([key]) => key in b.stats);
      return have.length ? [el("h3", "", title), el("dl", "stats", have.map(([key, name, how]) => {
        const v = b.stats[key], up = (how === "x" && v > 1.001) || (how === "c" && v > 1.001);
        return [el("dt", "", name), el("dd", up ? "up" : "", stat(v, how))];
      }).flat())] : [];
    }).flat());
    $("hero").replaceChildren(
      el("div", "top", slot(b.icon, b.name), el("div", "", el("h2", "", b.name), el("div", "facts", facts.map(([k, v]) => el("p", "", el("span", "", k + " "), String(v)))), el("p", "desc", plain(b.desc)))),
      el("div", "cols", left, right));
  }
  function sheet(t, badge) {
    $("sheet").replaceChildren(el("div", "", slot(t.i, t.n), el("div", "", el("h2", "", t.n + (t.lvl ? ", level " + t.lvl : badge ? " " + badge : "")), el("p", "desc", plain(t.d) || "No description."))));
    $("sheet").hidden = false;
    droiddeck.haptic(10);
  }
  // Any tap puts the sheet away, and that tap does nothing else.
  addEventListener("click", (e) => { if (!$("sheet").hidden) { $("sheet").hidden = true; e.stopPropagation(); e.preventDefault(); } }, true);

  // ---- what is on screen ----

  function draw() {
    drawTop();
    for (const id of ["map", "damage", "hero"]) $(id).hidden = !run.on || id !== tab;
    for (const b of document.querySelectorAll("nav button")) b.setAttribute("aria-selected", String(b.dataset.tab === tab));
    $("empty").hidden = run.on;
    if (!run.on) {
      const wait = status !== "connected";
      $("empty").querySelector("h1").textContent = wait ? "Waiting for Megabonk" : "Not in a run";
      $("empty").querySelector("p").textContent = wait ? "Start the game from DroidDeck. The first launch with the mod takes a few minutes and needs internet."
        : "Pick a character and get bonking. The map, damage meter and your build show up here.";
      return;
    }
    if (tab === "map") { drawChip(); drawSpot(); follow(); }
    else if (tab === "damage") drawDamage();
    else drawHero();
  }
  function show(next) {
    tab = next;
    store.set("tab", tab);
    draw();
    if (tab !== "map") $(tab).scrollTop = 0;
  }
  document.querySelector("nav").addEventListener("click", (e) => { const b = e.target.closest("button"); if (b) { droiddeck.haptic(10); show(b.dataset.tab); } });
  new ResizeObserver(() => { redraw(); if (run.on && tab === "damage" && bars) drawBars(dps || { line: [], best: 0, avg: 0 }); }).observe(document.querySelector("main"));

  // A rebuild between finger down and finger up would swallow the tap, so the two list pages wait for the finger.
  let held = false, late = false;
  const refresh = (name) => { if (name === "map" || tab !== name || !run.on) return; if (held) late = true; else name === "damage" ? drawDamage() : drawHero(); };
  const release = () => setTimeout(() => { held = false; if (late) { late = false; refresh(tab); } }, 40);
  addEventListener("pointerdown", () => { held = true; });
  addEventListener("pointerup", release);
  addEventListener("pointercancel", release);

  // ---- messages from the mod ----

  const topics = {
    STAGE() { picture = loading = null; objects = []; chosen = pin = pan = null; facing = null; redraw(); drawSpot(); },
    POS(p) {
      if (me && Math.hypot(p.x - me.x, p.z - me.z) > 0.25) facing = Math.atan2(p.x - me.x, p.z - me.z);
      me = p;
      if (tab === "map" && run.on) { redraw(); drawSpot(); }
    },
    RUN(r) {
      const turned = r.on !== run.on, rose = r.lvl !== run.lvl || r.gold !== run.gold;
      run = r;
      if (!r.on) { me = null; dps = null; build = null; topics.STAGE(); }
      if (turned) draw(); else { drawTop(); if (rose) refresh("hero"); }
    },
    DPS(d) { dps = d; if (!run.on) return; if (tab === "map") drawChip(); else refresh("damage"); },
    BUILD(b) { build = b; refresh("hero"); },
    OBJ(list) {
      objects = list;
      if (chosen) chosen = list.find((o) => same(o, chosen)) || null; // it was opened
      if (!$("legend").hidden) drawLegend();
      drawSpot();
      redraw();
    },
    MAP(m) {
      if (!loading || loading.id !== m.id) loading = { id: m.id, parts: [], left: m.of };
      if (loading.parts[m.part] === undefined) { loading.parts[m.part] = m.png; loading.left--; }
      if (loading.left) return;
      const image = new Image(), mine = loading;
      image.onload = () => { if (loading === mine) { picture = { image, x: m.x, z: m.z, half: m.half }; redraw(); } };
      image.src = "data:image/png;base64," + mine.parts.join("");
    },
    ICON(i) {
      const image = new Image();
      image.onload = () => { icons.set(i.id, image); redraw(); drawSpot(); if (!$("legend").hidden) drawLegend(); clearTimeout(topics.soon); topics.soon = setTimeout(() => refresh(tab), 60); };
      image.src = "data:image/png;base64," + i.png;
    },
  };
  droiddeck.onMessage((line) => {
    const cut = line.indexOf("\t"), handler = topics[line.slice(0, cut)];
    if (typeof handler === "function") handler(JSON.parse(line.slice(cut + 1)));
  });
  droiddeck.onStatus((s) => {
    status = s;
    if (s !== "connected") { run = { on: false }; me = null; }
    draw();
  });
  if (document.fonts) document.fonts.load("16px Bonk").then(redraw, () => {});
  draw();
})();
