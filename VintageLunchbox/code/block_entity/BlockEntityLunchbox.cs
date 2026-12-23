using VintageLunchbox.code.block;
using VintageLunchbox.code.inventory;
using VintageLunchbox.code.utility;
using System.IO;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VintageLunchbox.code.block_entity;

/**
 * \brief 4-slot chest-like BlockEntity for placed Lunchboxes and Coolers.
 * \details Only accepts food/drink/meal containers, preserves its contents when broken, and applies the block's spoilage rate multiplier.
 */
public class BlockEntityLunchbox : BlockEntityOpenableContainer
{
    public const int DEFAULT_SLOT_COUNT = 4;

    private InventoryGeneric? inventory;
    private int quantitySlots = DEFAULT_SLOT_COUNT;
    private string dialogTitleLangCode = "vintagelunchbox:lunchboxcontents";

    public override InventoryBase Inventory => inventory!;
    public override string InventoryClassName => "vintagelunchbox";

    public override void Initialize(ICoreAPI api)
    {
        if (Block?.Attributes != null)
        {
            quantitySlots = Block.Attributes["quantitySlots"].AsInt(DEFAULT_SLOT_COUNT);
            dialogTitleLangCode = Block.Attributes["dialogTitleLangCode"].AsString("vintagelunchbox:lunchboxcontents");
        }

        if (inventory == null)
        {
            InitInventory();
        }

        base.Initialize(api);
    }

    private void InitInventory()
    {
        inventory = new InventoryGeneric(quantitySlots, null, null, (id, self) => new FoodContainerSlot(self));
        inventory.OnAcquireTransitionSpeed += OnAcquireTransitionSpeed;
    }

    private float OnAcquireTransitionSpeed(EnumTransitionType transType, ItemStack stack, float baseMul)
    {
        if (transType != EnumTransitionType.Perish) return baseMul;
        return baseMul * SpoilageUtility.GetSpoilageRateMul(Block);
    }

    public ItemStack?[] GetContentStacks()
    {
        if (inventory == null) return [];

        var stacks = new ItemStack?[inventory.Count];
        for (int i = 0; i < inventory.Count; i++)
        {
            stacks[i] = inventory[i].Itemstack?.Clone();
        }
        return stacks;
    }

    public void LoadContentsFromStacks(ItemStack?[]? stacks)
    {
        if (inventory == null || stacks == null) return;

        for (int i = 0; i < inventory.Count && i < stacks.Length; i++)
        {
            inventory[i].Itemstack = stacks[i]?.Clone();
            inventory[i].MarkDirty();
        }
        MarkDirty();
    }

    public override bool OnPlayerRightClick(IPlayer byPlayer, BlockSelection blockSel)
    {
        if (inventory == null) return false;

        if (Api.Side == EnumAppSide.Server)
        {
            byte[] data;
            using (MemoryStream ms = new MemoryStream())
            {
                BinaryWriter writer = new BinaryWriter(ms);
                writer.Write("BlockEntityInventory");
                writer.Write(Lang.Get(dialogTitleLangCode));
                writer.Write((byte)quantitySlots);
                TreeAttribute tree = new TreeAttribute();
                inventory.ToTreeAttributes(tree);
                tree.ToBytes(writer);
                data = ms.ToArray();
            }

            ((ICoreServerAPI)Api).Network.SendBlockEntityPacket(
                (IServerPlayer)byPlayer, Pos, (int)EnumBlockContainerPacketId.OpenInventory, data
            );

            byPlayer.InventoryManager.OpenInventory(inventory);
        }

        return true;
    }

    public override void OnBlockPlaced(ItemStack? byItemStack = null)
    {
        base.OnBlockPlaced(byItemStack);

        if (byItemStack != null && Block is BlockLunchbox lunchboxBlock && Api?.World != null)
        {
            if (inventory == null)
            {
                InitInventory();
            }

            var contents = lunchboxBlock.GetContents(Api.World, byItemStack);
            LoadContentsFromStacks(contents);
        }
    }

    public override void OnBlockBroken(IPlayer? byPlayer = null)
    {
        // Intentionally do NOT drop inventory items onto the ground:
        // BlockLunchbox.GetDrops packs the contents into the dropped Lunchbox/Cooler ItemStack.
        if (Api?.Side == EnumAppSide.Client)
        {
            invDialog?.TryClose();
        }
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldForResolving)
    {
        if (inventory == null)
        {
            InitInventory();
        }

        base.FromTreeAttributes(tree, worldForResolving);
    }
}
