"use strict";
(function () {
  const $ = (id) => document.getElementById(id);
  const store = {
    get(k, or) { try { return JSON.parse(localStorage.getItem(k)) ?? or; } catch { return or; } },
    set(k, v) { try { localStorage.setItem(k, JSON.stringify(v)); } catch { /* not kept */ } },
  };
  const pics = new Map(), parts = new Map();
  let status = "waiting", state = { on: false }, gear = null, tab = store.get("tab", "map"), pick = null, soon = 0;
  document.title = GAME.title;
  document.querySelector('[data-tab="gear"]').textContent = GAME.gear;
  $("nomap").textContent = GAME.nomap;
  DeckMap.use(pics, store);

  function el(tag, cls, ...kids) {
    const n = document.createElement(tag);
    if (cls) n.className = cls;
    for (const k of kids.flat(Infinity)) if (k !== null && k !== undefined && k !== false) n.append(k);
    return n;
  }
  const picture = (id) => { const p = pics.get(id); if (!p) return null; const i = el("img"); i.src = p.src; i.alt = ""; return i; };
  const plain = (t) => String(t || "").replace(/<[^>]*>/g, "").trim();

  // ---- top ----

  function drawTop() {
    const life = $("life");
    life.replaceChildren(...Array.from({ length: state.maxHp || 0 }, (_, i) => el("i", i < state.hp ? "on" : "")), ...Array.from({ length: state.blue || 0 }, () => el("i", "blue")));
    life.classList.toggle("low", state.hp === 1);
    life.setAttribute("aria-label", "Health " + state.hp + " of " + state.maxHp);
    $("power").firstElementChild.style.width = (state.maxPower ? Math.min(100, (100 * state.power) / state.maxPower) : 0) + "%";
    $("zone").textContent = plain(state.zone);
    $("money").replaceChildren(state.money.toLocaleString() + " ", el("small", "", GAME.money), ...(state.shards !== undefined ? [el("br"), state.shards + " ", el("small", "", GAME.shards)] : []));
  }

  // ---- what is equipped ----

  /** A tap on something equipped shows what it does and opens the game's own menu on it, where it can be changed. */
  function open(it) {
    droiddeck.haptic(12);
    pick = it.id || null;
    droiddeck.send("open " + it.open + (it.id !== undefined && it.open === "Tools" && !it.crest ? " " + it.id : ""));
    drawGear();
  }
  const look = (it) => { droiddeck.haptic(8); pick = it.id; drawGear(); };

  function item(it, tap, label) {
    const b = el("button", "item" + (it.id !== undefined && it.id === pick ? " pick" : "") + (it.broken ? " broken" : "") + (it.max && !it.left ? " spent" : "") + (it.locked ? " locked" : ""),
      picture(it.i) || (it.n ? plain(it.n).slice(0, 2) : null), it.max ? el("b", "", String(it.left)) : it.cost && !it.on ? el("b", "", String(it.cost)) : null);
    b.setAttribute("aria-label", label || plain(it.n) || "Empty slot");
    const color = gear.colors && gear.colors[it.slot || it.type];
    if (color) b.style.setProperty("--type", color);
    if (!it.locked) b.onclick = () => tap(it);
    return b;
  }

  function weapon(w) {
    const b = el("button", "weapon", picture(w.i), el("div", "", el("h2", "", plain(w.n)), el("small", "", w.note)));
    b.onclick = () => open(w);
    if (!gear.crest) return b;
    const c = el("button", "weapon", el("div", "", el("h2", "", plain(gear.crest.n)), el("small", "", "Change crest")));
    c.onclick = () => open({ ...gear.crest, crest: true });
    return el("div", "pair", b, c);
  }

  function crest(worn) {
    const c = gear.crest, ring = gear.slots.filter((s) => s.x !== undefined), size = 50;
    const more = gear.slots.filter((s) => s.x === undefined), w = worn.clientWidth || 260, h = Math.max(150, worn.clientHeight - 82);
    // Slots are placed in the crest picture's own units, so one scale fits both.
    let k = Math.min(w / c.w, h / c.h);
    for (const s of ring) { if (s.x) k = Math.min(k, (w - size) / 2 / Math.abs(s.x)); if (s.y) k = Math.min(k, (h - size) / 2 / Math.abs(s.y)); }
    const up = Math.max(c.h / 2, ...ring.map((s) => s.y + size / 2 / k)) * k, down = Math.max(c.h / 2, ...ring.map((s) => -s.y + size / 2 / k)) * k;
    const box = el("div"), art = picture(c.i);
    box.id = "crest"; box.style.width = w + "px"; box.style.height = up + down + "px";
    if (art) { art.style.cssText = `width:${c.w * k}px;height:${c.h * k}px;left:${w / 2 - (c.w * k) / 2}px;top:${up - (c.h * k) / 2}px`; box.append(art); }
    for (const s of ring) { const b = item(s, open, s.locked ? "Locked slot" : ""); b.style.cssText += `;width:${size}px;left:${w / 2 + s.x * k - size / 2}px;top:${up - s.y * k - size / 2}px`; box.append(b); }
    // The slots that belong to no crest sit in the corner the round crest leaves free.
    if (more.length) box.append(el("div", "extras", more.map((s) => item(s, open))));
    return [box];
  }

  function belt() {
    const on = gear.items.filter((i) => i.on).sort((a, b) => a.on - b.on);
    return [el("h3", "", el("span", "", "Equipped"), el("span", "notches", Array.from({ length: Math.max(gear.slots, gear.used) }, (_, i) => el("i", i >= gear.slots ? "over" : i < gear.used ? "on" : "")))),
      on.length ? el("div", "belt", on.map((i) => item(i, open))) : el("button", "go", "Choose charms")];
  }

  function about(all) {
    const it = all.find((i) => i.id !== undefined && i.id === pick), out = [];
    let go = null;
    if (it) out.push(el("h2", "", plain(it.n)), it.note ? el("p", "note", it.note) : null, it.cost ? el("p", "note", it.cost + (it.cost === 1 ? " notch" : " notches")) : null, el("p", "", plain(it.d)));
    out.push(el("p", "note", state.menu ? "The menu is open on the top screen." : state.bench ? GAME.bench : GAME.away));
    if (gear.canOpen && !state.menu) { go = el("button", "go", "Open " + GAME.menu.toLowerCase() + " menu"); go.onclick = () => { droiddeck.haptic(12); droiddeck.send("open " + GAME.menu + (it && it.open === "Tools" && it !== gear.crest ? " " + it.id : "")); }; }
    const text = $("about").firstElementChild, at = text && text.dataset.of === String(pick) ? text.scrollTop : 0, box = el("div", "text", out);
    box.dataset.of = String(pick);
    $("about").replaceChildren(...[box, go].filter(Boolean));
    box.scrollTop = at;
  }

  function drawGear() {
    if (!gear || tab !== "gear" || !state.on) return;
    const worn = $("worn"), keep = [worn.scrollTop, $("owned").scrollTop], ring = Array.isArray(gear.slots);
    worn.replaceChildren(...[weapon(gear.weapon), ...(ring ? (gear.crest ? crest(worn) : []) : belt())].filter(Boolean));
    const choose = worn.querySelector(":scope > .go");
    if (choose) choose.onclick = () => droiddeck.send("open " + GAME.menu);
    const spare = gear.items.filter((i) => !i.on);
    $("owned").replaceChildren(el("h3", "", GAME.owned + (spare.length ? "" : ": nothing yet")), ...spare.map((i) => { const b = item(i, look); if (ring) b.classList.add("typed"); return b; }));
    about([gear.weapon, gear.crest, ...(ring ? gear.slots : []), ...gear.items].filter(Boolean));
    worn.scrollTop = keep[0]; $("owned").scrollTop = keep[1];
  }

  // ---- what is on screen ----

  function draw() {
    const on = state.on;
    $("top").hidden = document.querySelector("nav").hidden = !on;
    $("empty").hidden = on; $("map").hidden = !on || tab !== "map"; $("gear").hidden = !on || tab !== "gear";
    for (const b of document.querySelectorAll("nav button")) b.setAttribute("aria-selected", String(b.dataset.tab === tab));
    if (on) { drawTop(); if (tab === "map") DeckMap.redraw(); else drawGear(); return; }
    const wait = status !== "connected";
    $("empty").querySelector("h1").textContent = wait ? "Waiting for the game" : "No save loaded";
    $("empty").querySelector("p").textContent = wait ? "Start " + GAME.name + " from DroidDeck with this companion turned on." : "Load a save. Your map and equipment show up here.";
  }
  document.querySelector("nav").onclick = (e) => { const b = e.target.closest("button"); if (!b) return; tab = b.dataset.tab; store.set("tab", tab); droiddeck.haptic(10); draw(); };
  const refresh = () => { if (!soon) soon = setTimeout(() => { soon = 0; drawGear(); }, 100); };
  new ResizeObserver(refresh).observe($("gear"));

  let quiet = 0;
  function say(text) { $("say").textContent = text; $("say").hidden = false; clearTimeout(quiet); quiet = setTimeout(() => { $("say").hidden = true; }, 3000); }

  /** Puts a file that came in numbered lines back together. */
  function whole(topic, m, done) {
    const key = topic + m.id, p = parts.get(key) || { got: [], left: m.of };
    parts.set(key, p);
    if (m.head) p.head = m.head;
    if (p.got[m.part] === undefined) { p.got[m.part] = m.data; p.left--; }
    if (!p.left) { parts.delete(key); done(p.got.join(""), p.head); }
  }
  async function useFont(id, data, head) {
    const raw = Uint8Array.from(atob(data), (c) => c.charCodeAt(0));
    const fields = new Uint8Array(await new Response(new Blob([raw]).stream().pipeThrough(new DecompressionStream("deflate"))).arrayBuffer());
    const face = new FontFace(id === "title" ? "DeckTitle" : "DeckBody", DeckFont.build(head, fields).buffer);
    await face.load(); document.fonts.add(face); draw();
  }

  const topics = {
    STATE(s) { const was = state; state = s; if (was.on !== s.on) { if (!s.on) DeckMap.me({ on: false }); draw(); } else if (s.on) { drawTop(); if (was.bench !== s.bench || was.menu !== s.menu) refresh(); } },
    ME: DeckMap.me, MAP: DeckMap.map, SAY(m) { say(m.t); },
    GEAR(g) { gear = g; refresh(); },
    PIC(m) { whole("PIC", m, (data) => { const i = new Image(); i.onload = () => { pics.set(m.id, i); DeckMap.redraw(); refresh(); }; i.src = "data:image/png;base64," + data; }); },
    FONT(m) { whole("FONT", m, (data, head) => useFont(m.id, data, head).catch((e) => console.warn("Font " + m.id + " could not be used:", e))); },
  };
  droiddeck.onMessage((line) => { const cut = line.indexOf("\t"), f = topics[line.slice(0, cut)]; if (typeof f === "function") f(JSON.parse(line.slice(cut + 1))); });
  droiddeck.onStatus((s) => { status = s; if (s !== "connected") state = { on: false }; draw(); });
  draw();
})();
