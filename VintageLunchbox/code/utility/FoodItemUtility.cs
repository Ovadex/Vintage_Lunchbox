using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace VintageLunchbox.code.utility;

/**
 * \brief Contains various utilities used by the Lunchbox to determine food items & related functionality.
 */
public static class FoodItemUtility
{
    /**
     * \brief Returns whether the item in \p source_slot is allowed inside a food-only slot of \p inventory.
     */
    public static bool CanStoreFoodItem(ItemSlot? source_slot, InventoryBase? inventory)
    {
        var player_entity = GetPlayerOwnerFromInventory(inventory);
        var world = player_entity?.World ?? inventory?.Api?.World;
        if (world == null) return false;

        bool food_item_has_satiety = HasNutritionInformation(source_slot, player_entity, world);
        bool food_item_has_hydration = HasHydrationInformation(source_slot, player_entity, world);
        bool is_meal_container = IsMealContainer(source_slot);

        return food_item_has_satiety || food_item_has_hydration || is_meal_container;
    }

    /**
     * \brief Returns whether the \p slot in the \p player_entity's inventory contains nutritional information or not.
     */
    public static bool HasNutritionInformation(ItemSlot? slot, EntityPlayer? player_entity, IWorldAccessor? world)
    {
        var item = slot?.Itemstack?.Collectible;
        FoodNutritionProperties? nutrition = item?.GetNutritionProperties(world, slot?.Itemstack, player_entity);

        if (nutrition?.Satiety > 0.0f)
        {
            return true;
        }

        BlockMeal? block_meal = item as BlockMeal;
        FoodNutritionProperties[]? nutrition_props = block_meal?.GetContentNutritionProperties(world, slot, player_entity);
        if (nutrition_props != null && nutrition_props.Length > 0)
        {
            bool result = true;
            foreach (FoodNutritionProperties? props in nutrition_props)
            {
                result = result && props?.Satiety > 0.0f;
                if (!result) { break; }
            }

            return result;
        }

        BlockCookedContainerBase? block_container = item as BlockCookedContainerBase;
        if (block_container != null && world != null)
        {
            var contents = block_container.GetNonEmptyContents(world, slot?.Itemstack);
            return contents.Length > 0 && !MealMeshCache.ContentsRotten(contents);
        }

        return false;
    }

    /**
     * \brief Returns whether the item held in \p slot is a meal container or not.
     * \note A meal container is a bowl, a pot, a crock, etc.
     */
    public static bool IsMealContainer(ItemSlot? slot)
    {
        return slot?.Itemstack?.Collectible?.Attributes?["mealContainer"].AsBool() == true;
    }

    /**
     * \brief Returns the PlayerEntity which owns the \p inventory, if applicable.
     */
    public static EntityPlayer? GetPlayerOwnerFromInventory(InventoryBase? inventory)
    {
        if (inventory is not InventoryBasePlayer player_inventory)
        {
            return null;
        }

        return player_inventory.Player?.Entity;
    }

    /**
     * \brief Returns whether the item in \p slot is a meal container that can hold meals or not.
     * \note There is no way to be sure what a "meal holding container" is (ex. Bowl). For now we check the code to verify it is a bowl.
     */
    public static bool IsMealHoldingContainer(ItemSlot? slot)
    {
        return IsMealContainer(slot) && slot?.Itemstack?.Collectible?.FirstCodePart().ToString() == "bowl";
    }

    /**
     * \brief Returns whether the \p slot in the \p player_entity's inventory contains hydration information or not.
     * \note Hydrate or Diedrate Compatibility
     */
    public static bool HasHydrationInformation(ItemSlot? slot, EntityPlayer? player_entity, IWorldAccessor? world)
    {
        // Hydrate or Diedrate adds an item attribute called Hydration.
        // Hydration can be negative, positive or zero.
        // Only look for Hydratation Information that is positive since we are triggering this because we thirsty.

        var item = slot?.Itemstack?.Collectible;
        if (item == null)
        {
            return false;
        }

        var hydration = item.Attributes?["Hydration"].AsFloat();
        if (hydration > 0.0f)
        {
            return true;
        }

        BlockContainer? block_container = item as BlockContainer;
        if (block_container != null && world != null)
        {
            var contents = block_container.GetNonEmptyContents(world, slot?.Itemstack);

            foreach (var i in contents)
            {
                if (i.ItemAttributes?["Hydration"].AsFloat() > 0.0f)
                {
                    return true;
                }
            }
        }

        return false;
    }
}



