// requestguildinfo, areapercentheal and healap (Commands/Requestguildinfo.cs, Commands/Areapercentheal.cs,
// Commands/Healap.cs), against rathena script.cpp:14095-14108, 5737-5765 and 6024-6033 (commit 1c33058).
using RoServer.GameApi;

namespace RoServer.Scripting.Tests;

public sealed class GuildBgCommandTests
{
    private sealed class World
    {
        public readonly NpcTestApi T = new();
        public readonly FakeGroup Guild, Status;

        public World()
        {
            var (guild, gf) = FakeGroup.Create<IGuildApi>();
            var (status, sf) = FakeGroup.Create<IStatusApi>();
            (Guild, Status) = (gf, sf);
            T.Game.Handlers["get_Guild"] = _ => guild;
            T.Game.Handlers["get_Status"] = _ => status;
            gf.Handlers["RequestInfo"] = _ => ApiResult.Success;
            sf.Handlers["AreaPercentHeal"] = a => (string)a[1]! == "bat_a01" ? ApiResult.Success : (ApiResult)ResultCode.NotFound;
        }

        public void Run(string body)
        {
            T.Click(body);
            T.Scheduler.RunAll();
        }
    }

    [Fact]
    public void RequestguildinfoPassesTheGuildAndTheEvent()
    {
        var w = new World();
        w.Run("""{ requestguildinfo 5,"Castle::OnRecvCastle"; requestguildinfo 7; requestguildinfo 0,"X::OnY"; end; }""");
        var calls = w.Guild.Calls.Where(c => c.Method == "RequestInfo").ToList();
        Assert.Equal(2, calls.Count); // guild_id 0 asks nothing
        Assert.Equal((5, "Castle::OnRecvCastle"), ((int)calls[0].Args[1]!, (string)calls[0].Args[2]!));
        Assert.Equal((7, ""), ((int)calls[1].Args[1]!, (string)calls[1].Args[2]!));
    }

    [Fact]
    public void AreapercenthealPassesTheAreaAndRates()
    {
        var w = new World();
        w.Run("""{ areapercentheal "bat_a01",10,20,30,40,100,50; set $@after, 1; end; }""");
        var c = Assert.Single(w.Status.Calls, c => c.Method == "AreaPercentHeal");
        Assert.Equal(("bat_a01", 10, 20, 30, 40, 100, 50),
            ((string)c.Args[1]!, (int)c.Args[2]!, (int)c.Args[3]!, (int)c.Args[4]!, (int)c.Args[5]!, (int)c.Args[6]!, (int)c.Args[7]!));
        Assert.Equal(1, w.T.Global("$@after"));
    }

    [Fact]
    public void AreapercenthealOnAnUnknownMapReportsTheFailure()
    {
        var w = new World();
        w.Run("""{ areapercentheal "nowhere",1,1,2,2,100,100; set $@after, 1; end; }""");
        Assert.Equal(1, w.T.Global("$@after")); // SCRIPT_CMD_FAILURE only warns (script.cpp:4134-4138)
        Assert.Contains(w.T.Errors, e => e.Contains("'areapercentheal' returned failure", StringComparison.Ordinal));
    }
    [Fact]
    public void HealapPassesTheAmountToStatusHeal()
    {
        // BUILDIN_FUNC(healap): status_heal(sd, 0, 0, ap, 1) on the attached player
        var w = new World();
        w.T.Player.Handlers["HealAp"] = a => ApiResult<int>.Success((int)a[1]!);
        w.Run("""{ healap 30; healap -5; set $@after, 1; end; }""");
        var calls = w.T.Player.Calls.Where(c => c.Method == "HealAp").Select(c => (int)c.Args[1]!).ToList();
        Assert.Equal([30, -5], calls);
        Assert.Equal(1, w.T.Global("$@after"));
    }
}
