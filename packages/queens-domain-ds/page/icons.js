"use strict";
// Marker shapes from Pivix15/queens-domain-map by Leny15 (MIT, see licenses/), drawn in a -1..1 square.
const drawIcon = (() => {
  const line = (c, p) => { c.beginPath(); c.moveTo(p[0], p[1]); for (let i = 2; i < p.length; i += 2) c.lineTo(p[i], p[i + 1]); };
  const circle = (c, x, y, r) => { c.beginPath(); c.arc(x, y, r, 0, 6.2832); };
  const icons = {
    save(c) { line(c, [0, -0.62, 0.36, -0.05, 0, 0.62, -0.36, -0.05]); c.closePath(); c.fill(); },
    tp(c) { circle(c, 0, 0, 0.5); c.stroke(); circle(c, 0, 0, 0.2); c.fill(); },
    chest(c, back) {
      c.fillRect(-0.58, -0.12, 1.16, 0.56); c.beginPath(); c.moveTo(-0.58, -0.12); c.lineTo(-0.58, -0.3);
      c.quadraticCurveTo(0, -0.62, 0.58, -0.3); c.lineTo(0.58, -0.12); c.closePath(); c.fill();
      c.fillStyle = back; c.fillRect(-0.58, -0.17, 1.16, 0.1); c.fillRect(-0.09, -0.12, 0.18, 0.22);
    },
    unique(c) { line(c, [-0.5, 0.5, 0.52, -0.52]); c.stroke(); line(c, [-0.44, 0.06, -0.06, 0.44]); c.stroke(); },
    key(c) { circle(c, -0.32, 0, 0.22); c.stroke(); line(c, [-0.1, 0, 0.58, 0, 0.58, 0.22]); c.stroke(); line(c, [0.36, 0, 0.36, 0.18]); c.stroke(); },
    sci(c) {
      for (let i = 0; i < 8; i++) { const x = Math.cos(i * 0.7854), y = Math.sin(i * 0.7854); line(c, [x * 0.3, y * 0.3, x * 0.58, y * 0.58]); c.stroke(); }
      circle(c, 0, 0, 0.32); c.stroke();
    },
    upgrade(c) { line(c, [0, 0.55, 0, -0.45]); c.stroke(); line(c, [-0.38, -0.08, 0, -0.5, 0.38, -0.08]); c.stroke(); },
    ticket(c, back) { c.fillRect(-0.6, -0.32, 1.2, 0.64); c.fillStyle = back; for (let y = -0.26; y < 0.3; y += 0.18) c.fillRect(0.16, y, 0.07, 0.1); },
    skull(c, back) {
      circle(c, 0, -0.1, 0.46); c.fill(); c.fillRect(-0.24, 0.2, 0.48, 0.34); c.fillStyle = back;
      circle(c, -0.18, -0.08, 0.13); c.fill(); circle(c, 0.18, -0.08, 0.13); c.fill(); c.fillRect(-0.03, 0.3, 0.06, 0.24);
    },
    collect(c) {
      c.beginPath();
      for (let i = 0; i < 10; i++) { const a = -1.5708 + i * 0.6283, r = i % 2 ? 0.26 : 0.62; c.lineTo(Math.cos(a) * r, Math.sin(a) * r + 0.05); }
      c.closePath(); c.fill();
    },
    egg(c) { c.beginPath(); c.ellipse(0, 0.06, 0.38, 0.52, 0, 0, 6.2832); c.fill(); },
    memento(c) { circle(c, 0, 0.15, 0.36); c.fill(); circle(c, 0, -0.38, 0.13); c.stroke(); },
    energy(c) { line(c, [0.12, -0.62, -0.38, 0.08, -0.02, 0.08, -0.14, 0.62, 0.38, -0.1, 0.02, -0.1]); c.closePath(); c.fill(); },
    npc(c) { circle(c, 0, -0.3, 0.22); c.fill(); c.beginPath(); c.ellipse(0, 0.48, 0.46, 0.4, 0, 3.1416, 6.2832); c.fill(); },
    flesh(c) {
      c.beginPath(); c.moveTo(0, -0.6); c.bezierCurveTo(0.2, -0.25, 0.45, 0, 0.45, 0.2); c.arc(0, 0.2, 0.45, 0, 3.1416);
      c.bezierCurveTo(-0.45, 0, -0.2, -0.25, 0, -0.6); c.fill();
    },
    secret(c, back) {
      c.beginPath(); c.moveTo(-0.4, 0.58); c.lineTo(-0.4, -0.12); c.arc(0, -0.12, 0.4, 3.1416, 0); c.lineTo(0.4, 0.58); c.closePath(); c.fill();
      c.fillStyle = back; circle(c, 0.18, 0.12, 0.08); c.fill();
    },
  };
  return (c, id, x, y, size, ink, back) => {
    if (!icons[id]) return;
    c.save(); c.translate(x, y); c.scale(size, size);
    c.fillStyle = c.strokeStyle = ink; c.lineWidth = 0.17; c.lineCap = c.lineJoin = "round";
    icons[id](c, back); c.restore();
  };
})();
