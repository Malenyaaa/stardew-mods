using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using StardewValley;

namespace PinnedItems;

internal enum PinSource
{
    /// <summary>Just an item, not needed for anything in particular.</summary>
    Item,
    Bundle,
    Raccoon,
    Shop,
    Building,
    Recipe,
    Quest,
    SpecialOrder
}

/// <summary>One thing on the sign.</summary>
internal sealed class Pin
{
    public PinSource Source { get; set; }

    /// <summary>What it is needed for, e.g. a bundle number, a recipe name or a quest ID.</summary>
    public string Key { get; set; } = "";

    /// <summary>Which of the needed things this is, if there are several.</summary>
    public int Index { get; set; }

    /// <summary>The display name of what it is needed for.</summary>
    public string For { get; set; } = "";

    /// <summary>The item to show, or null for a quest without one.</summary>
    public string? ItemId { get; set; }

    /// <summary>The item ID or category which counts, if it isn't <see cref="ItemId"/>.</summary>
    public string? Match { get; set; }

    /// <summary>The fruit, fish, etc. inside a preserved item like jelly.</summary>
    public string? Preserved { get; set; }

    /// <summary>The name to show, if it isn't the item's own.</summary>
    public string? Name { get; set; }

    public int Quality { get; set; }

    /// <summary>How many are needed, or 0 if any number is fine.</summary>
    public int Count { get; set; }

    /// <summary>The gold it costs on top.</summary>
    public int Price { get; set; }

    /// <summary>How often it was crafted or owned when it was pinned, to notice when it is done.</summary>
    public int Baseline { get; set; }

    /// <summary>How many the player has, updated by <see cref="PinRules"/>.</summary>
    [JsonIgnore]
    public int Have { get; set; }

    /// <summary>How many are still missing.</summary>
    [JsonIgnore]
    public int Missing => Math.Max(0, Count - Have);

    [JsonIgnore]
    public bool IsReady => Count > 0 && Have >= Count;

    [JsonIgnore]
    private Item? CachedItem;

    /// <summary>The item to draw.</summary>
    public Item? GetItem()
    {
        if (ItemId is null)
            return null;
        if (CachedItem is null)
        {
            int stack = Math.Max(1, Count);
            CachedItem = Preserved is null ? null : Utility.CreateFlavoredItem(ItemId, Preserved, Quality, stack);
            CachedItem ??= ItemRegistry.Create(ItemId, stack, Quality);
            CachedItem.Stack = stack;
        }
        return CachedItem;
    }

    public bool IsSameAs(Pin other)
    {
        return Source == other.Source && Key == other.Key && Index == other.Index && (Source != PinSource.Item || ItemId == other.ItemId);
    }
}

/// <summary>Keeps the pins in the player's mod data, so they are saved with the farmer and work for farmhands too.</summary>
internal static class PinStore
{
    private const string DataKey = "Malenya.PinnedItems/Pins";

    public static List<Pin> Load()
    {
        if (Game1.player.modData.TryGetValue(DataKey, out string? json) && !string.IsNullOrWhiteSpace(json))
        {
            try
            {
                return JsonConvert.DeserializeObject<List<Pin>>(json) ?? new();
            }
            catch (JsonException)
            {
                // unreadable data: start with an empty sign
            }
        }
        return new();
    }

    public static void Save(List<Pin> pins)
    {
        if (pins.Count == 0)
            Game1.player.modData.Remove(DataKey);
        else
            Game1.player.modData[DataKey] = JsonConvert.SerializeObject(pins, new JsonSerializerSettings { DefaultValueHandling = DefaultValueHandling.Ignore });
    }
}
