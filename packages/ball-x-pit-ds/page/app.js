"use strict";
(function () {
  const EVOLVE_AT = 3; // every ingredient has to be this level before the game lets it evolve
  const items = new Map(); // id -> {id, n, k, dlc, r, tier, into}
  const icons = new Map(); // id -> data URL
  let order = [], seen = null, chars = [], run = { on: false }, owned = new Map();
  let status = "waiting", tab = "run", evoKind = "ball", evoFilter = "all", missingOnly = false;
  const trail = []; // ids opened in the detail sheet

  const view = document.getElementById("view");
  const sheet = document.getElementById("sheet");

  // One art pixel is always a whole number of screen pixels, or the lettering and frames would come out uneven.
  function grid() {
    const d = window.devicePixelRatio || 1;
    const big = Math.max(1, Math.round(1.3 * d));
    document.documentElement.style.setProperty("--px", big / d + "px");
    document.documentElement.style.setProperty("--sm", Math.max(1, big - 1) / d + "px");
  }
  grid();
  addEventListener("resize", grid);

  // ---- small helpers ----

  function el(tag, cls, ...kids) {
    const node = document.createElement(tag);
    if (cls) node.className = cls;
    for (const kid of kids) if (kid !== null && kid !== undefined && kid !== false) node.append(kid);
    return node;
  }
  function button(cls, onTap, ...kids) {
    const b = el("button", cls, ...kids);
    b.type = "button";
    b.addEventListener("click", onTap);
    return b;
  }
  function box(title, ...kids) {
    return el("section", "box", el("h2", "", ...[].concat(title)), ...kids);
  }
  function short(n) {
    if (n >= 1e7) return (n / 1e6).toFixed(1).replace(/\.0$/, "") + "M";
    if (n >= 1e4) return (n / 1e3).toFixed(1).replace(/\.0$/, "") + "k";
    return String(n);
  }
  function clock(s) {
    const mm = Math.floor(s / 60), ss = String(s % 60).padStart(2, "0");
    return mm >= 60 ? Math.floor(mm / 60) + ":" + String(mm % 60).padStart(2, "0") + ":" + ss : mm + ":" + ss;
  }
  const nameOf = (id) => (items.get(id) || chars.find((c) => c.id === id) || { n: id }).n;
  const isSeen = (id) => !seen || seen[id] > 0;

  /** A black tile with the game's icon, or the name's first letters until that icon has arrived. */
  function tile(id, opt = {}) {
    const t = el("span", "tile");
    t.dataset.icon = id;
    t.title = nameOf(id);
    fillTile(t);
    const have = owned.get(id);
    if (opt.live && run.on) t.classList.add(have ? "own" : "dim");
    if (opt.level && have) t.append(el("span", "lvl" + (have.lvl >= EVOLVE_AT ? " max" : ""), String(have.lvl)));
    if (opt.locked) t.classList.add("locked");
    if (opt.mark && !isSeen(id)) t.append(el("span", "new"));
    return t;
  }
  function fillTile(t) {
    const old = t.querySelector("img, .abc");
    if (old) old.remove();
    const src = icons.get(t.dataset.icon);
    if (src) {
      const img = el("img");
      img.src = src;
      img.alt = nameOf(t.dataset.icon);
      t.prepend(img);
    } else t.prepend(el("span", "abc", nameOf(t.dataset.icon).slice(0, 2)));
  }

  // ---- recipes ----

  /** Ingredient tier as in the community guide: 1 = two plain balls, 2 = one evolved, 3 = all evolved. */
  function index(list) {
    items.clear();
    for (const it of list) items.set(it.id, Object.assign(it, { into: [] }));
    order = list.map((it) => it.id);
    for (const it of list) {
      let tier = 0;
      for (const set of it.r) {
        const evolved = set.filter((p) => items.has(p) && items.get(p).r.length > 0).length;
        const t = evolved === 0 ? 1 : evolved < set.length ? 2 : 3;
        tier = tier === 0 ? t : Math.min(tier, t);
        for (const p of new Set(set)) if (items.has(p) && !items.get(p).into.includes(it.id)) items.get(p).into.push(it.id);
      }
      it.tier = tier;
    }
  }

  /** Folds "A x B" and "A x C" into one line, "A x (B or C)". Each line is a list of ingredient slots. */
  function lines(recipes) {
    const pairs = recipes.filter((r) => r.length === 2).map((r) => r.slice());
    const out = recipes.filter((r) => r.length !== 2).map((r) => r.map((p) => [p]));
    const has = (a, b) => pairs.some((r) => (r[0] === a && r[1] === b) || (r[0] === b && r[1] === a));
    const partners = (a) => pairs.filter((r) => r.includes(a)).map((r) => (r[0] === a ? r[1] : r[0]));
    while (pairs.length) {
      let best = null;
      for (const a of new Set(pairs.flat())) {
        const right = [...new Set(partners(a))];
        const left = [...new Set(partners(right[0]))].filter((x) => right.every((y) => has(x, y)));
        if (!best || left.length * right.length > best[0].length * best[1].length) best = [left, right];
      }
      if (best[0].length > best[1].length) best.reverse();
      for (let i = pairs.length - 1; i >= 0; i--) {
        const [a, b] = pairs[i];
        if ((best[0].includes(a) && best[1].includes(b)) || (best[0].includes(b) && best[1].includes(a))) pairs.splice(i, 1);
      }
      out.push(best);
    }
    return out;
  }

  function recipeRow(result, slots, opt = {}) {
    const it = items.get(result);
    const into = el("span", "in");
    slots.forEach((slot, i) => {
      if (i) into.append(el("i", "", "x"));
      slot.forEach((id, j) => {
        if (j) into.append(el("i", "", "or"));
        into.append(tile(id, { live: true, level: opt.level }));
      });
    });
    const row = button("recipe" + (it && it.dlc > 0 ? " dlc" : ""), () => open(result), into,
      el("span", "out", tile(result, { mark: true })),
      opt.text ? el("span", "txt", nameOf(result), opt.need ? el("div", "need", opt.need) : null) : null);
    row.setAttribute("aria-label", nameOf(result) + ": " + slots.map((s) => s.map(nameOf).join(" or ")).join(" x "));
    return row;
  }

  /** What the current equipment can become. */
  function chances() {
    const ready = [], level = [], one = [];
    for (const id of order) {
      if (owned.has(id)) continue;
      for (const set of items.get(id).r) {
        const missing = set.filter((p) => !owned.has(p));
        if (missing.length === 0) {
          const low = set.filter((p) => owned.get(p).lvl < EVOLVE_AT);
          (low.length ? level : ready).push({ id, set, low });
        } else if (missing.length === 1 && set.length > 1) one.push({ id, set, missing: missing[0] });
      }
    }
    // Things not in the encyclopedia yet are the ones worth going for, so they come first.
    one.sort((a, b) => isSeen(a.id) - isSeen(b.id));
    return { ready, level, one };
  }

  // ---- tabs ----

  function drawRun() {
    if (!run.on) return [message("Not in a run", "Head into the pit and your balls, damage and possible evolutions show up here. Recipes and unlocks are ready on the other tabs.")];
    const bar = (label, now, max, fill, hi) => {
      const f = el("div");
      f.style.width = (max > 0 ? Math.max(0, Math.min(100, (100 * now) / max)) : 0) + "%";
      const b = el("div", "bar", f, el("p", "", el("span", "", label), el("span", "", short(now) + " / " + short(max))));
      b.style.setProperty("--fill", fill);
      b.style.setProperty("--hi", hi);
      return b;
    };
    const facts = el("dl", "");
    for (const [k, v] of [["Level", run.lvl], ["Time", clock(run.time)], ["Kills", short(run.kills)], ["Gold", short(run.gold)], ["Ball DPS", short(run.dps)]])
      facts.append(el("dt", "", k), el("dd", "", String(v)));
    const team = (run.chars || []).length ? run.chars : [{ n: "In the pit" }];
    // The game marks some line breaks in its names as {[x]}.
    const place = (run.place || "").replace(/\s*\{\[.*?\]\}\s*/g, " ").trim();
    const stats = el("div", "box stats",
      ...team.map((c, i) => el("div", "who", c.id ? tile(c.id) : null, el("div", "", el("b", "", c.n), team.length === 1 ? el("span", "", place) : null))),
      team.length > 1 && place ? el("p", "small place", place) : null,
      bar("Health", run.hp, run.maxHp, "#a3262f", "#d8434a"), bar("XP", run.xp, run.maxXp, "#8a4a24", "#d47849"), facts);

    const equip = (kind) => {
      const list = run.items.filter((i) => i.k === kind);
      return list.length ? el("div", "equip", ...list.map((i) => button("", () => open(i.id), tile(i.id, { level: true }), i.dps > 0 ? short(i.dps) + "/s" : ""))) : null;
    };
    const { ready, level, one } = chances();
    const list = (rows) => {
      const g = el("div", "recipes", ...rows);
      g.style.setProperty("--col", "270px");
      return g;
    };
    const right = el("div", "",
      box("Equipped", equip("ball"), equip("passive"), run.items.length ? null : el("p", "note", "Nothing equipped yet.")),
      ready.length ? box("Ready to evolve", list(ready.map((c) => recipeRow(c.id, c.set.map((p) => [p]), { text: true, level: true })))) : null,
      level.length ? box("Level up to evolve", list(level.map((c) => recipeRow(c.id, c.set.map((p) => [p]),
        { text: true, level: true, need: "Needs level " + EVOLVE_AT })))) : null,
      one.length ? box("One pickup away", list(one.map((c) => recipeRow(c.id, c.set.map((p) => [p]),
        { text: true, level: true, need: "Find " + nameOf(c.missing) })))) : null);
    return [el("div", "run", stats, right)];
  }

  function filters(list, current, pick) {
    return list.map(([key, label]) => {
      const b = button("", () => { pick(key); draw(true); }, label);
      b.setAttribute("aria-pressed", String(key === current));
      return b;
    });
  }

  function drawEvos() {
    if (!order.length) return [message("Reading recipes", "The game is still loading its item list.")];
    const all = order.map((id) => items.get(id)).filter((it) => it.k === evoKind && it.r.length);
    const mine = (it) => it.r.some((set) => set.some((p) => owned.has(p)));
    const show = all.filter((it) => (evoFilter === "new" ? !isSeen(it.id) : evoFilter === "mine" ? mine(it) : true));
    const out = [el("div", "filters",
      ...filters([["ball", "Balls"], ["passive", "Passives"]], evoKind, (k) => { evoKind = k; }),
      ...filters([["new", "Not found yet"], ["mine", "Uses my items"]], evoFilter, (k) => { evoFilter = evoFilter === k ? "all" : k; }))];
    for (const tier of [1, 2, 3]) {
      const rows = show.filter((it) => it.tier === tier).flatMap((it) => lines(it.r).map((l) => recipeRow(it.id, l)));
      // Lines with several alternatives are wider, so they go last in columns of their own, as in the guide.
      const slots = (r) => r.querySelectorAll(".in .tile").length;
      const narrow = rows.filter((r) => slots(r) <= 2), mid = rows.filter((r) => slots(r) === 3), wide = rows.filter((r) => slots(r) > 3);
      const grid = (list, col) => {
        if (!list.length) return null;
        const g = el("div", "recipes", ...list);
        g.style.setProperty("--col", col);
        return g;
      };
      if (rows.length) out.push(box("Tier " + tier, grid(narrow, "136px"), grid(mid, "205px"), grid(wide, "270px")));
    }
    if (out.length === 1) out.push(el("p", "note", evoFilter === "new" ? "You have found every evolution here."
      : evoFilter === "mine" ? "Nothing you are carrying evolves here." : "The game lists no evolutions here."));
    return out;
  }

  function drawUnlocks() {
    if (!seen && !chars.length) return [message("Reading your save", "Load your save in the game to see what you have unlocked.")];
    const toggle = button("", () => { missingOnly = !missingOnly; draw(true); }, "Missing only");
    toggle.setAttribute("aria-pressed", String(missingOnly));
    const out = [el("div", "filters", toggle)];
    const group = (title, list, has) => {
      if (!list.length) return;
      const n = list.filter(has).length;
      const fill = el("div");
      fill.style.width = (100 * n) / list.length + "%";
      const shown = missingOnly ? list.filter((x) => !has(x)) : list;
      out.push(box([title + " ", el("span", "", n + "/" + list.length)], el("div", "meter", fill),
        shown.length ? el("div", "grid", ...shown.map((x) => {
          const b = button("", () => open(x.id), tile(x.id, { locked: !has(x) }));
          b.setAttribute("aria-label", x.n + (has(x) ? "" : ", not unlocked"));
          return b;
        })) : el("p", "note", "All unlocked.")));
    };
    const of = (kind, evolved) => order.map((id) => items.get(id)).filter((it) => it.k === kind && it.r.length > 0 === evolved);
    if (seen) {
      group("Balls", of("ball", false), (x) => isSeen(x.id));
      group("Evolved balls", of("ball", true), (x) => isSeen(x.id));
    }
    group("Characters", chars, (c) => c.u);
    if (seen) {
      group("Passives", of("passive", false), (x) => isSeen(x.id));
      group("Evolved passives", of("passive", true), (x) => isSeen(x.id));
    }
    return out;
  }

  function message(title, text) {
    return el("div", "empty", el("h1", "", title), el("p", "", text));
  }

  // ---- detail sheet ----

  function open(id) {
    if (trail[trail.length - 1] !== id) trail.push(id);
    droiddeck.haptic(10);
    drawSheet();
    sheet.scrollTop = 0;
  }

  function drawSheet() {
    const id = trail[trail.length - 1];
    sheet.hidden = !id;
    if (!id) return sheet.replaceChildren();
    const it = items.get(id), c = chars.find((x) => x.id === id), have = owned.get(id);
    const facts = [];
    if (c) facts.push(c.u ? "Unlocked, level " + c.lvl : "Not unlocked yet");
    else if (it) {
      const n = seen ? seen[id] || 0 : null;
      facts.push(n === null ? "" : n ? "Obtained " + n + (n === 1 ? " time" : " times") : "Not found yet");
      if (have) facts.push("Equipped at level " + have.lvl + (have.dmg ? ", " + short(have.dmg) + " damage" : ""));
    }
    if ((it || c || {}).dlc > 0) facts.push("From an expansion");
    const back = button("close", () => { trail.pop(); drawSheet(); }, trail.length > 1 ? "Back" : "Close");
    const parts = [el("header", "", tile(id, { locked: c ? !c.u : false }),
      el("div", "", el("h1", "", nameOf(id)), ...facts.filter(Boolean).map((f) => el("p", "", f))), back)];
    if (it) {
      const list = (rows) => {
        const g = el("div", "recipes", ...rows);
        g.style.setProperty("--col", "300px");
        return g;
      };
      parts.push(it.r.length
        ? box("Made from", ...lines(it.r).map((l) => {
          const row = el("div", "made");
          l.forEach((slot, i) => slot.forEach((p, j) => {
            if (i || j) row.append(el("i", "", j ? "or" : "x"));
            const b = button("", () => open(p), tile(p, { live: true, level: true }));
            b.setAttribute("aria-label", nameOf(p));
            row.append(b);
          }));
          return row;
        }))
        : el("p", "note", "Not an evolution: you find this one during a run."));
      const next = it.into.flatMap((r) => lines(items.get(r).r.filter((set) => set.includes(id))).map((l) => recipeRow(r, l, { text: true })));
      if (next.length) parts.push(box("Evolves into", list(next)));
    }
    sheet.replaceChildren(...parts);
  }

  // ---- drawing ----

  let queued = false, keepScroll = true;
  function draw(top) {
    if (top) keepScroll = false;
    if (queued) return;
    queued = true;
    requestAnimationFrame(() => {
      queued = false;
      const at = keepScroll ? view.scrollTop : 0;
      keepScroll = true;
      const waiting = status !== "connected" && !order.length;
      view.replaceChildren(...(waiting
        ? [message("Waiting for Ball x Pit", "Start the game from DroidDeck. The first launch with the mod takes a few minutes and needs internet.")]
        : tab === "run" ? drawRun() : tab === "evos" ? drawEvos() : drawUnlocks()));
      view.scrollTop = at;
      for (const b of document.querySelectorAll("#tabs button")) b.setAttribute("aria-selected", String(b.dataset.tab === tab));
      if (trail.length) {
        const s = sheet.scrollTop;
        drawSheet();
        sheet.scrollTop = s;
      }
    });
  }

  // A redraw between finger down and finger up would swallow the tap, so new state waits for the finger.
  let held = false, late = false;
  const change = () => { if (held) late = true; else draw(); };
  const release = () => setTimeout(() => { held = false; if (late) { late = false; draw(); } }, 30);
  addEventListener("pointerdown", () => { held = true; });
  addEventListener("pointerup", release);
  addEventListener("pointercancel", release);

  document.getElementById("tabs").addEventListener("click", (e) => {
    const b = e.target.closest("button");
    if (!b) return;
    tab = b.dataset.tab;
    draw(true);
  });

  // ---- messages from the mod ----

  const equipKey = (r) => JSON.stringify([r.on, (r.items || []).map((i) => [i.id, i.lvl])]);
  const topics = {
    DB(data) { index(data.items); change(); },
    SEEN(data) { seen = data; if (tab !== "run" || run.on) change(); },
    CHARS(data) { chars = data; change(); },
    RUN(data) {
      const same = equipKey(run) === equipKey(data);
      run = data;
      owned = new Map((run.on ? run.items : []).map((i) => [i.id, i]));
      // The clock and damage change several times a second; only the Run tab shows them.
      if (!same || (tab === "run" && !trail.length)) change();
    },
    ICON(data) {
      icons.set(data.id, "data:image/png;base64," + data.png);
      for (const t of document.querySelectorAll(".tile")) if (t.dataset.icon === data.id) fillTile(t);
    },
  };
  droiddeck.onMessage((line) => {
    const cut = line.indexOf("\t");
    const handler = topics[line.slice(0, cut)];
    if (handler) handler(JSON.parse(line.slice(cut + 1)));
  });
  droiddeck.onStatus((s) => {
    status = s;
    if (s !== "connected") { run = { on: false }; owned = new Map(); }
    change();
  });
  draw();
})();
