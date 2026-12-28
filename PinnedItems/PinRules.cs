using System;
using System.Collections.Generic;
using System.Linq;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Quests;
using StardewValley.SpecialOrders;
using StardewValley.SpecialOrders.Objectives;
using SObject = StardewValley.Object;

namespace PinnedItems;

/// <summary>Knows how many of a pinned item the player has, and when a pin is done.</summary>
internal static class PinRules
{
    /*********
    ** Progress
    *********/
    public static int CountHave(Pin pin)
    {
        switch (pin.Source)
        {
            case PinSource.Quest:
                return FindQuest(pin.Key) switch
                {
                    FishingQuest q => q.numberFished.Value,
                    ResourceCollectionQuest q => q.numberCollected.Value,
                    SlayMonsterQuest q => q.numberKilled.Value,
                    CraftingQuest => 0,
                    _ => pin.ItemId is null ? 0 : CountInInventory(item => Matches(pin, item))
                };

            case PinSource.SpecialOrder:
                if (FindObjective(pin) is not { } objective)
                    return 0;
                int have = objective.GetCount();
                // these are handed in later, so what the player carries counts too
                if (objective is DeliverObjective or DonateObjective or ShipObjective or GiftObjective && GetTagSets(objective) is { } tagSets)
                {
                    have += CountInInventory(item => MatchesTags(item, tagSets));
                    // the game counts shipped items overnight, so until then they are still in the bin
                    if (objective is ShipObjective)
                        have += Count(Game1.getFarm().getShippingBin(Game1.player), item => MatchesTags(item, tagSets));
                }
                return have;

            default:
                return CountInInventory(item => Matches(pin, item));
        }
    }

    private static int CountInInventory(Func<Item, bool> matches)
    {
        return Count(Game1.player.Items, matches);
    }

    private static int Count(IEnumerable<Item?> items, Func<Item, bool> matches)
    {
        return items.Where(item => item is not null && matches(item)).Sum(item => item!.Stack);
    }

    private static bool Matches(Pin pin, Item item)
    {
        if (pin.ItemId is null || item.Quality < pin.Quality)
            return false;
        if (pin.Preserved is not null)
            return item.QualifiedItemId == ItemRegistry.QualifyItemId(pin.ItemId) && item is SObject obj && obj.preservedParentSheetIndex.Value == pin.Preserved;
        return CraftingRecipe.ItemMatchesForCrafting(item, pin.Match ?? pin.ItemId);
    }

    /*********
    ** Done
    *********/
    /// <summary>Whether the pin isn't needed anymore.</summary>
    public static bool IsDone(Pin pin)
    {
        switch (pin.Source)
        {
            case PinSource.Raccoon:
                var world = Game1.netWorldState.Value;
                return pin.Key != world.TimesFedRaccoons.ToString() || (pin.Index < world.raccoonBundles.Count && world.raccoonBundles[pin.Index]);

            case PinSource.Bundle:
                return int.TryParse(pin.Key, out int bundle)
                    && Game1.getLocationFromName("CommunityCenter") is CommunityCenter center
                    && center.bundlesDict().TryGetValue(bundle, out bool[]? done)
                    && pin.Index < done.Length
                    && done[pin.Index];

            case PinSource.Shop:
                return Game1.player.toolBeingUpgraded.Value?.QualifiedItemId == pin.Key || CountOwned(pin.Key) > pin.Baseline;

            case PinSource.Recipe:
                return CountCrafted(pin.Key) > pin.Baseline;

            case PinSource.Quest:
                return FindQuest(pin.Key) is not { } quest || quest.completed.Value;

            case PinSource.SpecialOrder:
                return FindObjective(pin) is not { } objective || objective.IsComplete();

            default:
                return false;
        }
    }

    public static int CountOwned(string itemId)
    {
        return CountInInventory(item => item.QualifiedItemId == itemId);
    }

    /// <summary>How often the player made a recipe. The key is the recipe name, with "cooking:" in front for dishes.</summary>
    public static int CountCrafted(string key)
    {
        if (!key.StartsWith(CookingPrefix))
            return Game1.player.craftingRecipes.TryGetValue(key, out int crafted) ? crafted : 0;

        string dish = new CraftingRecipe(key[CookingPrefix.Length..], isCookingRecipe: true).getIndexOfMenuView();
        dish = ItemRegistry.GetDataOrErrorItem(dish).ItemId;
        return Game1.player.recipesCooked.TryGetValue(dish, out int cooked) ? cooked : 0;
    }

    public const string CookingPrefix = "cooking:";

    public static CraftingRecipe GetRecipe(string key)
    {
        return key.StartsWith(CookingPrefix)
            ? new CraftingRecipe(key[CookingPrefix.Length..], isCookingRecipe: true)
            : new CraftingRecipe(key, isCookingRecipe: false);
    }

    /*********
    ** Quests
    *********/
    /// <summary>Daily quests have no ID of their own, so describe the quest instead.</summary>
    public static string GetKey(Quest quest)
    {
        return $"{quest.id.Value}|{quest.GetType().Name}|{GetNeededItem(quest).ItemId}|{quest.dayQuestAccepted.Value}";
    }

    public static Quest? FindQuest(string key)
    {
        return Game1.player.questLog.FirstOrDefault(quest => quest is not null && GetKey(quest) == key);
    }

    /// <summary>Get the item a quest asks for, if any, and how many things it asks for.</summary>
    public static (string? ItemId, int Count) GetNeededItem(Quest quest)
    {
        return quest switch
        {
            ItemDeliveryQuest q => (q.ItemId.Value, q.number.Value),
            ResourceCollectionQuest q => (q.ItemId.Value, q.number.Value),
            FishingQuest q => (q.ItemId.Value, q.numberToFish.Value),
            ItemHarvestQuest q => (q.ItemId.Value, q.Number.Value),
            LostItemQuest q => (q.ItemId.Value, 1),
            SecretLostItemQuest q => (q.ItemId.Value, 1),
            CraftingQuest q => (q.ItemId.Value, 1),
            SlayMonsterQuest q => (null, q.numberToKill.Value),
            _ => (null, 0)
        };
    }

    public static SpecialOrder? FindOrder(string key)
    {
        return Game1.player.team.specialOrders.FirstOrDefault(order => order.questKey.Value == key);
    }

    private static OrderObjective? FindObjective(Pin pin)
    {
        return FindOrder(pin.Key) is { } order && pin.Index < order.objectives.Count ? order.objectives[pin.Index] : null;
    }

    /// <summary>Get the tags which decide what counts for a special order, or null if it isn't about items.</summary>
    public static IList<string>? GetTagSets(OrderObjective objective)
    {
        return objective switch
        {
            CollectObjective o => o.acceptableContextTagSets,
            DeliverObjective o => o.acceptableContextTagSets,
            DonateObjective o => o.acceptableContextTagSets,
            FishObjective o => o.acceptableContextTagSets,
            GiftObjective o => o.acceptableContextTagSets,
            ShipObjective o when !o.useShipmentValue.Value => o.acceptableContextTagSets,
            _ => null
        };
    }

    private static bool MatchesTags(Item item, IList<string> tagSets)
    {
        return MatchesTags(item.GetContextTags(), tagSets);
    }

    /// <summary>One set must match. In a set, each part separated by commas must match, with "/" for alternatives.</summary>
    private static bool MatchesTags(HashSet<string> tags, IList<string> tagSets)
    {
        return tagSets.Any(set => set.Split(',').All(part => ItemContextTagManager.DoAnyTagsMatch(part.Split('/'), tags)));
    }

    /// <summary>Find an item to show for a special order, and whether it is the only one which counts.</summary>
    public static (string? ItemId, bool IsOnlyOne) FindExample(IList<string> tagSets)
    {
        var found = ItemRegistry.GetObjectTypeDefinition().GetAllIds()
            .Select(id => ItemRegistry.type_object + id)
            .Where(id => MatchesTags(ItemContextTagManager.GetBaseContextTags(id), tagSets))
            .Take(2)
            .ToList();
        return (found.FirstOrDefault(), found.Count == 1);
    }
}
