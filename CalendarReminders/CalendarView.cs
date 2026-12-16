using System;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;

namespace CalendarReminders;

/// <summary>Lets the calendar show other seasons than the current one.</summary>
/// <remarks>
/// The vanilla calendar reads the season, year and day straight from <see cref="Game1"/>. To show another season,
/// those values are swapped for a moment while the calendar is built and drawn, and put back right after.
/// </remarks>
internal static class CalendarView
{
    private sealed class Offset
    {
        public int Seasons;
    }

    private readonly record struct SavedDate(Season Season, int Year, int DayOfMonth);

    private static readonly ConditionalWeakTable<Billboard, Offset> Offsets = new();

    /// <summary>How many seasons the calendar is moved from the current one (negative = past).</summary>
    public static int GetOffset(Billboard menu)
    {
        return Offsets.TryGetValue(menu, out Offset? offset) ? offset.Seasons : 0;
    }

    /// <summary>The smallest offset that is still on or after spring of year 1.</summary>
    public static int MinOffset => -((Game1.year - 1) * 4 + Game1.seasonIndex);

    /// <summary>The season and year shown for an offset.</summary>
    public static (Season Season, int Year) GetSeason(int offset)
    {
        int index = Math.Max(0, (Game1.year - 1) * 4 + Game1.seasonIndex + offset);
        return ((Season)(index % 4), index / 4 + 1);
    }

    /// <summary>The date of a day on the calendar, in the season it shows.</summary>
    public static WorldDate GetDate(Billboard menu, int dayOfMonth)
    {
        var (season, year) = GetSeason(GetOffset(menu));
        return new WorldDate(year, season, dayOfMonth);
    }

    /// <summary>Build a calendar that shows the given season.</summary>
    public static Billboard Create(int offset)
    {
        offset = Math.Max(offset, MinOffset);
        SavedDate? saved = Swap(offset);
        try
        {
            var menu = new Billboard(dailyQuest: false);
            if (offset != 0)
                Offsets.Add(menu, new Offset { Seasons = offset });
            return menu;
        }
        finally
        {
            Restore(saved);
        }
    }

    /*********
    ** Arrows
    *********/
    /// <summary>The arrows sit outside the board at mid height, like the page arrows of other vanilla menus. If the window is too narrow, they move onto the wooden frame.</summary>
    public static Rectangle GetLeftArrow(Billboard menu)
    {
        int x = menu.xPositionOnScreen - 48 - 20;
        if (x < 8)
            x = menu.xPositionOnScreen + 28;
        return new Rectangle(x, menu.yPositionOnScreen + menu.height / 2 - 22, 48, 44);
    }

    public static Rectangle GetRightArrow(Billboard menu)
    {
        int x = menu.xPositionOnScreen + menu.width + 20;
        if (x + 48 > Game1.uiViewport.Width - 8)
            x = menu.xPositionOnScreen + menu.width - 28 - 48;
        return new Rectangle(x, menu.yPositionOnScreen + menu.height / 2 - 22, 48, 44);
    }

    public static bool CanGoBack(Billboard menu) => GetOffset(menu) > MinOffset;

    /// <summary>Handle a click on the arrows. Returns whether the click was used.</summary>
    public static bool TryClickArrow(Billboard menu, int x, int y)
    {
        int step;
        if (CanGoBack(menu) && GetLeftArrow(menu).Contains(x, y))
            step = -1;
        else if (GetRightArrow(menu).Contains(x, y))
            step = 1;
        else
            return false;

        Game1.activeClickableMenu = Create(GetOffset(menu) + step); // plays the calendar's opening sound
        return true;
    }

    public static void DrawArrows(SpriteBatch b, Billboard menu)
    {
        int mouseX = Game1.getMouseX(), mouseY = Game1.getMouseY();

        if (CanGoBack(menu))
            DrawArrow(b, GetLeftArrow(menu), new Rectangle(352, 495, 12, 11), mouseX, mouseY);
        DrawArrow(b, GetRightArrow(menu), new Rectangle(365, 495, 12, 11), mouseX, mouseY);
    }

    private static void DrawArrow(SpriteBatch b, Rectangle bounds, Rectangle source, int mouseX, int mouseY)
    {
        float scale = bounds.Contains(mouseX, mouseY) ? 4.4f : 4f;
        var center = new Vector2(bounds.Center.X, bounds.Center.Y);
        b.Draw(Game1.mouseCursors, center, source, Color.White, 0f, new Vector2(6f, 5.5f), scale, SpriteEffects.None, 1f);
    }

    /*********
    ** Swapping the date
    *********/
    /// <summary>Before the calendar draws itself, show the season it was built for.</summary>
    public static void Before_Draw(Billboard __instance, out object? __state)
    {
        int offset = GetOffset(__instance);
        __state = offset != 0 ? Swap(offset) : null;
    }

    public static Exception? Finally_Draw(object? __state, Exception? __exception)
    {
        Restore(__state as SavedDate?);
        return __exception;
    }

    private static SavedDate? Swap(int offset)
    {
        if (offset == 0)
            return null;

        var saved = new SavedDate(Game1.season, Game1.year, Game1.dayOfMonth);
        var (season, year) = GetSeason(offset);
        Game1.season = season;
        Game1.year = year;
        Game1.dayOfMonth = offset < 0 ? 29 : 0; // past seasons are all greyed out, future ones have no "today"
        return saved;
    }

    private static void Restore(SavedDate? saved)
    {
        if (saved is not { } date)
            return;

        Game1.season = date.Season;
        Game1.year = date.Year;
        Game1.dayOfMonth = date.DayOfMonth;
    }
}
