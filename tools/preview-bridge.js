// Stand-in for DroidDeck's bridge in a desktop browser: replays preview/sample.txt and logs what the page sends.
(function () {
  "use strict";
  const messageListeners = [];
  const statusListeners = [];
  const api = {
    version: 1,
    info: { appId: null, id: "preview", version: "preview", gameFiles: false, commands: true },
    status: "waiting",
    onMessage(fn) { messageListeners.push(fn); },
    onStatus(fn) { statusListeners.push(fn); fn(api.status); },
    send(text) { console.log("[droiddeck.send]", text); return true; },
    haptic() {},
    gameFileUrl(path) { return "/game/" + path; },
    async readGameFile(path) { throw new Error("No game files in the preview: " + path); },
  };
  window.droiddeck = api;
  fetch("/preview/sample.txt").then((r) => (r.ok ? r.text() : "")).then((text) => {
    api.status = "connected";
    statusListeners.forEach((fn) => fn(api.status));
    const lines = text.split(/\r?\n/).filter(Boolean);
    lines.forEach((line) => messageListeners.forEach((fn) => fn(line)));
  });
})();
