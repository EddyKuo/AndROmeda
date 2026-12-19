// e_option (sc.option, the look option bits), rathena src/map/status.hpp:3024-3064 (commit 1c33058).
// rathena types it uint32; the ports keep it in an int, so these are int too (the highest bit used is 0x20000000).
namespace RoServer.Core.Primitives;

public static class UnitOption
{
    public const int OptionNothing = 0x0;
    public const int OptionSight = 0x00000001;
    public const int OptionHide = 0x00000002;
    public const int OptionCloak = 0x00000004;
    public const int OptionCart1 = 0x00000008;
    public const int OptionFalcon = 0x00000010;
    public const int OptionRiding = 0x00000020;
    public const int OptionInvisible = 0x00000040;
    public const int OptionCart2 = 0x00000080;
    public const int OptionCart3 = 0x00000100;
    public const int OptionCart4 = 0x00000200;
    public const int OptionCart5 = 0x00000400;
    public const int OptionOrcish = 0x00000800;
    public const int OptionWedding = 0x00001000;
    public const int OptionRuwach = 0x00002000;
    public const int OptionChasewalk = 0x00004000;
    public const int OptionFlying = 0x00008000;
    public const int OptionXmas = 0x00010000;
    public const int OptionTransform = 0x00020000;
    public const int OptionSummer = 0x00040000;
    public const int OptionDragon1 = 0x00080000;
    public const int OptionWug = 0x00100000;
    public const int OptionWugRider = 0x00200000;
    public const int OptionMadogear = 0x00400000;
    public const int OptionDragon2 = 0x00800000;
    public const int OptionDragon3 = 0x01000000;
    public const int OptionDragon4 = 0x02000000;
    public const int OptionDragon5 = 0x04000000;
    public const int OptionHanbok = 0x08000000;
    public const int OptionOktoberfest = 0x10000000;
    public const int OptionSummer2 = 0x20000000;
    /// <summary>OPTION_CART: the compound constant for the older carts.</summary>
    public const int OptionCart = OptionCart1 | OptionCart2 | OptionCart3 | OptionCart4 | OptionCart5;
    public const int OptionDragon = OptionDragon1 | OptionDragon2 | OptionDragon3 | OptionDragon4 | OptionDragon5;
    public const int OptionCostume = OptionWedding | OptionXmas | OptionSummer | OptionHanbok | OptionOktoberfest | OptionSummer2;
}
