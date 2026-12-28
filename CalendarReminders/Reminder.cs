using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using StardewValley;

namespace CalendarReminders;

internal enum Repeat
{
    Once,
    Weekly,
    EverySeason,
    Yearly,
    EveryNDays
}

/// <summary>A reminder the player wrote on the calendar.</summary>
internal sealed class Reminder
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";
    public Repeat Repeat { get; set; }

    /// <summary>For <see cref="Repeat.EveryNDays"/>: how many days between two reminders.</summary>
    public int Interval { get; set; }

    /// <summary>The first day the reminder is due, as <see cref="WorldDate.TotalDays"/>.</summary>
    public int StartDay { get; set; }

    /// <summary>Whether the reminder is due on the given day (as <see cref="WorldDate.TotalDays"/>).</summary>
    public bool IsDueOn(int totalDays)
    {
        if (totalDays < StartDay)
            return false;

        int diff = totalDays - StartDay;
        return Repeat switch
        {
            Repeat.Once => diff == 0,
            Repeat.Weekly => diff % 7 == 0,
            Repeat.EverySeason => diff % 28 == 0,
            Repeat.Yearly => diff % (28 * 4) == 0,
            Repeat.EveryNDays => diff % Math.Max(1, Interval) == 0,
            _ => false
        };
    }
}

/// <summary>Reads and writes the current player's reminders. They are kept in the player's mod data, so they are saved with the farmer and work for farmhands too.</summary>
internal static class ReminderStore
{
    private const string Key = "Malenya.CalendarReminders/Reminders";

    private static string? CachedJson;
    private static List<Reminder> Cached = new();

    /// <summary>Get a copy of all reminders of the current player.</summary>
    public static List<Reminder> Load()
    {
        if (!Game1.player.modData.TryGetValue(Key, out string? json) || string.IsNullOrWhiteSpace(json))
            return new List<Reminder>();

        if (json != CachedJson)
        {
            try
            {
                Cached = JsonConvert.DeserializeObject<List<Reminder>>(json) ?? new List<Reminder>();
            }
            catch
            {
                Cached = new List<Reminder>();
            }
            CachedJson = json;
        }
        return new List<Reminder>(Cached);
    }

    public static void Save(List<Reminder> reminders)
    {
        if (reminders.Count == 0)
            Game1.player.modData.Remove(Key);
        else
            Game1.player.modData[Key] = JsonConvert.SerializeObject(reminders);
    }

    public static List<Reminder> GetDueOn(int totalDays)
    {
        return Load().Where(r => r.IsDueOn(totalDays)).ToList();
    }

    public static void Add(Reminder reminder)
    {
        var list = Load();
        list.Add(reminder);
        Save(list);
    }

    /// <summary>Replace the reminder with the same ID, keeping its place in the list.</summary>
    public static void Replace(Reminder reminder)
    {
        var list = Load();
        int index = list.FindIndex(r => r.Id == reminder.Id);
        if (index < 0)
            return;
        list[index] = reminder;
        Save(list);
    }

    public static void Remove(string id)
    {
        var list = Load();
        list.RemoveAll(r => r.Id == id);
        Save(list);
    }

}
