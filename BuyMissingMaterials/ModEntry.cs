using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewMods.Common;
using StardewValley;
using StardewValley.Internal;
using StardewValley.Menus;
using SObject = StardewValley.Object;

namespace BuyMissingMaterials;

internal sealed class ModEntry : Mod
{
    /// <summary>The shops whose prices are used, in order.</summary>
    private static readonly string[] Shops = { "Carpenter", "Blacksmith" };

    /// <summary>For materials no shop sells: how many times the sell price they cost. The Traveling Cart asks for 3 to 5 times.</summary>
    private const int UnsoldMarkup = 5;

    private static ModEntry Instance = null!;
    private ModConfig Config = null!;

    /// <summary>The unit prices for each open menu (0 if it can't be bought), so the shops are only read once.</summary>
    private readonly ConditionalWeakTable<CarpenterMenu, Dictionary<string, int>> Prices = new();

    private static readonly AccessTools.FieldRef<CarpenterMenu, string> HoverText = AccessTools.FieldRefAccess<CarpenterMenu, string>("hoverText");
    private static readonly AccessTools.FieldRef<CarpenterMenu, bool> OnFarm = AccessTools.FieldRefAccess<CarpenterMenu, bool>("onFarm");

    public override void Entry(IModHelper helper)
    {
        Instance = this;
        Config = helper.ReadConfig<ModConfig>();

        var harmony = new Harmony(ModManifest.UniqueID);
        // last, so mods which take materials from chests get to say yes first
        harmony.Patch(
            original: AccessTools.Method(typeof(CarpenterMenu), nameof(CarpenterMenu.DoesFarmerHaveEnoughResourcesToBuild)),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(After_DoesFarmerHaveEnoughResourcesToBuild)) { priority = Priority.Last }
        );
        harmony.Patch(
            original: AccessTools.Method(typeof(CarpenterMenu), nameof(CarpenterMenu.ConsumeResources)),
            prefix: new HarmonyMethod(typeof(ModEntry), nameof(Before_ConsumeResources)) { priority = Priority.First },
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(After_ConsumeResources))
        );
        harmony.Patch(
            original: AccessTools.Method(typeof(CarpenterMenu), nameof(CarpenterMenu.performHoverAction)),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(After_PerformHoverAction))
        );
        // draw as part of the menu (right after the OK button), so tooltips and the cursor stay on top
        harmony.Patch(
            original: AccessTools.Method(typeof(ClickableTextureComponent), nameof(ClickableTextureComponent.draw), new[] { typeof(SpriteBatch), typeof(Color), typeof(float), typeof(int), typeof(int), typeof(int) }),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(After_ClickableTextureComponent_Draw))
        );

        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
    }

    private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
    {
        var gmcm = Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu");
        if (gmcm is null)
            return;

        gmcm.Register(ModManifest, reset: () => Config = new ModConfig(), save: () => Helper.WriteConfig(Config));
        gmcm.AddBoolOption(ModManifest, () => Config.Enabled, v => Config.Enabled = v,
            () => Helper.Translation.Get("config.enabled.name"), () => Helper.Translation.Get("config.enabled.tooltip"));
        gmcm.AddNumberOption(ModManifest, () => Config.PriceMultiplier, v => Config.PriceMultiplier = v,
            () => Helper.Translation.Get("config.price-multiplier.name"), () => Helper.Translation.Get("config.price-multiplier.tooltip"),
            min: 0.5f, max: 5f, interval: 0.25f, formatValue: v => $"{v:0.##}x");
        gmcm.AddBoolOption(ModManifest, () => Config.AllBuilders, v => Config.AllBuilders = v,
            () => Helper.Translation.Get("config.all-builders.name"), () => Helper.Translation.Get("config.all-builders.tooltip"));
    }

    /// <summary>Get what the missing materials would cost, or null if nothing is missing or something can't be bought.</summary>
    private Quote? GetQuote(CarpenterMenu menu)
    {
        if (!Config.Enabled || menu.Blueprint is null || menu.Blueprint.BuildCost < 0)
            return null;
        if (menu.Builder != Game1.builder_robin && !Config.AllBuilders)
            return null;

        List<QuoteLine>? lines = null;
        foreach (Item item in menu.ingredients)
        {
            int missing = item.Stack - Game1.player.Items.CountId(item.QualifiedItemId);
            if (missing <= 0)
                continue;

            int price = GetPrice(menu, item);
            if (price <= 0)
                return null;
            int total = (int)Math.Min(int.MaxValue / 8, Math.Ceiling((double)price * missing * Math.Max(0f, Config.PriceMultiplier)));
            (lines ??= new()).Add(new QuoteLine(item, missing, total));
        }
        return lines is null ? null : new Quote(lines);
    }

    private int GetPrice(CarpenterMenu menu, Item item)
    {
        Dictionary<string, int> prices = Prices.GetValue(menu, _ => ReadShopPrices());
        if (!prices.TryGetValue(item.QualifiedItemId, out int price))
            prices[item.QualifiedItemId] = price = (item is SObject obj ? obj.Price : item.salePrice(true) / 2) * UnsoldMarkup;
        return price;
    }

    private Dictionary<string, int> ReadShopPrices()
    {
        Dictionary<string, int> prices = new();
        foreach (string shop in Shops)
        {
            try
            {
                foreach ((ISalable item, ItemStockInformation stock) in ShopBuilder.GetShopStock(shop))
                {
                    if (stock.Price > 0 && stock.TradeItem is null && !item.IsRecipe && item.Stack <= 1)
                        prices.TryAdd(item.QualifiedItemId, stock.Price);
                }
            }
            catch (Exception ex)
            {
                Monitor.Log($"Couldn't read the prices of the '{shop}' shop:\n{ex}", LogLevel.Warn);
            }
        }
        return prices;
    }

    /// <summary>Whether <see cref="After_DoesFarmerHaveEnoughResourcesToBuild"/> should leave the result alone.</summary>
    private static bool CheckingWithoutMod;

    /// <summary>Get the quote if the player needs it, i.e. neither the game nor another mod finds enough materials.</summary>
    private static Quote? GetNeededQuote(CarpenterMenu menu)
    {
        CheckingWithoutMod = true;
        try
        {
            if (menu.DoesFarmerHaveEnoughResourcesToBuild())
                return null;
        }
        finally
        {
            CheckingWithoutMod = false;
        }
        return Instance.GetQuote(menu);
    }

    private static bool CanAfford(CarpenterMenu menu, Quote quote)
    {
        return Game1.player.Money >= (long)menu.Blueprint.BuildCost + quote.Total;
    }

    private static void After_DoesFarmerHaveEnoughResourcesToBuild(CarpenterMenu __instance, ref bool __result)
    {
        try
        {
            if (!__result && !CheckingWithoutMod && Instance.GetQuote(__instance) is { } quote)
                __result = CanAfford(__instance, quote);
        }
        catch (Exception ex)
        {
            Instance.Monitor.Log($"Failed in {nameof(After_DoesFarmerHaveEnoughResourcesToBuild)}:\n{ex}", LogLevel.Error);
        }
    }

    /// <summary>Remember the price before the game takes the materials the player does have.</summary>
    private static void Before_ConsumeResources(CarpenterMenu __instance, out int __state)
    {
        __state = 0;
        try
        {
            __state = GetNeededQuote(__instance)?.Total ?? 0;
        }
        catch (Exception ex)
        {
            Instance.Monitor.Log($"Failed in {nameof(Before_ConsumeResources)}:\n{ex}", LogLevel.Error);
        }
    }

    private static void After_ConsumeResources(int __state)
    {
        if (__state > 0)
            Game1.player.Money -= __state;
    }

    private static void After_PerformHoverAction(CarpenterMenu __instance, int x, int y)
    {
        try
        {
            if (OnFarm(__instance))
                return;
            bool overOk = __instance.okButton.containsPoint(x, y);
            if (GetNeededQuote(__instance) is not { } quote)
                return;
            if (!overOk && !GetBox(__instance, quote.Total).Contains(x, y))
                return;

            var translation = Instance.Helper.Translation;
            var text = new List<string>();
            if (overOk && CanAfford(__instance, quote))
                text.Add(Game1.content.LoadString("Strings\\UI:Carpenter_Build"));
            text.Add(translation.Get("tooltip.title"));
            text.AddRange(quote.Lines.Select(line => $"{line.Count} x {line.Item.DisplayName}: {FormatMoney(line.Price)}"));
            text.Add(translation.Get("tooltip.total", new { price = FormatMoney(__instance.Blueprint.BuildCost + quote.Total) }));
            HoverText(__instance) = string.Join("\n", text);
        }
        catch (Exception ex)
        {
            Instance.Monitor.Log($"Failed in {nameof(After_PerformHoverAction)}:\n{ex}", LogLevel.Error);
        }
    }

    private static void After_ClickableTextureComponent_Draw(ClickableTextureComponent __instance, SpriteBatch b)
    {
        try
        {
            if (Game1.activeClickableMenu is not CarpenterMenu menu || !ReferenceEquals(menu.okButton, __instance) || GetNeededQuote(menu) is not { } quote)
                return;

            Rectangle box = GetBox(menu, quote.Total);
            IClickableMenu.drawTextureBox(b, box.X, box.Y, box.Width, box.Height, Color.White);
            b.Draw(Game1.mouseCursors_1_6, new Vector2(box.X + 14, box.Y + 15), new Rectangle(241, 303, 14, 13), Color.White, 0f, Vector2.Zero, 3f, SpriteEffects.None, 0.89f);
            Utility.drawTextWithShadow(b, GetBoxText(quote.Total), Game1.smallFont, new Vector2(box.X + 62, box.Y + 20), CanAfford(menu, quote) ? Game1.textColor : Color.Red);
        }
        catch (Exception ex)
        {
            Instance.Monitor.LogOnce($"Failed in {nameof(After_ClickableTextureComponent_Draw)}:\n{ex}", LogLevel.Error);
        }
    }

    /// <summary>The box for the extra cost, below the game's box for the building time.</summary>
    private static Rectangle GetBox(CarpenterMenu menu, int price)
    {
        int width = 84 + (int)Game1.smallFont.MeasureString(GetBoxText(price)).X;
        return new Rectangle(menu.xPositionOnScreen + menu.width - 40, menu.yPositionOnScreen + 80 + 72, width, 68);
    }

    private static string GetBoxText(int price)
    {
        return "+" + FormatMoney(price);
    }

    private static string FormatMoney(int amount)
    {
        return Game1.content.LoadString("Strings\\StringsFromCSFiles:LoadGameMenu.cs.11020", Utility.getNumberWithCommas(amount));
    }
}
