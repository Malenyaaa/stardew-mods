using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewModdingAPI.Utilities;
using StardewMods.Common;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Quests;

namespace PinnedItems;

internal sealed class ModEntry : Mod
{
    /// <summary>What each split-screen player has on their screen.</summary>
    private sealed class ScreenState
    {
        public List<Pin> Pins = new();
        public bool Hidden;
        public string? Message;
        public int MessageEnd;
    }

    private const int MessageTicks = 150;
    private const int MessageFade = 30;

    private static ModEntry Instance = null!;

    private ModConfig Config = null!;
    private PinFinder Finder = null!;
    private Sign Sign = null!;
    private readonly PerScreen<ScreenState> Screen = new(() => new ScreenState());

    private ScreenState State => Screen.Value;

    public override void Entry(IModHelper helper)
    {
        Instance = this;
        Config = helper.ReadConfig<ModConfig>();
        Finder = new PinFinder(helper);
        Sign = new Sign(helper.Translation, () => Config);

        var harmony = new Harmony(ModManifest.UniqueID);
        harmony.Patch(
            original: AccessTools.Method(typeof(CarpenterMenu), nameof(CarpenterMenu.ConsumeResources)),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(After_ConsumeResources))
        );

        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
        helper.Events.GameLoop.SaveLoaded += (_, _) => State.Pins = PinStore.Load();
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => Screen.ResetAllScreens();
        helper.Events.GameLoop.UpdateTicked += OnUpdateTicked;
        helper.Events.Input.ButtonsChanged += OnButtonsChanged;
        helper.Events.Input.ButtonPressed += OnButtonPressed;
        helper.Events.Display.RenderedHud += OnRenderedHud;
        helper.Events.Display.RenderingActiveMenu += OnRenderingActiveMenu;
        helper.Events.Display.RenderedActiveMenu += OnRenderedActiveMenu;
    }

    private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
    {
        var gmcm = Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu");
        if (gmcm is null)
            return;

        var t = Helper.Translation;
        gmcm.Register(ModManifest, reset: () => Config = new ModConfig(), save: () => Helper.WriteConfig(Config));
        gmcm.AddKeybindList(ModManifest, () => Config.PinKey, v => Config.PinKey = v, () => t.Get("config.pin-key.name"), () => t.Get("config.pin-key.tooltip"));
        gmcm.AddKeybindList(ModManifest, () => Config.ToggleKey, v => Config.ToggleKey = v, () => t.Get("config.toggle-key.name"), () => t.Get("config.toggle-key.tooltip"));
        gmcm.AddBoolOption(ModManifest, () => Config.RemoveWhenDone, v => Config.RemoveWhenDone = v, () => t.Get("config.remove-when-done.name"), () => t.Get("config.remove-when-done.tooltip"));
        gmcm.AddNumberOption(ModManifest, () => Config.OffsetX, v => Config.OffsetX = (int)v, () => t.Get("config.offset-x.name"), () => t.Get("config.offset.tooltip"), min: 0, max: 1000, interval: 4);
        gmcm.AddNumberOption(ModManifest, () => Config.OffsetY, v => Config.OffsetY = (int)v, () => t.Get("config.offset-y.name"), () => t.Get("config.offset.tooltip"), min: 0, max: 600, interval: 4);
    }

    /*********
    ** Pins
    *********/
    private void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
    {
        if (Context.IsWorldReady && e.IsMultipleOf(15) && State.Pins.Count > 0)
            Refresh();
    }

    /// <summary>Count what the player has, and take off what is done.</summary>
    private void Refresh()
    {
        try
        {
            if (Config.RemoveWhenDone && State.Pins.RemoveAll(PinRules.IsDone) > 0)
                PinStore.Save(State.Pins);
            foreach (Pin pin in State.Pins)
                pin.Have = PinRules.CountHave(pin);
        }
        catch (Exception ex)
        {
            Monitor.LogOnce($"Couldn't update the pinned items:\n{ex}", LogLevel.Error);
        }
    }

    /// <summary>Pin something, or take it off if all of it is already pinned.</summary>
    private void Toggle(List<Pin> found)
    {
        var missing = found.Where(pin => !State.Pins.Any(pin.IsSameAs)).ToList();
        if (missing.Count == 0)
        {
            State.Pins.RemoveAll(pin => found.Any(pin.IsSameAs));
            Game1.playSound("woodyStep");
        }
        else if (State.Pins.Count + missing.Count > Sign.MaxPins)
        {
            ShowMessage(Helper.Translation.Get("message.full"));
            Game1.playSound("cancel");
            return;
        }
        else
        {
            State.Pins.AddRange(missing);
            State.Hidden = false;
            Game1.playSound("axchop");
        }
        PinStore.Save(State.Pins);
        Refresh();

        // say what happened if the signs can't show it
        if (GetVisibleBoards().Count == 0 && Game1.activeClickableMenu is not null)
            ShowMessage(Helper.Translation.Get(missing.Count > 0 ? "message.pinned" : "message.unpinned"));
    }

    private void Unpin(Pin pin)
    {
        State.Pins.Remove(pin);
        PinStore.Save(State.Pins);
        Game1.playSound("woodyStep");
    }

    private static void After_ConsumeResources(CarpenterMenu __instance)
    {
        try
        {
            if (Instance.Config.RemoveWhenDone && Instance.State.Pins.RemoveAll(pin => pin.Source == PinSource.Building && pin.Key == __instance.Blueprint.Id) > 0)
                PinStore.Save(Instance.State.Pins);
        }
        catch (Exception ex)
        {
            Instance.Monitor.Log($"Failed in {nameof(After_ConsumeResources)}:\n{ex}", LogLevel.Error);
        }
    }

    /*********
    ** Input
    *********/
    private void OnButtonsChanged(object? sender, ButtonsChangedEventArgs e)
    {
        // don't react to letters typed into a text box
        if (!Context.IsWorldReady || Game1.keyboardDispatcher.Subscriber is not null)
            return;

        if (Config.ToggleKey.JustPressed())
        {
            State.Hidden = !State.Hidden;
            Helper.Input.SuppressActiveKeybinds(Config.ToggleKey);
        }
        if (!Config.PinKey.JustPressed())
            return;

        try
        {
            Point mouse = Game1.getMousePosition(true);
            if (GetVisibleBoards().Select(board => board.GetPinAt(mouse)).FirstOrDefault(pin => pin is not null) is { } pin)
                Unpin(pin);
            else if (PinFinder.GetMenu() is { } menu && CanPinIn(menu))
            {
                if (Finder.FindAt(menu, mouse.X, mouse.Y) is { Count: > 0 } found)
                    Toggle(found);
                else
                    return;
            }
            else
                return;
            Helper.Input.SuppressActiveKeybinds(Config.PinKey);
        }
        catch (Exception ex)
        {
            Monitor.Log($"Couldn't pin this:\n{ex}", LogLevel.Error);
        }
    }

    /// <summary>A plain click pins too, where the game does nothing with it.</summary>
    private void OnButtonPressed(object? sender, ButtonPressedEventArgs e)
    {
        if (!Context.IsWorldReady || !e.Button.IsUseToolButton() || Game1.activeClickableMenu is null)
            return;

        try
        {
            Point mouse = Game1.getMousePosition(true);
            List<Pin>? found = PinFinder.GetMenu() switch
            {
                JunimoNoteMenu { heldItem: null, partialDonationItem: null } note => Finder.FromBundle(note, mouse.X, mouse.Y),
                CarpenterMenu carpenter => Finder.FromBuilding(carpenter, mouse.X, mouse.Y),
                QuestLog log when Finder.GetOpenQuest(log) is { } quest && GetQuestButton(log).Contains(mouse) => Finder.FromQuest(quest),
                _ => null
            };
            if (found is not { Count: > 0 })
                return;
            Toggle(found);
            Helper.Input.Suppress(e.Button);
        }
        catch (Exception ex)
        {
            Monitor.Log($"Couldn't pin this:\n{ex}", LogLevel.Error);
        }
    }

    /*********
    ** Drawing
    *********/
    private static bool CanPinIn(IClickableMenu menu)
    {
        return menu is JunimoNoteMenu or ShopMenu or CarpenterMenu { onFarm: false } or QuestLog or CraftingPage or CollectionsPage or InventoryPage or MenuWithInventory
            || PinFinder.IsBetterCrafting(menu);
    }

    /// <summary>Get the signs to show. They are hidden while there is something to read, if an open menu would cover one of them, when the game hides its own display and when the day ends.</summary>
    private List<Sign.Board> GetVisibleBoards()
    {
        bool hidden = State.Hidden || !Game1.displayHUD || Game1.eventUp || Game1.farmEvent is not null || Game1.newDay
            || Game1.activeClickableMenu is CarpenterMenu { onFarm: true } or ShippingMenu or SaveGameMenu or LevelUpMenu;
        if (hidden || IsReading())
            return new();

        var boards = Sign.GetBoards(State.Pins);
        return Game1.activeClickableMenu is { } menu && Sign.IsCovering(menu, boards) ? new() : boards;
    }

    /// <summary>Whether a dialogue or a letter is open, also on top of another menu or in the collections.</summary>
    private static bool IsReading()
    {
        for (IClickableMenu? menu = Game1.activeClickableMenu; menu is not null; menu = menu.GetChildMenu())
        {
            if (menu is DialogueBox or LetterViewerMenu)
                return true;
        }
        return PinFinder.GetMenu() is CollectionsPage { letterviewerSubMenu: not null };
    }

    private void OnRenderedHud(object? sender, RenderedHudEventArgs e)
    {
        if (!Context.IsWorldReady || Game1.activeClickableMenu is not null)
            return;

        try
        {
            Sign.Draw(e.SpriteBatch, GetVisibleBoards());
            DrawOverlay(e.SpriteBatch);
        }
        catch (Exception ex)
        {
            Monitor.LogOnce($"Couldn't draw the pinned items:\n{ex}", LogLevel.Error);
        }
    }

    /// <summary>Draw the signs behind the open menu.</summary>
    private void OnRenderingActiveMenu(object? sender, RenderingActiveMenuEventArgs e)
    {
        if (!Context.IsWorldReady)
            return;

        try
        {
            Sign.Draw(e.SpriteBatch, GetVisibleBoards());
        }
        catch (Exception ex)
        {
            Monitor.LogOnce($"Couldn't draw the pinned items:\n{ex}", LogLevel.Error);
        }
    }

    private void OnRenderedActiveMenu(object? sender, RenderedActiveMenuEventArgs e)
    {
        // the menu may have closed itself while it was drawn
        if (!Context.IsWorldReady || Game1.activeClickableMenu is not { } active)
            return;

        try
        {
            bool overButton = PinFinder.GetMenu() is QuestLog log && DrawQuestButton(e.SpriteBatch, log);
            // the menu has already drawn the cursor, so draw it again if it is above something new
            if (DrawOverlay(e.SpriteBatch) || overButton)
                active.drawMouse(e.SpriteBatch);
        }
        catch (Exception ex)
        {
            Monitor.LogOnce($"Couldn't draw the pinned items:\n{ex}", LogLevel.Error);
        }
    }

    /// <summary>Draw the tooltip of a sign and the message, on top of everything.</summary>
    /// <returns>Whether there is a tooltip.</returns>
    private bool DrawOverlay(SpriteBatch b)
    {
        Point mouse = Game1.getMousePosition(true);
        Pin? pin = GetVisibleBoards().Select(board => board.GetPinAt(mouse)).FirstOrDefault(pin => pin is not null);
        if (pin is not null)
            Sign.DrawTooltip(b, pin, State.Pins);
        DrawMessage(b);
        return pin is not null;
    }

    private void ShowMessage(string text)
    {
        State.Message = text;
        State.MessageEnd = Game1.ticks + MessageTicks;
    }

    private void DrawMessage(SpriteBatch b)
    {
        int left = State.MessageEnd - Game1.ticks;
        if (State.Message is null || left <= 0)
            return;
        float alpha = Math.Min(1f, left / (float)MessageFade);
        Vector2 size = Game1.smallFont.MeasureString(State.Message);
        int y = Game1.uiViewport.Height - (int)size.Y - 40 - 16;
        IClickableMenu.drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), 16, y, (int)size.X + 40, (int)size.Y + 40, Color.White * alpha, drawShadow: false);
        Utility.drawTextWithShadow(b, State.Message, Game1.smallFont, new Vector2(36, y + 20), Game1.textColor * alpha);
    }

    /*********
    ** Button on the quest page
    *********/
    /// <summary>The button hangs left of the page, below the game's back arrow.</summary>
    private static Rectangle GetQuestButton(QuestLog log)
    {
        return new Rectangle(log.xPositionOnScreen - 72, log.yPositionOnScreen + 72, 64, 64);
    }

    /// <returns>Whether the cursor is on the button.</returns>
    private bool DrawQuestButton(SpriteBatch b, QuestLog log)
    {
        if (Finder.GetOpenQuest(log) is not { } quest || Finder.FromQuest(quest) is not { Count: > 0 } pins)
            return false;

        Rectangle button = GetQuestButton(log);
        bool hovered = button.Contains(Game1.getMousePosition(true));
        bool pinned = pins.All(pin => State.Pins.Any(pin.IsSameAs));

        IClickableMenu.drawTextureBox(b, Game1.mouseCursors, new Rectangle(384, 396, 15, 15), button.X, button.Y, button.Width, button.Height, hovered ? Color.Wheat : Color.White, 4f, drawShadow: false);
        Vector2 symbol = button.Center.ToVector2();
        if (pins.FirstOrDefault(pin => pin.ItemId is not null) is { } withItem)
        {
            withItem.Count = 0; // the picture is enough here
            Sign.DrawItem(b, withItem, new Vector2(button.X, button.Y) + new Vector2((button.Width - Sign.Slot) / 2f));
            symbol += new Vector2(16, 16);
        }
        Rectangle source = pinned ? new Rectangle(322, 498, 12, 12) : new Rectangle(0, 428, 10, 10);
        b.Draw(Game1.mouseCursors, symbol, source, Color.White, 0f, source.Size.ToVector2() / 2, 3f, SpriteEffects.None, 0.95f);

        if (hovered)
            IClickableMenu.drawHoverText(b, Helper.Translation.Get(pinned ? "quest-button.unpin" : "quest-button.pin"), Game1.smallFont);
        return hovered;
    }
}
