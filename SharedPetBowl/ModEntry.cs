using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewMods.Common;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Characters;

namespace SharedPetBowl;

internal sealed class ModEntry : Mod
{
    private static ModEntry Instance = null!;
    private ModConfig Config = null!;

    /// <summary>Whether a full bowl was found this night, so every pet counts as fed.</summary>
    private static bool FedTonight;

    private static readonly AccessTools.FieldRef<PetBowl, string> NameTimerMessage = AccessTools.FieldRefAccess<PetBowl, string>("nameTimerMessage");

    public override void Entry(IModHelper helper)
    {
        Instance = this;
        Config = helper.ReadConfig<ModConfig>();

        var harmony = new Harmony(ModManifest.UniqueID);
        harmony.Patch(
            original: AccessTools.Method(typeof(Pet), nameof(Pet.GetPetBowl)),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(After_GetPetBowl))
        );
        harmony.Patch(
            original: AccessTools.Method(typeof(Pet), nameof(Pet.dayUpdate)),
            prefix: new HarmonyMethod(typeof(ModEntry), nameof(Before_DayUpdate)),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(After_DayUpdate))
        );
        harmony.Patch(
            original: AccessTools.Method(typeof(Pet), nameof(Pet.WarpToPetBowl)),
            prefix: new HarmonyMethod(typeof(ModEntry), nameof(Before_WarpToPetBowl))
        );
        harmony.Patch(
            original: AccessTools.Method(typeof(PetBowl), nameof(PetBowl.doAction)),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(After_DoAction))
        );

        helper.Events.GameLoop.GameLaunched += OnGameLaunched;
        helper.Events.GameLoop.DayEnding += (_, _) => FedTonight = false;
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => FedTonight = false;
    }

    private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
    {
        var gmcm = Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu");
        if (gmcm is null)
            return;

        gmcm.Register(ModManifest, reset: () => Config = new ModConfig(), save: () => Helper.WriteConfig(Config));
        gmcm.AddBoolOption(ModManifest, () => Config.Enabled, v => Config.Enabled = v,
            () => Helper.Translation.Get("config.enabled.name"), () => Helper.Translation.Get("config.enabled.tooltip"));
    }

    /// <summary>Get the finished pet bowls in the pet's home location, or on the farm if there are none.</summary>
    private static List<PetBowl> GetBowlsFor(Pet pet)
    {
        GameLocation farm = Game1.getFarm();
        GameLocation home = Game1.getLocationFromName(pet.homeLocationName.Value) ?? farm;
        List<PetBowl> bowls = GetBowls(home);
        return bowls.Count > 0 || ReferenceEquals(home, farm) ? bowls : GetBowls(farm);
    }

    private static List<PetBowl> GetBowls(GameLocation location)
    {
        return location.buildings.OfType<PetBowl>().Where(bowl => !bowl.isUnderConstruction()).ToList();
    }

    /// <summary>Get the bowl which the game assigned to this pet, if any.</summary>
    private static PetBowl? GetOwnBowl(Pet pet)
    {
        GameLocation home = Game1.getLocationFromName(pet.homeLocationName.Value) ?? Game1.getFarm();
        return home.buildings.OfType<PetBowl>().FirstOrDefault(bowl => bowl.petId.Value == pet.petId.Value);
    }

    /// <summary>Let a pet without its own bowl use another one.</summary>
    private static void After_GetPetBowl(Pet __instance, ref PetBowl? __result)
    {
        try
        {
            if (__result is null && Instance.Config.Enabled)
                __result = GetBowlsFor(__instance).FirstOrDefault();
        }
        catch (Exception ex)
        {
            Instance.Monitor.Log($"Failed in {nameof(After_GetPetBowl)}:\n{ex}", LogLevel.Error);
        }
    }

    /// <summary>
    /// If any bowl was full, fill this pet's bowl right before the game checks it. The game then gives the usual
    /// friendship and empties the bowl again.
    /// </summary>
    /// <param name="__state">A bowl which was filled again during the night (e.g. by the spouse), so it should stay full.</param>
    private static void Before_DayUpdate(Pet __instance, out PetBowl? __state)
    {
        __state = null;
        try
        {
            if (!Instance.Config.Enabled || !Context.IsMainPlayer)
                return;

            // the game only does this when GetPetBowl finds nothing, which no longer happens if there's any bowl
            if (GetOwnBowl(__instance) is null)
                GetBowls(Game1.getFarm()).FirstOrDefault(bowl => !bowl.HasPet())?.AssignPet(__instance);

            List<PetBowl> bowls = GetBowlsFor(__instance);
            bool foundFull = false;
            if (!FedTonight && bowls.Any(bowl => bowl.watered.Value))
            {
                FedTonight = foundFull = true;
                foreach (PetBowl bowl in bowls)
                    bowl.watered.Value = false;
            }

            if (FedTonight && __instance.GetPetBowl() is { } ownBowl)
            {
                if (!foundFull && ownBowl.watered.Value)
                    __state = ownBowl;
                ownBowl.watered.Value = true;
            }
        }
        catch (Exception ex)
        {
            Instance.Monitor.Log($"Failed in {nameof(Before_DayUpdate)}:\n{ex}", LogLevel.Error);
        }
    }

    private static void After_DayUpdate(PetBowl? __state)
    {
        if (__state != null)
            __state.watered.Value = true;
    }

    /// <summary>Put pets that share a bowl next to it instead of all on the same tile.</summary>
    private static bool Before_WarpToPetBowl(Pet __instance)
    {
        try
        {
            if (!Instance.Config.Enabled || GetOwnBowl(__instance) != null || __instance.GetPetBowl() is not { } bowl)
                return true;
            if (Game1.getLocationFromName(bowl.parentLocationName.Value) is not { } location)
                return true;

            Vector2 spot = Utility.PointToVector2(bowl.GetPetSpot());
            Vector2 tile = FindFreeTile(__instance, location, spot) ?? spot;
            __instance.faceDirection(2);
            Game1.warpCharacter(__instance, location, tile);
            return false;
        }
        catch (Exception ex)
        {
            Instance.Monitor.Log($"Failed in {nameof(Before_WarpToPetBowl)}:\n{ex}", LogLevel.Error);
            return true;
        }
    }

    /// <summary>Find a close spot with room for a pet (they're two tiles wide) and no other pet right next to it.</summary>
    private static Vector2? FindFreeTile(Pet pet, GameLocation location, Vector2 center)
    {
        List<Vector2> taken = location.characters.OfType<Pet>().Where(other => !ReferenceEquals(other, pet)).Select(other => other.Tile).ToList();
        // the assigned pet may arrive later, so keep its spot free
        taken.Add(center);

        const int radius = 5;
        var tiles =
            from x in Enumerable.Range(-radius, radius * 2 + 1)
            from y in Enumerable.Range(-radius, radius * 2 + 1)
            let tile = center + new Vector2(x, y)
            orderby x * x + y * y + (y < 0 ? 10 : 0), y descending, x // rather beside or below the bowl than behind it
            select tile;

        foreach (Vector2 tile in tiles)
        {
            if (taken.Any(other => Math.Abs(other.X - tile.X) < 2 && Math.Abs(other.Y - tile.Y) < 2))
                continue;
            if (location.CanSpawnCharacterHere(tile) && location.CanSpawnCharacterHere(tile + new Vector2(1, 0)))
                return tile;
        }
        return null;
    }

    /// <summary>When clicking a bowl, show the names of all pets that use it.</summary>
    private static void After_DoAction(PetBowl __instance, Vector2 tileLocation)
    {
        try
        {
            if (!Instance.Config.Enabled || !__instance.HasPet() || __instance.isTilePassable(tileLocation))
                return;

            string[] names = Utility.getAllPets()
                .Where(pet => ReferenceEquals(pet.GetPetBowl(), __instance))
                .OrderByDescending(pet => pet.petId.Value == __instance.petId.Value)
                .Select(pet => pet.displayName)
                .ToArray();
            if (names.Length > 1)
                NameTimerMessage(__instance) = Game1.content.LoadString("Strings\\1_6_Strings:PetBowlName", string.Join(", ", names));
        }
        catch (Exception ex)
        {
            Instance.Monitor.Log($"Failed in {nameof(After_DoAction)}:\n{ex}", LogLevel.Error);
        }
    }
}
