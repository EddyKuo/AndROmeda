// guardian, guardianinfo, getguildalliance, maprespawnguildid, mapwarp, jobcanentermap, getmonsterinfo and awake
// (Scripting/Commands/*.cs) over fake Castle, Guild, Movement, World, Monster and Unit groups. Expected values follow
// rathena src/map/script.cpp (commit 1c33058).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using MapInfo = RoServer.GameApi.MapInfo;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Tests;

public sealed class WoeCommandTests
{
    private sealed class Env
    {
        public NpcTestApi T { get; } = new();
        public FakeGroup Castle { get; }
        public FakeGroup Guild { get; }
        public FakeGroup World { get; }
        public FakeGroup Monster { get; }

        public Env()
        {
            var (castle, cf) = FakeGroup.Create<ICastleApi>();
            var (guild, gf) = FakeGroup.Create<IGuildApi>();
            var (world, wf) = FakeGroup.Create<IWorldApi>();
            var (monster, mf) = FakeGroup.Create<IMonsterApi>();
            var (unit, uf) = FakeGroup.Create<IUnitApi>();
            (Castle, Guild, World, Monster) = (cf, gf, wf, mf);
            T.Game.Handlers["get_Castle"] = _ => castle;
            T.Game.Handlers["get_Guild"] = _ => guild;
            T.Game.Handlers["get_World"] = _ => world;
            T.Game.Handlers["get_Monster"] = _ => monster;
            T.Game.Handlers["get_Unit"] = _ => unit;
            uf.Handlers["GroupLevel"] = _ => ApiResult<int>.Success(3);
            cf.Handlers["SpawnGuardian"] = a => (string)a[1]! == "prtg_cas01" ? ApiResult<int>.Success(4242) : (ApiResult<int>)ResultCode.NotFound;
            cf.Handlers["GuardianInfo"] = a => (string)a[1]! == "prtg_cas01" && (int)a[2]! == 0
                ? ApiResult<int>.Success((int)a[3]! == 0 ? 1 : 30000)
                : (ApiResult<int>)ResultCode.NotFound;
            cf.Handlers["RespawnGuild"] = _ => ApiResult.Success;
            gf.Handlers["Alliance"] = a => ApiResult<int>.Success((int)a[1]! switch { 1 => (int)a[2]! == 2 ? 1 : (int)a[2]! == 9 ? -1 : 0, _ => -2 });
            wf.Handlers["GetMap"] = a => (string)a[1]! == "prtg_cas01"
                ? ApiResult<MapInfo>.Success(new MapInfo("prtg_cas01", 200, 200, true, 0, 0))
                : (ApiResult<MapInfo>)ResultCode.NotFound;
            wf.Handlers["JobCanEnterMap"] = a => ApiResult<bool>.Success((int)a[2]! != 4001 || (int)a[3]! > 0);
            mf.Handlers["Template"] = a =>
            {
                var id = (int)a[1]!;
                var name = a.Length > 2 ? a[2] as string : null;
                if (id == 1002 || string.Equals(name, "PORING", StringComparison.OrdinalIgnoreCase))
                    return ApiResult<MonsterTemplate>.Success(new MonsterTemplate(1002, "Poring", 1, 60, 0, 150, 40, 8, 1, 2, 5, 0, 0,
                        6, 1, 1, 0, 6, 5, 400, 1, 10, 12, 1, 3, 21, 1, 0x3081, 0));
                return (ApiResult<MonsterTemplate>)ResultCode.NotFound;
            };
            T.Movement.Handlers["MapWarp"] = _ => ApiResult<int>.Success(1);
        }
    }

    private static object?[] Single(FakeGroup f, string method) => Assert.Single(f.Calls, c => c.Method == method).Args;

    [Fact]
    public void GuardianReadsTheEventOrTheIndexFromTheSeventhArgument()
    {
        var e = new Env();
        e.T.Click("""
            {
                $@a = guardian("prtg_cas01", 10, 20, "Guard", 1287, "test_npc::OnDead");
                end;
            OnDead:
                end;
            }
            """);
        Assert.Equal(4242, e.T.Global("$@a"));
        var args = Single(e.Castle, "SpawnGuardian");
        Assert.Equal(("prtg_cas01", 10, 20, "Guard", 1287, "test_npc::OnDead", (int?)null),
            ((string)args[1]!, (int)args[2]!, (int)args[3]!, (string)args[4]!, (int)args[5]!, (string)args[6]!, (int?)args[7]));

        var f = new Env();
        f.T.Click("""{ $@b = guardian("prtg_cas01", 10, 20, "Guard", 1287, 3); $@c = guardian("prtg_cas01", 1, 2, "G", 1287, "", 5); $@d = guardian("nomap", 1, 2, "G", 1287); end; }""");
        Assert.Equal(4242, f.T.Global("$@b"));
        Assert.Equal(0, f.T.Global("$@d")); // mob_spawn_guardian: map not found -> 0
        var calls = f.Castle.Calls.Where(c => c.Method == "SpawnGuardian").ToList();
        Assert.Equal(3, (int?)calls[0].Args[7]);
        Assert.Equal("", (string)calls[0].Args[6]!);
        Assert.Equal(5, (int?)calls[1].Args[7]);
    }

    [Fact]
    public void GuardianinfoGivesMinusOneForUnknownGuardians()
    {
        var e = new Env();
        e.T.Click("""{ $@v = guardianinfo("prtg_cas01", 0, 0); $@hp = guardianinfo("prtg_cas01", 0, 1); $@none = guardianinfo("prtg_cas01", 3, 0); end; }""");
        Assert.Equal((1L, 30000L, -1L), (e.T.Global("$@v"), e.T.Global("$@hp"), e.T.Global("$@none")));
    }

    [Fact]
    public void GetguildallianceFailsForUnknownGuilds()
    {
        var e = new Env();
        e.T.Click("""{ $@ally = getguildalliance(1, 2); $@none = getguildalliance(1, 3); end; }""");
        Assert.Equal((1L, 0L), (e.T.Global("$@ally"), e.T.Global("$@none")));
        Assert.Empty(e.T.Errors);

        var f = new Env();
        f.T.Click("""{ $@x = getguildalliance(1, 9); $@after = 1; end; }""");
        Assert.Equal((-1L, 1L), (f.T.Global("$@x"), f.T.Global("$@after"))); // SCRIPT_CMD_FAILURE: reported, the script goes on
        Assert.Contains(f.T.Errors, m => m.Contains("non-existent GuildID2 '9'"));
    }

    [Fact]
    public void MaprespawnguildidAndMapwarpPassTheirArguments()
    {
        var e = new Env();
        e.T.Click("""{ maprespawnguildid "prtg_cas01", 7, 6; mapwarp "prtg_cas01", "prontera", 150, 160, 1, 7; mapwarp "a", "b", 1, 2; end; }""");
        var r = Single(e.Castle, "RespawnGuild");
        Assert.Equal(("prtg_cas01", 7, 6), ((string)r[1]!, (int)r[2]!, (int)r[3]!));
        var w = e.T.Movement.Calls.Where(c => c.Method == "MapWarp").Select(c => c.Args).ToList();
        Assert.Equal(("prtg_cas01", "prontera", 150, 160, 1, 7), ((string)w[0][1]!, (string)w[0][2]!, (int)w[0][3]!, (int)w[0][4]!, (int)w[0][5]!, (int)w[0][6]!));
        Assert.Equal((0, 0), ((int)w[1][5]!, (int)w[1][6]!)); // no type: everyone
    }

    [Fact]
    public void JobcanentermapUsesTheAttachedPlayerOrTheGivenJob()
    {
        var e = new Env();
        e.T.Click("""{ $@me = jobcanentermap("prtg_cas01"); $@job = jobcanentermap("prtg_cas01", 4001); end; }""");
        Assert.Equal((1L, 0L), (e.T.Global("$@me"), e.T.Global("$@job")));
        var calls = e.World.Calls.Where(c => c.Method == "JobCanEnterMap").Select(c => c.Args).ToList();
        Assert.Equal((0, 3), ((int)calls[0][2]!, (int)calls[0][3]!)); // Info() class 0, pc_get_group_level
        Assert.Equal((4001, 0), ((int)calls[1][2]!, (int)calls[1][3]!));

        var f = new Env();
        f.T.Click("""{ $@x = jobcanentermap("nowhere"); $@after = 1; end; }""");
        Assert.Equal((0L, 1L), (f.T.Global("$@x"), f.T.Global("$@after"))); // failure is reported only
        Assert.Contains(f.T.Errors, m => m.Contains("Map 'nowhere' is not found"));
    }

    [Fact]
    public void GetmonsterinfoReadsTheMobDatabase()
    {
        var e = new Env();
        e.T.Click("""
            {
                $@name$ = getmonsterinfo(1002, MOB_NAME);
                $@lv = getmonsterinfo("poring", MOB_LV);
                $@hp = getmonsterinfo(1002, MOB_MAXHP);
                $@mode = getmonsterinfo(1002, MOB_MODE);
                $@id = getmonsterinfo("PORING", MOB_ID);
                $@miss$ = getmonsterinfo(9999, MOB_NAME);
                $@missn = getmonsterinfo("NOPE", MOB_LV);
                $@wrap = getmonsterinfo(66538, MOB_ID);
                end;
            }
            """);
        Assert.Equal("Poring", e.T.GlobalStr("$@name$"));
        Assert.Equal((1L, 60L, 0x3081L, 1002L), (e.T.Global("$@lv"), e.T.Global("$@hp"), e.T.Global("$@mode"), e.T.Global("$@id")));
        Assert.Equal("null", e.T.GlobalStr("$@miss$"));
        Assert.Equal(-1, e.T.Global("$@missn"));
        Assert.Equal(1002, e.T.Global("$@wrap")); // uint16: 66538 & 0xFFFF = 1002

        var f = new Env();
        f.T.Click("""{ $@x = getmonsterinfo(1002, 99); $@after = 1; end; }""");
        Assert.Equal(0, f.T.Global("$@after")); // invalid type ends the script
        Assert.Contains(f.T.Errors, m => m.Contains("Invalid getmonsterinfo type '99'"));
    }

    [Fact]
    public void AwakeEndsTheSleepOfTheNpcsScripts()
    {
        var t = new NpcTestApi();
        t.Game.Handlers["get_Events"] = _ => new FakeEvents();
        t.Scheduler.Timed = true;
        t.Runtime.Register(new NpcScriptEntry(NpcTestApi.NpcId + 1, "sleeper", "sleeper",
            ScriptTestEnv.Compile("""{ end; OnInit: set $@s, 1; sleep 10000; set $@s, $@s + 1; end; }""", ParseOptions.UseLabelDb)));
        t.Runtime.Start();
        t.Scheduler.Advance(0);
        Assert.Equal(1, t.Global("$@s"));
        t.Click("""{ awake "sleeper"; end; }""");
        t.Scheduler.Advance(0);
        Assert.Equal(2, t.Global("$@s"));
        t.Scheduler.Advance(10000); // the old timer was deleted: no second run
        Assert.Equal(2, t.Global("$@s"));

        t.Click("""{ awake "nobody"; set $@after, 1; end; }""");
        Assert.Equal(1, t.Global("$@after")); // failure is reported only
        Assert.Contains(t.Errors, m => m.Contains("buildin_awake: NPC \"nobody\" not found"));
    }
}
