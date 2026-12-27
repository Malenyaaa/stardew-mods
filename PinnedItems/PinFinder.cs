using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Quests;
using StardewValley.SpecialOrders;

namespace PinnedItems;

/// <summary>Finds what the player can pin in the open menu.</summary>
internal sealed class PinFinder
{
    private readonly IModHelper Helper;

    public PinFinder(IModHelper helper)
    {
        Helper = helper;
    }

    /// <summary>The menu the player sees, i.e. the open tab in the game menu.</summary>
    public static IClickableMenu? GetMenu()
    {
        return Game1.activeClickableMenu is GameMenu gameMenu ? gameMenu.GetCurrentPage() : Game1.activeClickableMenu;
    }

    public static bool IsBetterCrafting(IClickableMenu menu)
    {
        return menu.GetType().FullName == "Leclair.Stardew.BetterCrafting.Menus.BetterCraftingPage";
    }

    /// <summary>Get what is under the cursor: one pin, or several for a recipe or quest. Null if there is nothing.</summary>
    public List<Pin>? FindAt(IClickableMenu menu, int x, int y)
    {
        switch (menu)
        {
            case JunimoNoteMenu note:
                return FromBundle(note, x, y) ?? FromItem(note.hoveredItem);

            case ShopMenu shop:
                return FromShop(shop, x, y);

            case CarpenterMenu carpenter:
                return FromBuilding(carpenter, x, y);

            case QuestLog log:
                return GetQuestAt(log, x, y) is { } quest ? FromQuest(quest) : null;

            case CraftingPage crafting:
                return crafting.hoverRecipe is not null ? FromRecipe(crafting.hoverRecipe) : FromItem(crafting.hoverItem);

            case CollectionsPage collections:
                if (Helper.Reflection.GetField<Item?>(collections, "hoverItem").GetValue() is not { } collected)
                    return null;
                return collections.currentTab == CollectionsPage.cookingTab && Helper.Reflection.GetField<CraftingRecipe?>(collections, "hoverCraftingRecipe").GetValue() is { } dish
                    ? FromRecipe(dish)
                    : FromItem(collected);

            case InventoryPage inventory:
                return FromItem(inventory.hoveredItem);

            case MenuWithInventory withInventory:
                return FromItem(withInventory.hoveredItem);
        }

        if (IsBetterCrafting(menu))
        {
            object? hovered = Helper.Reflection.GetField<object?>(menu, "hoverRecipe", required: false)?.GetValue();
            if (hovered is not null)
            {
                var recipe = Helper.Reflection.GetProperty<CraftingRecipe?>(hovered, "CraftingRecipe", required: false)?.GetValue();
                return recipe is null ? null : FromRecipe(recipe);
            }
            return FromItem(Helper.Reflection.GetField<Item?>(menu, "hoverItem", required: false)?.GetValue());
        }
        return null;
    }

    private static List<Pin>? FromItem(Item? item)
    {
        if (item is null)
            return null;
        string? preserved = (item as StardewValley.Object)?.preservedParentSheetIndex.Value;
        return new()
        {
            new Pin { Source = PinSource.Item, ItemId = item.QualifiedItemId, Preserved = string.IsNullOrEmpty(preserved) || preserved == "-1" ? null : preserved, Name = item.DisplayName }
        };
    }

    /*********
    ** Bundles and raccoons
    *********/
    /// <summary>Get the needed item under the cursor on the page of a bundle.</summary>
    public List<Pin>? FromBundle(JunimoNoteMenu menu, int x, int y)
    {
        if (!menu.specificBundlePage || menu.scrambledText || menu.currentPageBundle is not { } bundle)
            return null;

        int index = menu.ingredientList.FindIndex(slot => slot.containsPoint(x, y));
        if (index < 0 || menu.ingredientList[index].item is not { } item)
            return null;

        // items the game doesn't know are left out of the list, so look at the ID the game gives the slot
        int ingredientIndex = menu.ingredientList[index].myID - JunimoNoteMenu.region_ingredientListModifier;
        if (ingredientIndex < 0 || ingredientIndex >= bundle.ingredients.Count)
            return null;
        BundleIngredientDescription needed = bundle.ingredients[ingredientIndex];
        if (needed.completed)
            return null;

        var pin = new Pin
        {
            Index = ingredientIndex,
            ItemId = item.QualifiedItemId,
            Match = needed.category?.ToString(),
            Preserved = needed.preservesId,
            Name = menu.ingredientList[index].hoverText,
            Quality = needed.quality,
            Count = needed.stack
        };

        if (menu.noteTexture?.Name?.Contains("raccoon", StringComparison.OrdinalIgnoreCase) == true)
        {
            pin.Source = PinSource.Raccoon;
            pin.Key = Game1.netWorldState.Value.TimesFedRaccoons.ToString();
            pin.For = Helper.Translation.Get("for.raccoon");
        }
        else if (menu.onIngredientDeposit is not null)
        {
            // a bundle from another mod: it can't be checked later, so treat it as a plain item
            pin.Source = PinSource.Item;
            pin.Key = bundle.name ?? "";
            pin.For = bundle.label ?? "";
        }
        else
        {
            pin.Source = PinSource.Bundle;
            pin.Key = bundle.bundleIndex.ToString();
            pin.For = Game1.player.hasOrWillReceiveMail("canReadJunimoText") ? Game1.content.LoadString("Strings\\UI:JunimoNote_BundleName", bundle.label) : "???";
        }
        return new() { pin };
    }

    /*********
    ** Shops and buildings
    *********/
    private static List<Pin>? FromShop(ShopMenu shop, int x, int y)
    {
        int row = shop.forSaleButtons.FindIndex(button => button.containsPoint(x, y));
        int index = shop.currentItemIndex + row;
        if (row < 0 || index >= shop.forSale.Count || shop.forSale[index] is not Item product)
            return null;

        shop.itemPriceAndStock.TryGetValue(product, out ItemStockInformation? stock);
        var pin = new Pin
        {
            Source = PinSource.Shop,
            // a recipe has the ID of what it makes, and owning that doesn't mean the recipe was bought
            Key = product.IsRecipe ? "recipe:" + product.QualifiedItemId : product.QualifiedItemId,
            Price = shop.currency == 0 && stock is not null ? stock.Price : 0,
            Baseline = PinRules.CountOwned(product.QualifiedItemId)
        };

        if (stock?.TradeItem is { } tradeItem)
        {
            pin.ItemId = ItemRegistry.QualifyItemId(tradeItem) ?? tradeItem;
            pin.Count = stock.TradeItemCount ?? ShopMenu.numberRequiredForExtraItemTrade;
            pin.For = product.DisplayName;
        }
        else
        {
            pin.ItemId = product.QualifiedItemId;
            pin.Name = product.DisplayName;
        }
        return new() { pin };
    }

    /// <summary>Get the area of a material in the build menu. The game only draws them, so this follows its drawing code.</summary>
    private static Rectangle GetMaterialBounds(CarpenterMenu menu, int index)
    {
        int y = menu.yPositionOnScreen + 256 + 32 - 21 + 68 * (index + 1);
        if (menu.ingredients.Count < 3 && LocalizedContentManager.CurrentLanguageCode is LocalizedContentManager.LanguageCode.fr or LocalizedContentManager.LanguageCode.ko or LocalizedContentManager.LanguageCode.pt)
            y += 64;
        return new Rectangle(menu.xPositionOnScreen + menu.maxWidthOfBuildingViewer, y, 380, 68);
    }

    public List<Pin>? FromBuilding(CarpenterMenu menu, int x, int y)
    {
        if (menu.onFarm || menu.Blueprint is null)
            return null;

        for (int i = 0; i < menu.ingredients.Count; i++)
        {
            if (!GetMaterialBounds(menu, i).Contains(x, y))
                continue;
            Item material = menu.ingredients[i];
            return new()
            {
                new Pin
                {
                    Source = PinSource.Building,
                    Key = menu.Blueprint.Id,
                    Index = i,
                    For = menu.Blueprint.DisplayName,
                    ItemId = material.QualifiedItemId,
                    Count = material.Stack,
                    Price = Math.Max(0, menu.Blueprint.BuildCost)
                }
            };
        }
        return null;
    }

    /*********
    ** Recipes
    *********/
    private static List<Pin> FromRecipe(CraftingRecipe recipe)
    {
        string key = recipe.isCookingRecipe ? PinRules.CookingPrefix + recipe.name : recipe.name;
        int baseline = PinRules.CountCrafted(key);
        return recipe.recipeList
            .Select((ingredient, index) => new Pin
            {
                Source = PinSource.Recipe,
                Key = key,
                Index = index,
                For = recipe.DisplayName,
                ItemId = ItemRegistry.QualifyItemId(recipe.getSpriteIndexFromRawIndex(ingredient.Key)) ?? ingredient.Key,
                Match = ingredient.Key.StartsWith('-') ? ingredient.Key : null,
                Name = recipe.getNameFromIndex(ingredient.Key),
                Count = ingredient.Value,
                Baseline = baseline
            })
            .ToList();
    }

    /*********
    ** Quests
    *********/
    /// <summary>Get the quest whose page is open, if any.</summary>
    public IQuest? GetOpenQuest(QuestLog log)
    {
        return Helper.Reflection.GetField<int>(log, "questPage").GetValue() == -1
            ? null
            : Helper.Reflection.GetField<IQuest?>(log, "_shownQuest").GetValue();
    }

    private IQuest? GetQuestAt(QuestLog log, int x, int y)
    {
        if (GetOpenQuest(log) is { } open)
            return log.isWithinBounds(x, y) ? open : null;

        int row = log.questLogButtons.FindIndex(button => button.containsPoint(x, y));
        var pages = Helper.Reflection.GetField<List<List<IQuest>>>(log, "pages").GetValue();
        int page = Helper.Reflection.GetField<int>(log, "currentPage").GetValue();
        return row >= 0 && page < pages.Count && row < pages[page].Count ? pages[page][row] : null;
    }

    public List<Pin>? FromQuest(IQuest quest)
    {
        switch (quest)
        {
            case Quest q when !q.completed.Value:
            {
                (string? itemId, int count) = PinRules.GetNeededItem(q);
                var pin = new Pin { Source = PinSource.Quest, Key = PinRules.GetKey(q), For = q.GetName(), Count = Math.Max(0, count) };
                if (!string.IsNullOrEmpty(itemId))
                {
                    if (itemId.StartsWith('-'))
                    {
                        var recipe = new CraftingRecipe("Torch");
                        pin.Match = itemId;
                        pin.Name = recipe.getNameFromIndex(itemId);
                        itemId = recipe.getSpriteIndexFromRawIndex(itemId);
                    }
                    pin.ItemId = ItemRegistry.QualifyItemId(itemId) ?? itemId;
                }
                return new() { pin };
            }

            case SpecialOrder order:
            {
                var pins = new List<Pin>();
                for (int i = 0; i < order.objectives.Count; i++)
                {
                    var objective = order.objectives[i];
                    if (objective.IsComplete())
                        continue;

                    var pin = new Pin { Source = PinSource.SpecialOrder, Key = order.questKey.Value, Index = i, For = order.GetName(), Count = objective.GetMaxCount() };
                    if (PinRules.GetTagSets(objective) is { } tagSets)
                    {
                        (pin.ItemId, bool isOnlyOne) = PinRules.FindExample(tagSets);
                        if (!isOnlyOne)
                            pin.Name = order.GetName();
                    }
                    pins.Add(pin);
                }
                return pins.Count > 0 ? pins : null;
            }

            default:
                return null;
        }
    }
}
