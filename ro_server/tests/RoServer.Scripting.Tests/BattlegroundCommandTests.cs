// waitingroom ... warpwaitingpc, waitingroom2bg(_single) and the bg_* commands (Scripting/Commands/*.cs) over fake
// WaitingRoom, Battleground, Npc and World groups. Expected values follow rathena src/map/script.cpp (commit 1c33058).
using System.Text;
using RoServer.GameApi;
using MapInfo = RoServer.GameApi.MapInfo;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Tests;

public sealed class BattlegroundCommandTests
{
    private const int Guide = 110000077;

    private sealed class Env
    {
        public NpcTestApi T { get; } = new();
        public FakeGroup Room { get; }
        public FakeGroup Bg { get; }

        public Env()
        {
            var (room, rf) = FakeGroup.Create<IWaitingRoomApi>();
            var (bg, bf) = FakeGroup.Create<IBattlegroundApi>();
            var (world, wf) = FakeGroup.Create<IWorldApi>();
            (Room, Bg) = (rf, bf);
            T.Game.Handlers["get_WaitingRoom"] = _ => room;
            T.Game.Handlers["get_Battleground"] = _ => bg;
            T.Game.Handlers["get_World"] = _ => world;
            T.Npc.Handlers["Find"] = a => (string)a[1]! == "guide" ? ApiResult<int>.Success(Guide) : (ApiResult<int>)ResultCode.NotFound;
            wf.Handlers["GetMap"] = a => (string)a[1]! == "bat_a01"
                ? ApiResult<MapInfo>.Success(new MapInfo("bat_a01", 400, 400, true, 0, 0))
                : (ApiResult<MapInfo>)ResultCode.NotFound;
            rf.Handlers["Create"] = _ => ApiResult.Success;
            rf.Handlers["Delete"] = _ => ApiResult.Success;
            rf.Handlers["KickAll"] = _ => ApiResult.Success;
            rf.Handlers["SetEvent"] = _ => ApiResult.Success;
            rf.Handlers["Users"] = _ => ApiResult<IReadOnlyList<int>>.Success([2000005, 2000009]);
            rf.Handlers["WarpUsers"] = a => ApiResult<IReadOnlyList<int>>.Success([2000005]);
            rf.Handlers["State"] = _ => ApiResult<WaitingRoomState>.Success(new(2, 5, 0x83, "Arena"u8.ToArray(), [], "guide::OnFull"));
            bf.Handlers["Create"] = a => ApiResult<int>.Success((string)a[1]! == "bat_a01" ? 3 : 0);
            bf.Handlers["Members"] = a => (int)a[1]! == 3 ? ApiResult<IReadOnlyList<int>>.Success([2000005, 2000009]) : (ApiResult<IReadOnlyList<int>>)ResultCode.NotFound;
            bf.Handlers["Join"] = a => ApiResult<bool>.Success(true);
            bf.Handlers["FromWaitingRoom"] = _ => ApiResult<WaitingRoomTeam>.Success(new(4, [2000005, 2000009]));
            bf.Handlers["Info"] = a => (string)a[1]! == "Tierra Gorge"
                ? ApiResult<BattlegroundInfo>.Success(new(1, "Tierra Gorge", 6, 15, 80, 275, ["bat_a01", "bat_a02"], 600))
                : (ApiResult<BattlegroundInfo>)ResultCode.NotFound;
            bf.Handlers["Reserve"] = a => ApiResult<bool>.Success((string)a[1]! == "bat_a01");
            bf.Handlers["AreaUsers"] = _ => ApiResult<int>.Success(7);
            bf.Handlers["SpawnMonster"] = _ => ApiResult<int>.Success(9001);
            foreach (var op in new[] { "SetRespawn", "UpdateScore", "Leave", "Destroy", "SetMonsterTeam", "Warp" }) bf.Handlers[op] = _ => ApiResult.Success;
        }
    }

    private static object?[] Single(FakeGroup f, string method) => Assert.Single(f.Calls, c => c.Method == method).Args;

    [Fact]
    public void WaitingroomDefaultsTheTriggerToTheLimitAndTheLevelsToMaxLevel()
    {
        var e = new Env();
        e.T.Click("""{ waitingroom "Arena", 5; waitingroom "PvP", 10, "test_npc::OnFull", 3, 500, 50; end; OnFull: end; }""");
        var calls = e.Room.Calls.Where(c => c.Method == "Create").Select(c => c.Args).ToList();
        Assert.Equal(2, calls.Count);
        Assert.Equal((NpcTestApi.NpcId, "Arena", 5, "", 5, 0, 1, 275),
            ((int)calls[0][1]!, Encoding.Latin1.GetString((byte[])calls[0][2]!), (int)calls[0][3]!, (string)calls[0][4]!, (int)calls[0][5]!, (int)calls[0][6]!, (int)calls[0][7]!, (int)calls[0][8]!));
        Assert.Equal(("test_npc::OnFull", 3, 500, 50, 275), ((string)calls[1][4]!, (int)calls[1][5]!, (int)calls[1][6]!, (int)calls[1][7]!, (int)calls[1][8]!));
    }

    [Fact]
    public void RoomCommandsTakeTheNpcByName()
    {
        var e = new Env();
        e.T.Click("""{ delwaitingroom "guide"; kickwaitingroomall; disablewaitingroomevent "guide"; enablewaitingroomevent; end; }""");
        Assert.Equal(Guide, (int)Single(e.Room, "Delete")[1]!);
        Assert.Equal(NpcTestApi.NpcId, (int)Single(e.Room, "KickAll")[1]!);
        var ev = e.Room.Calls.Where(c => c.Method == "SetEvent").Select(c => ((int)c.Args[1]!, (bool)c.Args[2]!)).ToList();
        Assert.Equal([(Guide, false), (NpcTestApi.NpcId, true)], ev);
    }

    [Fact]
    public void GetwaitingroomstateAnswersEachType()
    {
        var e = new Env();
        e.T.Click("""
            {
                $@u = getwaitingroomstate(0); $@l = getwaitingroomstate(1); $@t = getwaitingroomstate(2); $@on = getwaitingroomstate(3);
                $@title$ = getwaitingroomstate(4); $@ev$ = getwaitingroomstate(16); $@full = getwaitingroomstate(32); $@trig = getwaitingroomstate(33);
                $@bad = getwaitingroomstate(7); $@none = getwaitingroomstate(0, "nobody");
                end;
            }
            """);
        Assert.Equal((2, 5, 3, 1), (e.T.Global("$@u"), e.T.Global("$@l"), e.T.Global("$@t"), e.T.Global("$@on")));
        Assert.Equal(("Arena", "guide::OnFull"), (e.T.GlobalStr("$@title$"), e.T.GlobalStr("$@ev$")));
        Assert.Equal((0, 0, -1, -1), (e.T.Global("$@full"), e.T.Global("$@trig"), e.T.Global("$@bad"), e.T.Global("$@none")));
    }

    [Fact]
    public void WarpwaitingpcAndWaitingroom2bgFillTheGlobalArrays()
    {
        var e = new Env();
        e.T.Click("""{ warpwaitingpc "bat_a01", 50, 374, 1; $@bg = waitingroom2bg("bat_a01", 50, 374, "test_npc::OnQuit", "", "guide"); end; OnQuit: end; }""");
        Assert.Equal(1, e.T.Global("$@warpwaitingpcnum"));
        Assert.Equal(2000005, e.T.Global("$@warpwaitingpc"));
        var warp = Single(e.Room, "WarpUsers");
        Assert.Equal(("bat_a01", 50, 374, (int?)1), ((string)warp[2]!, (int)warp[3]!, (int)warp[4]!, (int?)warp[5]));
        Assert.Equal(4, e.T.Global("$@bg"));
        Assert.Equal(2, e.T.Global("$@arenamembersnum"));
        Assert.Equal(Guide, (int)Single(e.Bg, "FromWaitingRoom")[1]!);
    }

    [Fact]
    public void BgCommandsReachTheBattlegroundGroup()
    {
        var e = new Env();
        e.T.Click("""
            {
                $@id = bg_create("bat_a01", 50, 374, "test_npc::OnQuit", "test_npc::OnDie");
                $@j = bg_join($@id, "bat_a01", 52, 374);
                $@n = bg_get_data($@id, 1);
                $@n0 = bg_get_data(99, 0);
                $@area = bg_getareausers($@id, "bat_a01", 0, 0, 100, 100);
                $@mob = bg_monster($@id, "bat_a01", 10, 10, "Guardian", 1949, "test_npc::OnDie");
                bg_team_setxy $@id, 60, 60;
                bg_updatescore "bat_a01", 1, 2;
                bg_leave;
                bg_desert;
                bg_destroy $@id;
                end;
            OnQuit:
            OnDie:
                end;
            }
            """);
        Assert.Equal(3, e.T.Global("$@id"));
        Assert.Equal(1, e.T.Global("$@j"));
        Assert.Equal(2, e.T.Global("$@n"));
        Assert.Equal(2, e.T.Global("$@arenamemberscount"));
        Assert.Equal(0, e.T.Global("$@n0"));
        Assert.Equal(7, e.T.Global("$@area"));
        Assert.Equal(9001, e.T.Global("$@mob"));
        var create = Single(e.Bg, "Create");
        Assert.Equal(("test_npc::OnQuit", "test_npc::OnDie"), ((string)create[4]!, (string)create[5]!));
        var join = Single(e.Bg, "Join");
        Assert.Equal((3, NpcTestApi.CharId, "bat_a01", 52, 374), ((int)join[1]!, (int)join[2]!, (string?)join[3], (int)join[4]!, (int)join[5]!));
        var leaves = e.Bg.Calls.Where(c => c.Method == "Leave").Select(c => (bool)c.Args[2]!).ToList();
        Assert.Equal([false, true], leaves);
        Assert.Equal(3, (int)Single(e.Bg, "Destroy")[1]!);
        Assert.Equal((60, 60), ((int)Single(e.Bg, "SetRespawn")[2]!, (int)Single(e.Bg, "SetRespawn")[3]!));
    }

    [Fact]
    public void BgInfoAndReserve()
    {
        var e = new Env();
        e.T.Click("""
            {
                $@id = bg_info("Tierra Gorge", 0); $@min = bg_info("Tierra Gorge", 1); $@max = bg_info("Tierra Gorge", 2);
                $@lv = bg_info("Tierra Gorge", 3); $@des = bg_info("Tierra Gorge", 6);
                $@maps = bg_info("Tierra Gorge", 5);
                $@m0$ = .@bgmaps$[1];
                $@mc = .@bgmapscount;
                bg_reserve "bat_a01"; bg_unbook "prontera";
                end;
            }
            """);
        Assert.Equal((1, 6, 15, 80, 600), (e.T.Global("$@id"), e.T.Global("$@min"), e.T.Global("$@max"), e.T.Global("$@lv"), e.T.Global("$@des")));
        Assert.Equal((2, "bat_a02", 2), (e.T.Global("$@maps"), e.T.GlobalStr("$@m0$"), e.T.Global("$@mc")));
        var res = e.Bg.Calls.Where(c => c.Method == "Reserve").Select(c => ((string)c.Args[1]!, (bool)c.Args[2]!)).ToList();
        Assert.Equal([("bat_a01", true), ("prontera", false)], res);
    }
}
