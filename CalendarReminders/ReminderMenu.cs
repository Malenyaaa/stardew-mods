using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.Menus;

namespace CalendarReminders;

/// <summary>Lists the reminders of one calendar day and lets the player add, edit or delete them.</summary>
internal sealed class ReminderMenu : IClickableMenu
{
    private const int MenuWidth = 760;
    private const int Pad = 44;
    private const int RowHeight = 52;
    private const int MaxRows = 7;

    /// <summary>Where the reminder list starts, below the top border.</summary>
    private const int Top = 48;

    /// <summary>Space for the separator between the list and the new-reminder row.</summary>
    private const int PartitionSpace = 72;

    private readonly ITranslationHelper T;
    private readonly IClickableMenu? Parent;
    private readonly WorldDate Date;
    private readonly int TotalDays;
    private readonly bool IsPast;

    private List<Reminder> Reminders = new();
    private readonly List<ClickableTextureComponent> DeleteButtons = new();

    /// <summary>The reminder being edited, or null when writing a new one.</summary>
    private Reminder? Editing;

    /// <summary>What was typed for a new reminder before an edit was started, to restore it when the edit is cancelled.</summary>
    private (string Text, Repeat Repeat, int Interval) Draft = ("", Repeat.Once, 2);

    private int HoveredRow = -1;

    private readonly CaretTextBox Input;
    private ClickableTextureComponent AddButton = null!;
    private ClickableTextureComponent RepeatLeft = null!;
    private ClickableTextureComponent RepeatRight = null!;
    private Repeat RepeatChoice = Repeat.Once;
    private Rectangle RepeatLabelBounds;
    private ClickableTextureComponent IntervalMinus = null!;
    private ClickableTextureComponent IntervalPlus = null!;
    private int IntervalChoice = 2;

    private const int MaxInterval = 99;

    private string HoverText = "";

    private static readonly HarmonyLib.AccessTools.FieldRef<Billboard, string> BillboardHoverText = HarmonyLib.AccessTools.FieldRefAccess<Billboard, string>("hoverText");

    public ReminderMenu(ITranslationHelper translation, IClickableMenu? parent, WorldDate date)
    {
        T = translation;
        Parent = parent;
        Date = date;
        TotalDays = date.TotalDays;
        IsPast = TotalDays < Game1.Date.TotalDays;

        Input = new CaretTextBox(Game1.content.Load<Texture2D>("LooseSprites\\textBox"), Game1.smallFont, Game1.textColor)
        {
            Height = 48,
            textLimit = 80
        };
        Input.OnEnterPressed += _ => Confirm();
        Game1.keyboardDispatcher.Subscriber = Input;
        Input.Selected = true;

        Reload();
    }

    /*********
    ** Layout
    *********/
    private void Reload()
    {
        Reminders = ReminderStore.GetDueOn(TotalDays);
        Layout();
    }

    private void Layout()
    {
        int rows = Math.Clamp(Reminders.Count, 1, MaxRows);
        width = MenuWidth;
        height = Top + rows * RowHeight + PartitionSpace + 64 + 72 + 32;
        xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - height) / 2 + 32; // room for the title scroll
        initializeUpperRightCloseButton();

        int x = xPositionOnScreen + Pad;
        int right = xPositionOnScreen + width - Pad;

        DeleteButtons.Clear();
        for (int i = 0; i < Reminders.Count && i < MaxRows; i++)
        {
            int y = yPositionOnScreen + Top + i * RowHeight;
            DeleteButtons.Add(new ClickableTextureComponent(Reminders[i].Id, new Rectangle(right - 36, y + 6, 36, 36), null, null, Game1.mouseCursors, new Rectangle(337, 494, 12, 12), 3f));
        }

        int inputY = yPositionOnScreen + Top + rows * RowHeight + PartitionSpace;
        Input.X = x;
        Input.Y = inputY + 8;
        Input.Width = right - x - 80;
        AddButton = new ClickableTextureComponent(new Rectangle(right - 64, inputY, 64, 64), Game1.mouseCursors, Game1.getSourceRectForStandardTileSheet(Game1.mouseCursors, 46), 1f);

        int repeatY = inputY + 72;
        int labelX = x + (int)Game1.smallFont.MeasureString(T.Get("menu.repeat")).X + 24;
        RepeatLeft = new ClickableTextureComponent(new Rectangle(labelX, repeatY + 8, 48, 44), Game1.mouseCursors, new Rectangle(352, 495, 12, 11), 4f);
        int labelWidth = 0;
        foreach (Repeat r in Enum.GetValues<Repeat>())
            labelWidth = Math.Max(labelWidth, (int)Game1.smallFont.MeasureString(RepeatName(r, 88)).X);
        RepeatLabelBounds = new Rectangle(labelX + 60, repeatY, labelWidth + 24, 60);
        RepeatRight = new ClickableTextureComponent(new Rectangle(RepeatLabelBounds.Right + 12, repeatY + 8, 48, 44), Game1.mouseCursors, new Rectangle(365, 495, 12, 11), 4f);

        // minus and plus for "every N days", like the vanilla options menu
        IntervalMinus = new ClickableTextureComponent(new Rectangle(RepeatRight.bounds.Right + 28, repeatY + 14, 28, 32), Game1.mouseCursors, OptionsPlusMinus.minusButtonSource, 4f);
        IntervalPlus = new ClickableTextureComponent(new Rectangle(IntervalMinus.bounds.Right + 12, repeatY + 14, 28, 32), Game1.mouseCursors, OptionsPlusMinus.plusButtonSource, 4f);
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
    {
        base.gameWindowSizeChanged(oldBounds, newBounds);
        Layout();
    }

    /// <summary>The clickable area of a reminder in the list, without its delete button.</summary>
    private Rectangle RowBounds(int row)
    {
        return new Rectangle(xPositionOnScreen + Pad - 12, yPositionOnScreen + Top + row * RowHeight, width - Pad * 2 - 36, RowHeight - 4);
    }

    private string RepeatName(Repeat repeat, int interval)
    {
        if (repeat != Repeat.EveryNDays)
            return T.Get($"repeat.{repeat}");
        return interval <= 1 ? T.Get("repeat.EveryDay") : T.Get("repeat.EveryNDays", new { count = interval });
    }

    private void ChangeInterval(int step)
    {
        int value = Math.Clamp(IntervalChoice + step, 1, MaxInterval);
        if (value == IntervalChoice)
            return;
        IntervalChoice = value;
        Game1.playSound("drumkit6");
    }

    /*********
    ** Actions
    *********/
    /// <summary>OK button and Enter: save what was typed (if anything) and close the window.</summary>
    private void Confirm()
    {
        string text = Input.Text.Trim();
        if (text.Length == 0)
        {
            exitThisMenu();
            return;
        }
        if (IsBlockedPastDay)
        {
            Game1.playSound("cancel");
            return;
        }

        int interval = RepeatChoice == Repeat.EveryNDays ? IntervalChoice : 0;
        if (Editing is null)
            ReminderStore.Add(new Reminder { Text = text, Repeat = RepeatChoice, Interval = interval, StartDay = TotalDays });
        else
        {
            // a new repeat counts from the clicked day; otherwise keep the start, so earlier repeats stay
            bool sameRepeat = Editing.Repeat == RepeatChoice && (RepeatChoice != Repeat.EveryNDays || Editing.Interval == interval);
            ReminderStore.Replace(new Reminder { Id = Editing.Id, Text = text, Repeat = RepeatChoice, Interval = interval, StartDay = sameRepeat ? Editing.StartDay : TotalDays });
        }
        Game1.playSound("newRecipe");
        exitThisMenu(playSound: false);
    }

    /// <summary>Whether saving would put a one-time reminder on a day that is already over. Fixing the text of an old one is fine.</summary>
    private bool IsBlockedPastDay => IsPast && RepeatChoice == Repeat.Once && Editing?.Repeat != Repeat.Once;

    private void StartEdit(Reminder reminder)
    {
        if (Editing is null)
            Draft = (Input.Text, RepeatChoice, IntervalChoice);
        Editing = reminder;
        FillIn(reminder.Text, reminder.Repeat, reminder.Repeat == Repeat.EveryNDays ? Math.Clamp(reminder.Interval, 1, MaxInterval) : 2);
        Game1.playSound("smallSelect");
    }

    private void CancelEdit()
    {
        Editing = null;
        FillIn(Draft.Text, Draft.Repeat, Draft.Interval);
    }

    private void FillIn(string text, Repeat repeat, int interval)
    {
        Input.SetText(text);
        RepeatChoice = repeat;
        IntervalChoice = interval;
        Input.Selected = true;
    }

    private void CycleRepeat(int step)
    {
        var values = Enum.GetValues<Repeat>();
        int index = (Array.IndexOf(values, RepeatChoice) + step + values.Length) % values.Length;
        RepeatChoice = values[index];
        Game1.playSound("shwip");
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        base.receiveLeftClick(x, y, playSound);
        if (Game1.activeClickableMenu != this)
            return;

        Input.Update();
        if (Input.Selected)
        {
            Input.MoveCaretTo(x);
            return;
        }

        foreach (var button in DeleteButtons)
        {
            if (button.containsPoint(x, y))
            {
                ReminderStore.Remove(button.name);
                if (Editing?.Id == button.name)
                    CancelEdit();
                Game1.playSound("trashcan");
                Reload();
                return;
            }
        }

        for (int i = 0; i < DeleteButtons.Count; i++)
        {
            if (!RowBounds(i).Contains(x, y))
                continue;
            if (Editing?.Id == Reminders[i].Id)
            {
                CancelEdit();
                Game1.playSound("bigDeSelect");
            }
            else
                StartEdit(Reminders[i]);
            return;
        }

        if (AddButton.containsPoint(x, y))
            Confirm();
        else if (RepeatLeft.containsPoint(x, y))
            CycleRepeat(-1);
        else if (RepeatRight.containsPoint(x, y) || RepeatLabelBounds.Contains(x, y))
            CycleRepeat(1);
        else if (RepeatChoice == Repeat.EveryNDays && IntervalMinus.containsPoint(x, y))
            ChangeInterval(-1);
        else if (RepeatChoice == Repeat.EveryNDays && IntervalPlus.containsPoint(x, y))
            ChangeInterval(1);
    }

    public override void receiveRightClick(int x, int y, bool playSound = true)
    {
    }

    public override void receiveKeyPress(Keys key)
    {
        if (key == Keys.Escape)
        {
            exitThisMenu();
            return;
        }

        // don't close the menu when typing the letter of the menu key
        if (!Input.Selected)
            base.receiveKeyPress(key);
    }

    public override void update(GameTime time)
    {
        base.update(time);
        Input.UpdateKeys();
    }

    public override void performHoverAction(int x, int y)
    {
        base.performHoverAction(x, y);
        HoverText = "";
        HoveredRow = -1;
        for (int i = 0; i < DeleteButtons.Count; i++)
        {
            var button = DeleteButtons[i];
            button.tryHover(x, y, 0.4f);
            if (button.containsPoint(x, y))
                HoverText = Reminders[i].Repeat == Repeat.Once ? T.Get("menu.delete") : T.Get("menu.delete-all");
            else if (RowBounds(i).Contains(x, y))
            {
                HoveredRow = i;
                HoverText = Editing?.Id == Reminders[i].Id ? T.Get("menu.cancel-edit") : T.Get("menu.edit");
            }
        }
        AddButton.tryHover(x, y);
        RepeatLeft.tryHover(x, y);
        RepeatRight.tryHover(x, y);
        if (AddButton.containsPoint(x, y))
            HoverText = Input.Text.Trim().Length == 0 ? T.Get("menu.close") : T.Get(Editing is null ? "menu.add" : "menu.save");
    }

    protected override void cleanupBeforeExit()
    {
        base.cleanupBeforeExit();
        if (Game1.keyboardDispatcher.Subscriber == Input)
            Game1.keyboardDispatcher.Subscriber = null;
        Input.Selected = false;

        // go back to the calendar
        if (Parent is not null)
            exitFunction = () => Game1.activeClickableMenu = Parent;
    }

    /*********
    ** Drawing
    *********/
    public override void draw(SpriteBatch b)
    {
        // keep the calendar visible behind the window
        if (Parent is Billboard calendar)
        {
            BillboardHoverText(calendar) = "";
            calendar.draw(b);
            ModEntry.DrawDayMarks(b, calendar);
            b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.35f);
        }
        else if (!Game1.options.showClearBackgrounds)
            b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.6f);

        drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);

        int x = xPositionOnScreen + Pad;
        int right = xPositionOnScreen + width - Pad;

        // date on a scroll, like other vanilla menus
        SpriteText.drawStringWithScrollCenteredAt(b, Date.Localize(), xPositionOnScreen + width / 2, yPositionOnScreen - 64);

        // reminders
        if (Reminders.Count == 0)
        {
            string empty = T.Get("menu.empty");
            float emptyWidth = Game1.smallFont.MeasureString(empty).X;
            b.DrawString(Game1.smallFont, empty, new Vector2(xPositionOnScreen + (width - emptyWidth) / 2, yPositionOnScreen + Top + 12), Game1.textColor * 0.55f);
        }
        for (int i = 0; i < Reminders.Count && i < MaxRows; i++)
        {
            var reminder = Reminders[i];
            int y = yPositionOnScreen + Top + i * RowHeight;

            bool isEdited = Editing?.Id == reminder.Id;
            if (isEdited || i == HoveredRow)
                b.Draw(Game1.staminaRect, RowBounds(i), Color.Wheat * (isEdited ? 0.9f : 0.5f));

            string repeat = reminder.Repeat == Repeat.Once ? "" : RepeatName(reminder.Repeat, reminder.Interval);
            int repeatWidth = repeat.Length > 0 ? (int)Game1.smallFont.MeasureString(repeat).X + 24 : 0;
            string text = Fit(reminder.Text, right - x - 56 - repeatWidth);
            Utility.drawTextWithShadow(b, text, Game1.smallFont, new Vector2(x, y + 12), Game1.textColor);
            if (repeat.Length > 0)
                b.DrawString(Game1.smallFont, repeat, new Vector2(right - 56 - repeatWidth + 24, y + 12), Game1.textColor * 0.55f);

            DeleteButtons[i].draw(b);
        }

        // new reminder, below the vanilla separator
        drawHorizontalPartition(b, Input.Y - 8 - PartitionSpace + 4, small: true);
        Input.Draw(b);
        if (Input.Text.Length == 0 && Editing is null)
            b.DrawString(Game1.smallFont, T.Get("menu.placeholder"), new Vector2(Input.X + 22, Input.Y + 12), Game1.textColor * 0.4f);
        AddButton.draw(b);

        Utility.drawTextWithShadow(b, T.Get("menu.repeat"), Game1.smallFont, new Vector2(x, RepeatLabelBounds.Y + 16), Game1.textColor);
        RepeatLeft.draw(b);
        drawTextureBox(b, Game1.mouseCursors, new Rectangle(432, 439, 9, 9), RepeatLabelBounds.X, RepeatLabelBounds.Y, RepeatLabelBounds.Width, RepeatLabelBounds.Height, Color.White, 4f, false);
        string choice = RepeatName(RepeatChoice, IntervalChoice);
        float choiceWidth = Game1.smallFont.MeasureString(choice).X;
        Utility.drawTextWithShadow(b, choice, Game1.smallFont, new Vector2(RepeatLabelBounds.Center.X - choiceWidth / 2, RepeatLabelBounds.Y + 16), Game1.textColor);
        RepeatRight.draw(b);
        if (RepeatChoice == Repeat.EveryNDays)
        {
            b.Draw(Game1.mouseCursors, IntervalMinus.bounds.Location.ToVector2(), IntervalMinus.sourceRect, Color.White * (IntervalChoice <= 1 ? 0.5f : 1f), 0f, Vector2.Zero, 4f, SpriteEffects.None, 1f);
            b.Draw(Game1.mouseCursors, IntervalPlus.bounds.Location.ToVector2(), IntervalPlus.sourceRect, Color.White * (IntervalChoice >= MaxInterval ? 0.5f : 1f), 0f, Vector2.Zero, 4f, SpriteEffects.None, 1f);
        }
        if (IsBlockedPastDay)
        {
            string note = T.Get("menu.past-day");
            b.DrawString(Game1.smallFont, note, new Vector2(right - Game1.smallFont.MeasureString(note).X, RepeatLabelBounds.Y + 16), Game1.textColor * 0.55f);
        }

        base.draw(b);
        if (HoverText.Length > 0)
            drawHoverText(b, HoverText, Game1.smallFont);
        drawMouse(b);
    }

    private static string Fit(string text, int maxWidth)
    {
        if (Game1.smallFont.MeasureString(text).X <= maxWidth)
            return text;
        while (text.Length > 1 && Game1.smallFont.MeasureString(text + "…").X > maxWidth)
            text = text[..^1];
        return text + "…";
    }
}
