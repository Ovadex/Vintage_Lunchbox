using VintageLunchbox.code.inventory;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace VintageLunchbox.code.utility;

/**
 * \brief Contains various utilities used by the Lunchbox for assisting with auto-eat functionality.
 */
public static class AutoEatUtility
{
    private static readonly object activePlayersLock = new();
    private static readonly HashSet<string> activePlayers = [];

    /**
     * \brief Clears the re-entrancy tracking set (e.g. on server shutdown).
     */
    public static void ClearActivePlayers()
    {
        lock (activePlayersLock)
        {
            activePlayers.Clear();
        }
    }

    private static string GetPlayerKey(EntityPlayer player)
    {
        return !string.IsNullOrEmpty(player.PlayerUID)
            ? player.PlayerUID
            : player.EntityId.ToString();
    }

    /**
    * \brief Called when hunger-related statistics are changed for the \p data. If the current satiety is less than the minimum then auto-eat from the lunchbox inventory.
    */
    public static void OnHungerChanged(LunchboxData data)
    {
        var player = data.GetPlayerEntity();
        if (player == null) return;

        TryEatFromSlots(data.GetSlots(), player);
    }

    /**
     * \brief Called when thirst-related statistics are changed for the \p data. If the current thirst is less than the minimum then auto-drink from the lunchbox inventory.
     */
    public static void OnThirstChanged(LunchboxData data)
    {
        var player = data.GetPlayerEntity();
        if (player == null) return;

        TryDrinkFromSlots(data.GetSlots(), player);
    }

    /**
     * \brief Checks if \p player is hungry and attempts to consume the first valid edible item from \p slots.
     * \return True if an item was consumed.
     */
    public static bool TryEatFromSlots(IReadOnlyList<ItemSlot>? slots, EntityPlayer? player)
    {
        if (player == null || slots == null || slots.Count == 0) return false;

        string playerKey = GetPlayerKey(player);
        lock (activePlayersLock)
        {
            if (!activePlayers.Add(playerKey)) return false;
        }

        try
        {
            ITreeAttribute? hunger_tree = player.WatchedAttributes.GetTreeAttribute(LunchboxData.HUNGER_KEY);
            if (hunger_tree == null) return false;

            var current_old = hunger_tree.GetFloat("currentsaturation");
            if (current_old > (float)VintageLunchboxModSystem.config.minimum_satiety)
            {
                return false;
            }

            var edible_slot = FindFirstValidSlot(slots, player, FoodItemUtility.HasNutritionInformation);
            if (edible_slot == null) return false;

            ConsumeItem(edible_slot, player);

            var current_new = hunger_tree.GetFloat("currentsaturation");
            VintageLunchboxModSystem.Log(player, "Saturation change from [" + current_old + "] to [" + current_new + "]");
            VintageLunchboxModSystem.Log(player, "Edible slot changed [" + edible_slot.Itemstack?.ToString() + "]");
            return true;
        }
        finally
        {
            lock (activePlayersLock)
            {
                activePlayers.Remove(playerKey);
            }
        }
    }

    /**
     * \brief Checks if \p player is thirsty and attempts to consume the first valid drinkable item from \p slots.
     * \return True if an item was consumed.
     */
    public static bool TryDrinkFromSlots(IReadOnlyList<ItemSlot>? slots, EntityPlayer? player)
    {
        if (player == null || slots == null || slots.Count == 0) return false;

        string playerKey = GetPlayerKey(player);
        lock (activePlayersLock)
        {
            if (!activePlayers.Add(playerKey)) return false;
        }

        try
        {
            ITreeAttribute? thirst_tree = player.WatchedAttributes.GetTreeAttribute(LunchboxData.THIRST_KEY);
            if (thirst_tree == null) return false;

            var current_old = thirst_tree.GetFloat("currentThirst");
            if (current_old > (float)VintageLunchboxModSystem.config.minimum_thirst)
            {
                return false;
            }

            var drinkable_slot = FindFirstValidSlot(slots, player, FoodItemUtility.HasHydrationInformation);
            if (drinkable_slot == null) return false;

            ConsumeItem(drinkable_slot, player);

            var current_new = thirst_tree.GetFloat("currentThirst");
            VintageLunchboxModSystem.Log(player, "Thirst change from [" + current_old + "] to [" + current_new + "]");
            VintageLunchboxModSystem.Log(player, "Drinkable slot changed [" + drinkable_slot.Itemstack?.ToString() + "]");
            return true;
        }
        finally
        {
            lock (activePlayersLock)
            {
                activePlayers.Remove(playerKey);
            }
        }
    }

    /**
     * \brief Attempts to have the \p player consume the food item located in the \p slot.
     */
    private static void ConsumeItem(ItemSlot? slot, EntityPlayer? player)
    {
        const float minimum_seconds = 2; // In order for eating to occur for meals they must have been munched on for at least 2 seconds. The lunchbox fakes this and does it instantly.
        var item = slot?.Itemstack?.Collectible;
        if (item == null || player == null) return;

        item.OnHeldInteractStop(minimum_seconds, slot, player, null, null);
    }

    /**
     * \brief Returns the first inventory slot within \p contents that contains edible items matching \p CriteriaFunction.
     */
    private static ItemSlot? FindFirstValidSlot(IReadOnlyList<ItemSlot> contents, EntityPlayer player, System.Func<ItemSlot?, EntityPlayer?, IWorldAccessor?, bool> CriteriaFunction)
    {
        ItemSlot? cooked_container_slot = null;
        ItemSlot? meal_holding_container_slot = null;
        ItemSlot? first_edible_slot = null;

        var world = player.World;
        if (world == null)
        {
            return null;
        }

        foreach (ItemSlot? slot in contents)
        {
            if (slot == null) { continue; }

            // Cooked Container Search (ex. Crocks, Pots)
            var item = slot.Itemstack?.Collectible;
            if (cooked_container_slot == null && item is BlockCookedContainerBase)
            {
                var container = item as BlockCookedContainerBase;
                if (container == null || container.IsEmpty(slot.Itemstack)) { continue; }
                if (!CriteriaFunction(slot, player, world)) { continue; }

                cooked_container_slot = slot;
            }

            // Meal Holding Container Check (ex. Empty Bowls)
            if (meal_holding_container_slot == null && item is not BlockMeal && FoodItemUtility.IsMealHoldingContainer(slot) && !CriteriaFunction(slot, player, world))
            {
                meal_holding_container_slot = slot;
            }

            // If our slot has nutrition/hydration information
            // This could also include cooked containers so let's make sure we don't select it directly
            if (first_edible_slot == null && item is not BlockCookedContainerBase && CriteriaFunction(slot, player, world))
            {
                first_edible_slot = slot;
            }

            // We found an edible slot and we haven't found a cooked container so this is the slot we want to eat
            if (first_edible_slot != null && cooked_container_slot == null) { return first_edible_slot; }

            // We haven't found both a cooked container and a meal holding container so keep looking
            if (meal_holding_container_slot == null || cooked_container_slot == null) { continue; }

            // Make Meal
            var cooked_container = cooked_container_slot.Itemstack?.Collectible as BlockCookedContainerBase;
            bool? result = cooked_container?.ServeIntoStack(meal_holding_container_slot, cooked_container_slot, world);
            if (result != true)
            {
                meal_holding_container_slot = null;
                continue;
            }

            return meal_holding_container_slot;
        }

        return first_edible_slot;
    }
}