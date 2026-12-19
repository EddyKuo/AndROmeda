// The guild requests of the client (clif_parse_* in upstream/rathena/src/map/clif.cpp, commit 1c33058,
// GPL-3.0): 14256-14274 CreateGuild, 14277-14284 GuildCheckMaster, 14287-14327 GuildRequestInfo,
// 14333-14346 GuildChangePositionInfo, 14351-14385 GuildChangeMemberPosition, 14388-14397
// GuildRequestEmblem, 14403-14432 clif_validate_emblem, 14435-14466 GuildChangeEmblem, 14469-14491
// GuildChangeEmblem2, 14495-14510 GuildChangeNotice, 14514-14555 GuildInvite / GuildInvite2 /
// GuildReplyInvite, 14559-14580 GuildLeave / GuildExpulsion, 14585-14596 GuildMessage, 14601-14686
// GuildRequestAlliance / GuildReplyAlliance / GuildDelAlliance / GuildOpposition, 14691-14699 GuildBreak;
// src/map/pc.cpp:9129-9145 pc_skillup (guild skills go to guild_skillup).
// The guildlock map flag (msg 228) is checked where rathena checks it: here for CreateGuild, GuildRequestAlliance,
// GuildDelAlliance and GuildOpposition, in guild_invite / guild_leave / guild_expulsion / guild_break
// (GuildService.Members.cs) for the others (guild_break since local batch 28, the rest since local batch 29).
// @noask (msg 396 / 397) in GuildRequestAlliance / GuildOpposition and CreateGuild's clan check since local batch 30.
// Left out: emblem changes during WoE.
using System.IO.Compression;
using System.Text;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Social;

public sealed partial class GuildService
{
    private static readonly HashSet<ushort> PacketIds =
    [
        CzReqMakeGuild.PacketId, CzReqGuildMenuinterface.PacketId, CzReqGuildMenu.PacketId, CzRegChangeGuildPositioninfo.PacketId,
        CzReqChangeMemberpos.PacketId, CzReqGuildEmblemImg.PacketId, CzRegisterGuildEmblemImg.PacketId, CzReqAddNewEmblem.PacketId,
        CzGuildNotice.PacketId, CzReqJoinGuild.PacketId, CzReqJoinGuild2.PacketId, CzJoinGuild.PacketId, CzReqLeaveGuild.PacketId,
        CzReqBanGuild.PacketId, CzGuildChat.PacketId, CzReqAllyGuild.PacketId, CzAllyGuild.PacketId, CzReqDeleteRelatedGuild.PacketId,
        CzReqHostileGuild.PacketId, CzReqDisorganizeGuild.PacketId, CzUpgradeSkilllevel.PacketId,
        CzReqAgitInvestment.PacketId, CzReqMoveGuildAgit.PacketId, // GuildService.CastlePackets.cs
        CzBattlefieldChat.PacketId, // clif_parse_BattleChat (clif.cpp:18511-18521, Battle/Battlegrounds.cs)
    ];

    /// <summary>True for the packets HandlePacket takes (CZ_UPGRADE_SKILLLEVEL only for GD_* skills).</summary>
    public static bool IsGuildPacket(ushort id) => PacketIds.Contains(id);

    /// <summary>The packet ids HandlePacket takes; the map server routes each to it (MapServer.Routes.cs).</summary>
    public static IReadOnlyCollection<ushort> Packets => PacketIds;

    /// <summary>
    /// Handles a guild packet of a player who is on a map; false when the id is not a guild packet.
    /// Call on the player's map actor (the map server posts requests there).
    /// </summary>
    public bool HandlePacket(Player sd, ushort id, byte[] bytes)
    {
        switch (id)
        {
            case CzReqMakeGuild.PacketId:
                if (GuildLocked(sd)) return true; // clif.cpp:14263-14266 (not @guild, which calls guild_create directly)
                // clif.cpp:14268-14271: in a clan (the client should say "You are currently joined in Clan !!")
                lock (Sync) if (sd.Character.ClanId is > 0) return true;
                Create(sd, GuildPackets.S(CzReqMakeGuild.Decode(bytes).GuildName));
                return true;
            case CzReqGuildMenuinterface.PacketId:
                lock (Sync) sd.Client.Send(GuildPackets.MasterOrMember(sd));
                return true;
            case CzReqGuildMenu.PacketId:
                RequestInfo(sd, CzReqGuildMenu.Decode(bytes).Type);
                return true;
            case CzReqAgitInvestment.PacketId:
                CastleInfoRequest(sd, CzReqAgitInvestment.Decode(bytes).CastleId);
                return true;
            case CzReqMoveGuildAgit.PacketId:
                CastleTeleportRequest(sd, CzReqMoveGuildAgit.Decode(bytes).CastleId);
                return true;
            case CzRegChangeGuildPositioninfo.PacketId:
            {
                var r = CzRegChangeGuildPositioninfo.Decode(bytes);
                int guildId;
                lock (Sync)
                {
                    if (!sd.GuildState.MasterFlag) return true;
                    guildId = sd.Character.GuildId ?? 0;
                }
                foreach (var p in r.Positions)
                    ChangePosition(guildId, p.PositionId, p.Mode, p.PayRate, GuildPackets.S(p.PosName));
                return true;
            }
            case CzReqChangeMemberpos.PacketId:
                RequestMemberPositions(sd, CzReqChangeMemberpos.Decode(bytes).Members
                    .Select(m => ((int)m.Aid, (int)m.Cid, m.PositionId)).ToList());
                return true;
            case CzReqGuildEmblemImg.PacketId:
            {
                var guildId = CzReqGuildEmblemImg.Decode(bytes).GuildId;
                lock (Sync) if (MapSearch(guildId) is { } g) Send(sd, GuildPackets.Emblem(g));
                return true;
            }
            case CzRegisterGuildEmblemImg.PacketId:
            {
                var emblem = bytes.AsSpan(4).ToArray();
                lock (Sync) if (emblem.Length == 0 || !sd.GuildState.MasterFlag) return true;
                switch (ValidateEmblem(emblem, Db.EmblemTransparencyLimit))
                {
                    case 1:
                        DisplayColor(sd, world.Data.Msg(386)); // "The chosen emblem was detected invalid"
                        return true;
                    case 2:
                        DisplayColor(sd, world.Data.Messages.Format(387, Db.EmblemTransparencyLimit)); // "... too much transparency (limit=%d)"
                        return true;
                }
                ChangeEmblem(sd, emblem);
                return true;
            }
            case CzReqAddNewEmblem.PacketId:
            {
                var r = CzReqAddNewEmblem.Decode(bytes);
                lock (Sync)
                {
                    if (sd.GuildState.Guild is not { } g || g.GuildId != r.GuildId) return true;
                    if (!sd.GuildState.MasterFlag) return true;
                }
                ChangeEmblemVersion(sd, (int)r.Version);
                return true;
            }
            case CzGuildNotice.PacketId:
            {
                var r = CzGuildNotice.Decode(bytes);
                lock (Sync) if (!sd.GuildState.MasterFlag) return true;
                var msg1 = GuildPackets.S(r.Subject);
                var msg2 = GuildPackets.S(r.Notice);
                if (msg1.Length > 3 && msg1[0] == '|' && msg1[3] == '|') msg1 = msg1[3..]; // skip duplicate marker
                if (msg2.Length > 3 && msg2[0] == '|' && msg2[3] == '|') msg2 = msg2[3..];
                if (msg2.Length > 0 && msg2[0] == '|') msg2 = msg2[..^1]; // delete extra space at the end of string
                ChangeNotice(sd, (int)r.GuildId, msg1, msg2);
                return true;
            }
            case CzReqJoinGuild.PacketId:
                Invite(sd, world.OnlineByAccount((int)CzReqJoinGuild.Decode(bytes).Aid));
                return true;
            case CzReqJoinGuild2.PacketId:
                Invite(sd, world.OnlineByName(GuildPackets.S(CzReqJoinGuild2.Decode(bytes).Name)));
                return true;
            case CzJoinGuild.PacketId:
            {
                var r = CzJoinGuild.Decode(bytes);
                ReplyInvite(sd, (int)r.GuildId, r.Answer);
                return true;
            }
            case CzReqLeaveGuild.PacketId:
            {
                var r = CzReqLeaveGuild.Decode(bytes);
                Leave(sd, (int)r.GuildId, (int)r.Aid, (int)r.Cid, GuildPackets.S(r.Message));
                return true;
            }
            case CzReqBanGuild.PacketId:
            {
                var r = CzReqBanGuild.Decode(bytes);
                Expel(sd, (int)r.GuildId, (int)r.Aid, (int)r.Cid, GuildPackets.S(r.Message));
                return true;
            }
            case CzGuildChat.PacketId:
            {
                // clif_process_message: the text must start with "<name> : ".
                var raw = CzGuildChat.Decode(bytes).Message;
                var n = Array.IndexOf(raw, (byte)0);
                var text = raw[..(n < 0 ? raw.Length : n)];
                var prefix = GuildPackets.B(sd.Character.Name + " : ");
                if (text.Length <= prefix.Length || !text.AsSpan(0, prefix.Length).SequenceEqual(prefix)) return true;
                // is_atcommand / sc.cant.chat under SC_NOCHAT (clif.cpp:10555-10559, Status/Manner.cs)
                if (Status.Manner.Blocks(sd, Status.Manner.NoCommand | Status.Manner.NoChat)) return true;
                PlayerIdle.Touch(sd, PlayerIdle.Chat, world.Data.Battle); // clif_process_message (clif.cpp:10567-10568)
                if (RoServer.Core.Battle.Battlegrounds.BgIdOf(sd) != 0) world.Battlegrounds.SendMessage(sd, GuildPackets.S(text)); // clif_parse_GuildMessage: bg_send_message while in a team
                else SendMessage(sd, text);
                return true;
            }
            case CzBattlefieldChat.PacketId:
            {
                // clif_parse_BattleChat: clif_process_message, then bg_send_message
                var raw = CzBattlefieldChat.Decode(bytes).Message;
                var n = Array.IndexOf(raw, (byte)0);
                var text = raw[..(n < 0 ? raw.Length : n)];
                var prefix = GuildPackets.B(sd.Character.Name + " : ");
                if (text.Length <= prefix.Length || !text.AsSpan(0, prefix.Length).SequenceEqual(prefix)) return true;
                PlayerIdle.Touch(sd, PlayerIdle.Chat, world.Data.Battle); // clif_process_message (clif.cpp:10567-10568)
                world.Battlegrounds.SendMessage(sd, GuildPackets.S(text));
                return true;
            }
            case CzReqAllyGuild.PacketId:
            {
                lock (Sync) if (!sd.GuildState.MasterFlag) return true;
                if (GuildLocked(sd)) return true; // clif.cpp:14608-14611
                var tsd = world.OnlineByAccount((int)CzReqAllyGuild.Decode(bytes).Aid);
                if (tsd is { NoAsk: true }) // @noask [LuzZza]
                {
                    NoAsk.Sub(world.Data.Messages, sd, tsd, NoAsk.Alliance); // Autorejected alliance request from %s.
                    return true;
                }
                RequestAlliance(sd, tsd);
                return true;
            }
            case CzAllyGuild.PacketId:
            {
                var r = CzAllyGuild.Decode(bytes);
                ReplyAlliance(sd, (int)r.InviterAid, r.Answer);
                return true;
            }
            case CzReqDeleteRelatedGuild.PacketId:
            {
                lock (Sync) if (!sd.GuildState.MasterFlag) return true;
                if (GuildLocked(sd)) return true; // clif.cpp:14650-14653
                var r = CzReqDeleteRelatedGuild.Decode(bytes);
                DeleteAlliance(sd, (int)r.GuildId, r.Relation);
                return true;
            }
            case CzReqHostileGuild.PacketId:
            {
                lock (Sync) if (!sd.GuildState.MasterFlag) return true;
                if (GuildLocked(sd)) return true; // clif.cpp:14669-14672
                var tsd = world.OnlineByAccount((int)CzReqHostileGuild.Decode(bytes).Aid);
                if (tsd is { NoAsk: true }) // @noask [LuzZza]
                {
                    NoAsk.Sub(world.Data.Messages, sd, tsd, NoAsk.Opposition); // Autorejected opposition request from %s.
                    return true;
                }
                Opposition(sd, tsd);
                return true;
            }
            case CzReqDisorganizeGuild.PacketId:
                Break(sd, GuildPackets.S(CzReqDisorganizeGuild.Decode(bytes).Key));
                return true;
            case CzUpgradeSkilllevel.PacketId:
            {
                // pc_skillup: only the guild skills are handled here; the others belong to the skill system.
                var skillId = CzUpgradeSkilllevel.Decode(bytes).SkillId;
                if (skillId < Data.GuildDb.SkillBase || skillId >= Data.GuildDb.SkillBase + Data.GuildDb.MaxGuildSkill) return false;
                SkillUp(sd, skillId);
                return true;
            }
        }
        return false;
    }

    /// <summary>clif_parse_GuildRequestInfo (CZ_REQ_GUILD_MENU).</summary>
    public void RequestInfo(Player sd, int type)
    {
        lock (Sync)
        {
            if (sd.Character.GuildId is not > 0) return;
            switch (type)
            {
                case 0: // basic information, alliances, the castle list (only when the guild owns castles)
                    Send(sd, GuildPackets.BasicInfo(sd));
                    Send(sd, GuildPackets.AllianceInfo(sd));
                    SendCastleList(sd);
                    break;
                case 1: // member list, position names
                    Send(sd, GuildPackets.PositionNameList(sd));
                    Send(sd, GuildPackets.MemberList(sd));
                    break;
                case 2: // position names, position information
                    Send(sd, GuildPackets.PositionNameList(sd));
                    Send(sd, GuildPackets.PositionInfoList(sd));
                    break;
                case 3:
                    Send(sd, GuildPackets.SkillInfo(sd, Db));
                    break;
                case 4:
                    Send(sd, GuildPackets.ExpulsionList(sd));
                    break;
            }
        }
    }

    /// <summary>clif_messagecolor(sd, COLOR_RED, ...) as ZC_NPC_CHAT is not in the table: plain chat line instead.</summary>
    private static void DisplayColor(Player sd, string text) => DisplayMessage(sd, text);

    /// <summary>
    /// clif_validate_emblem: 0 ok, 1 not a zlib-packed bitmap, 2 too much transparency (magenta pixels)
    /// for inter_athena.conf emblem_transparency_limit.
    /// </summary>
    public static int ValidateEmblem(byte[] emblem, int transparencyLimit)
    {
        byte[] buf;
        try
        {
            using var input = new MemoryStream(emblem);
            using var z = new ZLibStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var chunk = new byte[1800];
            int read;
            while ((read = z.Read(chunk, 0, chunk.Length)) > 0)
            {
                output.Write(chunk, 0, read);
                if (output.Length > 1800) return 1; // decode_zip into a 1800-byte buffer fails
            }
            buf = output.ToArray();
        }
        catch (InvalidDataException) { return 1; }
        if (buf.Length < 18) return 1;
        if (BitConverter.ToUInt16(buf, 0) != 0x4d42) return 1;              // "BM"
        if (BitConverter.ToUInt32(buf, 2) != (uint)buf.Length) return 1;    // bfSize
        var offset = BitConverter.ToInt32(buf, 10);                          // bfOffBits
        if (offset >= buf.Length) return 1;
        if (transparencyLimit != 100)
        {
            int transcount = 1;
            var tmp = new uint[3];
            for (var i = offset; i < buf.Length - 1; i++)
            {
                var j = i % 3;
                tmp[j] = i + 4 <= buf.Length ? BitConverter.ToUInt32(buf, i) : ReadPartial(buf, i);
                if (j == 2 && tmp[0] == 0xFFFF00FF && tmp[1] == 0xFFFF00 && tmp[2] == 0xFF00FFFF) transcount++;
            }
            if (transcount * 300 / (buf.Length - offset) > transparencyLimit) return 2;
        }
        return 0;
    }

    /// <summary>RBUFL near the end of the buffer: rathena reads past it; the missing bytes count as 0 here.</summary>
    private static uint ReadPartial(byte[] buf, int at)
    {
        uint v = 0;
        for (var k = 0; k < 4 && at + k < buf.Length; k++) v |= (uint)buf[at + k] << (8 * k);
        return v;
    }
}
