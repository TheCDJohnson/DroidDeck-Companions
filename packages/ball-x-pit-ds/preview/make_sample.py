#!/usr/bin/env python3
"""Writes sample.txt: a made-up run for tools/preview.py. The icons are drawn here as placeholders; on a device the
mod sends the game's own. Recipes are the base game's; the mod reads the full list, expansions included, live."""
import base64, colorsys, hashlib, json, math, pathlib, struct, zlib

BASE = "Bleed,Brood Mother,Burn,Cell,Charm,Dark,Earthquake,Egg Sac,Flesh,Freeze,Ghost,Iron,Laser (Horizontal),Laser (Vertical),Light,Lightning,Stone,Poison,Time,Vampire,Wind".split(",")
LH, LV = "Laser (Horizontal)", "Laser (Vertical)"
EVOS = {
 "Armageddon": ["Inferno+Storm"], "Assassin": ["Iron+Ghost", "Iron+Dark"], "Banished Flame": ["Dark+Burn"], "Banshee": ["Phantom+Wraith"],
 "Berserk": ["Charm+Bleed", "Charm+Burn"], "Black Hole": ["Sun+Dark", "Sun+Time"], "Blizzard": ["Freeze+Wind", "Freeze+Lightning"],
 "Bomb": ["Burn+Iron"], "Brimstone": ["Burn+Stone", "Burn+Poison"], "Catapult": ["Stone+Egg Sac"], "Drill": ["Earthquake+Iron"],
 "Elemental": ["Burn+Wind+Freeze+Earthquake"], "Erosion": ["Time+Wind"], "Fireworks": ["Burn+Egg Sac"], "Flash": ["Lightning+Light"],
 "Flesh Mound": ["Brood Mother+Flesh"], "Flicker": ["Light+Dark"], "Freeze Ray": [f"Freeze+{LH}", f"Freeze+{LV}"], "Frozen Flame": ["Burn+Freeze"],
 "Glacier": ["Freeze+Earthquake", "Freeze+Stone"], "Heart Swallower": ["Bleed+Ghost"], "Hemorrhage": ["Bleed+Iron", "Bleed+Flesh"],
 "Holy Laser": [f"{LH}+{LV}"], "Incubus": ["Charm+Dark"], "Inferno": ["Burn+Wind", "Burn+Time"], "Landslide": ["Stone+Earthquake"],
 "Laser Beam": [f"Light+{LH}", f"Light+{LV}"], "Laser Cutter": [f"Steel+{LH}", f"Steel+{LV}"], "Leech": ["Brood Mother+Bleed"],
 "Lightning Bug": ["Lightning+Brood Mother"], "Lightning Rod": ["Lightning+Iron"], "Lovestruck": ["Charm+Light", "Charm+Lightning", "Charm+Time"],
 "Maggot": ["Brood Mother+Cell"], "Magma": ["Burn+Earthquake"], "Mosquito King": ["Vampire+Brood Mother"],
 "Mosquito Kingdom": ["Mosquito King+Mosquito Swarm"], "Mosquito Swarm": ["Vampire+Egg Sac"],
 "Nosferatu": ["Vampire Lord+Spider Queen+Mosquito King"], "Noxious": ["Wind+Poison", "Wind+Dark"], "Nuclear Bomb": ["Bomb+Poison"],
 "Offspring": ["Cell+Flesh"], "Overgrowth": ["Earthquake+Cell"], "Petrify": ["Stone+Flesh"], "Phantom": ["Dark+Ghost"],
 "Radiation Beam": [f"{a}+{b}" for a in (LH, LV) for b in ("Poison", "Cell")], "Reaper": ["Soul Sucker+Heart Swallower"],
 "Sacrifice": ["Bleed+Dark"], "Sandstorm": ["Wind+Earthquake", "Wind+Stone"], "Satan": ["Incubus+Succubus"], "Shotgun": ["Iron+Egg Sac"],
 "Sniper": ["Shotgun+Assassin"], "Soul Sucker": ["Vampire+Ghost"], "Spider Queen": ["Brood Mother+Egg Sac"], "Steel": ["Iron+Stone"],
 "Storm": ["Lightning+Wind"], "Succubus": ["Charm+Vampire"], "Sun": ["Burn+Light"], "Swamp": ["Poison+Earthquake"], "Time Bomb": ["Time+Bomb"],
 "Timestop": ["Time+Freeze"], "Tumor": ["Radiation Beam+Flesh"], "Vampire Lord": ["Vampire+Bleed", "Vampire+Dark"], "Venom": ["Poison+Freeze"],
 "Virus": ["Poison+Bleed", "Poison+Ghost", "Poison+Cell"], "Voluptuous Egg Sac": ["Egg Sac+Cell"], "Warp": ["Time+Light"],
 "Wraith": ["Freeze+Ghost"], "X Ray": ["Holy Laser+Laser Beam"], "Zombie": ["Vampire+Flesh"],
}
PASSIVES = ["Arrow of Fate", "Full Metal Rapier", "Platinum Dumbbell"]
CHARS = [("The Falconer", 1), ("The Tunneller", 1), ("The Tiptoer", 0), ("The Ball Bearer", 1)]
HUE = {"Burn": .07, "Freeze": .5, "Poison": .3, "Dark": .78, "Light": .14, "Bleed": .98, "Iron": None, "Ghost": .6, "Lightning": .16, "Wind": .46}


def png(name):
    """A shaded 20x20 pixel ball, coloured by name."""
    seed = hashlib.md5(name.encode()).digest()
    hue = HUE.get(name, seed[0] / 255)
    sat = 0 if hue is None else .5 + seed[1] / 600
    rows = b""
    for y in range(20):
        rows += b"\0"
        for x in range(20):
            dx, dy = x - 9.5, y - 9.5
            d = math.hypot(dx, dy)
            if d > 8.6:
                rows += b"\0\0\0\0"
                continue
            light = max(.15, 1 - math.hypot(dx + 3, dy + 3) / 13)
            band = ((x * (seed[2] % 3 + 1) + y * (seed[3] % 3 + 1)) // 4 + seed[4]) % 3 == 0
            v = round((light * (.72 if band else 1)) * 5) / 5
            r, g, b = colorsys.hsv_to_rgb(hue or 0, sat, max(.18, min(1, v)))
            rows += bytes((int(r * 255), int(g * 255), int(b * 255), 255))
    chunk = lambda t, d: struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d))
    data = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", 20, 20, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(rows)) + chunk(b"IEND", b"")
    return base64.b64encode(data).decode()


item = lambda n, k, r=(): {"id": n, "n": n, "k": k, "dlc": 0, "r": [x.split("+") for x in r]}
items = [item(n, "ball") for n in BASE] + [item(n, "ball", r) for n, r in EVOS.items()] + [item(n, "passive") for n in PASSIVES]
missing = {"Nosferatu", "Satan", "Reaper", "Banshee", "Mosquito Kingdom", "X Ray", "Tumor", "Elemental", "Armageddon", "Black Hole", "Sniper", "Warp", "Petrify", "Platinum Dumbbell"}
seen = {i["id"]: 1 + hashlib.md5(i["id"].encode()).digest()[5] % 40 for i in items if i["id"] not in missing}
chars = [{"id": "char:" + n, "n": n, "u": bool(u), "lvl": 7 if u else 0, "dlc": 0} for n, u in CHARS]
gear = [("Burn", "ball", 3, 4210, 126400), ("Light", "ball", 3, 2875, 80310), ("Vampire Lord", "ball", 2, 6140, 98200), ("Iron", "ball", 2, 1320, 40120),
        ("Arrow of Fate", "passive", 2, 310, 6200), ("Full Metal Rapier", "passive", 1, 0, 0)]
run = {"on": True, "state": "kPlaying", "chars": [{"id": "char:" + n, "n": n} for n in ("The Falconer", "The Tunneller")], "place": "Sample level", "hp": 84, "maxHp": 120,
       "xp": 312, "maxXp": 540, "lvl": 14, "time": 512, "kills": 1386, "gold": 742, "dps": 14545,
       "items": [{"id": i, "k": k, "lvl": l, "dmg": m, "dps": d} for i, k, l, d, m in gear]}
out = [("DB", {"mod": "0.1.0", "items": items}), ("SEEN", seen), ("CHARS", chars), ("RUN", run)]
out += [("ICON", {"id": n, "png": png(n)}) for n in [i["id"] for i in items] + [c["id"] for c in chars]]
path = pathlib.Path(__file__).with_name("sample.txt")
path.write_text("".join(t + "\t" + json.dumps(d, separators=(",", ":")) + "\n" for t, d in out), encoding="utf-8")
print(path, len(out), "lines")
