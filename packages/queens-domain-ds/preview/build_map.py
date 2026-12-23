#!/usr/bin/env python3
"""Builds page/map.json from map/data.json of https://github.com/Pivix15/queens-domain-map.

    python build_map.py <path to data.json>
"""
import json
import pathlib
import sys

NAMES = {
    "ile": "Isle of Neasied", "marchand": "Merchant's Isle", "aquatique": "Obmuer Temple", "tour-du-savoir": "Tower of Knowledge",
    "mausolee": "Deimpo Mausoleum", "automne": "Ancient World", "chateau": "Siraatsu Castle", "sz-ruines": "Ruins Secret Zone",
    "sz-aquatique": "Obmuer Secret Zone", "sz-tour": "Tower Secret Zone", "hod": "Primeval Shrine", "prison": "Underground Prison",
    "sz-mausolee": "Deep Mausoleum", "dekanima": "Overgrown Record of Sin", "ros": "Record of Sin", "marais": "Rotting Cavern",
    "jigeki": "Jigeki Temple", "foret": "Verdant Hollow", "jardin-de-pierre": "Stone Garden", "zone-finale": "Final Zone",
    "sipeha": "Sipeha's World",
}
# The source's categories that the page shows.
KINDS = {"save", "tp", "npc", "chest", "key", "sci", "upgrade", "ticket", "energy", "unique", "skull", "collect", "egg", "memento", "secret", "flesh"}
# Terrain colours, from THEMES in page/terrain.js; the rest are "stone".
THEMES = {"ile": "moss", "marchand": "moss", "aquatique": "temple", "automne": "autumn", "marais": "swamp", "foret": "forest"}

# Scenery that many zones share, so standing on it does not tell which zone the player is in.
SHARED = {"050_Ocean", "070_UpperShell"}


def main():
    source = json.loads(pathlib.Path(sys.argv[1]).read_text(encoding="utf-8"))
    zones = []
    for zone in source["zones"]:
        points = [[p[0], round(p[1]), round(p[2]), round(p[3])] for p in zone["pois"] if p[0] in KINDS]
        zones.append({"name": NAMES[zone["id"]], "theme": THEMES.get(zone["id"], "stone"), "levels": [name for name in zone["levels"] if name not in SHARED], "points": points, "floor": zone["bg"]})
    out = pathlib.Path(__file__).resolve().parent.parent / "page" / "map.json"
    data = {"credit": "Map data: Pivix15/queens-domain-map", "cell": 150, "zcell": 300, "zones": zones}
    out.write_text(json.dumps(data, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
    print(out.name, out.stat().st_size, "bytes,", sum(len(z["points"]) for z in zones), "points")


if __name__ == "__main__":
    main()
