#!/usr/bin/env python3
"""Serves the page with a pretend game: a walk through the Ancient World with changing vitals.

    python packages/queens-domain-ds/preview/mock_mod.py      # then open http://127.0.0.1:8765/

Add ?mock=menu to the address for the title screen, ?mock=off for a game that is not running, or a
name from PLACES below, such as ?mock=isle, for another world. ?mock=max is a maxed character,
?mock=bare one whose levels and XP cannot be read.
"""
import argparse
import http.server
import json
import math
import pathlib
import time

PACKAGE = pathlib.Path(__file__).resolve().parent.parent
STATE = "/game/QueensDomain/Binaries/Win64/ue4ss/Mods/QueensDomainDS/state.json"
BRIDGE = """window.droiddeck = { version: 1, info: { gameFiles: true, commands: false }, status: "waiting", onMessage() {},
  onStatus(fn) { fn("waiting"); }, send() { return false; }, haptic() {},
  gameFileUrl(path) { return "/game/" + path + "?mock=" + (new URLSearchParams(location.search).get("mock") || ""); } };"""
START = time.time()


# Where the pretend player walks: sublevel and centre.
PLACES = {"autumn": ("500_AUT", -51407, 11692, -30716), "isle": ("100_GR", 6400, 2400, 900), "castle": ("600_Castle", -52000, -34000, -37000),
          "swamp": ("770_SZ_Swamp", -18000, -24000, -14000), "surface": ("070_UpperShell", 5100, 3150, 300), "shell": ("070_UpperShell", -18000, -24000, -14000),
          "temple": ("200_AQ", -9000, -20000, 0), "mausoleum": ("400_MAUS_entrance", -4000, 20000, -3000)}


def state(place="autumn"):
    level, x, y, z = PLACES.get(place, PLACES["autumn"])
    radius = 900 if place == "surface" else 2500
    t = time.time() - START
    hp = 140 - 90 * abs(math.sin(t / 9))
    data = {
        "seq": int(t * 5) + 1, "play": True, "level": level, "weapon": {"name": "FlyingSwordEvolved_Item", "label": "Soul Bound Endu", "damage": 47, "level": 4, "levelMax": 10, "xp": int(t * 3) % 100, "xpMax": 100},
        "playerLevel": 23, "playerXp": int(t * 60) % 5400, "playerXpMax": 5400, "coins": 1250 + int(t / 4),
        "x": round(x + radius * math.cos(t / 12)), "y": round(y + radius * math.sin(t / 12)), "z": z,
        "yaw": round(math.degrees(t / 12) + 90) % 360,
        "hp": round(hp), "hpMax": 140,
        "energy": int(t / 3) % 5, "energyMax": 4, "jump": 10 - int(t) % 11, "jumpMax": 10,
        "items": [{"name": "HealingHerb", "label": "Dried Herbs", "count": 6, "selected": True}, {"name": "HealingHerb_02", "label": "Freshly Dried Herbs", "count": 2},
                  {"name": "HealingPotion_02", "label": "Large Elixer", "count": 1}, {"name": "BindingCure", "count": 3}, {"name": "AcidVial", "count": 12}],
    }
    if place == "max":
        data["weapon"].update(level=10)
        del data["weapon"]["xp"], data["weapon"]["xpMax"], data["playerXp"], data["playerXpMax"]
        data.update(playerLevel=100, playerMax=True)
    if place == "bare":  # a game version where none of the new values can be read
        data["weapon"] = {"name": "BasicSpear_Item"}
        del data["playerLevel"], data["playerXp"], data["playerXpMax"]
    return data


class Handler(http.server.SimpleHTTPRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=str(PACKAGE), **kwargs)

    def end_headers(self):
        self.send_header("Cache-Control", "no-store")
        super().end_headers()

    def log_message(self, *args):
        pass

    def reply(self, kind, body):
        self.send_response(200)
        self.send_header("Content-Type", kind)
        self.end_headers()
        self.wfile.write(body.encode())

    def do_GET(self):
        path, _, query = self.path.partition("?")
        if path == "/":
            self.send_response(302)
            self.send_header("Location", "/page/index.html" + ("?" + query if query else ""))
            self.end_headers()
        elif path == "/droiddeck/bridge.js":
            self.reply("text/javascript", BRIDGE)
        elif path == STATE:
            data = {"mock=off": {"seq": 0, "play": False}, "mock=menu": {"seq": int(time.time()), "play": False}}.get(query) or state(query.replace("mock=", ""))
            self.reply("application/json", json.dumps(data))
        else:
            super().do_GET()


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--port", type=int, default=8765)
    port = parser.parse_args().port
    print(f"http://127.0.0.1:{port}/")
    http.server.ThreadingHTTPServer(("127.0.0.1", port), Handler).serve_forever()
