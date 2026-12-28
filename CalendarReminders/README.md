# Calendar Reminders

Write your own reminders on the calendar. Click a day, type what you want to remember, pick how often it repeats, done. When that day starts, the game reminds you after you wake up.

## How to use

- Open the calendar (next to Pierre's shop, or any calendar in your house) and **click a day**.
- Type your reminder and press Enter or OK. OK always closes the window; with text in the box it saves the reminder first.
- **Repeat:** once, every week, every season, every year or every N days. Use the arrows to switch; for "every N days" set the number with minus and plus.
- **Edit:** click a reminder in the list to change its text or repeat, then press Enter or OK. Click it again to cancel. If you change how often it repeats, the new repeat counts from the day you clicked on the calendar.
- In the text box, move the caret with the **left and right arrow keys** (Ctrl jumps by word), Home and End, or click into the text.
- Click the red X next to a reminder to delete it. For a repeating reminder this deletes all its repeats.
- Use the **arrows next to the season** to flip to other seasons and years, so you can plan ahead (or look back). Festivals, birthdays and your reminders show up there too.
- Days with a reminder get a small journal icon, and the reminders show up in the day's tooltip.

Reminders are saved per player in the save file, so in multiplayer everyone has their own.

## Config

With [Generic Mod Config Menu](https://www.nexusmods.com/stardewvalley/mods/5098) you can change these in-game, or edit `config.json`:

| Option | Default | What it does |
|---|---|---|
| `ShowAsDialogue` | `true` | Show the morning reminder as a dialogue box. Off: a short message in the corner instead. |
| `ShowCalendarIcon` | `true` | Mark days with reminders on the calendar. |

Console command `calendar_reminders` lists all your reminders.

## Compatibility

Stardew Valley 1.6 with SMAPI 4. Works in multiplayer and split-screen.
