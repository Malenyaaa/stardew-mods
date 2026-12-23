# Shared Pet Bowl

A [SMAPI](https://smapi.io/) mod for Stardew Valley 1.6.

In the base game every pet needs its own bowl. Pets without one lose friendship every day, and each bowl has to be filled separately. With this mod, **one bowl is enough for all your pets**.

- Fill any bowl, and every pet gets the usual friendship the next morning.
- Pets without their own bowl share one and no longer lose friendship.
- Pets that share a bowl wait next to it instead of on top of each other.
- Click a shared bowl to see the names of all pets that use it.

Extra bowls you already have keep working. You can remove the mod at any time.

![Pets sitting around one shared bowl, with all their names shown above it](docs/in-game.jpg)

## Install

1. Install [SMAPI](https://smapi.io/).
2. Download the latest version from [Nexus Mods](https://www.nexusmods.com/stardewvalley/mods/57580) or [GitHub](https://github.com/Malenyaaa/stardew-mods/releases) and unzip it into your `Mods` folder.
3. Start the game through SMAPI.

## Config

Edit `config.json` (created on first launch) or use [Generic Mod Config Menu](https://www.nexusmods.com/stardewvalley/mods/5098):

| Option | Default | What it does |
|---|---|---|
| `Enabled` | `true` | Turns the mod on or off. |

## Compatibility

- Stardew Valley 1.6+, SMAPI 4.0+
- Multiplayer: the host needs it. Farmhands only need it to see all names on a shared bowl.
- Translations: English, German.

## Building

Needs the .NET 6+ SDK. Build from the repo root, since the mod uses shared code from `Common`.

```
dotnet build SharedPetBowl -c Release
```

## AI disclosure

This mod was written with the help of an AI coding assistant (Claude by Anthropic). It is based on a player request, and I tested it in-game. The AI wrote most of the code and this page, and also ran automated checks in the real game. The screenshots are from the game, with titles added.

## License

MIT
