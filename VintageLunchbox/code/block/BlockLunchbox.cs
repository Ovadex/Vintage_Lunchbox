using VintageLunchbox.code.block_entity;
using VintageLunchbox.code.utility;
using System;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VintageLunchbox.code.block;

/**
 * \brief Placeable 4-slot food container block (Lunchbox).
 * \details Opens like a chest when placed on the ground, keeps its contents when broken or shift-right-click picked up,
 * preserves food spoilage rates both placed and carried, and auto-feeds when on the hotbar.
 */
public class BlockLunchbox : BlockContainer
{
    public virtual bool CanAutoEat() => true;

    public override float GetContainingTransitionModifierContained(IWorldAccessor world, ItemSlot inSlot, EnumTransitionType transType)
    {
        if (transType != EnumTransitionType.Perish) return 1f;
        return SpoilageUtility.GetSpoilageRateMul(this);
    }

    public override float GetContainingTransitionModifierPlaced(IWorldAccessor world, BlockPos pos, EnumTransitionType transType)
    {
        if (transType != EnumTransitionType.Perish) return 1f;
        return SpoilageUtility.GetSpoilageRateMul(this);
    }

    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
    {
        if (blockSel != null && byPlayer != null && world.BlockAccessor.GetBlockEntity(blockSel.Position) is BlockEntityLunchbox be)
        {
            return be.OnPlayerRightClick(byPlayer, blockSel);
        }

        return base.OnBlockInteractStart(world, byPlayer, blockSel);
    }

    public override void OnBlockBroken(IWorldAccessor world, BlockPos pos, IPlayer byPlayer, float dropQuantityMultiplier = 1f)
    {
        // Handle drops directly so HorizontalOrientable.GetDrops does not replace our stack with an empty one
        if (world.Side == EnumAppSide.Server && (byPlayer == null || byPlayer.WorldData.CurrentGameMode != EnumGameMode.Creative))
        {
            ItemStack dropStack = BuildPickupStack(world, pos);
            world.SpawnItemEntity(dropStack, pos.ToVec3d().Add(0.5, 0.5, 0.5));
        }

        if (world.BlockAccessor.GetBlockEntity(pos) is BlockEntityLunchbox be)
        {
            be.OnBlockBroken(byPlayer);
        }

        world.BlockAccessor.SetBlock(0, pos);
    }

    public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer byPlayer, float dropQuantityMultiplier = 1f)
    {
        return [BuildPickupStack(world, pos)];
    }

    public ItemStack BuildPickupStack(IWorldAccessor world, BlockPos pos)
    {
        Block dropBlock = world.GetBlock(CodeWithVariant("side", "north")) ?? this;
        ItemStack dropStack = new ItemStack(dropBlock);

        if (world.BlockAccessor.GetBlockEntity(pos) is BlockEntityLunchbox be)
        {
            var stacks = be.GetContentStacks();
            bool hasAny = false;
            foreach (var s in stacks)
            {
                if (s != null)
                {
                    hasAny = true;
                    break;
                }
            }

            if (hasAny)
            {
                SetContents(dropStack, stacks);
            }
        }

        return dropStack;
    }

    public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos)
    {
        Block dropBlock = world.GetBlock(CodeWithVariant("side", "north")) ?? this;
        return new ItemStack(dropBlock);
    }

    public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection selection, IPlayer forPlayer)
    {
        return
        [
            new WorldInteraction
            {
                ActionLangCode = "blockhelp-open",
                MouseButton = EnumMouseButton.Right
            }
        ];
    }

    public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
    {
        base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);

        float spoilageModifier = SpoilageUtility.GetSpoilageRateMul(this);
        dsc.AppendLine(Lang.Get("Stored food perish speed: {0}x", Math.Round(spoilageModifier, 2)));

        var contents = GetNonEmptyContents(world, inSlot.Itemstack);
        if (contents == null || contents.Length == 0)
        {
            dsc.AppendLine(Lang.Get("Empty"));
        }
        else
        {
            dsc.AppendLine(Lang.Get("Contents:"));
            foreach (var stack in contents)
            {
                if (stack != null)
                {
                    dsc.AppendLine($"  {stack.StackSize}x {stack.GetName()}");
                }
            }
        }
    }
}
