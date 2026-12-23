using VintageLunchbox.code.block;
using VintageLunchbox.code.inventory;
using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace VintageLunchbox.code.utility;

/**
 * \brief Manages server-side auto-eating and auto-drinking from Lunchbox and Cooler blocks carried on a player's hotbar.
 */
public class HotbarAutoEatManager
{
    private const int DeferDelayMs = 50;
    private const long ConsumeCooldownMs = 250;

    private readonly ICoreServerAPI sapi;
    private readonly Dictionary<string, (EntityPlayer Entity, Action HungerHandler, Action ThirstHandler)> playerListeners = [];
    private readonly HashSet<(string PlayerUid, bool IsThirst)> pendingChecks = [];
    private readonly Dictionary<(string PlayerUid, bool IsThirst), long> lastConsumeTimeMs = [];
    private bool disposed = false;

    public HotbarAutoEatManager(ICoreServerAPI api)
    {
        sapi = api;
        sapi.Event.PlayerNowPlaying += OnPlayerNowPlaying;
        sapi.Event.PlayerDisconnect += OnPlayerDisconnect;
    }

    private void OnPlayerNowPlaying(IServerPlayer byPlayer)
    {
        var entity = byPlayer?.Entity;
        if (byPlayer == null || entity == null) return;

        UnregisterPlayer(byPlayer.PlayerUID);

        Action hungerHandler = () => ScheduleConsumeCheck(byPlayer, isThirst: false);
        Action thirstHandler = () => ScheduleConsumeCheck(byPlayer, isThirst: true);

        entity.WatchedAttributes.RegisterModifiedListener(LunchboxData.HUNGER_KEY, hungerHandler);
        entity.WatchedAttributes.RegisterModifiedListener(LunchboxData.THIRST_KEY, thirstHandler);

        playerListeners[byPlayer.PlayerUID] = (entity, hungerHandler, thirstHandler);
    }

    private void OnPlayerDisconnect(IServerPlayer byPlayer)
    {
        if (byPlayer == null) return;
        UnregisterPlayer(byPlayer.PlayerUID);
    }

    private void UnregisterPlayer(string playerUid)
    {
        if (playerListeners.TryGetValue(playerUid, out var entry))
        {
            entry.Entity.WatchedAttributes.UnregisterListener(entry.HungerHandler);
            entry.Entity.WatchedAttributes.UnregisterListener(entry.ThirstHandler);
            playerListeners.Remove(playerUid);
        }

        pendingChecks.Remove((playerUid, false));
        pendingChecks.Remove((playerUid, true));
        lastConsumeTimeMs.Remove((playerUid, false));
        lastConsumeTimeMs.Remove((playerUid, true));
    }

    private void ScheduleConsumeCheck(IServerPlayer player, bool isThirst)
    {
        if (disposed) return;

        string playerUid = player.PlayerUID;
        if (string.IsNullOrEmpty(playerUid)) return;

        var checkKey = (playerUid, isThirst);
        if (!pendingChecks.Add(checkKey))
        {
            return;
        }

        int delayMs = DeferDelayMs;
        if (lastConsumeTimeMs.TryGetValue(checkKey, out long lastMs))
        {
            long elapsed = sapi.World.ElapsedMilliseconds - lastMs;
            if (elapsed >= 0 && elapsed < ConsumeCooldownMs)
            {
                delayMs = (int)Math.Max(DeferDelayMs, ConsumeCooldownMs - elapsed);
            }
        }

        try
        {
            sapi.Event.RegisterCallback(_ => RunDeferredConsumeCheck(player, playerUid, isThirst, checkKey), delayMs);
        }
        catch
        {
            pendingChecks.Remove(checkKey);
            throw;
        }
    }

    private void RunDeferredConsumeCheck(IServerPlayer player, string playerUid, bool isThirst, (string PlayerUid, bool IsThirst) checkKey)
    {
        try
        {
            if (disposed) return;
            if (!playerListeners.TryGetValue(playerUid, out var entry) || !ReferenceEquals(entry.Entity, player.Entity))
            {
                return;
            }
            if (player.ConnectionState != EnumClientState.Playing) return;

            bool consumed = TryConsumeForPlayer(player, isThirst);
            if (consumed)
            {
                lastConsumeTimeMs[checkKey] = sapi.World.ElapsedMilliseconds;
            }
        }
        finally
        {
            pendingChecks.Remove(checkKey);
        }
    }

    private bool TryConsumeForPlayer(IServerPlayer player, bool isThirst)
    {
        var entity = player.Entity;
        if (entity == null || !entity.Alive) return false;

        // 1. Check Lunchboxes and Coolers on the player's hotbar (slots 0..9)
        if (TryConsumeFromHotbar(player, entity, isThirst))
        {
            return true;
        }

        // 2. Check equipped Temporal Backpacks in the player's backpack slots
        return TryConsumeFromTemporalBackpacks(player, entity, isThirst);
    }

    private bool TryConsumeFromHotbar(IServerPlayer player, EntityPlayer entity, bool isThirst)
    {
        var hotbar = player.InventoryManager?.GetOwnInventory(GlobalConstants.hotBarInvClassName);
        if (hotbar == null) return false;

        // Only scan the 10 standard hotbar slots (0..9)
        int maxHotbarSlots = Math.Min(10, hotbar.Count);
        for (int i = 0; i < maxHotbarSlots; i++)
        {
            ItemSlot? hotbarSlot = hotbar[i];
            if (hotbarSlot?.Itemstack?.Collectible is not BlockLunchbox lunchboxBlock) continue;
            if (!lunchboxBlock.CanAutoEat()) continue;

            var contents = lunchboxBlock.GetContents(sapi.World, hotbarSlot.Itemstack);
            if (contents == null || contents.Length == 0) continue;

            var dummyInv = new DummyInventory(sapi, contents.Length);
            var tempSlots = new List<ItemSlot>(contents.Length);
            for (int s = 0; s < contents.Length; s++)
            {
                dummyInv[s].Itemstack = contents[s];
                tempSlots.Add(dummyInv[s]);
            }

            bool consumed = isThirst
                ? AutoEatUtility.TryDrinkFromSlots(tempSlots, entity)
                : AutoEatUtility.TryEatFromSlots(tempSlots, entity);

            if (consumed)
            {
                var updatedStacks = new ItemStack?[contents.Length];
                for (int s = 0; s < contents.Length; s++)
                {
                    updatedStacks[s] = dummyInv[s].Itemstack;
                }

                lunchboxBlock.SetContents(hotbarSlot.Itemstack, updatedStacks);
                hotbarSlot.MarkDirty();
                return true;
            }
        }

        return false;
    }

    private bool TryConsumeFromTemporalBackpacks(IServerPlayer player, EntityPlayer entity, bool isThirst)
    {
        if (!VintageLunchboxModSystem.config.temporal_backpack_autoeat_enabled) return false;

        var backpackInv = player.InventoryManager?.GetOwnInventory(GlobalConstants.backpackInvClassName);
        if (backpackInv == null) return false;

        // Collect ItemSlotBagContent slots belonging to each equipped Temporal Backpack (bag indices 0..3)
        var slotsByBag = new Dictionary<int, List<ItemSlot>>();
        for (int i = 0; i < backpackInv.Count; i++)
        {
            if (backpackInv[i] is not ItemSlotBagContent bagSlot) continue;

            int bagIndex = bagSlot.BagIndex;
            if (bagIndex < 0 || bagIndex >= backpackInv.Count) continue;
            if (backpackInv[bagIndex]?.Itemstack?.Collectible is not ItemTemporalBackpack) continue;

            if (!slotsByBag.TryGetValue(bagIndex, out var list))
            {
                list = [];
                slotsByBag[bagIndex] = list;
            }
            list.Add(bagSlot);
        }

        foreach (var bagSlots in slotsByBag.Values)
        {
            bool consumed = isThirst
                ? AutoEatUtility.TryDrinkFromSlots(bagSlots, entity)
                : AutoEatUtility.TryEatFromSlots(bagSlots, entity);

            if (consumed)
            {
                return true;
            }
        }

        return false;
    }

    public void Dispose()
    {
        disposed = true;
        sapi.Event.PlayerNowPlaying -= OnPlayerNowPlaying;
        sapi.Event.PlayerDisconnect -= OnPlayerDisconnect;

        foreach (var entry in playerListeners.Values)
        {
            entry.Entity.WatchedAttributes.UnregisterListener(entry.HungerHandler);
            entry.Entity.WatchedAttributes.UnregisterListener(entry.ThirstHandler);
        }
        playerListeners.Clear();
        pendingChecks.Clear();
        lastConsumeTimeMs.Clear();
        AutoEatUtility.ClearActivePlayers();
    }
}
