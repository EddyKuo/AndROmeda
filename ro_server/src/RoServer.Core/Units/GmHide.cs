// @hide: a GM made invisible (OPTION_INVISIBLE). Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/atcommand.cpp:1127-1163 ACMD_FUNC(hide): the option, msg 10 / 11, clif_insight when showing again, then
//    clif_changeoption
//  - src/map/clif.cpp:4380-4411 clif_changeoption (Status.StatusChange.ChangeOption: a disguised player's -id copy and its
//    own invisible state), 5661-5689 clif_insight
//
// A hidden player is left out of appear, move and out-of-sight packets (World/MapInstance.cs GmHidden). The disguise view
// needs nothing here: the hidden player's look comes from GmHidden, and Disguise.Set keeps sd->disguise while hidden.
// The PvP ranking timer and users_pvp (atcommand.cpp:1140-1146, 1153-1159) are Battle/Pvp.cs HideChanged.
using RoServer.Core.World;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Units;

public static class GmHide
{
    /// <summary>
    /// Toggles OPTION_INVISIBLE; true when the player is hidden now. <paramref name="notice"/> runs where rAthena sends
    /// "Invisible: On / Off" (before clif_insight and clif_changeoption). Map queue of the player.
    /// </summary>
    public static bool Toggle(MapInstance? map, Player sd, Action? notice)
    {
        var c = sd.Character;
        var hidden = (c.Option & OptionInvisible) == 0;
        c.Option = hidden ? c.Option | OptionInvisible : c.Option & ~OptionInvisible;
        // @hide off: status_set_viewdata(sd, sd->disguise or sd->status.class_) (atcommand.cpp:1131-1135); the disguise
        // keeps its own view (Disguise.cs), the player's own view goes back to the class (a changebase ends)
        if (!hidden) ViewData.Reset(sd);
        notice?.Invoke(); // clif_displaymessage(fd, msg_txt(sd, 10 / 11))
        if (map is null || sd.Map != map || !sd.OnMap) return hidden;
        Battle.Pvp.HideChanged(map, sd, hidden); // users_pvp and the PvP ranking timer (atcommand.cpp:1137-1159)
        if (!hidden) Insight(map, sd); // bugreport:2266: map_foreachinmovearea(clif_insight, sd, AREA_SIZE, ..., BL_ALL, sd)
        Status.StatusChange.ChangeOption(map, sd); // clif_changeoption
        return hidden;
    }

    /// <summary>
    /// clif_insight over the area with sd as tbl: each unit is shown to sd (clif_getareachar_unit / the skill unit), then
    /// sd is shown to that unit when it is a player (clif_getareachar_unit, the disguise's copy to sd each time).
    /// </summary>
    private static void Insight(MapInstance map, Player sd)
    {
        var now = map.Now;
        foreach (var other in map.UnitsInRange(sd.X, sd.Y, MapInstance.AreaSize, skills: true))
        {
            if (other == sd) continue; // bl == tbl
            if (other is Skills.SkillUnitBl su) // BL_SKILL: skill_getareachar_skillunit_visibilty_single
            {
                if (su.Group is { } sg) Skills.SkillUnits.ShowTo(map, sg, su.Cell, sd);
                continue;
            }
            if (!other.Listed) continue;
            if (!MapInstance.HiddenFrom(other, sd)) // tsd: bl entered its view
            {
                var otherAppear = other.AppearPacketFor(sd, now, false);
                sd.Send(otherAppear);
                Disguise.SendSelfCopy(other, otherAppear);
                if (other is Mob zo && zo.SizeEffect != 0) sd.Send(MapInstance.SizeEffectPacket(zo)); // clif.cpp:5112-5115
                if (other is Mob om) MobName.SendArea(map, om); // clif_getareachar_unit BL_MOB: clif_name_area (clif.cpp:5126)
                Social.ChatRooms.OwnerSeen(other);
                if (other is Player bgp && map.World?.Battlegrounds.EmblemPacket(bgp) is { } bge) sd.Send(bge);
                Items.Market.Seen(sd, other);
                Skills.Devotion.Seen(map, sd, other);
                if (other is Player scp) Skills.SpiritCounters.Seen(sd, scp);
                EnterSequence.HpMeterSeen(sd, other);
            }
            if (other is Player op && op.OnMap) // sd: tbl walked into its view
            {
                var appear = sd.AppearPacket(now, false);
                op.Send(appear);
                Disguise.SendSelfCopy(sd, appear); // clif_set_unit_idle: the copy to the disguised player (clif.cpp:1196-1208)
                Social.ChatRooms.OwnerSeen(sd);
                if (map.World?.Battlegrounds.EmblemPacket(sd) is { } bgx) op.Send(bgx);
                Items.Market.Seen(op, sd);
                Skills.Devotion.Seen(map, op, sd);
                Skills.SpiritCounters.Seen(op, sd);
                EnterSequence.HpMeterSeen(op, sd);
            }
        }
    }
}
