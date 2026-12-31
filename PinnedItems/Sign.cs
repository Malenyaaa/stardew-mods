using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Utilities;
using StardewMods.Common;
using StardewValley;
using StardewValley.BellsAndWhistles;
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

    /// <summary>The space the floor number takes up in the mines, before zoom.</summary>
    private const int FloorNumber = 72;

    /// <summary>The width of the box in the top left corner which shows Qi gems, golden walnuts and the like.</summary>
    private const int CurrencyBox = 52 * 4;

    /// <summary>The box for calico eggs has room for more digits.</summary>
    private const int CalicoEggBox = 57 * 4;

    /// <summary>The height of the title which hangs above the journal.</summary>
    private const int JournalTitle = 72;

    /// <summary>The width of the shopkeeper's portrait and text next to a shop.</summary>
    private const int Shopkeeper = 320;

    private static readonly Rectangle RopeSource = new(96, 0, 3, 18);

    /// <summary>The clock the journal shows next to a quest with a time limit.</summary>
    private static readonly Rectangle ClockSource = new(410, 501, 9, 9);
    private const int ClockGap = 6;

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

    /// <summary>The time left for a quest, shown at the bottom of its sign.</summary>
    public sealed record Timer(Rectangle Bounds, string Text);

    /// <summary>One sign with everything that is needed for the same thing.</summary>
    public sealed record Board(Rectangle Bounds, int RopeTop, List<Entry> Entries, Timer? Timer)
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

    /// <summary>Get the time left for a quest, relative to the top left corner of its sign. Null if there is no limit.</summary>
    private Timer? GetTimer(Pin pin, int y)
    {
        if (GetDaysLeft(FindQuest(pin)) is not { } days)
            return null;
        string text = days == 1 ? T.Get("tooltip.last-day") : T.Get("sign.days", new { days });
        Vector2 size = Game1.smallFont.MeasureString(text);
        int width = ClockSource.Width * Scale + ClockGap + (int)Math.Ceiling(size.X);
        return new Timer(new Rectangle(Border, y, width, Math.Max(ClockSource.Height * Scale, (int)size.Y)), text);
    }

    /// <summary>Get how many days are left for a quest including today, or null if it has no time limit.</summary>
    private static int? GetDaysLeft(IQuest? quest)
    {
        return quest is not null && quest.IsTimedQuest() && quest.GetDaysLeft() > 0 ? quest.GetDaysLeft() : null;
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
        int left = 16 + Math.Max(GetCurrencyWidth(), Config().OffsetX);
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
            Timer? timer = GetTimer(group.First(), height - Border);
            if (timer is not null)
            {
                width = Math.Max(width, timer.Bounds.Right + Border);
                height = timer.Bounds.Bottom + Border;
            }
            // start another row at the edge of the screen
            if (x > left && x + width > maxRight)
            {
                x = left;
                y = rowBottom + Rope;
            }

            var placed = entries.Select(entry => entry with { Bounds = new Rectangle(x + entry.Bounds.X, y + entry.Bounds.Y, entry.Bounds.Width, entry.Bounds.Height) }).ToList();
            if (timer is not null)
                timer = timer with { Bounds = new Rectangle(x + timer.Bounds.X, y + timer.Bounds.Y, timer.Bounds.Width, timer.Bounds.Height) };
            boards.Add(new Board(new Rectangle(x, y, width, height), ceiling, placed, timer));
            x += width + Gap;
            rowBottom = Math.Max(rowBottom, y + height);
        }
        return boards;
    }

    /// <summary>Get the height to hang the signs from, which is below the floor number in the mines and the volcano.</summary>
    private static int GetCeiling()
    {
        bool hasFloorNumber = Game1.currentLocation is MineShaft mine && !mine.isSideBranch() || Game1.currentLocation is VolcanoDungeon { level.Value: > 0 };
        // the number is drawn with the world, so it follows the zoom instead of the UI scale
        return hasFloorNumber ? (int)Math.Ceiling(FloorNumber * Game1.options.zoomLevel / Game1.options.uiScale) : 0;
    }

    /// <summary>Get the width to keep free on the left for what the game shows there: Qi gems, golden walnuts, calico eggs, squid or casino coins.</summary>
    private static int GetCurrencyWidth()
    {
        // these slide in and out, so the signs make room at the same speed
        float width = Game1.specialCurrencyDisplay?.displayedCurrencies.Sum(currency => CurrencyBox * currency.slidePosition) ?? 0;

        int local = Game1.currentLocation switch
        {
            DesertFestival => CalicoEggBox,
            Beach when Game1.IsWinter && Game1.dayOfMonth is 12 or 13 => CurrencyBox,
            Club => 64 + SpriteText.getWidthOfString("     " + Game1.player.clubCoins) + 32,
            _ => 0
        };
        width = Math.Max(width, local);
        return width > 0 ? (int)width + Gap : 0;
    }

    /// <summary>Whether a menu would cover one of the signs. A menu which doesn't tell its size may be anywhere, so it counts too.</summary>
    public static bool IsCovering(IClickableMenu menu, List<Board> boards)
    {
        if (menu.width <= 0 || menu.height <= 0)
            return true;
        int title = menu is QuestLog ? JournalTitle : 0;
        // the shopkeeper stands left of the shop, if there is room
        int side = menu is ShopMenu && Game1.options.showMerchantPortraits && menu.xPositionOnScreen > Shopkeeper ? Shopkeeper : 0;
        var area = new Rectangle(menu.xPositionOnScreen - side, menu.yPositionOnScreen - title, menu.width + side, menu.height + title);
        return boards.Any(board => area.Intersects(board.Bounds));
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
            if (board.Timer is { } timer)
                DrawTimer(b, timer);
        }
    }

    private static void DrawTimer(SpriteBatch b, Timer timer)
    {
        Rectangle bounds = timer.Bounds;
        int clockSize = ClockSource.Height * Scale;
        var clock = new Vector2(bounds.X, bounds.Y + (bounds.Height - clockSize) / 2);
        b.Draw(Game1.mouseCursors, clock, ClockSource, Color.White, 0f, Vector2.Zero, Scale, SpriteEffects.None, 0.9f);
        Utility.drawTextWithShadow(b, timer.Text, Game1.smallFont, new Vector2(bounds.X + clockSize + ClockGap, bounds.Y), Game1.textColor);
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

        // count down what is still missing, until the check mark takes over
        if (pin.Count > 1 && pin.Missing > 0)
        {
            const float digitScale = Scale;
            var digits = new Vector2(Slot - Utility.getWidthOfTinyDigitString(pin.Missing, digitScale) + 2, Slot - 18);
            Utility.drawTinyDigits(pin.Missing, b, position + digits, digitScale, 1f, Color.White);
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

        if (GetDaysLeft(quest) is { } days)
            lines.Add(days == 1 ? T.Get("tooltip.last-day") : T.Get("tooltip.days-left", new { days }));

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
