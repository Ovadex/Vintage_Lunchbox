using HarmonyLib;
using VintageLunchbox.code.block;
using VintageLunchbox.code.block_behaviour;
using VintageLunchbox.code.block_entity;
using VintageLunchbox.code.core;
using VintageLunchbox.code.patch;
using VintageLunchbox.code.utility;
using System;
using System.Reflection;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace VintageLunchbox;

public class VintageLunchboxModSystem : ModSystem
{
    private const string HarmonyId = "vintagelunchbox.patches";
    private const string ToggleGlowHotkeyCode = "vintagelunchbox:togglebackpackglow";
    private static readonly object harmonyLock = new();
    private static Harmony? harmony;
    private static int activeSides = 0;

    public static Config config { get; private set; } = new Config();
    private static ILogger? logger;
    private HotbarAutoEatManager? hotbarAutoEatManager;
    private ICoreClientAPI? capi;
    private bool registeredHarmonySide = false;

    public override void Start(ICoreAPI api)
    {
        base.Start(api);

        lock (harmonyLock)
        {
            if (!registeredHarmonySide)
            {
                registeredHarmonySide = true;
                activeSides++;
                if (harmony == null)
                {
                    harmony = new Harmony(HarmonyId);
                    harmony.PatchAll(Assembly.GetExecutingAssembly());
                }
            }
        }

        api.RegisterBlockClass("VintageLunchbox.BlockLunchbox", typeof(BlockLunchbox));
        api.RegisterBlockClass("VintageLunchbox.BlockCooler", typeof(BlockCooler));
        api.RegisterBlockEntityClass("VintageLunchbox.BELunchbox", typeof(BlockEntityLunchbox));

        api.RegisterCollectibleBehaviorClass("VintageLunchbox.LunchboxBehaviour", typeof(CollectableBehaviorLunchbox));
        api.RegisterItemClass("VintageLunchbox.TemporalBackpackItem", typeof(ItemTemporalBackpack));
    }

    public override void StartClientSide(ICoreClientAPI api)
    {
        base.StartClientSide(api);

        capi = api;
        EntityPlayerLightHsvPatch.GlowEnabled = false;

        api.Input.RegisterHotKey(
            ToggleGlowHotkeyCode,
            Lang.Get("vintagelunchbox:hotkey-togglebackpackglow"),
            GlKeys.X,
            HotkeyType.CharacterControls
        );
        api.Input.SetHotKeyHandler(ToggleGlowHotkeyCode, OnToggleBackpackGlow);
    }

    private bool OnToggleBackpackGlow(KeyCombination comb)
    {
        var playerEntity = capi?.World?.Player?.Entity;
        if (!EntityPlayerLightHsvPatch.HasTemporalBackpackInBagSlot(playerEntity))
        {
            return false;
        }

        EntityPlayerLightHsvPatch.GlowEnabled = !EntityPlayerLightHsvPatch.GlowEnabled;
        return true;
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        base.StartServerSide(api);

        logger = Mod?.Logger;
        TryToLoadConfig(api);
        api.Event.PlayerDisconnect += OnPlayerDisconnect;
        hotbarAutoEatManager = new HotbarAutoEatManager(api);
    }

    private void OnPlayerDisconnect(IServerPlayer byPlayer)
    {
        CollectableBehaviorLunchbox.DetachPlayer(byPlayer?.Entity);
    }

    public override void Dispose()
    {
        hotbarAutoEatManager?.Dispose();
        hotbarAutoEatManager = null;
        capi = null;
        EntityPlayerLightHsvPatch.GlowEnabled = false;
        CollectableBehaviorLunchbox.ClearAllTracking();

        lock (harmonyLock)
        {
            if (registeredHarmonySide)
            {
                registeredHarmonySide = false;
                activeSides--;
                if (activeSides <= 0)
                {
                    activeSides = 0;
                    harmony?.UnpatchAll(HarmonyId);
                    harmony = null;
                }
            }
        }

        base.Dispose();
    }

    /**
     * \brief Tries to load the mod config.
     * \note If the configuration file does not exist it will create a new file.
     * \note On the server the newly created file will be saved.
     */
    private void TryToLoadConfig(ICoreServerAPI api)
    {
        try
        {
            var config_file_name = "vintagelunchbox_config.json";
            var loaded = api.LoadModConfig<Config>(config_file_name);

            config = loaded ?? new Config();
            config.verify();
            api.StoreModConfig<Config>(config, config_file_name);
        }
        catch (Exception e)
        {
            //Couldn't load the mod config... Create a new one with default settings, but don't save it.
            Mod.Logger.Error("Could not load config! Loading default settings instead.");
            Mod.Logger.Error(e);
            config = new Config();
        }
    }

    /**
     * \brief Prints the \p message to the server debug log.
     */
    public static void Log(String message)
    {
        if (config.enable_logger)
        {
            logger?.Debug(message);
        }
    }

    /**
     * \brief Prints the \p message to the server debug log along with the \p player name, if applicable.
     */
    public static void Log(EntityPlayer? player, String message)
    {
        if (player == null)
        {
            Log(message);
        }
        else
        {
            Log("[" + player.GetName() + "] " + message);
        }
    }
}
