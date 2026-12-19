// The spirit-type counters a player carries, shown to whoever sees the player. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/clif.cpp:1706-1723 (clif_spawn, BL_PC: spirit spheres, Millennium Shield, soul balls, servant weapons, abyss
//     balls and charms to the area), 4998-5009 (clif_getareachar_pc: the same to one player who sees dstsd, on entering the
//     map or walking into sight), 1524-1541 (clif_millenniumshield_single: SC_MILLENNIUMSHIELD's val2),
//     1546-1563 (clif_spiritcharm_single: only with a charm type and at least one charm).
// Servant weapons and abyss balls go out as ZC_SPIRITS like the spirit spheres (clif_servantball, clif_abyssball), so a
// client shows whichever came last, as with rathena. The spirit spheres a player sees on entering a map are sent by
// MonkSkills.SpiritBalls.OnEnterMap already; Spawned and the entry pass skip them.
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Skills;

public static class SpiritCounters
{
    /// <summary>clif_spawn (clif.cpp:1708-1723) for a player: the counters to the area, the player included.</summary>
    public static void Spawned(MapInstance map, Player sd)
    {
        foreach (var packet in Packets(sd, spiritBall: false)) map.SendArea(sd.X, sd.Y, packet);
    }

    /// <summary>clif_getareachar_pc (clif.cpp:4998-5009): viewer now sees dst.</summary>
    public static void Seen(Player viewer, Player dst, bool spiritBall = true)
    {
        if (viewer == dst) return;
        foreach (var packet in Packets(dst, spiritBall)) viewer.Send(packet);
    }

    /// <summary>
    /// clif_refresh (clif.cpp:9869-9879): the player's own counters to itself - spirit spheres, Millennium Shield, charms,
    /// soul balls, servant weapons, abyss balls.
    /// </summary>
    public static void Self(Player sd)
    {
        foreach (var packet in Packets(sd, spiritBall: true)) sd.Send(packet);
    }

    private static IEnumerable<IPacket> Packets(Player sd, bool spiritBall)
    {
        var st = sd.SkillState;
        if (spiritBall && st.SpiritBall > 0) yield return new ZcSpirits { Aid = (uint)sd.Id, Num = (short)st.SpiritBall };
        if (sd.Sc.Get(RuneKnightSc.MillenniumShield) is { } ms)
            yield return new ZcMillenniumshield { Aid = (uint)sd.Id, Num = (short)ms.Val2, State = 0 };
        if (SpiritCharms.Type(sd) is var type and not SpiritCharms.TypeNone && SpiritCharms.Count(sd) is var charms and > 0)
            yield return new ZcSpiritsAttribute { Aid = (uint)sd.Id, Type = (short)type, Num = (short)charms };
        if (st.SoulBall > 0) yield return new ZcSoulenergy { Aid = (uint)sd.Id, Num = (ushort)st.SoulBall };
        if (st.ServantBall > 0) yield return new ZcSpirits { Aid = (uint)sd.Id, Num = (short)st.ServantBall };
        if (st.AbyssBall > 0) yield return new ZcSpirits { Aid = (uint)sd.Id, Num = (short)st.AbyssBall };
    }
}
