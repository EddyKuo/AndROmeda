// Guild data (rathena struct mmo_guild and its parts, src/common/mmo.hpp:719-790) and the
// per-player guild state of map_session_data (src/map/pc.hpp: guild, guild_invite,
// guild_invite_account, guild_alliance, guild_alliance_account, guild_emblem_id,
// state.gmaster_flag, guild_x, guild_y). Ported from rathena (commit 1c33058), GPL-3.0.
//
// rathena keeps two copies of a guild: the char server's (int_guild.cpp) and each map
// server's (guild.cpp), kept in step by inter-server packets. ro_server runs both roles in
// one process, so there is one Guild object; GuildService decides which side's rule applies
// at each step (see GuildService.cs). Everything here is guarded by GuildService's lock.
using RoServer.Core.Units;

namespace RoServer.Core.Social;

/// <summary>mmo.hpp e_guild_permission (PACKETVER >= 20140205).</summary>
[Flags]
public enum GuildPermission
{
    Invite = 0x0001,
    Expel = 0x0010,
    Storage = 0x0100,
    All = Invite | Expel | Storage,
    Default = All,
}

public sealed class GuildMember
{
    public int AccountId;
    public int CharId;
    public short Hair, HairColor, Gender, Class, Lv;
    public long Exp;
    public short Online, Position;
    public string Name = "";
    /// <summary>guild_member::sd: the member's player while online on this server.</summary>
    public Player? Sd;
    public uint LastLogin;

    public GuildMember Clone() => (GuildMember)MemberwiseClone();
}

public sealed class GuildPosition
{
    public string Name = "";
    public int Mode;
    public int ExpMode;
}

public sealed class GuildAlliance
{
    /// <summary>0 ally, 1 enemy.</summary>
    public int Opposition;
    public int GuildId;
    public string Name = "";
}

public sealed class GuildExpulsion
{
    public string Name = "";
    public string Mes = "";
    public int AccountId;
    public int CharId;
}

public sealed class Guild
{
    /// <summary>MAX_GUILD: 16 + 10 * 6 (mmo.hpp:100).</summary>
    public const int MaxGuild = 16 + 10 * 6;
    public const int MaxPosition = 20;     // MAX_GUILDPOSITION
    public const int MaxExpulsion = 32;    // MAX_GUILDEXPULSION
    public const int MaxAlliance = 16;     // MAX_GUILDALLIANCE
    public const int MaxMes1 = 60;         // MAX_GUILDMES1
    public const int MaxMes2 = 120;        // MAX_GUILDMES2
    public const long MaxGuildExp = int.MaxValue; // const.hpp:71 MAX_GUILD_EXP
    public const int EmblemMax = 2048;     // sizeof(mmo_guild::emblem_data) (mmo.hpp:766)

    public int GuildId;
    public string Name = "";
    public string Master = "";
    public short GuildLv = 1, ConnectMember, MaxMember = 16, AverageLv = 1;
    public long Exp, NextExp;
    public int SkillPoint;
    public string Mes1 = "", Mes2 = "";
    public int EmblemLen, EmblemId;
    public byte[] EmblemData = [];
    public long LastLeaderChange;
    public readonly GuildMember[] Members = Enumerable.Range(0, MaxGuild).Select(_ => new GuildMember()).ToArray();
    public readonly GuildPosition[] Positions = Enumerable.Range(0, MaxPosition).Select(_ => new GuildPosition()).ToArray();
    public readonly GuildAlliance[] Alliances = Enumerable.Range(0, MaxAlliance).Select(_ => new GuildAlliance()).ToArray();
    public readonly GuildExpulsion[] Expulsions = Enumerable.Range(0, MaxExpulsion).Select(_ => new GuildExpulsion()).ToArray();
    /// <summary>skill[i].id is GD_SKILLBASE + i for every slot (mapif_parse_CreateGuild); only the levels change.</summary>
    public readonly int[] SkillLv = new int[Data.GuildDb.MaxGuildSkill];

    /// <summary>
    /// True once the map side has had this guild's info (guild_db holds it). False right after the
    /// char side loads it, so the first guild_recv_info runs the guild_new branch.
    /// </summary>
    internal bool MapKnown;

    /// <summary>The service that holds this guild (guild_payexp reaches the exp cache through it).</summary>
    internal GuildService? Service;

    /// <summary>guild_getindex.</summary>
    public int IndexOf(int accountId, int charId)
    {
        for (var i = 0; i < MaxMember; i++)
            if (Members[i].AccountId == accountId && Members[i].CharId == charId) return i;
        return -1;
    }

    /// <summary>guild_checkskill.</summary>
    public int SkillLevel(int skillId)
    {
        var idx = skillId - Data.GuildDb.SkillBase;
        return idx < 0 || idx >= Data.GuildDb.MaxGuildSkill ? 0 : SkillLv[idx];
    }

    /// <summary>guild_getavailablesd.</summary>
    public Player? AnyOnline()
    {
        for (var i = 0; i < MaxMember; i++)
            if (Members[i].Sd is { } sd) return sd;
        return null;
    }

    /// <summary>guild_get_alliance_count: 0 allies, 1 enemies.</summary>
    public int AllianceCount(int flag)
    {
        var c = 0;
        foreach (var a in Alliances)
            if (a.GuildId > 0 && a.Opposition == flag) c++;
        return c;
    }

    public int MemberCount => Members.Take(MaxMember).Count(m => m.AccountId > 0);
}

/// <summary>Guild fields of map_session_data. Guarded by GuildService's lock; appear packets read the ids.</summary>
public sealed class GuildSession
{
    private volatile Guild? _guild;
    /// <summary>sd->guild.</summary>
    public Guild? Guild { get => _guild; internal set => _guild = value; }
    /// <summary>sd->guild_emblem_id.</summary>
    public int EmblemId { get; internal set; }
    /// <summary>sd->state.gmaster_flag.</summary>
    public bool MasterFlag { get; internal set; }
    public int InviteGuild { get; internal set; }
    public int InviteAccount { get; internal set; }
    public int AllianceGuild { get; internal set; }
    public int AllianceAccount { get; internal set; }
    /// <summary>sd->guild_x / guild_y: the position last sent to the guild (guild_send_xy_timer_sub).</summary>
    internal int LastX = -1, LastY = -1;
}
