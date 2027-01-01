// Stand-in for DroidDeck's bridge in a desktop browser: replays preview/sample.txt and logs what the page sends.
// IMG lines are held back until the page asks for that picture, as the mod does.
(function () {
  "use strict";
  const messageListeners = [], statusListeners = [], pictures = {};
  const say = (line) => messageListeners.forEach((fn) => fn(line));
  const api = {
    version: 1,
    info: { appId: null, id: "preview", version: "preview", gameFiles: false, commands: true },
    status: "waiting",
    sent: [],
    say,
    setStatus(s) { api.status = s; statusListeners.forEach((fn) => fn(s)); },
    onMessage(fn) { messageListeners.push(fn); },
    onStatus(fn) { statusListeners.push(fn); fn(api.status); },
    send(text) {
      api.sent.push(text);
      console.log("[droiddeck.send]", text);
      const m = /^img (\d+)$/.exec(text);
      if (m) setTimeout(() => say(pictures[m[1]] || `IMG\t{"id":${m[1]},"png":""}`), 30);
      return true;
    },
    haptic() {},
  };
  window.droiddeck = api;
  const loaded = new Promise((done) => addEventListener("DOMContentLoaded", done));
  fetch("/preview/sample.txt").then((r) => (r.ok ? r.text() : "")).then(async (text) => {
    await loaded;
    const lines = text.split(/\r?\n/).filter(Boolean);
    for (const line of lines) if (line.startsWith("IMG\t")) pictures[JSON.parse(line.slice(4)).id] = line;
    api.setStatus("connected");
    lines.filter((l) => !l.startsWith("IMG\t")).forEach(say);
  });
})();
