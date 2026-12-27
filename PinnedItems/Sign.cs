using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Utilities;
using StardewMods.Common;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Menus;
using StardewValley.Quests;

namespace PinnedItems;

/// <summary>Draws the hanging signs with the pins.</summary>
internal sealed class Sign
{
    public const int MaxPins = 15;

    private const int Columns = 3;

    /// <summary>How big a pixel of the game's art is drawn. Most menus use 4, so the signs are a bit smaller. Keep it a whole number, or the pixels get uneven.</summary>
    private const int Scale = 3;

    public const int Slot = 16 * Scale;
    private const int Border = 5 * Scale;
    private const int Rope = 18;
    private const int TextWidth = 200;

    private const int Gap = 8;

    /// <summary>The space to keep free on the right, where the game shows buffs and the time.</summary>
    private const int RightSpace = 620;

    /// <summary>The space the floor number takes up in the mines.</summary>
    private const int FloorNumber = 72;

    private static readonly Rectangle RopeSource = new(96, 0, 3, 18);
    public static readonly Rectangle FrameSource = new(384, 373, 18, 18);

    /// <summary>The game's green check mark, without its outline.</summary>
    private static readonly string[] Check =
    {
        "........1",
        ".......23",
        "......23.",
        ".....23..",
        "21..23...",
        ".3223....",
        "..33....."
    };
    private static readonly Color[] CheckColors = { new(35, 159, 4), new(18, 116, 4), new(15, 91, 3) };

    private readonly ITranslationHelper T;
    private readonly Func<ModConfig> Config;

    public Sign(ITranslationHelper translation, Func<ModConfig> config)
    {
        T = translation;
        Config = config;
    }

    /// <summary>A pin on a sign. A quest without an item has a text instead of a picture.</summary>
    public sealed record Entry(Pin Pin, Rectangle Bounds, string? Text);

    /// <summary>One sign with everything that is needed for the same thing.</summary>
    public sealed record Board(Rectangle Bounds, int RopeTop, List<Entry> Entries)
    {
        public Pin? GetPinAt(Point point)
        {
            return Entries.FirstOrDefault(entry => entry.Bounds.Contains(point))?.Pin;
        }
    }

    /// <summary>Arrange what is on a sign, relative to its top left corner: first the items, then the texts.</summary>
    private List<Entry> GetEntries(IEnumerable<Pin> pins)
    {
        var entries = new List<Entry>();
        var items = pins.Where(pin => pin.ItemId is not null).ToList();
        for (int i = 0; i < items.Count; i++)
            entries.Add(new Entry(items[i], new Rectangle(Border + i % Columns * Slot, Border + i / Columns * Slot, Slot, Slot), null));

        int y = Border + (items.Count + Columns - 1) / Columns * Slot;
        foreach (Pin pin in pins.Where(pin => pin.ItemId is null))
        {
            string text = GetText(pin);
            Vector2 size = Game1.smallFont.MeasureString(text);
            entries.Add(new Entry(pin, new Rectangle(Border, y, (int)size.X, (int)size.Y), text));
            y += (int)size.Y;
        }
        return entries;
    }

    private static string GetText(Pin pin)
    {
        string? text = FindQuest(pin) is { } quest ? GetObjective(quest, pin.Index) : null;
        if (string.IsNullOrWhiteSpace(text))
            text = pin.For;
        else if (pin.Source == PinSource.SpecialOrder && pin.Count > 1)
            text = $"{text.Trim()} {pin.Have}/{pin.Count}";
        return Game1.parseText(text, Game1.smallFont, TextWidth).TrimEnd();
    }

    private static IQuest? FindQuest(Pin pin)
    {
        return pin.Source switch
        {
            PinSource.Quest => PinRules.FindQuest(pin.Key),
            PinSource.SpecialOrder => PinRules.FindOrder(pin.Key),
            _ => null
        };
    }

    /// <summary>Arrange the signs side by side. If there are too many, the rest hangs in another row below.</summary>
    public List<Board> GetBoards(List<Pin> pins)
    {
        var boards = new List<Board>();
        int ceiling = GetCeiling();
        int left = 16 + Config().OffsetX;
        int maxRight = Math.Max(left, Game1.uiViewport.Width - RightSpace);
        int x = left;
        int y = ceiling + Rope + Config().OffsetY;
        int rowBottom = y;

        // things without a purpose share one sign
        foreach (var group in pins.GroupBy(pin => pin.For.Length == 0 ? (PinSource.Item, "") : (pin.Source, pin.Key)))
        {
            var entries = GetEntries(group);
            int width = entries.Max(entry => entry.Bounds.Right) + Border;
            int height = entries.Max(entry => entry.Bounds.Bottom) + Border;
            if (x > left && x + width > maxRight)
            {
                x = left;
                y = rowBottom + Rope;
            }

            var placed = entries.Select(entry => entry with { Bounds = new Rectangle(x + entry.Bounds.X, y + entry.Bounds.Y, entry.Bounds.Width, entry.Bounds.Height) }).ToList();
            boards.Add(new Board(new Rectangle(x, y, width, height), ceiling, placed));
            x += width + Gap;
            rowBottom = Math.Max(rowBottom, y + height);
        }
        return boards;
    }

    private static int GetCeiling()
    {
        return Game1.activeClickableMenu is null && Game1.currentLocation is MineShaft or VolcanoDungeon ? FloorNumber : 0;
    }

    public void Draw(SpriteBatch b, List<Board> boards)
    {
        // the ropes first, so they disappear behind the signs
        const int ropeOffset = 15;
        foreach (Board board in boards)
        {
            DrawRope(b, board.Bounds.X + ropeOffset, board.RopeTop, board.Bounds.Y + 6);
            DrawRope(b, board.Bounds.Right - ropeOffset - RopeSource.Width * Scale, board.RopeTop, board.Bounds.Y + 6);
        }

        foreach (Board board in boards)
        {
            Rectangle bounds = board.Bounds;
            IClickableMenu.drawTextureBox(b, Game1.mouseCursors, FrameSource, bounds.X, bounds.Y, bounds.Width, bounds.Height, Color.White, Scale, drawShadow: false);
            foreach (Entry entry in board.Entries)
            {
                if (entry.Text is null)
                    DrawItem(b, entry.Pin, entry.Bounds.Location.ToVector2());
                else
                    Utility.drawTextWithShadow(b, entry.Text, Game1.smallFont, entry.Bounds.Location.ToVector2(), Game1.textColor);
            }
        }
    }

    private static void DrawRope(SpriteBatch b, int x, int top, int bottom)
    {
        // hang the rope from its lower end, so the knots stay in place
        for (float y = bottom; y > top;)
        {
            int pixels = Math.Min(RopeSource.Height, (int)Math.Ceiling((y - top) / Scale));
            y -= pixels * Scale;
            b.Draw(Game1.mouseCursors2, new Vector2(x, y), new Rectangle(RopeSource.X, RopeSource.Bottom - pixels, RopeSource.Width, pixels), Color.White, 0f, Vector2.Zero, Scale, SpriteEffects.None, 0.8f);
        }
    }

    public static void DrawItem(SpriteBatch b, Pin pin, Vector2 position)
    {
        // the game centers items in a 64 pixel slot, whatever their size
        var offset = new Vector2((64 - Slot) / 2f);
        pin.GetItem()?.drawInMenu(b, position - offset, Slot / 64f, 1f, 0.9f, StackDrawType.HideButShowQuality, Color.White, drawShadow: false);

        if (pin.Count > 1)
        {
            const float digitScale = Scale;
            var digits = new Vector2(Slot - Utility.getWidthOfTinyDigitString(pin.Count, digitScale) + 2, Slot - 18);
            Utility.drawTinyDigits(pin.Count, b, position + digits, digitScale, 1f, Color.White);
        }
        if (pin.IsReady)
            DrawCheck(b, position + new Vector2(Slot - Check[0].Length * Scale, 0));
    }

    private static void DrawCheck(SpriteBatch b, Vector2 position)
    {
        for (int y = 0; y < Check.Length; y++)
        {
            for (int x = 0; x < Check[y].Length; x++)
            {
                if (Check[y][x] != '.')
                    b.Draw(Game1.staminaRect, position + new Vector2(x, y) * Scale, null, CheckColors[Check[y][x] - '1'], 0f, Vector2.Zero, Scale, SpriteEffects.None, 1f);
            }
        }
    }

    /*********
    ** Tooltip
    *********/
    public void DrawTooltip(SpriteBatch b, Pin pin, List<Pin> pins)
    {
        IClickableMenu.drawHoverText(b, GetDescription(pin, pins), Game1.smallFont, boldTitleText: GetTitle(pin));
    }

    private static string GetTitle(Pin pin)
    {
        return pin.Name ?? pin.GetItem()?.DisplayName ?? pin.For;
    }

    private string GetDescription(Pin pin, List<Pin> pins)
    {
        var lines = new List<string>();

        if (pin.For.Length > 0 && pin.For != GetTitle(pin))
            lines.Add(T.Get("tooltip.for", new { name = pin.For }));

        IQuest? quest = FindQuest(pin);
        string? objective = quest is null ? null : GetObjective(quest, pin.Index);
        if (!string.IsNullOrWhiteSpace(objective))
            lines.Add(Game1.parseText(objective, Game1.smallFont, 400).TrimEnd());

        if (pin.Quality > 0)
            lines.Add(T.Get("tooltip.quality." + Math.Min(pin.Quality, 4)));

        // for a recipe show everything it takes, since that is what the player is collecting
        var recipe = pin.Source == PinSource.Recipe ? pins.Where(p => p.Source == PinSource.Recipe && p.Key == pin.Key).ToList() : null;
        if (recipe?.Count > 1)
            lines.AddRange(recipe.Select(p => $"{GetTitle(p)}: {p.Have}/{p.Count}"));
        else if (pin.Count > 0 && !(quest is Quest && pin.ItemId is null && lines.Count > 0)) // these quests count in their own text
            lines.Add(T.Get(pin.ItemId is null || pin.Source is PinSource.Quest or PinSource.SpecialOrder ? "tooltip.progress" : "tooltip.have", new { have = pin.Have, count = pin.Count }));
        else if (pin.ItemId is not null)
            lines.Add(T.Get("tooltip.have-any", new { have = pin.Have }));

        if (pin.Price > 0)
            lines.Add(T.Get("tooltip.price", new { price = Game1.content.LoadString("Strings\\StringsFromCSFiles:LoadGameMenu.cs.11020", Utility.getNumberWithCommas(pin.Price)) }));

        if (quest is not null && quest.IsTimedQuest() && quest.GetDaysLeft() > 0)
            lines.Add(quest.GetDaysLeft() == 1 ? T.Get("tooltip.last-day") : T.Get("tooltip.days-left", new { days = quest.GetDaysLeft() }));

        if (Config().PinKey.IsBound)
            lines.Add("\n" + T.Get("tooltip.remove", new { key = DescribeKey(Config().PinKey) }));
        return string.Join("\n", lines);
    }

    private static string? GetObjective(IQuest quest, int index)
    {
        try
        {
            var objectives = quest.GetObjectiveDescriptions();
            return index < objectives.Count ? objectives[index] : objectives.FirstOrDefault();
        }
        catch (Exception)
        {
            // a quest from another mod with a broken text: show the rest without it
            return null;
        }
    }

    private string DescribeKey(KeybindList keys)
    {
        return KeyNames.Describe(keys).Replace("MouseMiddle", T.Get("key.middle-click"));
    }
}
