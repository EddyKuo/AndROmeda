// weapon_type, rathena src/map/pc.hpp:958-994 (commit 1c33058).
namespace RoServer.Core.Primitives;

public static class WeaponType
{
    public const int WFist = 0;
    public const int WDagger = 1;
    public const int W1hSword = 2;
    public const int W2hSword = 3;
    public const int W1hSpear = 4;
    public const int W2hSpear = 5;
    public const int W1hAxe = 6;
    public const int W2hAxe = 7;
    public const int WMace = 8;
    public const int W2hMace = 9;
    public const int WStaff = 10;
    public const int WBow = 11;
    public const int WKnuckle = 12;
    public const int WMusical = 13;
    public const int WWhip = 14;
    public const int WBook = 15;
    public const int WKatar = 16;
    public const int WRevolver = 17;
    public const int WRifle = 18;
    public const int WGatling = 19;
    public const int WShotgun = 20;
    public const int WGrenade = 21;
    public const int WHuuma = 22;
    public const int W2hStaff = 23;
    public const int MaxWeaponType = 24;
    // dual-wield constants
    public const int WDoubleDd = 25;
    public const int WDoubleSs = 26;
    public const int WDoubleAa = 27;
    public const int WDoubleDs = 28;
    public const int WDoubleDa = 29;
    public const int WDoubleSa = 30;
    /// <summary>W_SHIELD = MAX_WEAPON_TYPE.</summary>
    public const int WShield = MaxWeaponType;
}
