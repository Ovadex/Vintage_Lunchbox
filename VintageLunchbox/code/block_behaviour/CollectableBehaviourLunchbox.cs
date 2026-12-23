using VintageLunchbox.code.inventory;
using VintageLunchbox.code.utility;
using System;
using System.Collections.Generic;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace VintageLunchbox.code.block_behaviour;

class CollectableBehaviorLunchbox(CollectibleObject obj) : CollectibleBehaviorHeldBag(obj), IHeldBag
{
    // Keyed by (Side, guid) so singleplayer server and client never overwrite each other's tracking
    private static readonly Dictionary<(EnumAppSide, string), LunchboxData> _lunchbox_tracking = [];

    private Type _slot_type = typeof(FoodSlot);
    private bool _is_mixed_slots = false;
    private int _food_slot_count = 0;
    private string? _food_slot_bg_color = null;

    // Overrides
    public override void Initialize(JsonObject properties)
    {
        base.Initialize(properties);

        var type = properties["slotType"].AsString("");
        if (type == "Generic")
        {
            _slot_type = typeof(ItemSlotBagContent);
        }
        else if (type == "Mixed")
        {
            _is_mixed_slots = true;
            _food_slot_count = properties["foodSlotCount"].AsInt(4);
            _food_slot_bg_color = properties["foodSlotBgColor"].AsString(null);
        }
    }

    private ItemSlotBagContent CreateBagSlot(InventoryBase parentinv, int bagIndex, int slotIndex, EnumItemStorageFlags flags, string defaultBgColHex)
    {
        if (_is_mixed_slots)
        {
            bool isFoodSlot = slotIndex < _food_slot_count;
            ItemSlotBagContent mixedSlot = isFoodSlot
                ? new FoodSlot(parentinv, bagIndex, slotIndex, flags)
                : new ItemSlotBagContent(parentinv, bagIndex, slotIndex, flags);
            mixedSlot.HexBackgroundColor = isFoodSlot && !string.IsNullOrEmpty(_food_slot_bg_color)
                ? _food_slot_bg_color
                : defaultBgColHex;
            return mixedSlot;
        }

        ItemSlotBagContent slot = (ItemSlotBagContent)Activator.CreateInstance(_slot_type, parentinv, bagIndex, slotIndex, flags)!;
        slot.HexBackgroundColor = defaultBgColHex;
        return slot;
    }

    public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
    {
        float spoilage_modifier = SpoilageUtility.GetSpoilageRateMul(inSlot?.Itemstack?.Collectible);

        // This info technically lives on the Lunchbox but the order looks strange so we'll put it here
        dsc.AppendLine(Lang.Get("Stored food perish speed: {0}x", Math.Round(spoilage_modifier, 2)));
    }

    /*
     * Copy of CollectibleBehaviorHeldBag::GetOrCreateSlots but ItemSlotBagContent slots are initialized to FoodSlot 
     * because we need to specify a new ItemSlot for this bag to hold and there is no nice way to do it and we can't override the parent.
     */
    public new List<ItemSlotBagContent> GetOrCreateSlots(ItemStack bagstack, InventoryBase parentinv, int bagIndex, IWorldAccessor world)
    {
        var bagContents = new List<ItemSlotBagContent>();

        string bgcolhex = GetSlotBgColor(bagstack);
        var flags = GetStorageFlags(bagstack);
        int quantitySlots = GetQuantitySlots(bagstack);

        ITreeAttribute stackBackPackTree = bagstack.Attributes.GetTreeAttribute("backpack");
        if (stackBackPackTree == null)
        {
            stackBackPackTree = new TreeAttribute();
            TreeAttribute slotsTree = new();

            for (int slotIndex = 0; slotIndex < quantitySlots; slotIndex++)
            {
                ItemSlotBagContent slot = CreateBagSlot(parentinv, bagIndex, slotIndex, flags, bgcolhex); // Change
                bagContents.Add(slot);
                slotsTree["slot-" + slotIndex] = new ItemstackAttribute(null);
            }

            stackBackPackTree["slots"] = slotsTree;
            bagstack.Attributes["backpack"] = stackBackPackTree;
        }
        else
        {
            ITreeAttribute slotsTree = stackBackPackTree.GetTreeAttribute("slots");

            foreach (var val in slotsTree)
            {
                int slotIndex = val.Key.Split("-")[1].ToInt();
                ItemSlotBagContent slot = CreateBagSlot(parentinv, bagIndex, slotIndex, flags, bgcolhex); // Change

                if (val.Value?.GetValue() != null)
                {
                    ItemstackAttribute attr = (ItemstackAttribute)val.Value;
                    slot.Itemstack = attr.value;
                    slot.Itemstack.ResolveBlockOrItem(world);
                }

                while (bagContents.Count <= slotIndex) bagContents.Add(null!);
                bagContents[slotIndex] = slot;
            }

            // Expand older saved bags (e.g. 8-slot Temporal Backpack upgraded to 18 slots)
            for (int slotIndex = 0; slotIndex < quantitySlots; slotIndex++)
            {
                if (slotIndex >= bagContents.Count)
                {
                    ItemSlotBagContent slot = CreateBagSlot(parentinv, bagIndex, slotIndex, flags, bgcolhex);
                    bagContents.Add(slot);
                    slotsTree["slot-" + slotIndex] = new ItemstackAttribute(null);
                }
                else if (bagContents[slotIndex] == null)
                {
                    ItemSlotBagContent slot = CreateBagSlot(parentinv, bagIndex, slotIndex, flags, bgcolhex);
                    bagContents[slotIndex] = slot;
                    slotsTree["slot-" + slotIndex] = new ItemstackAttribute(null);
                }
            }
        }

        /*
         * Cache the bagContents before we return because otherwise we cannot access the created slots 
         * for the lunchbox implementation without recreating the slots and we want them to match
         */
        ConfigureAutoEat(bagstack, parentinv, bagContents); // Change

        return bagContents;
    }

    // Lunchbox

    /**
    * \brief Returns the tracked LunchboxData for \p lunchbox, or null if not currently tracked.
    */
    public LunchboxData? GetLunchboxData(ItemStack lunchbox, EnumAppSide side = EnumAppSide.Server)
    {
        var guid = lunchbox.Attributes.GetAsString(LunchboxData.LUNCHBOX_ID, "");
        if (string.IsNullOrEmpty(guid)) return null;

        _lunchbox_tracking.TryGetValue((side, guid), out var data);
        return data;
    }

    /**
    * \brief Registers the data tracking for the \p lunchbox using its \p bagContents for the \p inventory.
    * \note Lazy loads and logs the tracking information as needed.
    */
    public void ConfigureAutoEat(ItemStack lunchbox, InventoryBase? inventory, List<ItemSlotBagContent> bagContents)
    {
        var side = inventory?.Api?.Side ?? EnumAppSide.Server;

        // Get the GUID or Assign if not exists
        var guid = lunchbox.Attributes.GetAsString(LunchboxData.LUNCHBOX_ID, null);
        if (guid == null)
        {
            guid = Guid.NewGuid().ToString();
            // Assign the GUID so it persists between saves / copies
            lunchbox.Attributes.SetString(LunchboxData.LUNCHBOX_ID, guid);

            VintageLunchboxModSystem.Log("Adding GUID [" + guid + "] to [" + lunchbox.GetName() + "]");
        }

        var key = (side, guid);

        // Add Tracking Status
        if (!_lunchbox_tracking.TryGetValue(key, out var data))
        {
            VintageLunchboxModSystem.Log("Adding Lunchbox Tracking for [" + lunchbox.GetName() + "-" + guid + "]");
            data = new LunchboxData(guid);
            _lunchbox_tracking.Add(key, data);
        }

        var old_inventory = data.GetInventory();

        data.UpdateData(lunchbox, inventory, bagContents);

        if (old_inventory != null && !ReferenceEquals(old_inventory, inventory))
        {
            UnsubscribeInventoryIfUnused(old_inventory);
        }

        if (inventory != null)
        {
            // Ensure we are subscribed exactly once
            inventory.OnAcquireTransitionSpeed -= Inventory_OnAcquireTransitionSpeed;
            inventory.OnAcquireTransitionSpeed += Inventory_OnAcquireTransitionSpeed;
        }
    }

    /**
    * \brief Detaches \p lunchbox from tracking, unregistering inventory listeners.
    */
    public void DetachLunchbox(ItemStack? lunchbox, EnumAppSide side = EnumAppSide.Server)
    {
        var guid = lunchbox?.Attributes?.GetAsString(LunchboxData.LUNCHBOX_ID, "");
        if (string.IsNullOrEmpty(guid)) return;

        var key = (side, guid);
        if (_lunchbox_tracking.TryGetValue(key, out var data))
        {
            var old_inventory = data.GetInventory();
            data.Detach();
            _lunchbox_tracking.Remove(key);

            if (old_inventory != null)
            {
                UnsubscribeInventoryIfUnused(old_inventory);
            }
        }
    }

    /**
    * \brief Detaches all tracked lunchboxes belonging to \p player (e.g. on player disconnect).
    */
    public static void DetachPlayer(EntityPlayer? player)
    {
        if (player == null) return;

        List<(EnumAppSide, string)> to_remove = [];
        foreach (var kvp in _lunchbox_tracking)
        {
            if (ReferenceEquals(kvp.Value.GetPlayerEntity(), player))
            {
                to_remove.Add(kvp.Key);
            }
        }

        foreach (var key in to_remove)
        {
            var data = _lunchbox_tracking[key];
            var old_inventory = data.GetInventory();
            data.Detach();
            _lunchbox_tracking.Remove(key);

            if (old_inventory != null)
            {
                UnsubscribeInventoryIfUnused(old_inventory);
            }
        }
    }

    /**
    * \brief Clears all tracked lunchboxes and listeners (e.g. on mod unload / world shutdown).
    */
    public static void ClearAllTracking()
    {
        foreach (var data in _lunchbox_tracking.Values)
        {
            var inv = data.GetInventory();
            if (inv != null)
            {
                inv.OnAcquireTransitionSpeed -= Inventory_OnAcquireTransitionSpeed;
            }
            data.Detach();
        }

        _lunchbox_tracking.Clear();
    }

    private static void UnsubscribeInventoryIfUnused(InventoryBase inventory)
    {
        foreach (var tracked in _lunchbox_tracking.Values)
        {
            if (ReferenceEquals(tracked.GetInventory(), inventory))
            {
                return;
            }
        }

        inventory.OnAcquireTransitionSpeed -= Inventory_OnAcquireTransitionSpeed;
    }

    /**
    * \brief Returns a transition speed modification for spoilage rate functionality.
    */
    private static float Inventory_OnAcquireTransitionSpeed(EnumTransitionType transType, ItemStack stack, float baseMul)
    {
        if (transType != EnumTransitionType.Perish) return baseMul;
        if (stack == null || stack.Collectible == null) return baseMul;

        foreach (var data in _lunchbox_tracking.Values)
        {
            if (data.ContainsStack(stack))
            {
                return baseMul * data.GetSpoilageModifier();
            }
        }

        return baseMul;
    }
}