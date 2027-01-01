# Silksong DS

A bottom-screen companion for Hollow Knight: Silksong, built on [DroidDeck-Companion-Template](https://github.com/Droid-Deck/DroidDeck-Companion-Template). It brings the bottom screen of [SilksongAndroid](https://github.com/jakobkhansen/SilksongAndroid) to the Steam game in DroidDeck, and adds cheats.

- **Always there**: masks, silk, rosaries and shell shards.
- **Map**: the parts you have mapped, drawn with the game's own art. Drag, pinch, follow Hornet, place and remove markers. As in the game, you only see yourself with the Compass equipped.
- **Crest**: your crest with its slots, all tools and silk skills. Change crest and tools, or open a locked slot, while resting on a bench.
- **Inventory**: belongings, abilities and upgrades, with their descriptions. Use an item with a tap.
- **Tasks** and **Journal**: open and finished wishes with their progress, and every creature you have recorded.
- **Cheats**: infinite health, infinite silk (so Bind always heals), infinite tools, endless jumps, change gear anywhere, always show yourself on the map, 2/5/10 times damage, and buttons to heal, fill silk or add rosaries and shards.

> **Status:** tested with the real game on an AYN Thor (version 0.1.0). 0.1.1 only changes the name and ID.

<img src="../../screenshots/silksong-ds.png" width="480" alt="Silksong on the top screen, the live map on the bottom">

On an AYN Thor: Silksong above, the companion's map below.

Cheats start off and stay as you leave them (`BepInEx/config/retrocorner.needledeck.cfg`). Rosaries, shards, gear, markers and opened slots become part of your save when the game saves, so copy your save first if you want to be able to go back.

## Install

Import `silksong-ds-0.1.1.ddcompanion` in DroidDeck and turn it on for Silksong. It downloads BepInEx 5 (the Silksong modders' pack) into the game folder.

If something is missing, look at `BepInEx/LogOutput.log` in the game folder: lines from this mod say `NeedleDeck`.

## Build

The "Build Silksong DS" workflow compiles the mod and attaches the `.ddcompanion`. Or, with the .NET 8 SDK:

```
python3 mod/fetch_loader.py
dotnet build mod/NeedleDeck/NeedleDeck.csproj -c Release -o out
mkdir -p packages/silksong-ds/game/BepInEx/plugins/NeedleDeck && cp out/NeedleDeck.dll packages/silksong-ds/game/BepInEx/plugins/NeedleDeck/
python3 tools/pack.py packages/silksong-ds
```

## Preview

`python3 tools/preview.py packages/silksong-ds`, then open http://127.0.0.1:8765/. `preview/make_sample.py` rewrites the sample, which has only drawn placeholders.

## Credits

How to read the game's lists, open its map and change gear safely was learned from SilksongAndroid by jakobkhansen and contributors (MIT, see `licenses/`). No game art is in this package: pictures are copied from your running game. Port 27431. MIT licensed.
