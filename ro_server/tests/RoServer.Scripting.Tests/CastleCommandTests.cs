// Castle, WoE and guild storage script commands (Getcastledata.cs, Setcastledata.cs, Getcastlename.cs,
// Flagemblem.cs, Agitstart*.cs, Agitend*.cs, Agitcheck*.cs, Gvgon*.cs, Gvgoff*.cs, Getgdskilllv.cs,
// Guild_has_permission.cs, Guildopenstorage.cs, Guildopenstorage_log.cs) over fake Castle, Guild and World groups.
using RoServer.GameApi;

namespace RoServer.Scripting.Tests;

public sealed class CastleCommandTests
{
    private sealed class Env
    {
        public NpcTestApi T { get; } = new();
        public FakeGroup Castle { get; }
        public FakeGroup Guild { get; }
        public Dictionary<(string Map, int Index), int> Data { get; } = new() { [("prtg_cas01", 1)] = 7 };
        public Dictionary<(string Map, int Flag), int> Flags { get; } = new();
        public bool[] Agit { get; } = new bool[4];

        public Env()
        {
            var (castle, cf) = FakeGroup.Create<ICastleApi>();
            var (guild, gf) = FakeGroup.Create<IGuildApi>();
            var (world, wf) = FakeGroup.Create<IWorldApi>();
            Castle = cf;
            Guild = gf;
            T.Game.Handlers["get_Castle"] = _ => castle;
            T.Game.Handlers["get_Guild"] = _ => guild;
            T.Game.Handlers["get_World"] = _ => world;
            cf.Handlers["GetData"] = a =>
            {
                if ((string)a[1]! != "prtg_cas01") return (ApiResult<int>)ResultCode.NotFound;
                var i = (int)a[2]!;
                return i is < 1 or >= 18 ? ResultCode.InvalidArgument : ApiResult<int>.Success(Data.GetValueOrDefault(("prtg_cas01", i)));
            };
            cf.Handlers["SetData"] = a =>
            {
                if ((string)a[1]! != "prtg_cas01") return (ApiResult)ResultCode.NotFound;
                var i = (int)a[2]!;
                if (i is < 1 or >= 18) return ResultCode.InvalidArgument;
                Data[("prtg_cas01", i)] = (int)a[3]!;
                return ApiResult.Success;
            };
            cf.Handlers["Name"] = a => ApiResult<string>.Success((string)a[1]! == "prtg_cas01" ? "Kriemhild" : "");
            cf.Handlers["AgitStart"] = a => { var e = (int)a[1]!; var was = Agit[e]; Agit[e] = true; return ApiResult<bool>.Success(!was); };
            cf.Handlers["AgitEnd"] = a => { var e = (int)a[1]!; var was = Agit[e]; Agit[e] = false; return ApiResult<bool>.Success(was); };
            cf.Handlers["AgitActive"] = a => ApiResult<bool>.Success(Agit[(int)a[1]!]);
            cf.Handlers["FlagEmblem"] = _ => ApiResult.Success;
            wf.Handlers["GetMap"] = a => (string)a[1]! == "prtg_cas01"
                ? ApiResult<MapInfo>.Success(new MapInfo("prtg_cas01", 200, 200, true, 0, 0))
                : (ApiResult<MapInfo>)ResultCode.NotFound;
            wf.Handlers["SetMapFlag"] = a => { Flags[((string)a[1]!, (int)a[2]!)] = (int)a[3]!; return ApiResult.Success; };
            wf.Handlers["GetMapFlag"] = a => ApiResult<int>.Success(Flags.GetValueOrDefault(((string)a[1]!, (int)a[2]!)));
            gf.Handlers["SkillLevel"] = a => (int)a[1]! == 7 ? ApiResult<int>.Success((int)a[2]! == 10016 ? 3 : 0) : (ApiResult<int>)ResultCode.NotFound;
            gf.Handlers["HasPermission"] = a => ApiResult<bool>.Success(((int)a[1]! & 0x100) != 0);
            gf.Handlers["OpenStorage"] = _ => ApiResult<int>.Success(5);
            gf.Handlers["StorageLog"] = _ => ApiResult<int>.Success(2);
        }
    }

    [Fact]
    public void CastleDataReadsAndWrites()
    {
        var e = new Env();
        e.T.Click("""
            {
                $@owner = getcastledata("prtg_cas01", 1);
                setcastledata "prtg_cas01", 2, 55;
                $@eco = getcastledata("prtg_cas01.gat", 2);
                $@name$ = getcastlename("prtg_cas01");
                $@none$ = getcastlename("prontera");
                end;
            }
            """);
        Assert.Equal(7, e.T.Global("$@owner"));
        Assert.Equal(55, e.Data[("prtg_cas01", 2)]);
        Assert.Equal("Kriemhild", e.T.GlobalStr("$@name$"));
        Assert.Equal("", e.T.GlobalStr("$@none$"));
        Assert.Equal("prtg_cas01", (string)e.Castle.Calls.Where(c => c.Method == "GetData").Last().Args[1]!); // mapindex_getmapname drops ".gat"
    }

    [Fact]
    public void AnIndexOutOfRangeGivesZeroAndAWarning()
    {
        var e = new Env();
        e.T.Click("""{ $@x = 5; $@x = getcastledata("prtg_cas01", 30); $@a = 2; end; }""");
        // SCRIPT_CMD_FAILURE: run_func reports it and the script goes on (script.cpp:4134-4138)
        Assert.Equal((0, 2), (e.T.Global("$@x"), e.T.Global("$@a")));
    }

    [Fact]
    public void AgitSwitchesAndChecks()
    {
        var e = new Env();
        e.T.Click("""
            {
                $@before = agitcheck();
                agitstart;
                agitstart2;
                $@fe = agitcheck();
                $@se = agitcheck2();
                $@te = agitcheck3();
                agitend;
                $@after = agitcheck();
                end;
            }
            """);
        Assert.Equal((0, 1, 1, 0, 0), (e.T.Global("$@before"), e.T.Global("$@fe"), e.T.Global("$@se"), e.T.Global("$@te"), e.T.Global("$@after")));
        Assert.Equal([1, 2], e.Castle.Calls.Where(c => c.Method == "AgitStart").Select(c => (int)c.Args[1]!));
    }

    [Fact]
    public void GvgSwitchesSetTheMapflag()
    {
        var e = new Env();
        e.T.Click("""{ gvgon "prtg_cas01"; gvgon3 "prtg_cas01"; end; }""");
        Assert.Equal(1, e.Flags[("prtg_cas01", 9)]);   // MF_GVG
        Assert.Equal(1, e.Flags[("prtg_cas01", 63)]);  // MF_GVG_TE
        e.T.Click("""{ gvgoff "prtg_cas01"; end; }""");
        Assert.Equal(0, e.Flags[("prtg_cas01", 9)]);
    }

    [Fact]
    public void FlagemblemSetsTheRunningNpc()
    {
        var e = new Env();
        e.T.Click("""{ flagemblem 7; flagemblem -1; end; }""");
        var call = Assert.Single(e.Castle.Calls, c => c.Method == "FlagEmblem");
        Assert.Equal((NpcTestApi.NpcId, 7), ((int)call.Args[1]!, (int)call.Args[2]!)); // a negative id does nothing
    }

    [Fact]
    public void GuildSkillLevelPermissionAndStorage()
    {
        var e = new Env();
        e.T.Click("""
            {
                $@lv = getgdskilllv(7, "GD_GUILD_STORAGE");
                $@lv2 = getgdskilllv(7, 10016);
                $@none = getgdskilllv(8, 10016);
                $@perm = guild_has_permission(GUILD_PERM_STORAGE);
                $@inv = guild_has_permission(GUILD_PERM_INVITE);
                $@open = guildopenstorage();
                $@log = guildopenstorage_log();
                end;
            }
            """);
        Assert.Equal((3, 3, -1), (e.T.Global("$@lv"), e.T.Global("$@lv2"), e.T.Global("$@none")));
        Assert.Equal((1, 0), (e.T.Global("$@perm"), e.T.Global("$@inv")));
        Assert.Equal((5, 2), (e.T.Global("$@open"), e.T.Global("$@log")));
        Assert.Equal(NpcTestApi.CharId, ((CallContext)e.Guild.Calls.First(c => c.Method == "OpenStorage").Args[0]!).Subject);
    }
}
