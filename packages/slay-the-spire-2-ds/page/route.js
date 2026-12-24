"use strict";
// Picks a way up the map. Pure functions, no page: preview/route.test.js runs them in Node.
(function (root) {
  // What a player expects to lose per room, as a share of max HP, before this run has shown better.
  const LOSS = { Monster: [0.09, 0.11, 0.12], Elite: [0.24, 0.27, 0.28], Unknown: [0.035, 0.045, 0.05] };
  const KEEP = 60; // ways kept per map point; the map is small, so this stays close to trying them all
  const REST = 0.3;
  // What a room is worth in each mode. Safe walks around fights and elites towards rest sites; Greedy looks for elites and fights.
  const MODES = {
    auto: { risk: 1, Monster: 1, Elite: 3.4, Unknown: 1.1, Treasure: 2.6, RestSite: 1.6, shop: 1 },
    safe: { risk: 2.2, Monster: -0.6, Elite: -5, Unknown: 0.9, Treasure: 2.6, RestSite: 3.2, shop: 1 },
    greedy: { risk: 0.3, Monster: 1.6, Elite: 9, Unknown: 1, Treasure: 4, RestSite: 0.5, shop: 0.8 },
  };
  const id = (n) => n.c + "," + n.r;

  /** Expected loss for a room: the usual share, pulled towards what fights have really cost this run. */
  function loss(type, act, early, seen) {
    const usual = LOSS[type];
    if (!usual) return 0;
    let share = usual[Math.max(0, Math.min(2, act))];
    if (type === "Monster" && early && act === 0) share *= 0.6; // the first fights of a run are the easy ones
    const s = seen && seen[type];
    return s && s.n ? (share * 3 + s.sum) / (3 + s.n) : share;
  }

  /** How good a shop is with this much gold: nothing without money, a lot with enough for a relic or a removal and a card. */
  function shop(gold) {
    return gold < 60 ? 0 : gold < 100 ? 0.7 : gold < 160 ? 1.8 : gold < 260 ? 2.8 : 3.6;
  }

  /** One more room on the way: health, gold and worth after it. */
  function visit(way, node, ctx) {
    const { act, seen, mode, maxHp } = ctx;
    let { hp, gold, score } = way, did = "";
    const n = Object.assign({}, way.n);
    n[node.t] = (n[node.t] || 0) + 1;
    const hurt = loss(node.t, act, node.r <= 3, seen);
    if (hurt) {
      hp -= hurt;
      // Low health costs more the lower it gets, and an elite makes a bad moment worse.
      const floor = node.t === "Elite" ? 0.4 : 0.3;
      if (hp < floor) score -= mode.risk * 40 * Math.pow(floor - hp, 2) * (node.t === "Elite" ? 1.6 : 1);
      if (hp <= 0.02) { score -= mode.risk * 8; hp = 0.02; }
    }
    switch (node.t) {
      case "Monster": score += mode.Monster; gold += 15; break;
      case "Elite": score += mode.Elite; gold += 35; break;
      case "Unknown": score += mode.Unknown; gold += 8; break;
      case "Treasure": score += mode.Treasure; gold += 30; break;
      case "Shop": {
        const worth = shop(gold);
        score += worth * mode.shop;
        if (worth) { did = "spend"; gold = Math.round(gold * 0.25); }
        break;
      }
      case "RestSite": {
        // Below about 60% the heal matters more than an upgrade.
        if (hp < 0.6) { did = "heal"; score += (0.6 - hp) * 5 * mode.risk; hp = Math.min(1, hp + REST); if (mode === MODES.safe) score += 1.6; }
        else { did = "upgrade"; score += mode.RestSite; }
        break;
      }
      default: break;
    }
    void maxHp;
    return { hp, gold, score, n, node, did, before: way };
  }

  function unroll(way) {
    const steps = [];
    for (let w = way; w && w.node; w = w.before) steps.unshift({ c: w.node.c, r: w.node.r, t: w.node.t, hp: w.hp, gold: w.gold, did: w.did });
    return { steps, hp: way.hp, gold: way.gold, score: way.score, n: way.n };
  }

  /**
   * map:  { nodes: [{ c, r, t, ch: [[c, r]] }] }
   * from: { at: [c, r] | null, next: [[c, r]], hp, maxHp, gold, act, seen, mode, pins: ["c,r"] }
   * Returns { best, choices } - the best way overall, and the best way through each room that can be entered next.
   */
  function plan(map, from) {
    const byId = new Map(map.nodes.map((n) => [id(n), n]));
    const here = from.at && byId.get(from.at.join(","));
    let first = (from.next || []).map((p) => byId.get(p.join(","))).filter(Boolean);
    if (!first.length && here) first = here.ch.map((p) => byId.get(p.join(","))).filter(Boolean);
    if (!first.length && !here) { const low = Math.min(...map.nodes.map((n) => n.r)); first = map.nodes.filter((n) => n.r === low); }
    if (!first.length) return { best: null, choices: [] };

    const pins = new Map((from.pins || []).map((p) => [Number(p.split(",")[1]), p]));
    const ctx = { act: from.act || 0, seen: from.seen, mode: MODES[from.mode] || MODES.auto, maxHp: from.maxHp };
    const start = { hp: from.maxHp > 0 ? from.hp / from.maxHp : 1, gold: from.gold || 0, score: 0, n: {}, node: null, before: null };

    const climb = (entry, usePins) => {
      const ways = new Map([[id(entry), [visit(start, entry, ctx)]]]), ends = [];
      const blocked = (n) => usePins && pins.has(n.r) && pins.get(n.r) !== id(n);
      if (blocked(entry)) return null;
      const queue = [entry], queued = new Set([id(entry)]);
      while (queue.length) {
        queue.sort((a, b) => a.r - b.r);
        const node = queue.shift(), list = ways.get(id(node)).sort((a, b) => b.score + 2 * b.hp - (a.score + 2 * a.hp)).slice(0, KEEP);
        const on = node.ch.map((p) => byId.get(p.join(","))).filter((n) => n && n.r > node.r);
        if (!on.length) { ends.push(...list); continue; }
        for (const next of on) {
          if (blocked(next)) continue;
          if (!ways.has(id(next))) ways.set(id(next), []);
          for (const w of list) ways.get(id(next)).push(visit(w, next, ctx));
          if (!queued.has(id(next))) { queued.add(id(next)); queue.push(next); }
        }
      }
      let best = null;
      for (const w of ends) {
        // Reaching the boss healthy is worth a relic or so.
        const total = w.score + 4 * w.hp * Math.sqrt(ctx.mode.risk);
        if (!best || total > best.total) best = { total, w };
      }
      return best && Object.assign(unroll(best.w), { total: best.total });
    };

    let choices = first.map((n) => climb(n, true)).filter(Boolean);
    const pinsFit = choices.length > 0;
    if (!pinsFit) choices = first.map((n) => climb(n, false)).filter(Boolean);
    choices.sort((a, b) => b.total - a.total);
    return { best: choices[0] || null, choices, pinsFit };
  }

  const floors = (n) => (n === 1 ? "next room" : "in " + n + " floors");

  /** Why this way, in the order a player cares about. Every line is read off the route itself. */
  function reasons(way, from) {
    if (!way) return [];
    const out = [], hp = from.maxHp > 0 ? from.hp / from.maxHp : 1, pct = Math.round(hp * 100);
    const find = (t) => way.steps.findIndex((s) => s.t === t) + 1;
    const rest = find("RestSite"), store = way.steps.findIndex((s) => s.t === "Shop" && s.did === "spend") + 1, elite = find("Elite"), chest = find("Treasure");
    if (hp < 0.6) {
      if (rest) out.push({ t: "RestSite", s: "You are at " + pct + "% HP. Rest site " + floors(rest) + (elite && elite < rest ? "." : ", no elite before it.") });
      else out.push({ t: "RestSite", s: "You are at " + pct + "% HP and no rest site is left on this route." });
    } else if (rest) {
      const s = way.steps[rest - 1];
      out.push({ t: "RestSite", s: "Rest site " + floors(rest) + (s.did === "upgrade" ? ", likely free for an upgrade." : ", likely needed to heal.") });
    }
    if (store) {
      const have = way.steps[store - 2] ? way.steps[store - 2].gold : from.gold;
      out.push({ t: "Shop", s: from.gold >= 100 ? "You have " + from.gold + " gold. Shop " + floors(store) + "." : "Shop " + floors(store) + ", with about " + have + " gold by then." });
    } else if (from.gold >= 150) out.push({ t: "Shop", s: way.n.Shop ? "" : "No shop on this route for your " + from.gold + " gold." });
    if (elite) {
      const s = way.steps[elite - 2], at = Math.round((s ? s.hp : hp) * 100);
      out.push({ t: "Elite", s: (way.n.Elite > 1 ? way.n.Elite + " elites for relics, the first " : "An elite for a relic, ") + floors(elite) + " at about " + at + "% HP." });
    }
    if (chest) out.push({ t: "Treasure", s: "Treasure " + floors(chest) + "." });
    return out.filter((r) => r.s);
  }

  root.Route = { plan, reasons, loss, shop };
  if (typeof module !== "undefined") module.exports = root.Route;
})(typeof window !== "undefined" ? window : globalThis);
