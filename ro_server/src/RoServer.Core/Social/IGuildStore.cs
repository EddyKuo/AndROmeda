// Where guilds are kept between logins (rathena int_guild.cpp inter_guild_tosql /
// inter_guild_fromsql / mapif_parse_BreakGuild, upstream/rathena/src/char/int_guild.cpp:104-541,
// 1420-1466; commit 1c33058, GPL-3.0). The host writes them to PostgreSQL
// (RoServer.Modules.Persistence/GuildStore.cs); tests use MemoryGuildStore.
//
// rathena saves a guild on a timer from save_flag bits; ro_server writes the whole guild after
// each change, from a snapshot taken under GuildService's lock, one write at a time.
namespace RoServer.Core.Social;

/// <summary>A copy of a guild that can leave the lock (what inter_guild_tosql writes).</summary>
public sealed record GuildSnapshot(
    int GuildId, string Name, int? MasterCharId, string Master, short GuildLv, short ConnectMember, short MaxMember,
    short AverageLv, long Exp, long NextExp, int SkillPoint, string Mes1, string Mes2, int EmblemLen, int EmblemId,
    byte[] EmblemData, long LastLeaderChange,
    IReadOnlyList<GuildSnapshot.Member> Members, IReadOnlyList<GuildPosition> Positions,
    IReadOnlyList<GuildAlliance> Alliances, IReadOnlyList<GuildExpulsion> Expulsions, IReadOnlyList<int> SkillLv)
{
    public sealed record Member(int AccountId, int CharId, long Exp, short Position);

    public static GuildSnapshot Of(Guild g) => new(
        g.GuildId, g.Name, g.Members[0].CharId > 0 ? g.Members[0].CharId : null, g.Master, g.GuildLv, g.ConnectMember,
        g.MaxMember, g.AverageLv, g.Exp, g.NextExp, g.SkillPoint, g.Mes1, g.Mes2, g.EmblemLen, g.EmblemId,
        g.EmblemData.ToArray(), g.LastLeaderChange,
        g.Members.Where(m => m.AccountId > 0).Select(m => new Member(m.AccountId, m.CharId, m.Exp, m.Position)).ToList(),
        g.Positions.Select(p => new GuildPosition { Name = p.Name, Mode = p.Mode, ExpMode = p.ExpMode }).ToList(),
        g.Alliances.Where(a => a.GuildId > 0).Select(a => new GuildAlliance { Opposition = a.Opposition, GuildId = a.GuildId, Name = a.Name }).ToList(),
        g.Expulsions.Select(e => new GuildExpulsion { AccountId = e.AccountId, CharId = e.CharId, Name = e.Name, Mes = e.Mes }).ToList(),
        g.SkillLv.ToArray());
}

/// <summary>A guild as the database has it, with each member's character data (the inter_guild_fromsql joins).</summary>
public sealed record GuildLoad(GuildSnapshot Guild, IReadOnlyList<GuildLoad.MemberChar> Chars)
{
    public sealed record MemberChar(int CharId, string Name, short Hair, short HairColor, short Gender, short Class, short Lv, uint LastLogin);
}

public interface IGuildStore
{
    /// <summary>search_guildname: the id of the guild with this name, 0 if none.</summary>
    Task<int> FindByNameAsync(string name);
    /// <summary>inter_guild_tosql with guild_id -1: inserts the guild and returns its new id (0 when the name is taken).</summary>
    Task<int> CreateAsync(GuildSnapshot guild);
    Task<GuildLoad?> LoadAsync(int guildId);
    /// <summary>Writes the whole guild, its members and char.guild_id for them (inter_guild_tosql).</summary>
    Task SaveAsync(GuildSnapshot guild);
    /// <summary>mapif_parse_BreakGuild: deletes the guild and clears char.guild_id.</summary>
    Task DeleteAsync(int guildId);
    /// <summary>mapif_parse_GuildLeave for an unknown guild: UPDATE char SET guild_id = 0.</summary>
    Task ClearCharGuildAsync(int charId);
}

/// <summary>In-memory store for tests and servers without a database.</summary>
public sealed class MemoryGuildStore : IGuildStore
{
    private readonly object _sync = new();
    private readonly Dictionary<int, GuildSnapshot> _guilds = new();
    private int _next;

    /// <summary>Character data returned with a loaded guild; tests fill it.</summary>
    public Func<int, GuildLoad.MemberChar?> CharLookup { get; set; } = _ => null;

    public IReadOnlyCollection<GuildSnapshot> Saved { get { lock (_sync) return _guilds.Values.ToList(); } }

    public Task<int> FindByNameAsync(string name)
    {
        lock (_sync) return Task.FromResult(_guilds.Values.FirstOrDefault(g => g.Name == name)?.GuildId ?? 0);
    }

    public Task<int> CreateAsync(GuildSnapshot guild)
    {
        lock (_sync)
        {
            if (_guilds.Values.Any(g => g.Name == guild.Name)) return Task.FromResult(0);
            var id = ++_next;
            _guilds[id] = guild with { GuildId = id };
            return Task.FromResult(id);
        }
    }

    public Task<GuildLoad?> LoadAsync(int guildId)
    {
        lock (_sync)
        {
            if (!_guilds.TryGetValue(guildId, out var g)) return Task.FromResult<GuildLoad?>(null);
            var chars = g.Members.Select(m => CharLookup(m.CharId)).OfType<GuildLoad.MemberChar>().ToList();
            return Task.FromResult<GuildLoad?>(new GuildLoad(g, chars));
        }
    }

    public Task SaveAsync(GuildSnapshot guild)
    {
        lock (_sync) if (_guilds.ContainsKey(guild.GuildId)) _guilds[guild.GuildId] = guild;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(int guildId)
    {
        lock (_sync) _guilds.Remove(guildId);
        return Task.CompletedTask;
    }

    public Task ClearCharGuildAsync(int charId) => Task.CompletedTask;
}
