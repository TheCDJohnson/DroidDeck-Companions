# Megabonk Map and Damage for DroidDeck

A bottom-screen companion for Megabonk, built on [DroidDeck-Companion-Template](https://github.com/Droid-Deck/DroidDeck-Companion-Template).

- **Map**: the game's own map of the whole stage. Drag, pinch, follow yourself or see all of it. Tap a marker for the way there, tap open ground to drop a pin, and choose what is shown under "Key".
- **Damage**: average DPS over the last 60 seconds, a bar for each of those seconds, and how much each weapon and item adds. Paused time and upgrade screens do not count.
- **Character**: portrait, passive, stats, weapons, tomes and items. Tap one for its description.

The map, icons, names and descriptions are copied from the running game. No game art is in this repository; the lettering and frames are original work in the style of the game's menus.

> **Status:** the page is tested in a desktop browser with made-up data. The mod has not been run with the game yet.

The mod changes no stat, enemy, score or save. For a few frames per stage it hides the game's map icons while it copies the map. It is still a mod: turn off **Upload score to Leaderboards** in the game's settings before playing with it.

## Build

The "Build Megabonk" workflow compiles the mod and attaches the `.ddcompanion` to each run on the `megabonk` branch. Or, with the .NET 8 SDK:

```
python3 mod/fetch_loader.py
dotnet build mod/BonkDeck/BonkDeck.csproj -c Release -o out
cp out/BonkDeck.dll packages/megabonk/game/BepInEx/plugins/BonkDeck/
dotnet build mod/BonkBoot/BonkBoot.csproj -c Release -o out-boot
mkdir -p packages/megabonk/game/BepInEx/core && cp out-boot/BonkBoot.dll packages/megabonk/game/BepInEx/core/
python3 tools/pack.py packages/megabonk
```

Then import `dist/megabonk-0.1.1.ddcompanion` in DroidDeck, or use `droiddeckctl companion push`.

## First launch

Turning it on downloads the BepInEx 6 mod loader. On the first game launch, and again after a game update, BepInEx spends a while reading the game before it starts. The package uses the same light loader setup as the Ball x Pit companion; other Megabonk mods may not work next to it.

BepInEx is started through `BonkBoot.dll`, which makes it write its files on one thread. With several, the first launch froze at "Writing assemblies..." on a handheld.

If something is missing, look at `BepInEx/LogOutput.log` in the game folder. Lines from this mod say `BonkDeck` and name any game class, field or Unity function it could not find.

## Preview

`python3 tools/preview.py packages/megabonk`, then open http://127.0.0.1:8765/. `preview/make_sample.py` rewrites the sample; its map and icons are drawn placeholders.

Port 27421. Credits are in `game/THIRD-PARTY.txt`. MIT licensed.
