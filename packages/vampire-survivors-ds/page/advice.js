"use strict";
/* What evolves into what, how far along the build is, and which offered card helps most. No page code in here, so
   preview/advice.test.js can run it. Everything it knows comes from the game's own data (ITEMS) and the current build. */
(function (root) {
  /** The game describes evolutions from two sides: the evolved weapon lists its parts, or the base names its result. */
  function recipes(items) {
    const list = [], seen = new Set(), covered = new Set();
    const add = (result, ids, max) => {
      const parts = [...new Set(ids)].filter((id) => id !== result && items.has(id));
      const key = result + "=" + [...parts].sort();
      if (parts.length < 2 || !items.has(result) || seen.has(key)) return;
      seen.add(key); covered.add(result);
      list.push({ result, parts: parts.map((id) => ({ id, max: max.includes(id) })) });
    };
    for (const it of items.values()) {
      const from = it.from || [], req = it.req || [], reqMax = it.reqMax || [];
      if (from.length + req.length + reqMax.length) add(it.id, [...from, ...req, ...reqMax], [...from, ...reqMax]);
    }
    for (const it of items.values()) if (it.into && it.with && !covered.has(it.into)) list.push(...base(it));
    function base(it) {
      const before = list.length;
      add(it.into, [it.id, ...it.with], [it.id]);
      return list.splice(before);
    }
    return list;
  }

  const held = (build) => new Map([...build.weapons, ...build.passives].map((h) => [h.id, h]));
  const maxOf = (items, h) => h.max || (items.get(h.id) || {}).max || 8;

  /** Every evolution the current build has started, nearest first. */
  function progress(items, all, build, drops) {
    const have = held(build), floor = new Set((drops || []).map((d) => d.w).filter(Boolean)), out = [];
    const free = room(build);
    for (const r of all) {
      if (have.has(r.result) || !r.parts.some((p) => have.has(p.id) && p.max)) continue;
      const parts = r.parts.map((p) => {
        const h = have.get(p.id), top = h ? maxOf(items, h) : (items.get(p.id) || {}).max || 8;
        return { id: p.id, needMax: p.max, lvl: h ? h.lvl : 0, max: top, ok: !!h && (!p.max || h.lvl >= top), have: !!h, floor: !h && floor.has(p.id) };
      });
      const missing = parts.filter((p) => !p.have), levels = parts.reduce((n, p) => n + (p.needMax ? p.max - p.lvl : 0), 0);
      const need = (passive) => missing.filter((p) => !p.floor && !!(items.get(p.id) || {}).p === passive).length;
      const blocked = need(true) > free.passives || need(false) > free.weapons;
      out.push({ result: r.result, parts, missing, levels, blocked, ready: parts.every((p) => p.ok) });
    }
    return out.sort((a, b) => b.ready - a.ready || a.blocked - b.blocked || a.missing.length - b.missing.length || a.levels - b.levels);
  }

  const room = (build) => ({ weapons: Math.max(0, build.maxWeapons - build.weapons.length), passives: Math.max(0, build.maxPassives - build.passives.length) });

  // Only for telling apart cards that do nothing for an evolution.
  const STAT = { amount: 9, cooldown: 8, power: 8, area: 7, armor: 5, moveSpeed: 5, duration: 4, growth: 4, speed: 3, regen: 3, maxHp: 3, luck: 3, magnet: 2, revivals: 5, greed: 1, curse: 0 };
  const HEAL = /ROAST|CHICKEN|HEART/;

  /** Rates the offered cards. ctx: { items, recipes, build, drops, hp, maxHp }. Same order as offered; `rank` 1 is the pick. */
  function rate(cards, ctx) {
    const { items, build } = ctx, have = held(build), free = room(build), started = progress(items, ctx.recipes, build, ctx.drops);
    const name = (id) => (items.get(id) || {}).n || id;
    const out = cards.map((c, index) => {
      let score = 0; const why = [];
      const say = (points, text) => { if (points > score) { score = points; why.unshift(text); } else why.push(text); };
      if (!c.id) {
        const hurt = ctx.maxHp > 0 ? ctx.hp / ctx.maxHp : 1;
        if (HEAL.test(c.item || "")) say(hurt < 0.35 ? 80 : hurt < 0.6 ? 30 : 5, hurt < 0.6 ? "You are at " + Math.round(hurt * 100) + "% health" : "You are healthy");
        else say(4, "Nothing for your build");
        return { index, id: null, item: c.item, score, why, evolves: [] };
      }
      const it = items.get(c.id) || { id: c.id }, h = have.get(c.id), passive = !!it.p, evolves = [];
      if (c.limit) return { index, id: c.id, score: 12, why: ["Limit break: a small lasting boost"], evolves };

      for (const e of started) {
        const part = e.parts.find((p) => p.id === c.id);
        if (!part || part.ok || e.blocked && !part.have) continue;
        evolves.push(e.result);
        const others = e.parts.filter((p) => p !== part), rest = others.every((p) => p.ok), after = part.lvl + 1;
        if (!part.have && !(part.needMax && part.max > 1)) rest ? say(100, "Completes " + name(e.result) + ": then open a chest") : say(85, "The missing piece for " + name(e.result));
        else if (!part.have) say(72, "Part of " + name(e.result));
        else if (after >= part.max) rest ? say(98, "Reaches max: " + name(e.result) + " is next") : say(66, "Reaches max for " + name(e.result));
        else {
          const complete = others.every((p) => p.have);
          say((complete ? 58 : 42) + Math.round((14 * after) / part.max), "Level " + after + " of " + part.max + " for " + name(e.result));
        }
      }
      if (!h) {
        if (!evolves.length) for (const r of ctx.recipes) {
          const me = r.parts.find((p) => p.id === c.id);
          if (!me || !me.max || have.has(r.result)) continue;
          const others = r.parts.filter((p) => p !== me);
          if (others.every((p) => have.has(p.id))) { evolves.push(r.result); say(62, "You already hold what " + name(r.result) + " needs"); break; }
          if (others.some((p) => (items.get(p.id) || {}).p) && free.passives > 0) { evolves.push(r.result); say(build.weapons.length < 3 ? 40 : 28, "Can become " + name(r.result)); break; }
        }
        // A slot is only worth guarding when an evolution you have started still needs one of its kind.
        const slots = passive ? free.passives : free.weapons;
        const waiting = [...new Set(started.filter((e) => !e.blocked && !e.parts.some((p) => p.id === c.id)).flatMap((e) => e.missing).filter((p) => !p.floor && !!(items.get(p.id) || {}).p === passive).map((p) => p.id))];
        if (waiting.length >= slots && slots > 0 && score < 85) { score = Math.max(1, score - 35); why.unshift((slots === 1 ? "Last slot" : slots + " slots left") + ": keep it for " + waiting.map(name).join(", ")); }
        if ((ctx.drops || []).some((d) => d.w === c.id)) { score = Math.max(1, score - 45); why.unshift("Lies on this stage: picking it up there needs no slot"); }
      }
      if (passive) {
        const worth = Math.max(0, ...(it.s || []).map((s) => STAT[s] || 0));
        score += worth;
        if (!why.length) why.push(worth >= 7 ? "A strong stat for every weapon" : "A small stat boost");
      } else if (!why.length) {
        say(h ? 18 + h.lvl : build.weapons.length < 3 ? 22 : 8, h ? "More damage, no evolution" : build.weapons.length < 3 ? "You need more weapons early" : "No evolution with your build");
      }
      return { index, id: c.id, score, why, evolves, isNew: !h, next: h ? h.lvl + 1 : 1, max: h ? maxOf(items, h) : it.max || 8 };
    });
    [...out].sort((a, b) => b.score - a.score || a.index - b.index).forEach((o, i) => { o.rank = i + 1; });
    for (const o of out) o.grade = o.score >= 85 ? "Evolves" : o.score >= 55 ? "Great" : o.score >= 30 ? "Good" : o.score >= 14 ? "Fine" : "Weak";
    return out;
  }

  // What a drop is, by the game's name for it.
  const COIN = /COIN|GOLDPILE|GILDED/, FOOD = /ROAST|CHICKEN|HEART|SORBETTO|HEAL/, POWER = /ROSARY|VACUUM|OROLOGION|CLOVER|NFT|GOLDFINGER|PURIFY|BOMB|SOULSTEAL/;
  function group(d) {
    return d.k === "BOSS" ? "boss" : d.w ? "item" : /CHEST|TREASURE/.test(d.k) ? "chest" : COIN.test(d.k) ? "coin" : FOOD.test(d.k) ? "food" : POWER.test(d.k) ? "power" : "special";
  }
  /** The nearest thing worth walking to, among the kinds the player left switched on. */
  function nearest(drops, me, off) {
    let best = null, far = Infinity;
    for (const d of drops) {
      const g = group(d);
      if (g === "boss" || off.has(g)) continue;
      const r = Math.hypot(d.x - me.x, d.y - me.y);
      if (r < far) { far = r; best = d; }
    }
    return best && { drop: best, far };
  }
  /** Clockwise angle from straight up, for turning an arrow that points up. */
  const angle = (me, d) => Math.atan2(d.x - me.x, d.y - me.y);

  root.Advice = { recipes, progress, rate, room, group, nearest, angle };
  if (typeof module !== "undefined") module.exports = root.Advice;
})(typeof window === "undefined" ? {} : window);
