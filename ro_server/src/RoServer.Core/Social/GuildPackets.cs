// The guild packets of clif.cpp for PACKETVER 20260219. Ported from rathena
// upstream/rathena/src/map/clif.cpp (commit 1c33058), GPL-3.0:
// clif_send GUILD* targets 638-670, clif_guild_xy / xy_single / xy_remove 3316-3355,
// clif_guild_created 8633-8640, clif_guild_belonginfo 8648-8676, clif_guild_memberlogin_notice
// 8683-8712, clif_guild_masterormember 8763-8776, clif_guild_basicinfo 8782-8815,
// clif_guild_allianceinfo 8820-8855, clif_guild_memberlist 8861-8905, clif_guild_positionnamelist
// 8911-8930, clif_guild_positioninfolist 8938-8965, clif_guild_positionchanged 8973-8999,
// clif_guild_memberpositionchanged 9004-9028, clif_guild_emblem 9033-9046, clif_guild_emblem_area
// 9053-9065, clif_guild_skillinfo 9070-9112, clif_guild_notice 9118-9136, clif_guild_invite
// 9141-9149, clif_guild_inviteack 9159-9166, clif_guild_leave 9172-9185, clif_guild_expulsion
// 9191-9209, clif_guild_expulsionlist 9215-9250, clif_guild_message 9257-9280,
// clif_guild_reqalliance 9285-9296, clif_guild_allianceack 9306-9314, clif_guild_delalliance
// 9322-9334, clif_guild_oppositionack 9342-9350, clif_guild_broken 9373-9380,
// clif_guild_position_selected 9382-9403, clif_skillup (ZC_SKILLINFO_UPDATE).
// Left out: clif_guild_castle_list (no castles before WoE), battleground guilds (bg_id),
// @spy (enable_spy) copies.
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Social;

public static class GuildPackets
{
    internal static byte[] B(string s) => Encoding.Latin1.GetBytes(s);
    internal static string S(byte[] b)
    {
        var n = Array.IndexOf(b, (byte)0);
        return Encoding.Latin1.GetString(b, 0, n < 0 ? b.Length : n);
    }

    /// <summary>safestrncpy into a fixed char[size]: at most size-1 bytes.</summary>
    internal static string Cut(string s, int size) => s.Length < size ? s : s[..(size - 1)];

    /// <summary>guild_getposition: the member's position, -1 if not in the guild.</summary>
    public static int PositionOf(Guild g, Player sd)
    {
        var i = g.IndexOf(sd.AccountId, sd.CharId);
        return i < 0 ? -1 : g.Members[i].Position;
    }

    public enum Target { Guild, GuildWos, GuildSameMapWos, GuildNoBg }

    /// <summary>clif_send to a GUILD* target: every online member of the sender's guild.</summary>
    public static void Send(Player from, IPacket packet, Target target)
    {
        if (from.Character.GuildId is not > 0 || from.GuildState.Guild is not { } g) return;
        for (var i = 0; i < g.MaxMember; i++)
        {
            if (g.Members[i].Sd is not { } sd) continue;
            if (sd.Id == from.Id && target is Target.GuildWos or Target.GuildSameMapWos) continue;
            if (target == Target.GuildSameMapWos && (sd.Map ?? sd.PendingMap) != (from.Map ?? from.PendingMap)) continue;
            sd.Client.Send(packet);
        }
    }

    public static ZcResultMakeGuild Created(int flag) => new() { Result = (byte)flag };

    public static ZcUpdateGdid? BelongInfo(Player sd)
    {
        if (sd.GuildState.Guild is not { } g) return null;
        var position = PositionOf(g, sd);
        if (position < 0) return null;
        return new ZcUpdateGdid
        {
            GuildId = (uint)g.GuildId,
            EmblemVersion = g.EmblemId,
            Mode = (uint)g.Positions[position].Mode,
            IsMaster = (byte)(sd.GuildState.MasterFlag ? 1 : 0),
            InterSid = 0,
            GuildName = B(Cut(g.Name, 24)),
            MasterGid = (uint)g.Members[0].CharId, // PACKETVER_MAIN_NUM >= 20220216
        };
    }

    public static void SendBelongInfo(Player sd) { if (BelongInfo(sd) is { } p) sd.Client.Send(p); }

    /// <summary>clif_guild_memberlogin_notice.</summary>
    public static void MemberLoginNotice(Guild g, int idx, int flag)
    {
        var m = g.Members[idx];
        var p = new ZcUpdateCharstat { Aid = (uint)m.AccountId, Cid = (uint)m.CharId, Status = (uint)flag };
        if (m.Sd is { } sd)
        {
            p.Gender = (ushort)(sd.Character.Sex == "F" ? 0 : 1);
            p.HairStyle = (ushort)sd.Character.Hair;
            p.HairColor = (ushort)sd.Character.HairColor;
            Send(sd, p, Target.GuildWos);
        }
        else if (g.AnyOnline() is { } any)
            Send(any, p, Target.Guild);
    }

    public static ZcAckGuildMenuinterface MasterOrMember(Player sd) => new() { MenuFlag = sd.GuildState.MasterFlag ? 0xd7 : 0x57 };

    public static ZcGuildInfo? BasicInfo(Player sd)
    {
        if (sd.GuildState.Guild is not { } g) return null;
        return new ZcGuildInfo
        {
            Gdid = g.GuildId,
            Level = g.GuildLv,
            UserNum = g.ConnectMember,
            MaxUserNum = g.MaxMember,
            UserAverageLevel = g.AverageLv,
            Exp = (int)Math.Clamp(g.Exp, 0, Guild.MaxGuildExp),
            MaxExp = (int)Math.Clamp(g.NextExp, 0, Guild.MaxGuildExp),
            Point = 0, Honor = 0, Virtue = 0,
            EmblemVersion = g.EmblemId,
            GuildName = B(Cut(g.Name, 24)),
            ManageLand = B("None Taken"), // msg_txt(300 + guild_checkcastles): no castles before WoE
            Zeny = 0,
            MasterGid = g.Members[0].CharId,
            MasterName = B(Cut(g.Master, 24)),
        };
    }

    public static ZcMyguildBasicInfo? AllianceInfo(Player sd)
    {
        if (sd.GuildState.Guild is not { } g) return null;
        return new ZcMyguildBasicInfo
        {
            Related = g.Alliances.Where(a => a.GuildId > 0)
                .Select(a => new RelatedGuildInfo { Relation = a.Opposition, Gdid = a.GuildId, GuildName = B(Cut(a.Name, 24)) }).ToList(),
        };
    }

    public static ZcMembermgrInfo? MemberList(Player sd)
    {
        if (sd.GuildState.Guild is not { } g) return null;
        var list = new List<GuildMemberInfo>();
        for (var i = 0; i < g.MaxMember; i++)
        {
            var m = g.Members[i];
            if (m.AccountId == 0) continue;
            list.Add(new GuildMemberInfo
            {
                Aid = (uint)m.AccountId, Gid = (uint)m.CharId, Head = m.Hair, HeadPalette = m.HairColor, Sex = m.Gender,
                Job = m.Class, Level = m.Lv, ContributionExp = (int)Math.Clamp(m.Exp, 0, Guild.MaxGuildExp),
                CurrentState = m.Online, PositionId = m.Position, LastLoginTime = m.LastLogin, CharName = B(Cut(m.Name, 24)),
            });
        }
        return new ZcMembermgrInfo { Members = list };
    }

    public static ZcPositionIdNameInfo? PositionNameList(Player sd)
    {
        if (sd.GuildState.Guild is not { } g) return null;
        return new ZcPositionIdNameInfo
        {
            Positions = g.Positions.Select((p, i) => new GuildPositionIdNameSub { PositionId = i, PosName = B(Cut(p.Name, 24)) }).ToList(),
        };
    }

    public static ZcPositionInfo? PositionInfoList(Player sd)
    {
        if (sd.GuildState.Guild is not { } g) return null;
        return new ZcPositionInfo
        {
            Positions = g.Positions.Select((p, i) => new ZcPositionInfoSub { PositionId = i, Right = p.Mode, Ranking = i, PayRate = p.ExpMode }).ToList(),
        };
    }

    /// <summary>clif_guild_positionchanged: to the whole guild.</summary>
    public static void PositionChanged(Guild g, int idx)
    {
        if (g.AnyOnline() is not { } sd) return;
        var p = g.Positions[idx];
        Send(sd, new ZcAckChangeGuildPositioninfo
        {
            Positions = [new GuildPositionInfoSub { PositionId = idx, Mode = p.Mode, Ranking = idx, PayRate = p.ExpMode, PosName = B(Cut(p.Name, 24)) }],
        }, Target.Guild);
    }

    /// <summary>clif_guild_memberpositionchanged: to the whole guild.</summary>
    public static void MemberPositionChanged(Guild g, int idx)
    {
        if (g.AnyOnline() is not { } sd) return;
        var m = g.Members[idx];
        Send(sd, new ZcAckReqChangeMembers
        {
            Members = [new GuildMemberPositionSub { Aid = (uint)m.AccountId, Cid = (uint)m.CharId, PositionId = m.Position }],
        }, Target.Guild);
    }

    /// <summary>clif_guild_emblem: nothing when the guild has no emblem bitmap.</summary>
    public static ZcGuildEmblemImg? Emblem(Guild g)
    {
        if (g.EmblemLen <= 0) return null;
        return new ZcGuildEmblemImg
        {
            GuildId = g.GuildId,
            EmblemId = g.EmblemId,
            Emblem = g.EmblemData.Take(g.EmblemLen).Select(b => new GuildByte { Value = b }).ToList(),
        };
    }

    /// <summary>clif_guild_emblem_area (status_get_guild_id / status_get_emblem_id of a player).</summary>
    public static ZcChangeGuild EmblemArea(Player sd) => new()
    {
        GuildId = sd.Character.GuildId ?? 0,
        EmblemId = (uint)sd.GuildState.EmblemId,
        Aid = (uint)sd.Id,
    };

    public static ZcGuildSkillinfo? SkillInfo(Player sd, GuildDb db)
    {
        if (sd.GuildState.Guild is not { } g) return null;
        var list = new List<GuildSkilldata>();
        for (var i = 0; i < GuildDb.MaxGuildSkill; i++)
        {
            var id = GuildDb.SkillBase + i;
            if (!CheckSkillRequire(g, db, id)) continue;
            var info = db.Skill(id)!;
            var lv = g.SkillLv[i];
            list.Add(new GuildSkilldata
            {
                Id = (ushort)id,
                Inf = info.Inf,
                Level = (ushort)lv,
                Sp = (ushort)(lv > 0 ? info.SpAt(lv) : 0),
                Range2 = (ushort)(lv > 0 ? info.RangeAt(lv) : 0),
                Name = B(Cut(info.Name, 24)),
                UpFlag = (byte)(lv < db.SkillMax(id) && ReferenceEquals(sd, g.Members[0].Sd) ? 1 : 0),
            });
        }
        return new ZcGuildSkillinfo { SkillPoint = (short)g.SkillPoint, Skills = list };
    }

    /// <summary>guild_check_skill_require (guild.cpp:255-268): false for a skill missing from the tree.</summary>
    public static bool CheckSkillRequire(Guild g, GuildDb db, int id)
    {
        if (db.Skill(id) is not { } skill) return false;
        foreach (var (need, lv) in skill.Need)
            if (lv > g.SkillLevel(need)) return false;
        return true;
    }

    public static ZcGuildNotice? Notice(Player sd)
    {
        if (sd.GuildState.Guild is not { } g) return null;
        if (g.Mes1.Length == 0 && g.Mes2.Length == 0) return null;
        return new ZcGuildNotice { Subject = B(Cut(g.Mes1, Guild.MaxMes1)), Notice = B(Cut(g.Mes2, Guild.MaxMes2)) };
    }

    public static void SendNotice(Player sd) { if (Notice(sd) is { } p) sd.Client.Send(p); }

    public static ZcReqJoinGuild Invite(Guild g) => new() { GuildId = (uint)g.GuildId, GuildName = B(Cut(g.Name, 24)) };
    public static ZcAckReqJoinGuild InviteAck(int flag) => new() { Result = (byte)flag };

    /// <summary>clif_guild_leave: guildLeave (0x0a83) with the char id, to every member outside battlegrounds.</summary>
    public static void Leave(Player sd, int charId, string mes) =>
        Send(sd, new ZcAckLeaveGuild { Gid = (uint)charId, Reason = B(Cut(mes, 40)) }, Target.GuildNoBg);

    /// <summary>clif_guild_expulsion: guildExpulsion (0x0a82).</summary>
    public static void Expulsion(Player sd, int charId, string mes) =>
        Send(sd, new ZcAckBanGuild { Reason = B(Cut(mes, 40)), Gid = (uint)charId }, Target.GuildNoBg);

    public static ZcBanList? ExpulsionList(Player sd)
    {
        if (sd.GuildState.Guild is not { } g) return null;
        return new ZcBanList
        {
            Chars = g.Expulsions.Where(e => e.AccountId != 0)
                .Select(e => new ZcBanListSub { CharId = e.CharId, Message = B(Cut(e.Mes, 40)), CharName = B(Cut(e.Name, 24)) }).ToList(),
        };
    }

    /// <summary>CHAT_SIZE_MAX - sizeof(PACKET_ZC_GUILD_CHAT) - 1 (map.hpp:286).</summary>
    public const int MaxChat = 256 - 4 - 1;

    /// <summary>clif_guild_message.</summary>
    public static void Message(Guild g, byte[] mes)
    {
        if (g.AnyOnline() is not { } sd) return;
        var len = Array.IndexOf(mes, (byte)0);
        if (len < 0) len = mes.Length;
        if (len == 0) return;
        if (len > MaxChat) len = MaxChat;
        Send(sd, new ZcGuildChat { Message = mes[..len] }, Target.GuildNoBg);
    }

    public static ZcReqAllyGuild ReqAlliance(int accountId, string name) => new() { InviterId = (uint)accountId, InviterGuildName = B(Cut(name, 24)) };
    public static ZcAckReqAllyGuild AllianceAck(int flag) => new() { Flag = (byte)flag };
    public static ZcDeleteRelatedGuild DelAlliance(int guildId, int flag) => new() { AllyId = (uint)guildId, Flag = (uint)flag };
    public static ZcAckReqHostileGuild OppositionAck(int flag) => new() { Flag = (byte)flag };
    public static ZcAckDisorganizeGuildResult Broken(int flag) => new() { Result = flag };

    /// <summary>clif_guild_position_selected: ZC_GUILD_POSITION to the area (PACKETVER_MAIN_NUM >= 20180605).</summary>
    public static ZcGuildPosition PositionSelected(Player sd)
    {
        var p = new ZcGuildPosition { Aid = (uint)sd.Id };
        if (sd.GuildState.Guild is { } g && PositionOf(g, sd) is var ps and >= 0)
        {
            var name = new byte[24];
            var src = B(Cut(g.Positions[ps].Name, 24));
            Array.Copy(src, name, src.Length);
            p.Position = name.Select(b => new GuildByte { Value = b }).ToList();
        }
        return p;
    }

    public static ZcNotifyPositionToGuildm Xy(Player sd) => new() { Aid = (uint)sd.AccountId, X = (short)sd.X, Y = (short)sd.Y };
    public static ZcNotifyPositionToGuildm XyRemove(Player sd) => new() { Aid = (uint)sd.AccountId, X = -1, Y = -1 };

    /// <summary>clif_name for a player (clif.cpp:9927-9985): the guild and position names when in a guild.</summary>
    public static ZcAckReqnameall2 Name(Player sd, string partyName = "")
    {
        var p = new ZcAckReqnameall2 { Gid = sd.Id, UnitName = B(Cut(sd.Character.Name, 24)), TitleId = sd.Character.TitleId };
        var g = sd.GuildState.Guild;
        // do not display party unless the player is also in a guild (display_party_name 0)
        if (partyName.Length > 0 && g is not null) p.PartyName = B(Cut(partyName, 24));
        if (g is not null)
        {
            var position = PositionOf(g, sd);
            p.GuildName = B(Cut(g.Name, 24));
            if (position >= 0) p.PositionName = B(Cut(g.Positions[position].Name, 24));
        }
        return p;
    }
}
