// pc_level_penalty_mod, moved out of Data/LevelPenaltyDb.cs so Data does not depend on Units. Ported from rathena
// src/map/pc.cpp:13325-13360 (commit 1c33058), GPL-3.0 (RENEWAL_DROP and RENEWAL_EXP are defined in
// src/config/renewal.hpp:45,52).
using RoServer.Core.Data;
using RoServer.Core.Units;

namespace RoServer.Core.Items;

public static class LevelPenalty
{
    /// <summary>pc_level_penalty_mod: no player means no change; fixed-drop monsters ignore drop penalties.</summary>
    public static int Mod(this LevelPenaltyDb db, Player? sd, PenaltyType type, MobData mob, int mobLevel)
    {
        if (sd is null) return 100;
        if (type is PenaltyType.Drop or PenaltyType.MvpDrop && (mob.Mode & MobMode.FixedItemDrop) != 0) return 100;
        return db.Rate(type, mobLevel - sd.Character.BaseLevel);
    }
}
