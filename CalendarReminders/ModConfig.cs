namespace CalendarReminders;

internal sealed class ModConfig
{
    /// <summary>Show today's reminders in a dialogue box (true) or as a message in the corner (false).</summary>
    public bool ShowAsDialogue { get; set; } = true;

    /// <summary>Mark days with reminders on the calendar.</summary>
    public bool ShowCalendarIcon { get; set; } = true;
}
