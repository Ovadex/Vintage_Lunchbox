using VintageLunchbox.code.item;

namespace VintageLunchbox;

public class ItemTemporalBackpack : ILunchbox
{
    public ItemTemporalBackpack() : base()
    {
    }

    public override bool CanAutoEat() { return VintageLunchboxModSystem.config.temporal_backpack_autoeat_enabled;}
}