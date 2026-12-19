// BattleUnit for a player. The values come from status_calc_pc (StatusCalcPort):
// size, race, def_ele and ele_lv as status_calc_pc_sub sets them
// (rathena src/map/status.cpp:3829-3840, commit 1c33058, GPL-3.0).
using RoServer.Core.Units;

namespace RoServer.Core.Battle;

public static class BattleUnits
{
    /// <summary>The attacking or defending side for a player, from the last status_calc_pc result.</summary>
    public static BattleUnit Of(Player p, int targetedCount = 0)
    {
        var s = p.Status;
        return new BattleUnit(p, BlType.Pc, s, p.Character.BaseLevel, s.Race, s.DefEle, s.EleLv, s.Size, targetedCount, p);
    }
}
