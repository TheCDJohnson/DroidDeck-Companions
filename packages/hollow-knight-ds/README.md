# Hollow Knight DS

A bottom-screen companion for Hollow Knight, built on [DroidDeck-Companion-Template](https://github.com/Droid-Deck/DroidDeck-Companion-Template).

- **Map**: the game's own map, filling in by the game's own rules: areas once you own their map, rooms once they are charted, pins once you have them. Drag, pinch, or follow yourself. Press and hold to leave a mark of your own; marks are kept per save slot on the device.
- **Charms**: your nail and your charms, with notches. Tap something equipped to open the game's own menu there. Changing it follows the game's rule: at a bench.
- **Top line**: health, soul and geo, and the area you are in.

> **Status:** 0.1.0 has not been run with the real game yet. It compiles against the community's reference assemblies for 1.5.78, and every game name is checked against the current 1.5.12620 build.

Rooms, pins, icons, words and both typefaces come from the running game; the package carries none of them. The page's lines and marks are original. The mod changes no item, stat or save: opening the menu presses the game's own inventory button.

The marker on the map always shows, also without the compass equipped.

## Build

The "Build Hollow Knight DS and Silksong DS" workflow compiles both mods and attaches the `.ddcompanion` files to each run on the `hollow-knight-ds` branch. Shared parts are in `mod/DeckCore` and `shared/page`; after changing the page, run `python3 tools/sync_pages.py`.

## If something is missing

Look at `BepInEx/LogOutput.log` in the game folder. Lines from this mod name whatever it could not find or read.
The mod loader is BepInEx 5. It does not work together with mods installed through Lumafly.

## Preview

`python3 tools/preview.py packages/hollow-knight-ds`, then open http://127.0.0.1:8765/. The sample's places, items and icons are made up (`shared/make_samples.py`).

Port 27440. Credits are in `game/THIRD-PARTY.txt`. MIT licensed. Unofficial fan project; Hollow Knight belongs to Team Cherry.
