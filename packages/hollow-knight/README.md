# Hollow Knight Map, Charms and Cheats for DroidDeck

A bottom-screen companion for Hollow Knight, built on [DroidDeck-Companion-Template](https://github.com/Droid-Deck/DroidDeck-Companion-Template). It is the sister of the Silksong companion, with the same screens and controls.

- **Always there**: masks, lifeblood, soul and soul vessels, geo and essence.
- **Map**: the parts you have mapped, drawn with the game's own art. Drag, pinch, follow the Knight, place and remove markers. As in the game, you only see yourself with Wayward Compass equipped.
- **Charms**: what you wear, your notches, and every charm you own. Equip and remove them while resting on a bench; overcharming works as in the game.
- **Inventory**: belongings, abilities, spells and nail arts, with their descriptions.
- **Progress**: Hollow Knight has no task list, so this shows what there is to finish: dreamers, grubs, essence, mask shards, vessel fragments, charms, maps, trials and pantheons. Each appears only once you have come across it.
- **Journal**: every creature you have recorded, with the hunter's notes.
- **Cheats**: infinite health, infinite soul (so Focus always heals), free notches, endless jumps, change charms anywhere, always show yourself on the map, 2/5/10 times damage, and buttons to heal, fill soul or add geo and essence.

> **Status:** version 0.1.0 is compiled against Hollow Knight 1.5.12620's classes, and the page is tested in a desktop browser with made-up data. It has not been run with the game yet.

Cheats start off and stay as you leave them (`BepInEx/config/retrocorner.naildeck.cfg`). Geo, essence, charms and markers become part of your save when the game saves, so copy your save first if you want to be able to go back.

## Install

Import `hollow-knight-0.1.0.ddcompanion` in DroidDeck and turn it on for Hollow Knight, version 1.5.12620 (the current one on Steam). It downloads BepInEx 5 into the game folder.

If something is missing, look at `BepInEx/LogOutput.log` in the game folder: lines from this mod say `NailDeck`.

## Build

The "Build Hollow Knight" workflow compiles the mod and attaches the `.ddcompanion`. Or, with the .NET 8 SDK:

```
python3 mod/fetch_loader.py
dotnet build mod/NailDeck/NailDeck.csproj -c Release -o out
mkdir -p packages/hollow-knight/game/BepInEx/plugins/NailDeck && cp out/NailDeck.dll packages/hollow-knight/game/BepInEx/plugins/NailDeck/
python3 tools/pack.py packages/hollow-knight
```

## Preview

`python3 tools/preview.py packages/hollow-knight`, then open http://127.0.0.1:8765/. `preview/make_sample.py` rewrites the sample, which has only drawn placeholders.

## Credits

The screens follow SilksongAndroid by jakobkhansen and contributors (MIT, see `licenses/`). The mod loader is BepInEx (LGPL-2.1), downloaded from its own release page. No game art is in this package: pictures are copied from your running game. Port 27441. MIT licensed.
