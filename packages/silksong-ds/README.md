# Silksong DS

A bottom-screen companion for Hollow Knight: Silksong, built on [DroidDeck-Companion-Template](https://github.com/Droid-Deck/DroidDeck-Companion-Template).

- **Map**: the game's own map, filling in by the game's own rules: areas once you own their map, rooms once they are charted, pins once you have them. Drag, pinch, or follow yourself. Press and hold to leave a mark of your own; marks are kept per save slot on the device.
- **Crest**: your needle, your crest with every tool in its slot, and the tools you left out. Tap something equipped to open the game's own menu there. Changing it follows the game's rule: at a bench.
- **Top line**: health, silk, rosaries and shards, and the area you are in.

> **Status:** 0.1.0 has not been run with the real game yet. It compiles against Silksong.GameLibs for 1.0.30000, the newest on NuGet. Later game updates (1.1.x) were compared by the modding community's change lists only.

Rooms, pins, icons, words and both typefaces come from the running game; the package carries none of them. The page's lines and marks are original. The mod changes no item, stat or save: opening the menu presses the game's own inventory button.

The marker on the map always shows, also without the compass equipped.

## Build

The "Build Hollow Knight DS and Silksong DS" workflow compiles both mods and attaches the `.ddcompanion` files to each run on the `hollow-knight-ds` branch. Shared parts are in `mod/DeckCore` and `shared/page`; after changing the page, run `python3 tools/sync_pages.py`.

## If something is missing

Look at `BepInEx/LogOutput.log` in the game folder. Lines from this mod name whatever it could not find or read.


## Preview

`python3 tools/preview.py packages/silksong-ds`, then open http://127.0.0.1:8765/. The sample's places, items and icons are made up (`shared/make_samples.py`).

Port 27441. Credits are in `game/THIRD-PARTY.txt`. MIT licensed. Unofficial fan project; Hollow Knight: Silksong belongs to Team Cherry.
