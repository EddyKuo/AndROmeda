// The overweight statuses of a player. Ported from rathena src/map/pc.cpp:3008-3052 (pc_getpercentweight,
// pc_updateweightstatus), src/map/clif.cpp:3636-3640 (clif_updatestatus SP_WEIGHT runs pc_updateweightstatus before
// the value goes out) and src/map/status.cpp:3692-3697 (status_calc_weight: a new max weight runs it after
// SP_MAXWEIGHT) (commit 1c33058), GPL-3.0.
//
// SC_WEIGHT50 (EFST_WEIGHTOVER50) from natural_heal_weight_rate (RENEWAL 70, battle.cpp:8390-8396) and SC_WEIGHT90
// (EFST_WEIGHTOVER90) from major_overweight_rate (90) are only started and ended here. Both set regen.state.overweight
// (no natural HP / SP regen, Status/NaturalHeal.cs; ST_RECOVER_WEIGHT_RATE fails, Skills/UnitSkill.cs); SC_WEIGHT90
// also fails skill_check_condition_castbegin / castend with USESKILL_FAIL_WEIGHTOVER (skill.cpp:8312-8315, 9374-9377)
// and stops the running attack (status.yml StopAttacking, status.cpp:13113-13115). rAthena has no other server
// check: a new attack request while at 90% is not refused (inference from the source: no SC_WEIGHT90 test in unit.cpp,
// battle.cpp or clif_parse_ActionRequest_sub; the client does not send one).
//
// The weight is rAthena's uint32 sd->weight: pc_delitem at login, before the first status_calc_pc, takes the
// party-bound items off a weight that is still pc_setnewpc's 0 (World/EnterSequence.PartyBoundCheck), and the
// percentage of that underflow is far above 90 (live batch 36, ploff).
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Status;

public static class WeightStatus
{
    /// <summary>pc_getpercentweight: weight * 100 / max(max_weight, 1) in uint32, cut to uint16; weight 0 is the player's own.</summary>
    public static ushort Percent(Player p, uint weight = 0)
    {
        if (weight == 0) weight = unchecked((uint)p.Status.Weight);
        return Percent(weight, p.Status.MaxWeight);
    }

    private static ushort Percent(uint weight, int maxWeight) =>
        unchecked((ushort)(weight * 100u / Math.Max((uint)maxWeight, 1u)));

    /// <summary>0 none, 1 SC_WEIGHT50, 2 SC_WEIGHT90 (pc_updateweightstatus's old_overweight).</summary>
    public static int State(Player p) => p.Sc.Has(Sc.Weight90) ? 2 : p.Sc.Has(Sc.Weight50) ? 1 : 0;

    public static bool IsWeightStatus(int type) => type is Sc.Weight50 or Sc.Weight90;

    /// <summary>
    /// pc_updateweightstatus. <paramref name="weight"/> stands for sd->weight when p.Status.Weight is already the
    /// recalculated one (StatusNotify.Recalc keeps the weight from before). <paramref name="noHp"/>: battle_status.hp is
    /// still 0 (before the first status_calc_pc, status.cpp:3771-3773), so status_isdead makes every sc_start fail
    /// (status.cpp:10175-10176) while regen.state.overweight is still set.
    /// </summary>
    public static void Update(Player p, GameData data, int? weight = null, bool noHp = false)
    {
        var old = State(p);
        var percent = Percent(unchecked((uint)(weight ?? p.Status.Weight)), p.Status.MaxWeight);
        var bc = data.Battle;
        var now = percent >= bc.Get("major_overweight_rate", 90) ? 2 : percent >= bc.Get("natural_heal_weight_rate", 70) ? 1 : 0;
        if (old == now) return; // No change
        var map = p.Map ?? p.PendingMap;
        if (map is not null)
        {
            // status_isdead (hp == 0) refuses the start; ending works on the dead too
            var canStart = !noHp && !p.IsDead && p.Character.Hp > 0;
            switch (now)
            {
                case 0:
                    StatusChange.End(map, p, Sc.Weight50);
                    StatusChange.End(map, p, Sc.Weight90);
                    break;
                case 1 when canStart: // EndOnStart ends SC_WEIGHT90 first (db/re/status.yml Weight50)
                    Start(map, p, Sc.Weight50);
                    break;
                case 2 when canStart:
                    Start(map, p, Sc.Weight90);
                    break;
            }
        }
        RegenState.Of(p).Overweight = now != 0; // Update overweight status
    }

    /// <summary>
    /// sc_start(sd, sd, type, 100, 0, 0): rate 10000 against the default status_get_sc_def case always starts, so the
    /// roll is left out (NoAvoid); a player has no BossResist / MvpResist to skip. The tick is infinite (status.cpp:10818-10819).
    /// </summary>
    private static void Start(MapInstance map, Player p, int type) =>
        StatusChange.Start(map, p, p, type, 10000, 0, 0, 0, 0, 0, ScStart.NoAvoid);

    /// <summary>clif_updatestatus(sd, SP_WEIGHT): pc_updateweightstatus, then ZC_PAR_CHANGE with the weight.</summary>
    public static void Par(Player p, GameData data)
    {
        Update(p, data);
        EnterSequence.Par(p, Sp.Weight, p.Status.Weight);
    }

    /// <summary>
    /// After a rolled-back change (Items/EconomyCommit, Items/GuildStorage put the old inventory and weight back): the
    /// statuses follow the restored weight again. Not in rAthena, which has no rollback. It has to stay: the change ran
    /// pc_updateweightstatus with the new weight, and a status it started or ended was sent to the players around at once
    /// (only the subject's own packets are held), so putting the old statuses back silently would leave their view
    /// wrong, and leaving them would keep SC_WEIGHT50 / SC_WEIGHT90 on a weight under the threshold. When the change did
    /// not move the state, Update returns at "No change" and nothing is sent.
    /// </summary>
    public static void Resync(Player p)
    {
        if ((p.Map ?? p.PendingMap)?.Data is { } data) Update(p, data);
    }
}
