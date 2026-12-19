// enum _look, rathena src/map/map.hpp:594-612 (commit 1c33058): the view slot ids of clif_changelook and the stylist.
namespace RoServer.Core.Primitives;

public static class LookType
{
    public const int LookBase = 0, LookHair = 1, LookWeapon = 2, LookHeadBottom = 3, LookHeadTop = 4, LookHeadMid = 5,
        LookHairColor = 6, LookClothesColor = 7, LookShield = 8, LookShoes = 9, LookBody = 10, LookResetCostumes = 11,
        LookRobe = 12, LookBody2 = 13;
}
