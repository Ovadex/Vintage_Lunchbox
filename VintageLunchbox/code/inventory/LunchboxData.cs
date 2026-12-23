using VintageLunchbox.code.item;
using VintageLunchbox.code.utility;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VintageLunchbox.code.inventory;

/**
 * \brief Data representation of a lunchbox's current equip and inventory status.
 * \details 
 * Lunchbox data is split up into various other classes and data structures such as ItemStacks, EntityPlayer, InventoryBase, and so on.
 * The Lunchboxes require all of the data to be consolidated in order to implement the auto-eat, spoilage rate, and other lunchbox functionality.
 */
public class LunchboxData(string guid)
{
    // Constants
    public static readonly string HUNGER_KEY = "hunger"; //! Key for hunger-related statistics for the player
    public static readonly string THIRST_KEY = "thirst"; //! Key for thirst-related statistics for the player. Hydrate or Diedrate compatibility.
    public static readonly string LUNCHBOX_ID = "vintagelunchbox_guid"; //! Key for tracking the lunchbox GUID value.

    // Members
    private EntityPlayer? _player_entity = null; //! Player entity that has the lunchbox equipped. If null then the box is not equipped.
    private InventoryBase? _inventory = null; //! Inventory of the player that has the lunchbox equipped. If null then the box is not equipped.
    private List<ItemSlotBagContent> _slots = []; //! Cached inventory slots of the player that has the lunchbox equipped. If empty then the box is not equipped.
    private ILunchbox? _lunchbox = null; //! Object type of the lunchbox we track.
    private float _spoilage_modifier = 1.0f; //! Spoilage multiplier for items stored in this lunchbox.
    private readonly string _id = guid; //! ID of the tracked lunchbox.

    // Overrides
    public override bool Equals(object? obj)
    {
        return obj is LunchboxData other && _id == other._id;
    }

    public override int GetHashCode()
    {
        return _id.GetHashCode();
    }

    public static bool operator !=(LunchboxData? a, LunchboxData? b)
    {
        return !(a == b);
    }

    public static bool operator ==(LunchboxData? a, LunchboxData? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;
        return a._id == b._id;
    }

    // Setters

    /**
     * \brief Updates the \p lunchbox data with the current player \p inventory and \p bagContents.
     */
    public void UpdateData(ItemStack lunchbox, InventoryBase? inventory, List<ItemSlotBagContent> bagContents)
    {
        var player = inventory?.ClassName == GlobalConstants.backpackInvClassName
            ? FoodItemUtility.GetPlayerOwnerFromInventory(inventory)
            : null;

        // Order Important
        SetLunchbox(lunchbox.Collectible as ILunchbox);
        _spoilage_modifier = SpoilageUtility.GetSpoilageRateMul(lunchbox.Collectible);
        SetPlayerEntity(player);
        SetInventory(inventory);
        SetSlots(bagContents);
    }

    /**
     * \brief Detaches this lunchbox from its player and inventory, unregistering all event listeners.
     */
    public void Detach()
    {
        SetPlayerEntity(null);
        SetInventory(null);
        _slots = [];
    }

    /**
     * \brief Sets the \p player that has the lunchbox currently equipped and configures that player for auto-eat functionality.
     * \note Logs when the lunchbox changes player ownership.
     */
    private void SetPlayerEntity(EntityPlayer? player)
    {
        var same = player == _player_entity;
        var old_entity_name = _player_entity != null ? _player_entity.GetName() : "null";
        var new_entity_name = player != null ? player.GetName() : "null";

        _player_entity = player;

        if (!same)
        {
            VintageLunchboxModSystem.Log("Changing Player Entity from [" + old_entity_name + "] to [" + new_entity_name + "]");
        }
    }

    private void SetLunchbox(ILunchbox? lunchbox)
    {
        _lunchbox = lunchbox;
    }

    private void SetInventory(InventoryBase? inventory)
    {
        _inventory = inventory;
    }

    public InventoryBase? GetInventory()
    {
        return _inventory;
    }

    public float GetSpoilageModifier()
    {
        return _spoilage_modifier;
    }

    public bool ContainsStack(ItemStack stack)
    {
        foreach (ItemSlotBagContent? slot in _slots)
        {
            if (slot != null && ReferenceEquals(slot.Itemstack, stack))
            {
                return true;
            }
        }

        return false;
    }

    /**
     * \brief Sets the cached inventory \p slots.
     */
    private void SetSlots(List<ItemSlotBagContent> slots)
    {
        _slots = slots;
    }

    // Getters
    public EntityPlayer? GetPlayerEntity()
    {
        return _player_entity;
    }

    public List<ItemSlotBagContent> GetSlots()
    {
        return _slots;
    }

    // Auto-Eat Functionality
    private void OnHungerChanged()
    {
        if (_lunchbox == null || _player_entity == null || _inventory == null || _slots.Count == 0) return;

        AutoEatUtility.OnHungerChanged(this);
    }

    private void OnThirstChanged()
    {
        if (_lunchbox == null || _player_entity == null || _inventory == null || _slots.Count == 0) return;

        AutoEatUtility.OnThirstChanged(this);
    }
}