# Queen's Domain DS

A bottom-screen companion for [Queen's Domain](https://store.steampowered.com/app/1799840/) in DroidDeck: a live area map, health, energy, sword jumps, the weapon in hand with its damage, level and XP, coins and consumables, and the player's level and XP.

**Status:** 0.1.0 was tested with the real game on an AYN Thor (2026-12-18). 0.2.1 picks the right area on scenery that several areas share (seen wrong on the device in 0.2.0). 0.3.0 adds levels, XP and weapon damage and drops the power bar; running on the AYN Thor (2026-12-18). 0.4.0 restyles the page after the game's menu and shows the game's own item names; checked with simulated game data only.

## How it works

`game/QueensDomainDS` is a read-only [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) Lua mod. It writes the player's state to `state.json` in its own folder up to five times a second, and the page reads that file through DroidDeck's `game-files:read` permission. There is no socket, and the page cannot change the game.

DroidDeck installs UE4SS 4.0.0 from its official release unless it is already there, and sets `WINEDLLOVERRIDES=dwmapi=n,b` so Proton loads it.

## Map

Chests, keys, upgrades, treasure and secrets are off until tapped, to avoid spoilers. The terrain is drawn by `page/terrain.js` from the floor samples in `page/map.json`, not from game art. Zoomed in, a small arrow on a marker means it is above or below you. The map does not know what you have already collected.

## Working on it

    python packages/queens-domain-ds/preview/mock_mod.py     # pretend game at http://127.0.0.1:8765/
    python tools/pack.py packages/queens-domain-ds           # dist/queens-domain-ds-<version>.ddcompanion

If a value is missing in the real game, look for `[QueensDomainDS]` lines in `ue4ss/UE4SS.log`: each field that cannot be read is logged once.

## Credits

- Map positions, floor samples, marker icons and colours: [Pivix15/queens-domain-map](https://github.com/Pivix15/queens-domain-map) by Leny15 (MIT, `licenses/queens-domain-map.txt`), rebuilt by `preview/build_map.py`.
- Area lookup and coin item path: [Skryvvara/qd-tools](https://github.com/Skryvvara/qd-tools) (MIT, `licenses/qd-tools.txt`).
- Player field names: [davidciglesias/queens-domain-vr](https://github.com/davidciglesias/queens-domain-vr).
- Level, XP and attack power fields and the XP curve: [zhanshuguicai/QueensDomainTrainer](https://github.com/zhanshuguicai/QueensDomainTrainer) and [BadBadDev/queens-domain-badbad-mod](https://github.com/BadBadDev/queens-domain-badbad-mod).
- Item name field: [Ethan0429/queens-domain-weapon-wheel](https://github.com/Ethan0429/queens-domain-weapon-wheel).
- Font: [Rokkitt](https://github.com/googlefonts/RokkittFont) (SIL Open Font License, `licenses/rokkitt-OFL.txt`).
- The stone and moss textures are generated from noise by `preview/build_textures.py`; no game art is included.

Unofficial fan project. Queen's Domain belongs to its owners.
