"use strict";
(function () {
  const $ = (id) => document.getElementById(id);
  const store = {
    get(key, otherwise) { try { return JSON.parse(localStorage.getItem(key)) ?? otherwise; } catch { return otherwise; } },
    set(key, value) { try { localStorage.setItem(key, JSON.stringify(value)); } catch { /* not kept */ } },
  };
  const TABS = [
    ["map", "Map", "M3 6l6-2 6 2 6-2v14l-6 2-6-2-6 2zM9 4v14M15 6v14"],
    ["gear", "Crest", "M12 2c2 4 6 5 8 5-1 7-3 12-8 15C7 19 5 14 4 7c2 0 6-1 8-5zM12 8v8M9 12h6"],
    ["items", "Inventory", "M6 9h12l1 11H5zM9 9V7a3 3 0 016 0v2"],
    ["tasks", "Tasks", "M6 3h12v18l-3-2-3 2-3-2-3 2zM9 8h6M9 12h6"],
    ["journal", "Journal", "M12 6c-2-2-5-2-8-2v14c3 0 6 0 8 2 2-2 5-2 8-2V4c-3 0-6 0-8 2zM12 6v14"],
    ["cheats", "Cheats", "M12 2l2.5 7H22l-6 4.5 2.3 7.5L12 16.5 5.7 21 8 13.5 2 9h7.5z"],
  ];
  const TYPES = [["Skill", "Silk skills"], ["Red", "Attack tools"], ["Blue", "Defence tools"], ["Yellow", "Exploration tools"]];
  const CHEATS = [
    ["health", "Infinite health", "Hits take no masks"],
    ["silk", "Infinite silk", "Always enough to Bind and heal"],
    ["tools", "Infinite tools", "Tools never run out"],
    ["jump", "Endless jumps", "Jump again in mid-air"],
    ["equip", "Change gear anywhere", "No bench needed"],
    ["compass", "Always show me", "On this map, without the Compass"],
  ];
  const GIFTS = [["health", "Heal now"], ["silk", "Fill silk"], ["rosaries", "+500 rosaries"], ["shards", "+100 shards"]];

  let status = "waiting", hud = { play: false }, cheats = {}, tab = store.get("tab", "map");
  const pages = {}, chosen = {};
  if (!TABS.some((t) => t[0] === tab)) tab = "map";

  // ---- small helpers ----

  function el(tag, cls, ...kids) {
    const node = document.createElement(tag);
    if (cls) node.className = cls;
    for (const kid of kids.flat(Infinity)) if (kid !== null && kid !== undefined && kid !== false) node.append(kid);
    return node;
  }
  function button(cls, onTap, ...kids) {
    const b = el("button", cls, ...kids);
    b.type = "button";
    b.addEventListener("click", () => { droiddeck.haptic(10); onTap(); });
    return b;
  }
  const send = (line) => droiddeck.send(line);
  const plain = (s) => String(s || "").replace(/<[^>]*>/g, "").trim();
  function say(text) {
    $("say").textContent = text;
    $("say").classList.add("on");
    clearTimeout(say.timer);
    say.timer = setTimeout(() => $("say").classList.remove("on"), 1800);
  }

  // Pictures come from the running game, each asked for once, when it is first shown.
  const pictures = new Map(); // id -> { src, waiting }
  function picture(id, cls, alt) {
    const img = el("img", cls);
    img.alt = "";
    if (!id) { img.hidden = true; return img; }
    let p = pictures.get(id);
    if (!p) { pictures.set(id, p = { src: null, waiting: [] }); send("img " + id); }
    if (p.src) img.src = p.src;
    else if (p.src === null) { img.hidden = true; p.waiting.push(img); }
    else img.hidden = true;
    return img;
  }
  const art = (thing) => { const img = picture(thing.i); return img.src ? [img] : [img, el("span", "stand", plain(thing.n).slice(0, 12))]; };

  // ---- top and tabs ----

  const MASK = '<path d="M9 1c4 5 7 8 7 12 0 4-4 6-7 8-3-2-7-4-7-8 0-4 3-7 7-12z"/><path class="eyes" d="M4.5 12c2 0 3.2 1.5 3 4-2 0-3.2-1.5-3-4zM13.5 12c-2 0-3.2 1.5-3 4 2 0 3.2-1.5 3-4z"/>';
  let drawnMasks = "";
  function drawHud() {
    const key = [hud.hp, hud.hpMax, hud.blue].join();
    if (key !== drawnMasks) {
      drawnMasks = key;
      const one = (cls) => `<svg viewBox="0 0 18 22" class="${cls}">${MASK}</svg>`;
      $("masks").innerHTML = Array.from({ length: Math.min(40, hud.hpMax) }, (_, i) => one(i < hud.hp ? "on" : "")).join("") + one("blue").repeat(Math.min(20, Math.max(0, hud.blue)));
    }
    $("silk").firstElementChild.style.width = (hud.silkMax > 0 ? Math.min(100, 100 * hud.silk / hud.silkMax) : 0) + "%";
    $("silk").style.width = Math.min(100, 30 + hud.silkMax * 4) + "%";
    $("geo").textContent = hud.geo.toLocaleString("en");
    $("shards").textContent = hud.shards.toLocaleString("en");
    $("area").textContent = hud.area;
  }

  for (const [id, name, path] of TABS) {
    const b = button("", () => open(id));
    b.dataset.tab = id;
    b.setAttribute("role", "tab");
    b.innerHTML = `<svg viewBox="0 0 24 24"><path d="${path}"/></svg>`;
    b.append(name);
    document.querySelector("nav").append(b);
  }
  function drawTabs() {
    for (const b of document.querySelectorAll("nav button")) {
      b.setAttribute("aria-selected", b.dataset.tab === tab);
      if (b.dataset.tab === "cheats") b.classList.toggle("lit", Object.entries(cheats).some(([k, v]) => v > (k === "damage" ? 1 : 0)));
    }
    for (const [id] of TABS) $(id).hidden = id !== tab;
  }
  function open(id) {
    tab = id;
    choosingCrest = false;
    store.set("tab", id);
    send("tab " + id);
    drawTabs();
    render();
  }

  const connected = () => status === "connected";
  function drawAll() {
    const playing = connected() && hud.play;
    $("game").hidden = !playing;
    $("waiting").hidden = playing;
    if (!playing) {
      document.querySelector("#waiting p").textContent = connected() ? "Load a save to begin" : "Waiting for the game…";
      return;
    }
    drawHud();
    drawTabs();
    render();
  }

  // ---- drawing a page ----

  // A new list must not pull the row from under a finger, so drawing waits until it lifts.
  let held = false, late = false;
  addEventListener("pointerdown", () => { held = true; }, true);
  for (const end of ["pointerup", "pointercancel"]) addEventListener(end, () => setTimeout(() => { held = false; if (late) { late = false; render(); } }, 60), true);

  const painters = { map: drawMapPage, gear: drawGear, items: drawItems, tasks: drawTasks, journal: drawJournal, cheats: drawCheats };
  function render(fromMod) {
    if ($("game").hidden) return;
    if (fromMod && held && tab !== "map") { late = true; return; }
    const box = $(tab);
    if (tab !== "map" && tab !== "cheats" && !pages[tab]) { box.replaceChildren(el("p", "empty", "Reading…")); return; }
    const before = [...box.querySelectorAll("[data-keep]")].map((n) => [n.dataset.keep, n.scrollTop]);
    const top = box.scrollTop;
    painters[tab]();
    for (const [key, at] of before) { const n = box.querySelector(`[data-keep="${key}"]`); if (n) n.scrollTop = at; }
    box.scrollTop = top;
  }
  function keep(node, key) { node.dataset.keep = key; return node; }
  function pick(id) { chosen[tab] = id; render(); }
  const current = (list) => list.find((x) => x.id === chosen[tab]) || list[0];

  // ---- inventory ----

  function drawItems() {
    const p = pages.items, all = [...p.items, ...p.abilities.map((a) => ({ ...a, id: "ability " + a.n, ability: true }))];
    const now = current(all);
    const cells = (list) => el("div", "grid", list.map((it) => {
      const c = button("cell", () => pick(it.id), art(it), it.c > 1 && el("b", "", String(it.c)));
      c.setAttribute("aria-pressed", it === now);
      c.setAttribute("aria-label", plain(it.n));
      return c;
    }));
    const useful = all.filter((i) => "use" in i), other = all.filter((i) => !("use" in i) && !i.ability), abilities = all.filter((i) => i.ability);
    const fact = (value, name) => el("div", "", el("b", "", String(value)), el("span", "", name));
    const list = keep(el("div", "list",
      el("div", "facts", fact(p.needleDamage, "Needle damage"), fact(`${p.masks}` + (p.maskPieces ? ` + ${p.maskPieces}/4` : ""), "Masks"), fact(`${p.spool}` + (p.spoolPieces ? ` + ${p.spoolPieces}/2` : ""), "Silk spool")),
      useful.length > 0 && [el("h3", "", "Usable"), cells(useful)],
      other.length > 0 && [el("h3", "", "Belongings"), cells(other)],
      abilities.length > 0 && [el("h3", "", "Abilities"), cells(abilities)]), "list");
    let side = el("div", "side", el("p", "empty", "Nothing collected yet"));
    if (now) {
      const use = "use" in now && button("act", () => send("use " + now.id), "Use");
      if (use) use.disabled = !now.use;
      side = keep(el("div", "side", el("div", "text", picture(now.i, "big"), el("h2", "", plain(now.n)), el("p", "", plain(now.d))), use), "side " + now.id);
    }
    $("items").replaceChildren(el("div", "split", list, side));
  }

  // ---- crest and tools ----

  let choosingCrest = false;
  function slotNode(slot, tools, size) {
    const tool = tools.find((t) => t.id === slot.tool);
    const node = button("slot" + (slot.locked ? " locked" : ""), () => pick(slot.locked ? "lock " + slot.index : slot.tool), slot.locked ? "🔒︎" : tool ? picture(tool.i) : slot.bind === "Up" ? "↑" : slot.bind === "Down" ? "↓" : "");
    node.style.setProperty("--c", `var(--${slot.type})`);
    if (size) node.style.width = node.style.height = size + "px";
    node.setAttribute("aria-label", slot.locked ? "Locked slot" : tool ? plain(tool.n) : "Empty slot");
    node.setAttribute("aria-pressed", slot.locked ? chosen.gear === "lock " + slot.index : !!tool && chosen.gear === tool.id);
    return node;
  }

  function drawGear() {
    const p = pages.gear, box = $("gear");
    if (choosingCrest) {
      const list = keep(el("div", "list", el("h3", "", "Choose a crest"), el("div", "crests", p.crests.map((c) => {
        const b = button("", () => { choosingCrest = false; if (!p.crest || c.id !== p.crest.id) send("crest " + c.id); render(); }, picture(c.i), plain(c.n));
        b.setAttribute("aria-pressed", !!p.crest && c.id === p.crest.id);
        return b;
      }))), "crests");
      list.style.height = "calc(100% - 60px)";
      const back = button("act", () => { choosingCrest = false; render(); }, "Back");
      back.style.cssText = "width:auto;margin:8px 12px;min-width:calc(100% - 24px)";
      box.replaceChildren(list, back);
      return;
    }

    const crestBox = el("div", "crest");
    const swap = button("act", () => { choosingCrest = true; render(); }, p.crest ? plain(p.crest.n) + " ▾" : "Crests");
    swap.disabled = !p.change || p.cursed;
    const side = el("div", "side", crestBox, p.extra.length > 0 && el("div", "extra", p.extra.map((s) => slotNode(s, p.tools))), swap);

    const groups = TYPES.map(([type, title]) => [title, type, p.tools.filter((t) => t.type === type)]).filter((g) => g[2].length);
    const list = keep(el("div", "list", groups.length ? groups.map(([title, type, tools]) => [el("h3", "", title), el("div", "grid", tools.map((t) => {
      const c = button("cell" + (t.on ? " on" : ""), () => pick(t.id), art(t), "max" in t && el("b", "", String(t.left)));
      c.style.setProperty("--c", `var(--${type})`);
      c.setAttribute("aria-pressed", chosen.gear === t.id);
      c.setAttribute("aria-label", plain(t.n));
      return c;
    }))]) : el("p", "empty", "No tools yet")), "list");

    const detail = el("div", "detail");
    const tool = p.tools.find((t) => t.id === chosen.gear), lock = /^lock (\d+)$/.exec(chosen.gear || "");
    if (tool) {
      const act = button("act", () => send((tool.on ? "unequip " : "equip ") + tool.id), tool.on ? "Remove" : "Equip");
      act.disabled = !p.change || p.cursed;
      detail.append(keep(el("div", "", el("h2", "", plain(tool.n)), keep(el("p", "", plain(tool.d)), "text " + tool.id)), "words"), act);
    } else if (lock && p.crest && p.crest.slots[lock[1]] && p.crest.slots[lock[1]].locked) {
      const act = button("act", () => send("unlock " + lock[1]), "Unlock");
      act.disabled = !p.change || p.keys < 1;
      detail.append(el("div", "", el("h2", "", "Locked slot"), el("p", "", p.keys > 0 ? "Opening it uses one Memory Locket. You have " + p.keys + "." : "You need a Memory Locket to open it.")), act);
    } else detail.append(el("div", "", el("p", "", p.change ? "Tap a tool to read about it or equip it." : "Tap a tool to read about it. Rest on a bench to change gear.")));

    box.replaceChildren(el("div", "split", side, el("div", "right", list, detail)));
    if (p.crest) layCrest(crestBox, p.crest, p.tools);
  }

  // Slots sit where the game puts them on the crest; crest and slots are scaled together to fit.
  function layCrest(box, crest, tools) {
    const w = box.clientWidth, h = box.clientHeight, size = Math.min(48, Math.max(34, Math.min(w, h) * 0.2));
    if (w < 40 || h < 40) return;
    const xs = crest.slots.map((s) => s.x), ys = crest.slots.map((s) => s.y);
    const halfW = crest.w / 2, halfH = crest.h / 2;
    const x0 = Math.min(-halfW, ...xs), x1 = Math.max(halfW, ...xs), y0 = Math.min(-halfH, ...ys), y1 = Math.max(halfH, ...ys);
    const spread = (list) => list.length ? Math.max(...list) - Math.min(...list) : 0;
    let scale = Math.min(w / (x1 - x0 || 1), h / (y1 - y0 || 1));
    if (spread(xs) > 0) scale = Math.min(scale, (w - size - 4) / spread(xs));
    if (spread(ys) > 0) scale = Math.min(scale, (h - size - 4) / spread(ys));
    // The middle of everything goes to the middle of the box, but no slot past its edge.
    const place = (middle, list, room) => {
      if (!list.length) return room / 2 - middle * scale;
      const lo = size / 2 + 2 - Math.min(...list) * scale, hi = room - size / 2 - 2 - Math.max(...list) * scale;
      return Math.max(lo, Math.min(hi, room / 2 - middle * scale));
    };
    const cx = place((x0 + x1) / 2, xs, w), cy = place(-(y0 + y1) / 2, ys.map((y) => -y), h);
    const image = picture(crest.i);
    image.style.cssText = `left:${cx - halfW * scale}px;top:${cy - halfH * scale}px;width:${crest.w * scale}px;height:${crest.h * scale}px`;
    box.replaceChildren(image, ...crest.slots.map((slot, index) => {
      const node = slotNode({ ...slot, index }, tools, size);
      node.style.left = cx + slot.x * scale - size / 2 + "px";
      node.style.top = cy - slot.y * scale - size / 2 + "px";
      return node;
    }));
  }

  // ---- tasks ----

  function drawTasks() {
    const order = (t) => t.done ? 2 : t.main ? 0 : 1;
    const tasks = pages.tasks.tasks.slice().sort((a, b) => order(a) - order(b)), now = current(tasks);
    if (!now) { $("tasks").replaceChildren(el("p", "empty", "No tasks yet")); return; }
    const row = (t) => {
      const small = el("small", "", plain(t.type));
      if (t.color) small.style.color = t.color;
      const s = t.steps.length === 1 ? t.steps[0] : null;
      const b = button("row" + (t.done ? " done" : ""), () => pick(t.id), picture(t.i), el("div", "", small, plain(t.n)), t.ready ? el("em", "ready", "Ready") : s && el("em", "", s.have + "/" + s.need));
      b.setAttribute("aria-pressed", t === now);
      return b;
    };
    const open = tasks.filter((t) => !t.done), done = tasks.filter((t) => t.done);
    const list = keep(el("div", "list", open.length ? open.map(row) : el("p", "empty", "Nothing left to do"), done.length > 0 && [el("h3", "", "Completed"), done.map(row)]), "list");
    const steps = now.steps.map((s) => el("div", "step", el("span", "", plain(s.n) || "Progress"), el("span", "", s.have + " / " + s.need)));
    $("tasks").replaceChildren(el("div", "split", list, keep(el("div", "side", el("div", "text", el("h2", "", plain(now.n)), el("p", "", plain(now.d)), steps)), "side " + now.id)));
  }

  // ---- journal ----

  function drawJournal() {
    const p = pages.journal, now = current(p.list);
    if (!now) { $("journal").replaceChildren(el("p", "empty", "No creatures recorded yet")); return; }
    const list = keep(el("div", "list", el("h3", "", `${p.complete} of ${p.total} complete`), el("div", "grid", p.list.map((e) => {
      const c = button("cell", () => pick(e.id), art(e), e.k < e.r && el("b", "", String(e.r - e.k)));
      c.setAttribute("aria-pressed", e === now);
      c.setAttribute("aria-label", plain(e.n));
      return c;
    }))), "list");
    const left = now.r - now.k;
    $("journal").replaceChildren(el("div", "split", list, keep(el("div", "side", el("div", "text", picture(now.p, "big"), el("h2", "", plain(now.n)), el("p", "", plain(now.d)),
      left > 0 ? el("p", "note", `Defeat ${left} more to complete these notes`) : now.notes && [el("h3", "", "Hornet's notes"), el("p", "", plain(now.notes))])), "side " + now.id)));
  }

  // ---- cheats ----

  function drawCheats() {
    const rows = CHEATS.map(([id, name, what]) => {
      const b = button("", () => set(id, cheats[id] > 0 ? 0 : 1), el("span", "", name, el("small", "", what)), el("i"));
      b.setAttribute("role", "switch");
      b.setAttribute("aria-checked", cheats[id] > 0);
      return b;
    });
    const damage = el("div", "wide", el("span", "", "Damage you deal", el("small", "", "Needle, skills and tools")), el("div", "pick", [1, 2, 5, 10].map((n) => {
      const b = button("", () => set("damage", n), n + "×");
      b.setAttribute("aria-pressed", (cheats.damage || 1) === n);
      return b;
    })));
    $("cheats").replaceChildren(el("div", "cheats", rows, damage), el("h3", "", "Give"), el("div", "give", GIFTS.map(([id, name]) => button("", () => send("give " + id), name))),
      el("p", "note", "Cheats stay on until you turn them off, even after a restart. Rosaries and shards are saved with your game."));
  }
  function set(id, value) {
    cheats[id] = value; // shown at once; the mod's answer follows
    send(`cheat ${id} ${value}`);
    drawTabs();
    render();
  }

  // ---- map ----

  const canvas = $("canvas"), ctx = canvas.getContext("2d");
  let tiles = [], loading = null, extent = null, mapId = -1;
  let me = null, shown = null, pan = null, zoom = store.get("zoom", 3), marking = null;
  const markers = () => (pages.map ? pages.map.markers : []);

  // zoom 1 shows the whole map
  const unit = () => extent ? zoom * Math.min(canvas.clientWidth / extent.w, canvas.clientHeight / extent.h) : 1;
  const middle = () => pan || shown || (extent ? { x: extent.x + extent.w / 2, y: extent.y + extent.h / 2 } : { x: 0, y: 0 });

  function drawMapPage() {
    const list = markers(), any = list.length > 0;
    $("marking").hidden = !any || !extent;
    if (!any) marking = null;
    $("marking").classList.toggle("on", marking !== null);
    $("marking").replaceChildren(any ? picture(list[0].i) : "");
    if (any && $("marking").firstChild.hidden) $("marking").append("⚑");
    $("palette").hidden = marking === null;
    if (marking !== null) $("palette").replaceChildren(...list.map((m) => {
      const b = button(m.left ? "" : "none", () => { marking = m.k; drawMapPage(); }, picture(m.i), el("b", "", String(m.left)));
      b.setAttribute("aria-pressed", marking === m.k);
      return b;
    }));
    $("nomap").hidden = !!extent;
    $("nomap").textContent = loading ? "Drawing your map…" : mapId === 0 ? "You have no map yet" : "Your map appears here a few seconds after you start playing";
    draw();
  }

  function draw() {
    if (tab !== "map" || $("game").hidden) return;
    const w = canvas.clientWidth, h = canvas.clientHeight, d = window.devicePixelRatio || 1;
    if (!w || !h) return;
    if (canvas.width !== Math.round(w * d) || canvas.height !== Math.round(h * d)) { canvas.width = Math.round(w * d); canvas.height = Math.round(h * d); }
    ctx.setTransform(d, 0, 0, d, 0, 0);
    ctx.clearRect(0, 0, w, h);
    $("follow").classList.toggle("on", !pan && !!shown);
    if (!extent) return;
    const s = unit(), at = middle(), X = (x) => (x - at.x) * s + w / 2, Y = (y) => (at.y - y) * s + h / 2;
    for (const t of tiles) {
      // Whole pixels, or a hairline shows between tiles.
      const x0 = Math.round(X(t.x) * d) / d, x1 = Math.round(X(t.x + t.w) * d) / d, y0 = Math.round(Y(t.y + t.h) * d) / d, y1 = Math.round(Y(t.y) * d) / d;
      if (x1 > 0 && y1 > 0 && x0 < w && y0 < h) ctx.drawImage(t.image, x0, y0, x1 - x0, y1 - y0);
    }
    for (const m of markers()) for (const [mx, my] of m.at) {
      const x = X(mx), y = Y(my), p = pictures.get(m.i), size = 26;
      if (p && p.image) { const f = size / Math.max(p.image.naturalWidth, p.image.naturalHeight); ctx.drawImage(p.image, x - p.image.naturalWidth * f / 2, y - p.image.naturalHeight * f / 2, p.image.naturalWidth * f, p.image.naturalHeight * f); }
      else { if (!p) picture(m.i); ctx.fillStyle = ["#d0484b", "#6c9fe0", "#dfb850", "#8fce7a", "#efe9dc"][m.k]; ctx.beginPath(); ctx.arc(x, y, 8, 0, 7); ctx.fill(); }
    }
    if (shown) {
      const x = X(shown.x), y = Y(shown.y);
      ctx.save();
      ctx.translate(x, y);
      if (me && me.left) ctx.scale(-1, 1);
      ctx.shadowColor = "#000"; ctx.shadowBlur = 6;
      // Hornet from the side: horned mask over a red cloak.
      ctx.fillStyle = "#c93b3f"; ctx.beginPath(); ctx.moveTo(-3, 1); ctx.quadraticCurveTo(-10, 8, -9, 14); ctx.lineTo(9, 14); ctx.quadraticCurveTo(8, 6, 4, 1); ctx.fill();
      ctx.fillStyle = "#f7f3ea"; ctx.beginPath(); ctx.moveTo(-5, -17); ctx.quadraticCurveTo(-3, -9, 0, -7); ctx.quadraticCurveTo(4, -9, 6, -16); ctx.quadraticCurveTo(11, -5, 7, 1); ctx.quadraticCurveTo(1, 6, -5, 1); ctx.quadraticCurveTo(-9, -6, -5, -17); ctx.fill();
      ctx.shadowBlur = 0; ctx.fillStyle = "#0a0a0a"; ctx.beginPath(); ctx.ellipse(4, -2.5, 1.6, 2.8, 0.2, 0, 7); ctx.ellipse(-1.5, -2.5, 1.5, 2.6, 0.1, 0, 7); ctx.fill();
      ctx.restore();
    }
  }

  // Places come five times a second; glide between them. A long way at once is a new room, so jump.
  let gliding = 0;
  function glide() {
    gliding = 0;
    if (!me || !shown) return;
    const dx = me.x - shown.x, dy = me.y - shown.y, far = Math.hypot(dx, dy) * unit();
    if (far > 160 || far < 0.3) shown = { x: me.x, y: me.y };
    else { shown = { x: shown.x + dx * 0.2, y: shown.y + dy * 0.2 }; gliding = requestAnimationFrame(glide); }
    draw();
  }

  function setZoom(next) { zoom = Math.max(0.9, Math.min(24, next)); store.set("zoom", zoom); draw(); }
  $("in").addEventListener("click", () => setZoom(zoom * 1.5));
  $("out").addEventListener("click", () => setZoom(zoom / 1.5));
  $("follow").addEventListener("click", () => {
    pan = null;
    if (!shown) say(me && me.compass === false ? "Equip the Compass to see yourself" : "You are not on the map here");
    draw();
  });
  $("marking").addEventListener("click", () => { marking = marking === null ? markers()[0].k : null; drawMapPage(); if (marking !== null) say("Tap the map to place, tap a marker to remove"); });

  const touches = new Map();
  let moved = false;
  canvas.addEventListener("pointerdown", (e) => { canvas.setPointerCapture(e.pointerId); if (!touches.size) moved = false; else moved = true; touches.set(e.pointerId, { x: e.offsetX, y: e.offsetY, x0: e.offsetX, y0: e.offsetY }); });
  canvas.addEventListener("pointermove", (e) => {
    const t = touches.get(e.pointerId);
    if (!t || !extent) return;
    const x = e.offsetX, y = e.offsetY;
    if (!moved && Math.hypot(x - t.x0, y - t.y0) < 9) return; // a tap that trembles
    moved = true;
    const from = middle();
    if (touches.size === 1) pan = { x: from.x - (x - t.x) / unit(), y: from.y + (y - t.y) / unit() };
    else {
      const other = [...touches.entries()].find(([id]) => id !== e.pointerId)[1];
      const was = Math.hypot(t.x - other.x, t.y - other.y), is = Math.hypot(x - other.x, y - other.y);
      if (was > 10) {
        // Keep the other finger's spot under it.
        const w = canvas.clientWidth / 2, h = canvas.clientHeight / 2, s = unit(), px = from.x + (other.x - w) / s, py = from.y - (other.y - h) / s;
        zoom = Math.max(0.9, Math.min(24, zoom * is / was));
        const n = unit();
        pan = { x: px - (other.x - w) / n, y: py + (other.y - h) / n };
        store.set("zoom", zoom);
      }
    }
    if (pan) pan = { x: Math.max(extent.x, Math.min(extent.x + extent.w, pan.x)), y: Math.max(extent.y, Math.min(extent.y + extent.h, pan.y)) };
    t.x = x; t.y = y;
    draw();
  });
  canvas.addEventListener("pointerup", (e) => {
    const t = touches.get(e.pointerId);
    touches.delete(e.pointerId);
    if (t && !moved && !touches.size && marking !== null && extent) tapMap(e.offsetX, e.offsetY);
  });
  canvas.addEventListener("pointercancel", (e) => touches.delete(e.pointerId));

  function tapMap(x, y) {
    const s = unit(), at = middle(), mx = at.x + (x - canvas.clientWidth / 2) / s, my = at.y - (y - canvas.clientHeight / 2) / s;
    let best = null;
    for (const m of markers()) m.at.forEach(([a, b], i) => {
      const far = Math.hypot(a - mx, b - my) * s;
      if (far < 24 && (!best || far < best.far)) best = { far, m, i };
    });
    droiddeck.haptic(15);
    if (best) {
      send(`unmark ${best.m.k} ${best.i}`);
      best.m.at.splice(best.i, 1);
      best.m.left++;
    } else {
      const m = markers().find((k) => k.k === marking);
      if (!m || !m.left) { say("No markers of this kind left"); return; }
      send(`mark ${marking} ${mx.toFixed(3)} ${my.toFixed(3)}`);
      m.at.push([mx, my]);
      m.left--;
    }
    drawMapPage();
  }
  new ResizeObserver(() => { if (tab === "gear") render(true); draw(); }).observe(document.querySelector("main"));

  // ---- messages from the mod ----

  const topics = {
    HUD(h) {
      const turned = h.play !== hud.play;
      hud = h;
      if (!h.play) me = shown = null;
      if (turned) drawAll(); else if (h.play) drawHud();
    },
    CHEATS(c) { cheats = c; drawTabs(); if (tab === "cheats") render(true); },
    SAY(text) { say(text); },
    POS(p) {
      me = p;
      if (!("x" in p)) { shown = null; draw(); return; }
      if (!shown) { shown = { x: p.x, y: p.y }; draw(); } else if (!gliding) gliding = requestAnimationFrame(glide);
    },
    PAGE(p) { pages[p.tab] = p; if (p.tab === tab) render(true); },
    IMG({ id, png }) {
      const p = pictures.get(id);
      if (!p) return;
      p.src = png ? "data:image/png;base64," + png : "";
      if (!png) { p.waiting = []; return; }
      p.image = new Image();
      p.image.onload = draw;
      p.image.src = p.src;
      for (const img of p.waiting) {
        img.src = p.src;
        img.hidden = false;
        const stand = img.nextElementSibling;
        if (stand && stand.className === "stand") stand.remove();
        if (img.parentElement && img.parentElement.id === "marking") drawMapPage();
      }
      p.waiting = [];
    },
    MAP(m) {
      if (m.of === 0) { tiles = []; extent = loading = null; mapId = 0; if (tab === "map") render(); return; }
      if (!loading || loading.id !== m.id) loading = { id: m.id, tiles: new Map(), left: m.tiles };
      const mine = loading;
      let t = mine.tiles.get(m.tile);
      if (!t) mine.tiles.set(m.tile, t = { x: m.x, y: m.y, w: m.w, h: m.h, parts: [], left: m.of });
      if (t.parts[m.part] === undefined) { t.parts[m.part] = m.jpg; t.left--; }
      if (t.left || t.image) return;
      t.image = new Image();
      t.image.onload = () => {
        if (loading !== mine || --mine.left) return;
        // All there: swap the whole picture at once.
        tiles = [...mine.tiles.values()];
        const x = Math.min(...tiles.map((q) => q.x)), y = Math.min(...tiles.map((q) => q.y));
        extent = { x, y, w: Math.max(...tiles.map((q) => q.x + q.w)) - x, h: Math.max(...tiles.map((q) => q.y + q.h)) - y };
        loading = null;
        mapId = mine.id;
        if (tab === "map") render();
      };
      t.image.src = "data:image/jpeg;base64," + t.parts.join("");
      t.parts = [];
    },
  };
  droiddeck.onMessage((line) => {
    const cut = line.indexOf("\t"), handler = topics[line.slice(0, cut)];
    if (typeof handler === "function") handler(JSON.parse(line.slice(cut + 1)));
  });
  droiddeck.onStatus((s) => {
    status = s;
    if (s === "connected") {
      // Picture numbers belong to one run of the game.
      pictures.clear();
      send("hello");
      send("tab " + tab);
    } else hud = { play: false };
    drawAll();
  });
  drawAll();
})();
