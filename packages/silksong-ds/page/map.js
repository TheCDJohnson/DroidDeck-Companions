"use strict";
/** The map: the game's own rooms, pins and names, laid out as the game lays them out, to drag, pinch and mark. */
const DeckMap = (function () {
  const $ = (id) => document.getElementById(id), canvas = $("canvas"), ctx = canvas.getContext("2d");
  const css = (name) => getComputedStyle(document.documentElement).getPropertyValue(name).trim();
  const NOTES = ["Come back", "Locked", "Danger", "Treasure"];
  const TONES = ["--glow", "--ink", "--warn", "--extra"];
  let map = { rooms: [], pins: [], names: [], save: "" }, me = { on: false }, pics = new Map(), store = null;
  let view = { x: 0, y: 0 }, scale = 40, follow = true, notes = [], chosen = -1, queued = false, tints = new Map(), box = null;

  /** A room's sprite in its area's colour. The sprites are pale; the game colours them while drawing. */
  function tinted(row) {
    const img = pics.get(row.i);
    if (!img) return null;
    if (row.c === "#ffffff") return img;
    const key = row.i + row.c;
    let c = tints.get(key);
    if (!c) {
      c = document.createElement("canvas"); c.width = img.naturalWidth; c.height = img.naturalHeight;
      const g = c.getContext("2d");
      g.drawImage(img, 0, 0); g.globalCompositeOperation = "multiply"; g.fillStyle = row.c; g.fillRect(0, 0, c.width, c.height);
      g.globalCompositeOperation = "destination-in"; g.drawImage(img, 0, 0);
      tints.set(key, c);
    }
    return c;
  }

  const X = (x) => (x - view.x) * scale + canvas.clientWidth / 2, Y = (y) => (view.y - y) * scale + canvas.clientHeight / 2;
  function put(row, grow) {
    const w = row.w * scale * grow, h = row.h * scale * grow, x = X(row.x), y = Y(row.y), reach = Math.hypot(w, h) / 2;
    if (x + reach < 0 || y + reach < 0 || x - reach > canvas.clientWidth || y - reach > canvas.clientHeight) return;
    const img = tinted(row);
    ctx.save(); ctx.translate(x, y); ctx.globalAlpha = row.a || 1;
    if (row.r) ctx.rotate((-row.r * Math.PI) / 180);
    ctx.scale(row.fx ? -1 : 1, row.fy ? -1 : 1);
    if (img) ctx.drawImage(img, -w / 2, -h / 2, w, h);
    else { ctx.strokeStyle = css("--faint"); ctx.lineWidth = 1; ctx.strokeRect(-w / 2, -h / 2, w, h); }   // its picture is on the way
    ctx.restore();
  }

  /** Our own four marks. */
  function mark(c, kind, x, y, r) {
    c.save(); c.translate(x, y); c.lineWidth = Math.max(1.5, r / 5); c.lineJoin = "round"; c.strokeStyle = css("--night"); c.fillStyle = css(TONES[kind]);
    c.beginPath();
    if (kind === 0) { c.moveTo(0, r); c.quadraticCurveTo(-r, 0, -r * 0.62, -r * 0.45); c.arc(0, -r * 0.4, r * 0.62, Math.PI, 0); c.quadraticCurveTo(r, 0, 0, r); }
    else if (kind === 1) { c.rect(-r * 0.7, -r * 0.15, r * 1.4, r * 1.05); c.moveTo(r * 0.45, -r * 0.15); c.arc(0, -r * 0.2, r * 0.45, 0, Math.PI, true); }
    else if (kind === 2) { c.moveTo(0, -r); c.lineTo(r, r * 0.8); c.lineTo(-r, r * 0.8); }
    else { c.moveTo(0, -r); c.lineTo(r * 0.75, 0); c.lineTo(0, r); c.lineTo(-r * 0.75, 0); }
    c.closePath(); c.stroke(); c.fill(); c.restore();
  }

  function draw() {
    queued = false;
    const w = canvas.clientWidth, h = canvas.clientHeight, d = devicePixelRatio || 1;
    if (!w || !h) return;
    if (canvas.width !== Math.round(w * d) || canvas.height !== Math.round(h * d)) { canvas.width = Math.round(w * d); canvas.height = Math.round(h * d); }
    if (follow && me.on) view = { x: me.x, y: me.y };
    ctx.setTransform(d, 0, 0, d, 0, 0); ctx.clearRect(0, 0, w, h); ctx.imageSmoothingQuality = "high";
    for (const r of map.rooms) put(r, 1);
    // The room you are in, so it stands out even without a marker.
    const here = map.rooms.find((r) => r.s === me.s);
    if (here) { ctx.strokeStyle = css("--glow"); ctx.globalAlpha = 0.45; ctx.lineWidth = 1; ctx.strokeRect(X(here.x - here.w / 2) - 3, Y(here.y + here.h / 2) - 3, here.w * scale + 6, here.h * scale + 6); ctx.globalAlpha = 1; }
    // Pins and names keep a readable size when the map is small, and never fill the screen when it is large.
    for (const p of map.pins) { const px = Math.max(p.w, p.h) * scale; put(p, Math.max(15, Math.min(34, px)) / px); }
    ctx.textAlign = "center"; ctx.textBaseline = "middle"; ctx.lineJoin = "round";
    for (const n of map.names) {
      const size = Math.min(26, n.s * scale), x = X(n.x), y = Y(n.y);
      if (size < 9 || x < -200 || y < -40 || x > w + 200 || y > h + 40) continue;
      ctx.font = size + "px DeckTitle, Georgia, serif"; ctx.lineWidth = 4; ctx.strokeStyle = css("--night"); ctx.fillStyle = n.c;
      n.t.split("\n").forEach((line, i, all) => { const ly = y + (i - (all.length - 1) / 2) * size * 1.1; ctx.strokeText(line, x, ly); ctx.fillText(line, x, ly); });
    }
    notes.forEach((n, i) => { mark(ctx, n.k, X(n.x), Y(n.y), 11); if (i === chosen) { ctx.strokeStyle = css("--glow"); ctx.lineWidth = 2; ctx.beginPath(); ctx.arc(X(n.x), Y(n.y), 18, 0, 7); ctx.stroke(); } });
    if (me.on) {
      const x = X(me.x), y = Y(me.y), img = pics.get(me.i);
      if (img) { const s = 36 / Math.max(img.naturalWidth, img.naturalHeight); ctx.drawImage(img, x - (img.naturalWidth * s) / 2, y - (img.naturalHeight * s) / 2, img.naturalWidth * s, img.naturalHeight * s); }
      else { ctx.fillStyle = css("--ink"); ctx.strokeStyle = css("--night"); ctx.lineWidth = 3; ctx.beginPath(); ctx.arc(x, y, 7, 0, 7); ctx.stroke(); ctx.fill(); }
    }
    $("me").classList.toggle("on", follow);
  }
  const redraw = () => { if (!queued) { queued = true; requestAnimationFrame(draw); } };

  function whole() {
    if (!box) return;
    follow = false;
    const side = 64;   // the buttons' column
    scale = Math.max(2, Math.min((canvas.clientWidth - side) / (box[2] - box[0] + 1), canvas.clientHeight / (box[3] - box[1] + 1)));
    view = { x: (box[0] + box[2]) / 2 + side / 2 / scale, y: (box[1] + box[3]) / 2 };
    redraw();
  }
  const limit = (s) => Math.max(3, Math.min(400, s));
  function zoom(by, at) {
    const was = scale;
    scale = limit(scale * by);
    if (at && !(follow && me.on)) { const dx = at.x - canvas.clientWidth / 2, dy = at.y - canvas.clientHeight / 2; view = { x: view.x + dx / was - dx / scale, y: view.y - dy / was + dy / scale }; }
    if (store) store.set("scale", scale);
    redraw();
  }

  // ---- marks of your own ----

  const keep = () => store && store.set("notes:" + map.save, notes);
  function choose(i) {
    chosen = i;
    const bar = $("note");
    bar.hidden = i < 0;
    if (i >= 0) {
      bar.replaceChildren(...NOTES.map((label, k) => {
        const b = document.createElement("button"), c = document.createElement("canvas");
        c.width = c.height = 56; mark(c.getContext("2d"), k, 28, 28, 20);
        b.append(c); b.setAttribute("aria-label", label); b.setAttribute("aria-pressed", String(notes[i].k === k));
        b.onclick = () => { notes[i].k = k; keep(); choose(-1); };
        return b;
      }));
      const gone = document.createElement("button");
      gone.textContent = "Remove"; gone.onclick = () => { notes.splice(i, 1); keep(); choose(-1); };
      bar.append(gone);
    }
    redraw();
  }

  const fingers = new Map();
  let moved = 0, hold = 0;
  const spot = (e) => { const b = canvas.getBoundingClientRect(); return { x: e.clientX - b.left, y: e.clientY - b.top }; };
  const world = (p) => ({ x: view.x + (p.x - canvas.clientWidth / 2) / scale, y: view.y - (p.y - canvas.clientHeight / 2) / scale });
  canvas.addEventListener("pointerdown", (e) => {
    canvas.setPointerCapture(e.pointerId);
    const p = spot(e);
    moved = fingers.size ? 99 : 0;
    fingers.set(e.pointerId, p);
    clearTimeout(hold);
    hold = setTimeout(() => {
      if (moved > 8 || fingers.size !== 1) return;
      moved = 99; notes.push({ ...world(p), k: 0 }); keep(); droiddeck.haptic(20); choose(notes.length - 1);
    }, 550);
  });
  canvas.addEventListener("pointermove", (e) => {
    const was = fingers.get(e.pointerId), now = spot(e);
    if (!was) return;
    if (fingers.size === 1) {
      moved += Math.hypot(now.x - was.x, now.y - was.y);
      if (moved > 8) { follow = false; view = { x: view.x - (now.x - was.x) / scale, y: view.y + (now.y - was.y) / scale }; redraw(); }
    } else {
      const other = [...fingers].find(([id]) => id !== e.pointerId)[1], a = Math.hypot(was.x - other.x, was.y - other.y), b = Math.hypot(now.x - other.x, now.y - other.y);
      if (a > 10) zoom(b / a, { x: (now.x + other.x) / 2, y: (now.y + other.y) / 2 });
    }
    fingers.set(e.pointerId, now);
  });
  const lift = (e) => { clearTimeout(hold); return fingers.delete(e.pointerId); };
  canvas.addEventListener("pointercancel", lift);
  canvas.addEventListener("pointerup", (e) => {
    if (!lift(e) || moved > 8) return;
    const p = spot(e), far = (n) => Math.hypot(X(n.x) - p.x, Y(n.y) - p.y);
    let best = -1;
    notes.forEach((n, i) => { if (far(n) < 26 && (best < 0 || far(n) < far(notes[best]))) best = i; });
    choose(best === chosen ? -1 : best);
  });
  $("in").onclick = () => zoom(1.4);
  $("out").onclick = () => zoom(1 / 1.4);
  $("me").onclick = () => { follow = true; if (scale < 20) scale = 40; redraw(); };
  $("all").onclick = whole;
  new ResizeObserver(redraw).observe(canvas);

  return {
    redraw, use(p, s) { pics = p; store = s; scale = limit(s.get("scale", 40)); },
    map(m) {
      if (m.save !== map.save) { notes = store.get("notes:" + m.save, []); chosen = -1; $("note").hidden = true; follow = true; }
      map = m; box = null;
      for (const r of m.rooms) { const b = [r.x - r.w / 2, r.y - r.h / 2, r.x + r.w / 2, r.y + r.h / 2]; box = box ? [Math.min(box[0], b[0]), Math.min(box[1], b[1]), Math.max(box[2], b[2]), Math.max(box[3], b[3])] : b; }
      $("nomap").hidden = m.rooms.length > 0;
      if (!me.on && follow && m.rooms.length) { whole(); follow = true; }
      redraw();
    },
    me(m) { me = m; redraw(); },
  };
})();
