// clif_name for BL_MOB. Ported from rathena src/map/clif.cpp:10024-10084 (clif_name, case BL_MOB) and the
// clif_name_area calls in clif_spawn (clif.cpp:1728-1738) and clif_getareachar_unit (clif.cpp:5109-5127)
// (commit 1c33058), GPL-3.0.
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Units;

public static class MobName
{
    /// <summary>
    /// The name packet of a monster: a castle guardian with a guild gets the guild and castle names; with
    /// show_mob_info (conf/battle/monster.conf, default 0) ZC_ACK_REQNAMEALL with "Lv. n | HP: a/b | HP: p%" in
    /// the party name; otherwise ZC_ACK_REQNAMEALL_NPC with the name and ud->group_id.
    /// </summary>
    public static IPacket Packet(Mob md, GameData? data)
    {
        if (Social.GuildService.GuardianNamePacket(md) is { } guardian) return guardian;
        var name = Trim(Encoding.Latin1.GetBytes(md.DisplayName));
        var info = data?.Battle.Get("show_mob_info", 0) ?? 0;
        if (info == 0) return new ZcAckReqnameallNpc { Gid = md.Id, GroupId = md.UnitGroupId, UnitName = name, Title = md.Title }; // ud->title
        var parts = new List<string>();
        if ((info & 4) != 0) parts.Add($"Lv. {md.Level}");
        if ((info & 1) != 0) parts.Add($"HP: {md.Hp}/{md.MaxHp}");
        if ((info & 2) != 0) parts.Add($"HP: {Percentage(md.Hp, md.MaxHp)}%");
        return new ZcAckReqnameall2 { Gid = md.Id, UnitName = name, PartyName = Trim(Encoding.Latin1.GetBytes(string.Join(" | ", parts))) };
    }

    /// <summary>clif_name_area(md): the name to every player around the monster.</summary>
    public static void SendArea(World.MapInstance map, Mob md) => map.SendArea(md.X, md.Y, Packet(md, map.Data));

    /// <summary>safestrncpy(..., NAME_LENGTH): at most 23 bytes and the terminator.</summary>
    private static byte[] Trim(byte[] b) => b.Length > 23 ? b[..23] : b;

    /// <summary>get_percentage (src/common/utils.cpp:362-381): (uint32)(100 * ((double)A / B)); ~0U for B == 0.</summary>
    private static uint Percentage(long a, long b) => b == 0 ? uint.MaxValue : (uint)Math.Min(100 * ((double)a / b), uint.MaxValue);
}
