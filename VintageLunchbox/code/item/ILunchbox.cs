using VintageLunchbox.code.block_behaviour;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VintageLunchbox.code.item;

public class ILunchbox : Item
{
    /**
    * \brief Called when the item changes inventory slots.
    */
    public override void OnModifiedInInventorySlot(IWorldAccessor world, ItemSlot slot, ItemStack extractedStack)
    {
        var behaviour = GetCollectibleInterface<CollectableBehaviorLunchbox>();
        if (behaviour == null) return;

        var side = world?.Side ?? EnumAppSide.Server;

        if (slot == null || slot.Itemstack == null)
        {
            if (extractedStack != null)
            {
                behaviour.DetachLunchbox(extractedStack, side);
            }
            return;
        }

        if (slot.Inventory?.ClassName != GlobalConstants.backpackInvClassName)
        {
            behaviour.DetachLunchbox(slot.Itemstack, side);
            return;
        }

        var data = behaviour.GetLunchboxData(slot.Itemstack, side);
        if (data != null)
        {
            behaviour.ConfigureAutoEat(slot.Itemstack, slot.Inventory, data.GetSlots());
        }
    }

    /**
    * \brief Whether to allow auto-eat or not for items of this type.
    */
    public virtual bool CanAutoEat() { return true; }
}

