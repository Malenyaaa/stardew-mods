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

namespace CalendarReminders;

internal sealed class ModEntry : Mod
{
    /// <summary>Wait this long after the player can move before showing the reminders, so the morning fade-in is done.</summary>
    private const int ShowDelayTicks = 30;

    private static ModEntry Instance = null!;
    private ModConfig Config = null!;

    private readonly PerScreen<List<Reminder>> Pending = new(() => new List<Reminder>());
    private readonly PerScreen<int> FreeTicks = new();

    private static readonly AccessTools.FieldRef<Billboard, string> BillboardHoverText = AccessTools.FieldRefAccess<Billboard, string>("hoverText");

    public override void Entry(IModHelper helper)
    {
        Instance = this;
        Config = helper.ReadConfig<ModConfig>();

        var harmony = new Harmony(ModManifest.UniqueID);
        harmony.Patch(
            original: AccessTools.Method(typeof(Billboard), nameof(Billboard.receiveLeftClick)),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(After_BillboardClick))
        );
        harmony.Patch(
            original: AccessTools.Method(typeof(Billboard), nameof(Billboard.draw), new[] { typeof(SpriteBatch) }),
            prefix: new HarmonyMethod(typeof(CalendarView), nameof(CalendarView.Before_Draw)),
            finalizer: new HarmonyMethod(typeof(CalendarView), nameof(CalendarView.Finally_Draw))
        );
        harmony.Patch(
            original: AccessTools.Method(typeof(Billboard), nameof(Billboard.gameWindowSizeChanged)),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(After_BillboardResized))
        );
        harmony.Patch(
            original: AccessTools.Method(typeof(Billboard), nameof(Billboard.performHoverAction)),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(After_BillboardHover))
        );

        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
        helper.Events.GameLoop.DayStarted += OnDayStarted;
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => Pending.Value.Clear();
        helper.Events.GameLoop.UpdateTicked += OnUpdateTicked;
        helper.Events.Display.RenderedActiveMenu += OnRenderedActiveMenu;
        helper.ConsoleCommands.Add("calendar_reminders", "Lists all your calendar reminders.", OnListCommand);
    }

    private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
    {
        var gmcm = Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu");
        if (gmcm is null)
            return;

        gmcm.Register(ModManifest, reset: () => Config = new ModConfig(), save: () => Helper.WriteConfig(Config));
        gmcm.AddBoolOption(ModManifest, () => Config.ShowAsDialogue, v => Config.ShowAsDialogue = v,
            () => Helper.Translation.Get("config.dialogue.name"), () => Helper.Translation.Get("config.dialogue.tooltip"));
        gmcm.AddBoolOption(ModManifest, () => Config.ShowCalendarIcon, v => Config.ShowCalendarIcon = v,
            () => Helper.Translation.Get("config.icon.name"), () => Helper.Translation.Get("config.icon.tooltip"));
    }

    /*********
    ** Morning reminder
    *********/
    private void OnDayStarted(object? sender, DayStartedEventArgs e)
    {
        Pending.Value = ReminderStore.GetDueOn(Game1.Date.TotalDays);
        FreeTicks.Value = 0;
    }

    private void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
    {
        if (Pending.Value.Count == 0)
            return;

        if (!Context.IsPlayerFree || Game1.eventUp || Game1.globalFade || Game1.fadeToBlack)
        {
            FreeTicks.Value = 0;
            return;
        }
        if (++FreeTicks.Value < ShowDelayTicks)
            return;

        var reminders = Pending.Value;
        Pending.Value = new List<Reminder>();

        string title = Helper.Translation.Get("reminder.title");
        if (Config.ShowAsDialogue)
        {
            Game1.playSound("bigSelect");
            Game1.drawObjectDialogue(reminders.Select(r => $"{title}: {r.Text}").ToList());
        }
        else
        {
            foreach (var reminder in reminders)
                Game1.addHUDMessage(new HUDMessage($"{title}: {reminder.Text}", HUDMessage.newQuest_type));
        }
    }

    private void OnListCommand(string command, string[] args)
    {
        if (!Context.IsWorldReady)
        {
            Monitor.Log("Load a save first.", LogLevel.Info);
            return;
        }

        var reminders = ReminderStore.Load();
        if (reminders.Count == 0)
        {
            Monitor.Log("No reminders.", LogLevel.Info);
            return;
        }
        foreach (var r in reminders.OrderBy(r => r.StartDay))
        {
            var date = WorldDate.ForDaysPlayed(r.StartDay);
            Monitor.Log($"{date.Season} {date.DayOfMonth}, year {date.Year} ({r.Repeat}): {r.Text}", LogLevel.Info);
        }
    }

    /*********
    ** Calendar
    *********/
    /// <summary>Open the reminder list when the player clicks a calendar day.</summary>
    private static void After_BillboardClick(Billboard __instance, int x, int y)
    {
        try
        {
            if (__instance.calendarDays is null || Game1.activeClickableMenu != __instance)
                return;

            if (CalendarView.TryClickArrow(__instance, x, y))
                return;

            var day = __instance.calendarDays.FirstOrDefault(d => d.bounds.Contains(x, y));
            if (day is null)
                return;

            Game1.playSound("bigSelect");
            Game1.activeClickableMenu = new ReminderMenu(Instance.Helper.Translation, __instance, CalendarView.GetDate(__instance, day.myID));
        }
        catch (Exception ex)
        {
            Instance.Monitor.Log($"Failed in {nameof(After_BillboardClick)}:\n{ex}", LogLevel.Error);
        }
    }

    /// <summary>The game rebuilds the calendar when the window size changes; keep showing the same season.</summary>
    private static void After_BillboardResized(Billboard __instance)
    {
        try
        {
            int offset = CalendarView.GetOffset(__instance);
            if (offset != 0 && Game1.activeClickableMenu is Billboard { calendarDays: not null } rebuilt && rebuilt != __instance)
                Game1.activeClickableMenu = CalendarView.Create(offset);
        }
        catch (Exception ex)
        {
            Instance.Monitor.Log($"Failed in {nameof(After_BillboardResized)}:\n{ex}", LogLevel.Error);
        }
    }

    /// <summary>Add the reminders to the calendar day tooltip.</summary>
    private static void After_BillboardHover(Billboard __instance, int x, int y)
    {
        try
        {
            if (__instance.calendarDays is null)
                return;

            var day = __instance.calendarDays.FirstOrDefault(d => d.bounds.Contains(x, y));
            if (day is null)
                return;

            var reminders = ReminderStore.GetDueOn(CalendarView.GetDate(__instance, day.myID).TotalDays);
            if (reminders.Count == 0)
                return;

            string title = Instance.Helper.Translation.Get("reminder.title");
            string lines = string.Join(Environment.NewLine, reminders.Select(r => $"{title}: {r.Text}"));
            string text = BillboardHoverText(__instance);
            BillboardHoverText(__instance) = string.IsNullOrEmpty(text) ? lines : text + Environment.NewLine + lines;
        }
        catch (Exception ex)
        {
            Instance.Monitor.Log($"Failed in {nameof(After_BillboardHover)}:\n{ex}", LogLevel.Error);
        }
    }

    /// <summary>Draw the season arrows and mark the days that have reminders.</summary>
    private void OnRenderedActiveMenu(object? sender, RenderedActiveMenuEventArgs e)
    {
        if (Game1.activeClickableMenu is not Billboard { calendarDays: not null } menu)
            return;

        var b = e.SpriteBatch;
        CalendarView.DrawArrows(b, menu);
        DrawDayMarks(b, menu);

        // these are drawn after the menu, so draw the tooltip and cursor again on top
        string hoverText = BillboardHoverText(menu);
        if (!string.IsNullOrEmpty(hoverText))
            IClickableMenu.drawHoverText(b, hoverText, Game1.dialogueFont);
        menu.drawMouse(b);
    }

    /// <summary>Put a quest "!" on calendar days that have reminders.</summary>
    public static void DrawDayMarks(SpriteBatch b, Billboard menu)
    {
        if (!Instance.Config.ShowCalendarIcon || menu.calendarDays is not { } days)
            return;

        var reminders = ReminderStore.Load();
        if (reminders.Count == 0)
            return;

        for (int i = 0; i < days.Count; i++)
        {
            var day = days[i];
            int totalDays = CalendarView.GetDate(menu, day.myID).TotalDays;
            if (!reminders.Any(r => r.IsDueOn(totalDays)))
                continue;

            // top right of the day, bobbing gently like the other calendar icons
            bool past = totalDays < Game1.Date.TotalDays;
            float bob = past ? 0f : 2f * (float)Math.Sin(Game1.currentGameTime.TotalGameTime.TotalSeconds * 3 + i * 0.4);
            var position = new Vector2(day.bounds.Right - 26, day.bounds.Top + 10 + bob);
            Utility.drawWithShadow(b, Game1.mouseCursors, position, new Rectangle(403, 496, 5, 14), past ? Color.White * 0.45f : Color.White, 0f, Vector2.Zero, 3f, false, 1f, shadowIntensity: past ? 0f : 0.35f);
        }
    }
}
