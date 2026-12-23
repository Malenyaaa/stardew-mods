# Buy Missing Materials

A [SMAPI](https://smapi.io/) mod for Stardew Valley 1.6.

Missing 50 wood for your new coop? With this mod you can still order it and **pay for the materials you don't have**. Materials you do have are used first.

The build menu shows the extra cost next to the building time. Hover over it or the build button to see what is missing and what it costs.

Wood, stone and other materials cost what Robin or Clint charge in their shops, so they get more expensive after year 1. Materials neither of them sells (like hardwood) cost 5 times their sell price.

It works for new buildings and building upgrades from Robin's build menu. House upgrades and community upgrades are not included.

![Robin's build menu with the extra cost for missing wood](docs/in-game.jpg)

## Install

1. Install [SMAPI](https://smapi.io/).
2. Download the latest version from [Nexus Mods](https://www.nexusmods.com/stardewvalley/mods/57581) or [GitHub](https://github.com/Malenyaaa/stardew-mods/releases) and unzip it into your `Mods` folder.
3. Start the game through SMAPI.

## Config

Edit `config.json` (created on first launch) or use [Generic Mod Config Menu](https://www.nexusmods.com/stardewvalley/mods/5098):

| Option | Default | What it does |
|---|---|---|
| `Enabled` | `true` | Turns the mod on or off. |
| `PriceMultiplier` | `1.0` | Multiplies the price of the missing materials. |
| `AllBuilders` | `false` | Also allow it for other builders, like the Wizard. |

## Compatibility

- Stardew Valley 1.6+, SMAPI 4.0+
- Multiplayer: each player only needs it if they want to use it themselves.
- Translations: English, German.

## Building

Needs the .NET 6+ SDK. Build from the repo root, since the mod uses shared code from `Common`.

```
dotnet build BuyMissingMaterials -c Release
```

## AI disclosure

This mod was written with the help of an AI coding assistant (Claude by Anthropic). It is based on a player request, and I tested it in-game. The AI wrote most of the code and this page, and also ran automated checks in the real game. The screenshots are from the game, with titles added.

## License

MIT
