# Special Order Gifts

A small [SMAPI](https://smapi.io/) mod for Stardew Valley 1.6.

Some Special Orders on the board in town give more than money: a crafting recipe like the Geode Crusher or Bone Mill, or an item like a Deluxe Fish Tank. The board doesn't tell you, because these rewards come later as a letter. With this mod, **a small gift shows on the board for every order that rewards an item or recipe**. It doesn't spoil what's inside unless you want it to (see Config).

- The gift sits where the board shows item rewards, at the right end of the "days left" row.
- It's faded if you already got that reward or already know the recipe. Then the tooltip always names it, since there's nothing left to spoil.
- With `ShowWhatItIs` on, hovering the gift names the item or recipe. If the letter picks one of several items at random, it lists all of them.

The mod reads the rewards from the game data, so orders added by other mods get a gift too if their reward letter contains an item or recipe.

## Install

1. Install [SMAPI](https://smapi.io/).
2. Download the latest version from [Nexus Mods](https://www.nexusmods.com/stardewvalley/mods/56200) or [GitHub](https://github.com/Malenyaaa/stardew-mods/releases) and unzip it into your `Mods` folder.
3. Start the game through SMAPI.

## Config

Edit `config.json` (created on first launch) or use [Generic Mod Config Menu](https://www.nexusmods.com/stardewvalley/mods/5098):

| Option | Default | What it does |
|---|---|---|
| `ShowWhatItIs` | `false` | Hovering the gift names the item or recipe. When off, it only says that the order gives one, unless you already have it. |

## Compatibility

- Stardew Valley 1.6+, SMAPI 4.0+
- Only changes what you see on the board, so it's safe to add or remove at any time. Works in multiplayer and split-screen; each player only needs it if they want the gifts.
- Translations: English, German.

## Building

Needs the .NET 6+ SDK. Build from the repo root, since the mod uses shared code from `Common`. The build uses [Pathoschild.Stardew.ModBuildConfig](https://www.nuget.org/packages/Pathoschild.Stardew.ModBuildConfig), which finds the game folder automatically (or set the `GamePath` environment variable).

```
dotnet build SpecialOrderGifts -c Release
```

## AI disclosure

This mod was written with the help of an AI coding assistant (Claude by Anthropic). I came up with the idea, decided how it should behave, tested it in-game and reviewed the result. The AI wrote most of the code.

## License

MIT
