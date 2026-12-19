// @noask's refusal. Ported from rathena src/map/clif.cpp:12479-12488 clif_noask_sub (commit 1c33058), GPL-3.0.
// The callers check sd->state.noask where rathena does: clif_parse_TradeRequest (clif.cpp:12502-12506, Items/Trade.cs),
// party_invite (party.cpp:421-425), guild_invite (guild.cpp:947-951), clif_parse_GuildRequestAlliance (clif.cpp:14617-14621),
// clif_parse_GuildOpposition (14676-14680) and clif_parse_FriendsListAdd (15459-15463). Local batch 30.
using RoServer.Core.Units;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Social;

public static class NoAsk
{
    /// <summary>e_noask_type: the map_msg.conf line the refused player gets ("Autorejected ... from %s.").</summary>
    public const int Trade = 393, Party = 394, Guild = 395, Alliance = 396, Opposition = 397, Friend = 398;

    /// <summary>
    /// clif_noask_sub: msg 392 "You request has been rejected by autoreject option." to the asker, then msg
    /// <paramref name="type"/> with the asker's name to the player who has @noask on, both as clif_messagecolor
    /// (COLOR_LIGHT_GREEN, SELF).
    /// </summary>
    public static void Sub(Data.MsgTable messages, Player sd, Player tsd, int type)
    {
        Color(sd, messages.Msg(392));
        Color(tsd, messages.Format(type, sd.Character.Name));
    }

    private static void Color(Player p, string text) =>
        p.Send(new ZcNpcChat { Gid = (uint)p.Id, Color = ColorLightGreen, Message = System.Text.Encoding.Latin1.GetBytes(text) });
}
