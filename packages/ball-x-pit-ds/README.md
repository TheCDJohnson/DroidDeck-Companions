# Ball x Pit DS

A bottom-screen companion for BALL x PIT, built on [DroidDeck-Companion-Template](https://github.com/Droid-Deck/DroidDeck-Companion-Template).

- **Run**: health, XP, level, time, kills, gold and ball DPS; what you have equipped; evolutions you can make now, after a level-up, or after one more pickup.
- **Evolutions**: every recipe in tiers 1 to 3. Expansion recipes sit on a crimson strip, items you hold a gold border, and results you have never made a gold corner.
- **Unlocks**: balls, evolutions, characters and passives, with counts and a "Missing only" switch.

Tap any icon for what it is made from and what it evolves into. Names, recipes and icons are read from the running game, so nothing here lists them by hand and the package carries no game art.

> **Status:** tested with the real game on an AYN Thor. 0.1.2 adds a fix for a freeze on the first launch, taken from Megabonk DS.

<img src="../../screenshots/ball-x-pit-ds.png" width="480" alt="Ball x Pit on the top screen, the Run page with evolutions ready to make on the bottom">

On an AYN Thor: Ball x Pit above, the companion's Run page below.

## Build

The "Build Ball x Pit DS" workflow compiles the mod and attaches the `.ddcompanion` to each run on the `ball-x-pit-ds` branch. Or, with the .NET 8 SDK:

```
python3 mod/fetch_loader.py
dotnet build mod/PitDeck/PitDeck.csproj -c Release -o out
cp out/PitDeck.dll packages/ball-x-pit-ds/game/BepInEx/plugins/PitDeck/
dotnet build mod/PitBoot/PitBoot.csproj -c Release -o out-boot
mkdir -p packages/ball-x-pit-ds/game/BepInEx/core && cp out-boot/PitBoot.dll packages/ball-x-pit-ds/game/BepInEx/core/
python3 tools/pack.py packages/ball-x-pit-ds
```

Then import `dist/ball-x-pit-ds-0.1.4.ddcompanion` in DroidDeck, or use `droiddeckctl companion push`.

## First launch

Turning it on downloads the BepInEx 6 mod loader (34 MB). On the first game launch, and again after a game update, BepInEx spends a while reading the game before it starts. The package's `BepInEx.cfg` skips the heaviest parts of that (rebuilding unused Unity functions, scanning the game binary) and `companion.json` sets cautious emulator and .NET options, because the full setup crashed on a handheld. Mods that need those Unity functions may not work next to this package. BepInEx is started through `PitBoot.dll`, which makes it write its files on one thread; with several, the first launch can freeze at "Writing assemblies...".

If the page stays on "Waiting", look at `BepInEx/LogOutput.log` in the game folder; lines from this mod say `PitDeck`, and it names any game class or field it could not find.

Turning the package off removes the files it installed. BepInEx's generated `pitdeck` and `cache` folders stay behind, unused.

## Preview

`python3 tools/preview.py packages/ball-x-pit-ds`, then open http://127.0.0.1:8765/. `preview/make_sample.py` rewrites the sample; its icons are drawn placeholders.

## Layout

| | |
| --- | --- |
| `packages/ball-x-pit-ds/` | The package: manifest, page, files for the game folder |
| `art/` | Scripts that draw the page's pixel font and frames, original work in the style of the game's menus |
| `mod/PitDeck/` | The BepInEx 6 plugin. It reads game classes by name, so it builds without game files |
| `mod/PitBoot/` | Starts BepInEx with its parallel work held to one thread; `mod/BootCheck/` tests that during the build |
| `mod/stubs/` | Compile-time stand-ins for a few Unity calls. Pass `-p:GameDir=...` to build against the real ones |

Port 27420. Credits are in `packages/ball-x-pit-ds/game/THIRD-PARTY.txt`. MIT licensed.
