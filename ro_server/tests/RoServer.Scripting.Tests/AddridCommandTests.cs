// addrid (Scripting/Commands/Bindatcmd.cs) over fake Game API groups: which online players run the rest of the script
// for each type. Expected values follow rathena src/map/script.cpp BUILDIN_FUNC(addrid) and buildin_addrid_sub
// (commit 1c33058): the attached player is skipped (it already runs), map_foreachinallarea swaps the corners.
using RoServer.GameApi;

namespace RoServer.Scripting.Tests;

public sealed class AddridCommandTests
{
    // 11: prontera 10,10 party 5 guild 7 bg 3 clan 2; 12: prontera 100,100 party 6; 13: geffen 50,50
    private static CommandEnv New()
    {
        var at = new Dictionary<int, MapPosition>
        {
            [NpcTestApi.CharId] = new("prontera", 150, 180),
            [11] = new("prontera", 10, 10),
            [12] = new("prontera", 100, 100),
            [13] = new("geffen", 50, 50),
        };
        PlayerInfo Info(int cid) => new(cid, cid == NpcTestApi.CharId ? NpcTestApi.AccountId : 3000000 + cid, "P" + cid, 0, 1, 1, 0, 0, 0,
            1, 1, 1, 1, at[cid], new MapPosition("prontera", 1, 1), 0);
        var e = new CommandEnv()
            .On("Player", "Online", ApiResult<IReadOnlyList<int>>.Success([NpcTestApi.CharId, 11, 12, 13]))
            .On("Player", "Get", a => at.ContainsKey((int)a[1]!) ? ApiResult<PlayerInfo>.Success(Info((int)a[1]!)) : (ApiResult<PlayerInfo>)ResultCode.NotFound)
            .On("Player", "CharOfAccount", a => (int)a[1]! switch { 3000012 => ApiResult<int>.Success(12), _ => (ApiResult<int>)ResultCode.NotFound })
            .On("Social", "Of", a => ApiResult<int>.Success((int)a[1]! switch { 11 => 5, 12 => 6, _ => 0 }))
            .On("Guild", "IdOf", a => ApiResult<int>.Success((int)a[1]! == 11 ? 7 : 0))
            .On("Battleground", "TeamOf", a => ApiResult<int>.Success((int)a[1]! == 11 ? 3 : 0))
            .On("Clan", "Of", a => ApiResult<int>.Success(((CallContext)a[0]!).Subject == 11 ? 2 : 0))
            .On("World", "GetMap", a => (string)a[1]! is "prontera" or "geffen"
                ? ApiResult<MapInfo>.Success(new MapInfo((string)a[1]!, 300, 300, true, 0, 0)) : (ApiResult<MapInfo>)ResultCode.NotFound);
        return e;
    }

    // addrid is a statement: each player picked starts at st->pos, right after the command (buildin_addrid_sub runs
    // run_script(st->script, st->pos, sd->id, st->oid)), so there is no return value left to assign there.
    private static string Run(CommandEnv e, string args)
    {
        e.Click($$"""
            {
                addrid({{args}});
                $@hits$ = $@hits$ + getcharid(0) + ",";
                end;
            }
            """);
        e.T.Scheduler.RunAll();
        return string.Join(",", e.Str("$@hits$").TrimEnd(',').Split(',').Where(s => s.Length > 0).Select(int.Parse).Where(c => c != NpcTestApi.CharId).Order());
    }

    [Theory]
    [InlineData("0", "11,12,13")]
    [InlineData("1", "11,12")]
    [InlineData("2, 0, 5", "11")]
    [InlineData("3, 0, 7", "11")]
    [InlineData("4, 0, 120, 120, 5, 5", "11,12")]
    [InlineData("4, 0, 50, 5, 5, 50", "11")]
    [InlineData("5, 0, \"geffen\"", "13")]
    [InlineData("6, 0, 3", "11")]
    [InlineData("7, 0, 2", "11")]
    [InlineData("3000012", "12")]
    public void EachTypePicksItsPlayers(string args, string expected)
    {
        var e = New();
        Assert.Equal(expected, Run(e, args));
        Assert.Empty(e.Errors);
    }

    [Theory]
    [InlineData("2, 0, 0")]
    [InlineData("3, 0, 0")]
    [InlineData("99999")] // an account that is not online: "Player not found."
    public void NoPartyGuildOrPlayerRunsNobodyElse(string args)
    {
        var e = New();
        Assert.Equal("", Run(e, args));
        Assert.Empty(e.Errors);
    }

    [Theory]
    [InlineData("5, 0, \"nowhere\"")]
    [InlineData("5, 0, \"\"")]
    [InlineData("6, 0, 0")]
    [InlineData("7, 0, 0")]
    public void ABadMapBattlegroundOrClanEndsTheScript(string args)
    {
        var e = New();
        Assert.Equal("", Run(e, args));
        Assert.Contains(e.Errors, m => m.Contains("Script command 'addrid' returned failure.")); // script_pushint(st, 0); SCRIPT_CMD_FAILURE
    }
}
