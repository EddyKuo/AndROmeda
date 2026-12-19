// The guild script commands (Scripting/Commands/Getguildname.cs, Getguildmaster.cs, Getguildmasterid.cs,
// Guildskill.cs, Is_guild_leader.cs, getcharid(2), strcharinfo(2)) over a fake Guild group.
using RoServer.GameApi;

namespace RoServer.Scripting.Tests;

public sealed class GuildCommandTests
{
    private const int GuildId = 7;

    private static (NpcTestApi T, FakeGroup Guild) New(int masterCharId = NpcTestApi.CharId)
    {
        var t = new NpcTestApi();
        var (guild, f) = FakeGroup.Create<IGuildApi>();
        t.Game.Handlers["get_Guild"] = _ => guild;
        var info = new GuildInfo(GuildId, "Knights", "Boss", masterCharId, 3, 2, 16, 1, 50, 10, 600, 1, 0, "Hi", "All");
        f.Handlers["Get"] = a => (int)a[1]! == GuildId ? ApiResult<GuildInfo>.Success(info) : (ApiResult<GuildInfo>)ResultCode.NotFound;
        f.Handlers["Members"] = a => (int)a[1]! == GuildId
            ? ApiResult<IReadOnlyList<GuildMemberSummary>>.Success([new GuildMemberSummary(1, masterCharId, "Boss", 0, "Master", true, 50, 7, 0)])
            : (ApiResult<IReadOnlyList<GuildMemberSummary>>)ResultCode.NotFound;
        f.Handlers["IdOf"] = a => (int)a[1]! == NpcTestApi.CharId ? ApiResult<int>.Success(GuildId) : (ApiResult<int>)ResultCode.NotFound;
        f.Handlers["SkillUp"] = _ => ApiResult<int>.Success(1);
        return (t, f);
    }

    [Fact]
    public void NameMasterAndMasterIdOfAGuild()
    {
        var (t, _) = New();
        t.Click("""
            {
                $@n$ = getguildname(7);
                $@none$ = getguildname(8);
                $@m$ = getguildmaster(7);
                $@nm$ = getguildmaster(8);
                $@mid = getguildmasterid(7);
                $@nmid = getguildmasterid(8);
                end;
            }
            """);
        Assert.Equal("Knights", t.GlobalStr("$@n$"));
        Assert.Equal("null", t.GlobalStr("$@none$"));
        Assert.Equal("Boss", t.GlobalStr("$@m$"));
        Assert.Equal("null", t.GlobalStr("$@nm$"));
        Assert.Equal(NpcTestApi.CharId, t.Global("$@mid"));
        Assert.Equal(0, t.Global("$@nmid"));
        Assert.Empty(t.Errors);
    }

    [Fact]
    public void GetcharidAndStrcharinfoReadTheAttachedPlayersGuild()
    {
        var (t, _) = New();
        t.Click("""{ $@g = getcharid(2); $@gn$ = strcharinfo(2); end; }""");
        Assert.Equal(GuildId, t.Global("$@g"));
        Assert.Equal("Knights", t.GlobalStr("$@gn$"));
    }

    [Fact]
    public void IsGuildLeaderComparesMemberZero()
    {
        var (t, _) = New();
        t.Click("""{ $@own = is_guild_leader(); $@g = is_guild_leader(7); $@other = is_guild_leader(8); end; }""");
        Assert.Equal((1, 1, 0), (t.Global("$@own"), t.Global("$@g"), t.Global("$@other")));
        var (t2, _) = New(masterCharId: 42);
        t2.Click("""{ $@own = is_guild_leader(); end; }""");
        Assert.Equal(0, t2.Global("$@own"));
    }

    [Fact]
    public void GuildskillTakesAnIdOrAName()
    {
        var (t, f) = New();
        t.Click("""{ guildskill "GD_EXTENSION", 2; guildskill 10000, 1; end; }""");
        var calls = f.Calls.Where(c => c.Method == "SkillUp").Select(c => ((int)c.Args[1]!, (int)c.Args[2]!)).ToList();
        Assert.Equal([(10004, 2), (10000, 1)], calls);
        Assert.Equal(NpcTestApi.CharId, ((CallContext)f.Calls.First(c => c.Method == "SkillUp").Args[0]!).Subject);
    }
}
