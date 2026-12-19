// e_element, rathena src/map/map.hpp:390-403 (commit 1c33058). Plain int constants, the type the ports pass around.
namespace RoServer.Core.Primitives;

public static class ElementType
{
    public const int EleNone = -1;
    public const int EleNeutral = 0;
    public const int EleWater = 1;
    public const int EleEarth = 2;
    public const int EleFire = 3;
    public const int EleWind = 4;
    public const int ElePoison = 5;
    public const int EleHoly = 6;
    public const int EleDark = 7;
    public const int EleGhost = 8;
    public const int EleUndead = 9;
    public const int EleAll = 10;
    public const int EleMax = 11;
}
