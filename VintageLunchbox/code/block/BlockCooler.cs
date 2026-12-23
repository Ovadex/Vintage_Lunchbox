namespace VintageLunchbox.code.block;

/**
 * \brief Placeable 4-slot insulated food container block (Cooler) with reduced spoilage rate and configurable auto-eat.
 */
public class BlockCooler : BlockLunchbox
{
    public override bool CanAutoEat() => VintageLunchboxModSystem.config.cooler_autoeat_enabled;
}
