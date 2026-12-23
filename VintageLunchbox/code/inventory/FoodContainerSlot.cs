using VintageLunchbox.code.utility;
using Vintagestory.API.Common;

namespace VintageLunchbox.code.inventory;

/**
 * \brief An ItemSlot for chest/container inventories which only accepts food, drink, or meal container items.
 */
public class FoodContainerSlot(InventoryBase inventory) : ItemSlot(inventory)
{
    public override bool CanTakeFrom(ItemSlot sourceSlot, EnumMergePriority priority = EnumMergePriority.AutoMerge)
    {
        return FoodItemUtility.CanStoreFoodItem(sourceSlot, inventory) && base.CanTakeFrom(sourceSlot, priority);
    }

    public override bool CanHold(ItemSlot sourceSlot)
    {
        return FoodItemUtility.CanStoreFoodItem(sourceSlot, inventory) && base.CanHold(sourceSlot);
    }
}
