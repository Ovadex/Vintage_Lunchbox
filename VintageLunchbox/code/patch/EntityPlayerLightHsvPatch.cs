using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace VintageLunchbox.code.patch;

/**
 * \brief Emits a light blue dynamic glow (light level 7) from the player when a
 *        Temporal Backpack is equipped in a bag slot and the glow hotkey is toggled on.
 */
[HarmonyPatch(typeof(EntityPlayer), nameof(EntityPlayer.LightHsv), MethodType.Getter)]
public static class EntityPlayerLightHsvPatch
{
    // Vintage Story HSV light: Hue 0..63 (36 = light blue), Saturation 0..7 (4 = soft tint), Value 0..31 (7 = light level 7)
    private static readonly byte[] BackpackGlowHsv = [36, 4, 7];

    public static bool GlowEnabled { get; set; } = false;

    public static void Postfix(EntityPlayer __instance, ref byte[]? __result)
    {
        if (!GlowEnabled) return;
        if (__instance == null || !__instance.Alive) return;

        // Only apply the client-side toggle to the local player
        if (__instance.World is not IClientWorldAccessor clientWorld || clientWorld.Player?.Entity != __instance)
        {
            return;
        }

        // Do not downgrade a brighter light source already emitted by the player (e.g., held torch or lantern)
        if (__result != null && __result.Length >= 3 && __result[2] >= BackpackGlowHsv[2]) return;

        if (!HasTemporalBackpackInBagSlot(__instance)) return;

        __result = BackpackGlowHsv;
    }

    public static bool HasTemporalBackpackInBagSlot(EntityPlayer? entity)
    {
        IInventory? backpackInv = entity?.Player?.InventoryManager?.GetOwnInventory(GlobalConstants.backpackInvClassName);
        if (backpackInv == null) return false;

        // Bag slots come first in InventoryPlayerBackPacks, followed by ItemSlotBagContent slots
        int count = backpackInv.Count;
        for (int i = 0; i < count; i++)
        {
            ItemSlot? slot = backpackInv[i];
            if (slot is ItemSlotBagContent) break;

            if (slot?.Itemstack?.Collectible is ItemTemporalBackpack)
            {
                return true;
            }
        }

        return false;
    }
}
