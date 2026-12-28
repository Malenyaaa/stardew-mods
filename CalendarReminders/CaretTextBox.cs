using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;

namespace CalendarReminders;

/// <summary>A vanilla-looking text box with a movable caret. The vanilla one can only type and delete at the end.</summary>
internal sealed class CaretTextBox : TextBox
{
    private const int TextOffset = 16;
    private const double RepeatDelay = 400;
    private const double RepeatRate = 40;

    private static readonly Keys[] CaretKeys = { Keys.Left, Keys.Right, Keys.Home, Keys.End, Keys.Delete };

    private int CaretIndex;
    private Keys HeldKey = Keys.None;
    private double NextRepeat;

    /// <summary>When the caret last moved, so it stays visible while moving instead of blinking.</summary>
    private double LastMoved;

    /// <summary>The caret position, as the number of characters before it.</summary>
    private int Caret
    {
        get => Math.Clamp(CaretIndex, 0, Text.Length);
        set
        {
            CaretIndex = Math.Clamp(value, 0, Text.Length);
            LastMoved = Now;
        }
    }

    private static double Now => Game1.currentGameTime?.TotalGameTime.TotalMilliseconds ?? 0;

    public CaretTextBox(Texture2D texture, SpriteFont font, Color textColor)
        : base(texture, null, font, textColor)
    {
        // the vanilla limit cuts off the end of the text, which is wrong when typing in the middle; see Insert
        limitWidth = false;
    }

    /// <summary>Replace the text and put the caret at its end.</summary>
    public void SetText(string text)
    {
        Text = text;
        Caret = Text.Length;
    }

    /// <summary>Put the caret at the character nearest to a clicked position.</summary>
    public void MoveCaretTo(int mouseX)
    {
        float target = mouseX - X - TextOffset;
        int best = 0;
        float bestDistance = float.MaxValue;
        for (int i = 0; i <= Text.Length; i++)
        {
            float distance = Math.Abs(WidthBefore(i) - target);
            if (distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
            }
        }
        Caret = best;
    }

    /// <summary>Handle the caret keys, including key repeat while one is held.</summary>
    public void UpdateKeys()
    {
        // not while the on-screen keyboard is open
        if (!Selected || Game1.textEntry is not null)
        {
            HeldKey = Keys.None;
            return;
        }

        KeyboardState state = Game1.input.GetKeyboardState();
        Keys pressed = Keys.None;
        foreach (Keys key in CaretKeys)
        {
            if (state.IsKeyDown(key))
            {
                pressed = key;
                break;
            }
        }

        if (pressed != HeldKey)
        {
            HeldKey = pressed;
            NextRepeat = Now + RepeatDelay;
        }
        else if (pressed == Keys.None || Now < NextRepeat)
            return;
        else
            NextRepeat = Now + RepeatRate;

        bool byWord = state.IsKeyDown(Keys.LeftControl) || state.IsKeyDown(Keys.RightControl);
        switch (pressed)
        {
            case Keys.Left:
                Caret = byWord ? PreviousWord() : Caret - 1;
                break;
            case Keys.Right:
                Caret = byWord ? NextWord() : Caret + 1;
                break;
            case Keys.Home:
                Caret = 0;
                break;
            case Keys.End:
                Caret = Text.Length;
                break;
            case Keys.Delete:
                RemoveAt(Caret);
                break;
        }
    }

    public override void RecieveTextInput(char inputChar)
    {
        if (Selected)
            Insert(inputChar);
    }

    /// <summary>Pasted text.</summary>
    public override void RecieveTextInput(string text)
    {
        if (!Selected)
            return;
        foreach (char c in text.Trim().ReplaceLineEndings(" "))
        {
            if (!Insert(char.IsControl(c) ? ' ' : c))
                break;
        }
    }

    public override void RecieveCommandInput(char command)
    {
        if (command != '\b')
            base.RecieveCommandInput(command);
        else if (Selected && Caret > 0)
        {
            int index = Caret - 1;
            RemoveAt(index);
            Caret = index;
        }
    }

    public override void Draw(SpriteBatch b, bool drawShadow = true)
    {
        b.Draw(_textBoxTexture, new Rectangle(X, Y, 16, Height), new Rectangle(0, 0, 16, Height), Color.White);
        b.Draw(_textBoxTexture, new Rectangle(X + 16, Y, Width - 32, Height), new Rectangle(16, 0, 4, Height), Color.White);
        b.Draw(_textBoxTexture, new Rectangle(X + Width - 16, Y, 16, Height), new Rectangle(_textBoxTexture.Width - 16, 0, 16, Height), Color.White);

        var position = new Vector2(X + TextOffset, Y + 12);
        if (drawShadow)
            Utility.drawTextWithShadow(b, Text, Font, position, TextColor);
        else
            b.DrawString(Font, Text, position, TextColor);

        if (Selected && (Now - LastMoved) % 1000 < 500)
        {
            // at the end like vanilla, otherwise in the gap between two letters
            int offset = Caret == Text.Length ? 2 : -2;
            b.Draw(Game1.staminaRect, new Rectangle(X + TextOffset + (int)WidthBefore(Caret) + offset, Y + 8, 4, 32), TextColor);
        }
    }

    /// <summary>Insert a character at the caret, unless the box is full.</summary>
    private bool Insert(char c)
    {
        int index = Caret;
        string text = Text.Insert(index, c.ToString());
        if ((textLimit != -1 && text.Length > textLimit) || Font.MeasureString(text).X > Width - 21)
            return false;

        Text = text;
        Caret = index + 1;
        return true;
    }

    private void RemoveAt(int index)
    {
        if (index < 0 || index >= Text.Length)
            return;
        Text = Text.Remove(index, 1);
        Caret = index;
        Game1.playSound("tinyWhip");
    }

    private int PreviousWord()
    {
        int i = Caret;
        while (i > 0 && Text[i - 1] == ' ')
            i--;
        while (i > 0 && Text[i - 1] != ' ')
            i--;
        return i;
    }

    private int NextWord()
    {
        int i = Caret;
        while (i < Text.Length && Text[i] != ' ')
            i++;
        while (i < Text.Length && Text[i] == ' ')
            i++;
        return i;
    }

    private float WidthBefore(int index)
    {
        return index <= 0 ? 0 : Font.MeasureString(Text[..index]).X;
    }
}
