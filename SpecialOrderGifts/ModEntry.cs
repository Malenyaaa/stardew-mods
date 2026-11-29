using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewMods.Common;
using StardewValley;
using StardewValley.Menus;
using StardewValley.SpecialOrders;
using StardewValley.SpecialOrders.Rewards;

namespace SpecialOrderGifts;

internal sealed class ModEntry : Mod
{
    /// <summary>The gift icon from the social page (the "gifts this week" column).</summary>
    private static readonly Rectangle GiftSource = new(166, 174, 14, 12);
    private const float Scale = 4f;

    /// <summary>One thing an order gives besides money or friendship.</summary>
    private sealed record RewardLine(string Text, string? RecipeKey, bool IsCooking);

    /// <summary>What an order gives and whether the player has it already.</summary>
    private sealed record OrderGift(List<RewardLine> Lines, bool AlreadyReceived, bool RecipesKnown);

    private ModConfig Config = null!;

    public override void Entry(IModHelper helper)
    {
        Config = helper.ReadConfig<ModConfig>();
        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
        helper.Events.Display.RenderedActiveMenu += OnRenderedActiveMenu;
    }

    private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
    {
        var gmcm = Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu");
        if (gmcm is null)
            return;

        gmcm.Register(ModManifest, reset: () => Config = new ModConfig(), save: () => Helper.WriteConfig(Config));
        gmcm.AddBoolOption(ModManifest, () => Config.ShowWhatItIs, v => Config.ShowWhatItIs = v,
            () => Helper.Translation.Get("config.show-what.name"), () => Helper.Translation.Get("config.show-what.tooltip"));
    }

    private void OnRenderedActiveMenu(object? sender, RenderedActiveMenuEventArgs e)
    {
        if (Game1.activeClickableMenu is not SpecialOrdersBoard board)
            return;

        try
        {
            var b = e.SpriteBatch;
            string? hoverText = null;
            string? hoverTitle = null;
            int mouseX = Game1.getMouseX();
            int mouseY = Game1.getMouseY();

            var sides = new[] { (board.leftOrder, board.xPositionOnScreen + 64 + 32), (board.rightOrder, board.xPositionOnScreen + 704 + 32) };
            foreach ((SpecialOrder? order, int x) in sides)
            {
                if (order is null || IsGreyedOut(board, order))
                    continue;

                OrderGift? gift = GetGift(order);
                if (gift is null)
                    continue;

                // right end of the "days left" row, where the board shows item rewards
                var bounds = new Rectangle(x + 512 - (int)(GiftSource.Width * Scale), board.yPositionOnScreen + 576 - 6, (int)(GiftSource.Width * Scale), (int)(GiftSource.Height * Scale));
                bool faded = gift.AlreadyReceived || gift.RecipesKnown;
                bool hovered = bounds.Contains(mouseX, mouseY);
                float alpha = faded ? 0.35f : 1f;
                float scale = hovered ? Scale + 0.25f : Scale;
                Vector2 offset = hovered ? new Vector2(-GiftSource.Width * 0.125f, -GiftSource.Height * 0.125f) : Vector2.Zero;
                Utility.drawWithShadow(b, Game1.mouseCursors2, new Vector2(bounds.X, bounds.Y) + offset, GiftSource, Color.White * alpha, 0f, Vector2.Zero, scale, flipped: false, 0.99f, -1, -1, faded ? 0f : 0.3f);

                if (hovered)
                {
                    hoverTitle = Helper.Translation.Get("tooltip.title");
                    hoverText = BuildTooltip(gift);
                }
            }

            if (hoverText is not null)
                IClickableMenu.drawHoverText(b, hoverText, Game1.smallFont, boldTitleText: hoverTitle);

            // our drawing comes after the menu, so put the cursor back on top
            if (!Game1.options.SnappyMenus || board.acceptLeftQuestButton.visible || board.acceptRightQuestButton.visible)
                board.drawMouse(b);
        }
        catch (Exception ex)
        {
            Monitor.LogOnce($"Failed drawing the Special Orders gifts:\n{ex}", LogLevel.Error);
        }
    }

    private string BuildTooltip(OrderGift gift)
    {
        var t = Helper.Translation;
        // keep it a surprise, unless the player has it already
        if (!Config.ShowWhatItIs && !gift.AlreadyReceived && !gift.RecipesKnown)
            return t.Get("tooltip.hidden");

        var lines = gift.Lines.Select(l => l.Text).ToList();
        if (gift.AlreadyReceived)
            lines.Add(t.Get("state.received"));
        else if (gift.RecipesKnown)
            lines.Add(t.Get(gift.Lines.Count > 1 ? "state.known-recipes" : "state.known-recipe"));
        return string.Join("\n", lines);
    }

    /// <summary>
    /// Same check the board uses to grey out an order: the other order on this board was accepted,
    /// so this one can't be taken anymore and the board hides its reward row.
    /// </summary>
    private static bool IsGreyedOut(SpecialOrdersBoard board, SpecialOrder order)
    {
        string type = board.GetOrderType();
        var team = Game1.player.team;
        foreach (SpecialOrder active in team.specialOrders)
        {
            if (active.questState.Value != SpecialOrderStatus.InProgress)
                continue;
            foreach (SpecialOrder available in team.availableSpecialOrders)
            {
                if (available.orderType.Value == type && active.questKey.Value == available.questKey.Value)
                    return order.questKey.Value != active.questKey.Value;
            }
        }
        return team.acceptedSpecialOrderTypes.Contains(type);
    }

    /// <summary>Find the items and recipes an order sends by mail, or null if it sends none.</summary>
    private OrderGift? GetGift(SpecialOrder order)
    {
        var lines = new List<RewardLine>();
        bool allReceived = true;

        foreach (OrderReward reward in order.rewards)
        {
            if (reward is not MailReward mailReward)
                continue;

            foreach (string granted in mailReward.grantedMails)
            {
                string key = granted;
                bool received = Game1.player.hasOrWillReceiveMail(key);

                // like the game: Clint's letter comes only once, later he sends a different one
                if (key == "ClintReward" && Game1.player.mailReceived.Contains("ClintReward"))
                {
                    key = "ClintReward2";
                    received = false;
                }

                var mailLines = ParseMail(key);
                if (mailLines.Count == 0)
                    continue;

                lines.AddRange(mailLines);
                if (!received)
                    allReceived = false;
            }
        }

        if (lines.Count == 0)
            return null;

        var recipes = lines.Where(l => l.RecipeKey is not null).ToList();
        bool recipesKnown = recipes.Count == lines.Count && recipes.All(l => l.IsCooking
            ? Game1.player.cookingRecipes.ContainsKey(l.RecipeKey!)
            : Game1.player.craftingRecipes.ContainsKey(l.RecipeKey!));

        return new OrderGift(lines, allReceived, recipesKnown);
    }

    /// <summary>Read the <c>%item … %%</c> commands of a letter, the same way the letter menu does.</summary>
    private List<RewardLine> ParseMail(string mailKey)
    {
        var result = new List<RewardLine>();
        if (!DataLoader.Mail(Game1.content).TryGetValue(mailKey, out string? text) || text is null)
            return result;

        int start = 0;
        while (true)
        {
            int open = text.IndexOf("%item", start, StringComparison.InvariantCulture);
            if (open < 0)
                break;
            int close = text.IndexOf("%%", open, StringComparison.InvariantCulture);
            if (close < 0)
                break;
            start = close + 2;

            string[] parts = ArgUtility.SplitBySpace(text.Substring(open + "%item".Length, close - open - "%item".Length), 2);
            string command = parts[0].ToLowerInvariant();
            string[] args = parts.Length > 1 ? ArgUtility.SplitBySpace(parts[1]) : Array.Empty<string>();

            try
            {
                RewardLine? line = command switch
                {
                    "craftingrecipe" => CraftingRecipeLine(args),
                    "cookingrecipe" => CookingRecipeLine(args),
                    "id" => args.Length == 1 ? ItemLine(new[] { (args[0], 1) }) : ItemLine(Pairs(args)),
                    "object" => ItemLine(Pairs(args)),
                    "bigobject" => ItemLine(args.Select(id => ("(BC)" + id, 1))),
                    "furniture" => ItemLine(args.Select(id => ("(F)" + id, 1))),
                    _ => null // money, quests, conversation topics etc. aren't items
                };
                if (line is not null)
                    result.Add(line);
            }
            catch (Exception ex)
            {
                Monitor.LogOnce($"Couldn't read reward '{parts[0]}' in letter '{mailKey}': {ex.Message}", LogLevel.Trace);
            }
        }

        return result;
    }

    private RewardLine? CraftingRecipeLine(string[] args)
    {
        if (args.Length == 0)
            return null;

        // the letter menu accepts the name as written or with underscores for spaces
        string key = args[0];
        if (!CraftingRecipe.craftingRecipes.ContainsKey(key))
            key = key.Replace('_', ' ');
        if (!CraftingRecipe.craftingRecipes.ContainsKey(key))
            return null;

        string name = new CraftingRecipe(key, isCookingRecipe: false).DisplayName;
        return new RewardLine(Helper.Translation.Get("reward.crafting-recipe", new { name }), key, false);
    }

    private RewardLine? CookingRecipeLine(string[] args)
    {
        // without a name the letter picks a recipe from its title (TV cooking show), skip those
        string key = string.Join(" ", args);
        if (string.IsNullOrWhiteSpace(key) || !CraftingRecipe.cookingRecipes.ContainsKey(key))
            return null;

        string name = new CraftingRecipe(key, isCookingRecipe: true).DisplayName;
        return new RewardLine(Helper.Translation.Get("reward.cooking-recipe", new { name }), key, true);
    }

    /// <summary>An item reward; if the letter picks randomly from several, list them all.</summary>
    private RewardLine? ItemLine(IEnumerable<(string Id, int Count)> options)
    {
        var names = new List<string>();
        foreach ((string id, int count) in options)
        {
            var data = ItemRegistry.GetData(id);
            if (data is null)
                continue;
            names.Add(count > 1
                ? Helper.Translation.Get("reward.item-stack", new { name = data.DisplayName, count })
                : Helper.Translation.Get("reward.item", new { name = data.DisplayName }));
        }

        if (names.Count == 0)
            return null;
        string text = names.Count == 1
            ? names[0]
            : Helper.Translation.Get("reward.one-of", new { list = string.Join(", ", names) });
        return new RewardLine(text, null, false);
    }

    private static IEnumerable<(string Id, int Count)> Pairs(string[] args)
    {
        for (int i = 0; i + 1 < args.Length; i += 2)
            yield return (args[i], int.TryParse(args[i + 1], out int count) ? count : 1);
    }
}
