# Vampire Survivors DS

A bottom-screen companion for Vampire Survivors, built on [DroidDeck-Companion-Template](https://github.com/Droid-Deck/DroidDeck-Companion-Template).

- **Map**: the ground you have walked, with chests, items, relics, pickups and bosses on it. A compass arrow points to the nearest drop; tap a marker to point it there instead, and choose what counts under "Show".
- **Evolve**: every evolution your weapons can reach, nearest first, with what is still missing. The tab counts the ones that are ready.
- **Pick**: opens by itself when the game offers level-up cards, a found item or a pick-any-one grid, and ranks the choices with the reason for each.
- **Build**: damage share and DPS per weapon, passives, free slots and stats.

> **Status:** 0.1.0 has not been run with the real game yet. The class names come from other open-source mods.

Icons, names, evolution recipes (DLC included) and the ground come from the running game. The package carries no game art; the page's frames are original. The mod changes no weapon, stat, drop or save. It adds one camera of its own, on for a single frame when you reach new ground, to photograph it.

## How picks are ranked

Completing an evolution comes first, then its missing piece, then levels toward one. A card that would take the last slot an evolution still needs is marked down, and so is an item that already lies on the stage. Stats only settle ties. The rules are in `page/advice.js`; `node preview/advice.test.js` checks them.

## Build

The "Build Vampire Survivors DS" workflow compiles the mod and attaches the `.ddcompanion` to each run on the `vampire-survivors-ds` branch. Import that file in DroidDeck.

## First launch

Turning it on downloads the BepInEx 6 mod loader. On the first game launch, and again after a game update, BepInEx spends a while reading the game. If something is missing, look at `BepInEx/LogOutput.log` in the game folder: lines from this mod say `VampDeck` and name whatever it could not find.

## Preview

`python3 tools/preview.py packages/vampire-survivors-ds`, then open http://127.0.0.1:8765/. The sample's items, icons and ground are made up.

Port 27424. Credits are in `game/THIRD-PARTY.txt`. MIT licensed. Unofficial fan project; Vampire Survivors belongs to poncle.
