# Pinned Items

A [SMAPI](https://smapi.io/) mod for Stardew Valley 1.6.

What did the raccoons want again? Pin it, and it hangs on a small wooden sign in the top left corner until you have it.

Every purpose gets **its own sign**: one for the raccoons, one for each recipe, tool upgrade, building, bundle and quest. Hover over an item to see its name, what it is for and how many you have. The number on an item counts down how many you still need, and a green check means you have enough.

![Pinned items on their signs, with the tooltip of a keg recipe](docs/in-game.jpg)

## What you can pin

Point at something and press the **middle mouse button**:

- **Raccoon requests and bundles:** the items they ask for. A normal click works here too.
- **Shops and tool upgrades:** pins what you have to bring, for example 5 iron bars for the Steel Pan, and shows the price. Without a trade it pins the item itself.
- **Buildings:** the materials in the build menu. A normal click works here too.
- **Recipes:** all ingredients at once, for crafting and cooking. Works with [Better Crafting](https://www.nexusmods.com/stardewvalley/mods/11115).
- **Quests and special orders:** in the journal, point at a quest or use the button next to its page. If a quest doesn't need an item, the sign shows its goal instead. If there is a time limit, a clock shows how many days are left.
- **Any other item** in your inventory, a chest or the collections page.

Press the middle mouse button on a sign to unpin something. Finished things come off by themselves: delivered, bought, built, crafted or quest done.

The signs stay behind open menus. They hide during dialogues, while you read a letter, and when a menu would cover them.

Pins are saved per player in the save file.

## Install

1. Install [SMAPI](https://smapi.io/).
2. Download the latest version from [Nexus Mods](https://www.nexusmods.com/stardewvalley/mods/57937) or [GitHub](https://github.com/Malenyaaa/stardew-mods/releases) and unzip it into your `Mods` folder.
3. Start the game through SMAPI.

## Config

Edit `config.json` (created on first launch) or use [Generic Mod Config Menu](https://www.nexusmods.com/stardewvalley/mods/5098):

| Option | Default | What it does |
|---|---|---|
| `PinKey` | `MouseMiddle` | Pins what is under the cursor, or unpins it. |
| `ToggleKey` | none | Hides or shows the signs. |
| `RemoveWhenDone` | `true` | Unpins finished things automatically. |
| `OffsetX`, `OffsetY` | `0` | Move the signs right or down, e.g. to make room for another mod. |

## Compatibility

- Stardew Valley 1.6+, SMAPI 4.0+
- Multiplayer: each player only needs it if they want to use it themselves.
- Translations: English, German.

## Building

Needs the .NET 6+ SDK. Build from the repo root, since the mod uses shared code from `Common`.

```
dotnet build PinnedItems -c Release
```

## AI disclosure

This mod was written with the help of an AI coding assistant (Claude by Anthropic). I came up with the idea and decided how it should look and behave. The AI wrote most of the code and this page, and ran automated checks in the real game. The screenshots are from the game, with a title added to one of them.

## License

MIT
