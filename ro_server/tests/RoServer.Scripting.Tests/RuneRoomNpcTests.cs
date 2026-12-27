// ro_server's own NPC that gives the room of the Rune Knight trials back (data/import/npc/rune_room_tw.txt). Seen live on
// 2026-12-26: a client that went away between "Move to the test field now" and the end of the dialog left the room
// taken for everybody until the restart of the server. Not in twRO or rAthena (227-csharp-server-prd.md 「刻意不同」).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;
using MapInfo = RoServer.GameApi.MapInfo;

namespace RoServer.Scripting.Tests;

public sealed class RuneRoomNpcTests
{
    private readonly NpcTestApi _t = new();
    private int _inside;

    public RuneRoomNpcTests()
    {
        var text = Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(TestPaths.ImportRoot, "npc", "rune_room_tw.txt"))).Replace("\r\n", "\n");
        var body = text[text.IndexOf("-1,{", StringComparison.Ordinal)..]["-1,".Length..].TrimEnd();
        var events = new FakeEvents();
        var (world, wf) = FakeGroup.Create<IWorldApi>();
        wf.Handlers["GetMap"] = a => ApiResult<MapInfo>.Success(new MapInfo((string)a[1]!, 100, 100, true, _inside, 0));
        _t.Game.Handlers["get_Events"] = _ => events;
        _t.Game.Handlers["get_World"] = _ => world;
        _t.Scheduler.Timed = true;
        _t.Runtime.Register(Entry(1, "tw_rune_room", body));
        _t.Runtime.Register(Entry(2, "taker", "{ end; OnTake: $@job_rune_test1 = 1; $@job_rune_test2 = 1; end; }"));
        _t.Runtime.Register(Entry(3, "#RK Test Hidden Portal 1", "{ end; OnDisable: end; OnEnable: $@opened++; end; }"));
        _t.Runtime.Start();
        _t.Scheduler.Advance(0);
    }

    private static NpcScriptEntry Entry(int n, string name, string body) =>
        new(NpcTestApi.NpcId + n, name, name, ScriptTestEnv.Compile(body, ParseOptions.UseLabelDb));

    [Fact]
    public void ARoomNobodyCameToIsGivenBack()
    {
        _t.Runtime.DoEvent("taker::OnTake");
        _t.Scheduler.Advance(9 * 60_000 + 30_000); // longer than any trial: 14 + 482 s
        Assert.Equal(1, _t.Global("$@job_rune_test1"));
        _t.Scheduler.Advance(60_000);
        Assert.Equal(0, _t.Global("$@job_rune_test1"));
        Assert.Equal(0, _t.Global("$@job_rune_test2"));
        Assert.Equal(1, _t.Global("$@opened"));
        _t.Scheduler.Advance(30 * 60_000); // and nothing more while it is free
        Assert.Equal(1, _t.Global("$@opened"));
    }

    [Fact]
    public void ARoomWithSomebodyInItStaysTaken()
    {
        _t.Runtime.DoEvent("taker::OnTake");
        _inside = 1;
        _t.Scheduler.Advance(30 * 60_000);
        Assert.Equal(1, _t.Global("$@job_rune_test1"));
        _inside = 0;
        _t.Scheduler.Advance(5 * 60_000); // the empty minutes count from when they left
        Assert.Equal(1, _t.Global("$@job_rune_test1"));
    }
}
