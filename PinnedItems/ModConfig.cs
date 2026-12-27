using StardewModdingAPI;
using StardewModdingAPI.Utilities;

namespace PinnedItems;

internal sealed class ModConfig
{
    /// <summary>Pins what is under the cursor, or takes it off the sign.</summary>
    public KeybindList PinKey { get; set; } = new(SButton.MouseMiddle);

    /// <summary>Hides or shows the sign.</summary>
    public KeybindList ToggleKey { get; set; } = new();

    /// <summary>Take pins off by themselves when they are done (delivered, bought, crafted, quest finished).</summary>
    public bool RemoveWhenDone { get; set; } = true;

    /// <summary>Move the sign right or down, e.g. to make room for another mod.</summary>
    public int OffsetX { get; set; }
    public int OffsetY { get; set; }
}
