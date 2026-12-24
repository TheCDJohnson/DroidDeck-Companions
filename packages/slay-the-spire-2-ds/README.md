# Slay the Spire 2 DS

A bottom-screen companion for Slay the Spire 2, built on [DroidDeck-Companion-Template](https://github.com/Droid-Deck/DroidDeck-Companion-Template).

- **Battle**: your hand, energy, health and block, how much HP the coming attacks will cost, and what every status effect and enemy intent on screen means. Tap a pile for its cards; the draw pile shows the chance to see each card in the next five, never the order.
- **Map**: the act's map with a suggested route, and why. Low health looks for a rest site, gold looks for a shop, good health goes after elites and treasure. Choose Balanced, Safe or Greedy, compare the next rooms, or tap a room to route through it.
- **Deck** and **Relics**: every card, relic and potion with its text.

It opens the battle page when a fight starts, your deck while you choose a card reward, and the map every time you open it in the game.

> **Status:** not yet tested with the real game. The mod compiles and the page works with sample data.

Pictures, map, font, names and texts are copied from the running game. The package carries no game art. The mod only reads: it plays no card, picks no room and changes no save.

## Before you start

- The first time, the game asks before it loads mods. Allow them.
- The game may keep a separate save profile for modded play, so your usual unlocks may not be there at first. Your normal saves are not touched by this mod.

## How the route is chosen

`page/route.js` scores the ways up the map by expected rewards, expected damage and what your gold can buy, and penalises arriving at a fight with low health. It starts from typical damage per room and adjusts to what fights have cost in this run. It does not know your deck, your relics or what is behind a "?" room, so treat it as advice.

## Build

The "Build Slay the Spire 2 DS" workflow compiles the mod and attaches the `.ddcompanion` to each run on the `slay-the-spire-2-ds` branch. Or, with the .NET 9 SDK:

```
dotnet build mod/SpireDeck/SpireDeck.csproj -c Release -o out
cp out/SpireDeck.dll packages/slay-the-spire-2-ds/game/mods/SpireDeck/
python3 tools/pack.py packages/slay-the-spire-2-ds
```

No game files are needed: the mod finds the game's classes by name while it runs. If a game update moves one, that part of the page goes empty and the game's log (`godot.log`) has a line starting with `[SpireDeck]` that names it.

## Preview

`python3 tools/preview.py packages/slay-the-spire-2-ds`, then open http://127.0.0.1:8765/. `preview/make_sample.py` rewrites the sample, whose cards, enemies and icons are made up. `node preview/route.test.js` checks the route planner.

Port 27431. MIT licensed. Class and member names were learned from the open-source mods [STS2MCP](https://github.com/Gennadiyev/STS2MCP), [BaseLib-StS2](https://github.com/Alchyr/BaseLib-StS2) and [STS2-Cli-Mod](https://github.com/longkerdandy/STS2-Cli-Mod). Unofficial fan project; Slay the Spire 2 belongs to Mega Crit.
