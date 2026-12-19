using RoServer.GameApi;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Tests;

/// <summary>The S3 command batch (M3-7) over NpcRuntime with a fake Game API: one test or more per command.</summary>
public sealed class EventCommandTests
{
    private sealed class World
    {
        public readonly NpcTestApi T = new();
        public readonly FakeGroup Monster, Map, Broadcast;
        public readonly Dictionary<(string, int), int> Flags = [];
        public readonly List<int> SkillDamageTypes = [];
        public readonly List<MonsterSpawn> Spawned = [];
        public readonly List<(string Map, string? Event, bool Run)> Killed = [];
        public readonly List<(BroadcastMessage M, string Where)> Said = [];

        public World()
        {
            var (monster, mf) = FakeGroup.Create<IMonsterApi>();
            var (world, wf) = FakeGroup.Create<IWorldApi>();
            var (bc, bf) = FakeGroup.Create<IBroadcastApi>();
            (Monster, Map, Broadcast) = (mf, wf, bf);
            T.Game.Handlers["get_Monster"] = _ => monster;
            T.Game.Handlers["get_World"] = _ => world;
            T.Game.Handlers["get_Broadcast"] = _ => bc;
            mf.Handlers["Find"] = a => (string)a[1]! is "1002" or "PORING" ? ApiResult<int>.Success(1002) : (ApiResult<int>)ResultCode.NotFound;
            mf.Handlers["Spawn"] = a =>
            {
                var s = (MonsterSpawn)a[1]!;
                Spawned.Add(s);
                return ApiResult<IReadOnlyList<int>>.Success([.. Enumerable.Range(0, s.Amount).Select(i => 120000000 + Spawned.Count * 10 + i)]);
            };
            mf.Handlers["KillScripted"] = a => { Killed.Add(((string)a[1]!, (string?)a[2], (bool)a[3]!)); return ApiResult<int>.Success(2); };
            mf.Handlers["KillEverything"] = a => { Killed.Add(((string)a[1]!, "*", (bool)a[2]!)); return ApiResult<int>.Success(5); };
            mf.Handlers["CountByEvent"] = a => ApiResult<int>.Success((string)a[2]! == "test_npc::OnDead" ? 4 : 0);
            wf.Handlers["GetMap"] = a => (string)a[1]! == "prontera"
                ? ApiResult<MapInfo>.Success(new MapInfo("prontera", 312, 392, true, 7, 30))
                : (ApiResult<MapInfo>)ResultCode.NotFound;
            wf.Handlers["UsersInArea"] = a => ApiResult<int>.Success((int)a[2]! + (int)a[3]!);
            wf.Handlers["SetMapFlag"] = a => { Flags[((string)a[1]!, (int)a[2]!)] = (int)a[3]!; return ApiResult.Success; };
            wf.Handlers["GetMapFlag"] = a => ApiResult<int>.Success(Flags.GetValueOrDefault(((string)a[1]!, (int)a[2]!)));
            wf.Handlers["GetSkillDamageMapFlag"] = a => { SkillDamageTypes.Add((int)a[2]!); return ApiResult<int>.Success(70 + (int)a[2]!); };
            bf.Handlers["Announce"] = a => { Said.Add(((BroadcastMessage)a[1]!, ((BroadcastTarget)a[2]!).ToString())); return ApiResult.Success; };
            bf.Handlers["MapAnnounce"] = a => { Said.Add(((BroadcastMessage)a[2]!, "map " + a[1])); return ApiResult.Success; };
            bf.Handlers["AreaAnnounce"] = a => { Said.Add(((BroadcastMessage)a[6]!, $"area {a[1]} {a[2]},{a[3]}-{a[4]},{a[5]}")); return ApiResult.Success; };
            T.Npc.Handlers["Get"] = a => (int)a[1]! == NpcTestApi.NpcId
                ? ApiResult<NpcInfo>.Success(new NpcInfo(NpcTestApi.NpcId, TextBytes.From("Guide#pront"), "test_npc", "prontera", 150, 170, 4, 105, true, false, false))
                : (ApiResult<NpcInfo>)ResultCode.NotFound;
            T.Npc.Handlers["Find"] = a => (string)a[1]! == "test_npc" ? ApiResult<int>.Success(NpcTestApi.NpcId) : (ApiResult<int>)ResultCode.NotFound;
            T.Npc.Handlers["SetView"] = _ => ApiResult.Success;
            T.Npc.Handlers["Effect"] = _ => ApiResult.Success;
        }

        public void Run(string body)
        {
            T.Click(body);
            T.Scheduler.RunAll();
        }
    }

    [Fact]
    public void MonsterSpawnsWithItsEventAndRecordsTheIds()
    {
        var w = new World();
        w.Run("""{ monster "prontera",150,150,"--ja--",1002,3,"test_npc::OnDead"; set $@n, getarraysize($@mobid); set $@first, $@mobid[0]; end; }""");
        var s = Assert.Single(w.Spawned);
        Assert.Equal(("prontera", 150, 150, 3, "test_npc::OnDead"), (s.Map, s.X, s.Y, s.Amount, s.Event));
        Assert.Null(s.Name); // "--ja--": the monster's own name
        Assert.Equal(3, w.T.Global("$@n"));
        Assert.Equal(120000010, w.T.Global("$@first"));
    }

    [Fact]
    public void MonsterWithAnUnknownMobDoesNotSpawn()
    {
        var w = new World();
        w.Run("""{ monster "prontera",150,150,"x",4242,1; set $@after, 1; end; }""");
        Assert.Empty(w.Spawned);
        Assert.Equal(1, w.T.Global("$@after"));
    }

    [Fact]
    public void AreamonsterSpawnsInTheRectangle()
    {
        var w = new World();
        w.Run("""{ areamonster "prontera",100,110,120,130,"Pori",1002,2; end; }""");
        var s = Assert.Single(w.Spawned);
        Assert.Equal((100, 110, 120, 130, 2, "Pori"), (s.X, s.Y, s.X1, s.Y1, s.Amount, s.Name));
    }

    [Fact]
    public void KillmonsterAndKillmonsterall()
    {
        var w = new World();
        w.Run("""{ killmonster "prontera","test_npc::OnDead"; killmonster "prontera","All"; killmonsterall "prontera"; killmonsterall "prontera",1; end; }""");
        Assert.Equal(("prontera", "test_npc::OnDead", false), w.Killed[0]);
        Assert.Equal(("prontera", (string?)null, false), w.Killed[1]);
        Assert.Equal(("prontera", "*", false), w.Killed[2]);
        Assert.Equal(("prontera", "*", true), w.Killed[3]);
    }

    [Fact]
    public void MobcountCountsTheEventsMonsters()
    {
        var w = new World();
        w.Run("""{ set $@m, mobcount("prontera","test_npc::OnDead"); set $@none, mobcount("prontera","x::y"); end; }""");
        Assert.Equal(4, w.T.Global("$@m"));
        Assert.Equal(0, w.T.Global("$@none"));
    }

    [Fact]
    public void MobcountWaitsForAnotherMapWithoutAPlayer()
    {
        // PRD §5.12: the count comes from the map's own queue; the event (no player) waits instead of blocking its actor
        var w = new World();
        var answer = new TaskCompletionSource<ApiResult<int>>();
        w.Monster.Handlers["CountByEventAsync"] = _ => new ValueTask<ApiResult<int>>(answer.Task);
        var code = ScriptTestEnv.Compile("""{ end; OnWait: set $@before, 1; set $@m, mobcount("prontera","all"); set $@after, $@m + 1; end; }""", Rathena.ParseOptions.UseLabelDb);
        w.T.Runtime.Register(new NpcScriptEntry(NpcTestApi.NpcId, "test_npc", "test_npc", code));
        Assert.Equal(1, w.T.Runtime.DoEvent("test_npc::OnWait"));
        w.T.Scheduler.RunAll();
        Assert.Equal((1L, 0L), (w.T.Global("$@before"), w.T.Global("$@after")));
        answer.SetResult(ApiResult<int>.Success(6));
        w.T.Scheduler.RunAll();
        Assert.Equal((6L, 7L), (w.T.Global("$@m"), w.T.Global("$@after")));
    }

    [Fact]
    public void GetmapusersAndGetareausers()
    {
        var w = new World();
        w.Run("""{ set $@u, getmapusers("prontera"); set $@bad, getmapusers("nomap"); set $@a, getareausers("prontera",10,20,30,40); end; }""");
        Assert.Equal(7, w.T.Global("$@u"));
        Assert.Equal(-1, w.T.Global("$@bad"));
        Assert.Equal(30, w.T.Global("$@a")); // the fake answers x0 + y0
    }

    [Fact]
    public void AnnounceFlagsPickTheTargetAndColour()
    {
        var w = new World();
        w.Run("""{ announce "all",0; announce "blue",bc_blue|bc_map; announce "me",bc_self,"0xFF0000"; mapannounce "prontera","m",0; areaannounce "prontera",1,2,3,4,"a",0; end; }""");
        Assert.Equal(("all", "All"), (w.Said[0].M.Text.ToString(), w.Said[0].Where));
        Assert.Equal("Map", w.Said[1].Where);
        Assert.Equal(0x10, w.Said[1].M.Type & 0x10);
        Assert.Equal("Self", w.Said[2].Where);
        Assert.Equal(0xFF0000L, w.Said[2].M.FontColor);
        Assert.Equal("map prontera", w.Said[3].Where);
        Assert.Equal("area prontera 1,2-3,4", w.Said[4].Where);
    }

    [Fact]
    public void SetmapflagGetmapflagRemovemapflag()
    {
        var w = new World();
        w.Run("""{ setmapflag "prontera",mf_loadevent; set $@on, getmapflag("prontera",mf_loadevent); removemapflag "prontera",mf_loadevent; set $@off, getmapflag("prontera",mf_loadevent); end; }""");
        Assert.Equal(1, w.T.Global("$@on"));
        Assert.Equal(0, w.T.Global("$@off"));
    }

    [Fact]
    public void GuildlockIsMapflag45()
    {
        // MF_GUILDLOCK (map.hpp:662, script_constants.hpp:503): the flag guild_invite / guild_leave / guild_expulsion /
        // guild_break and the guild packets read (Core MapFlags.GuildLock); the npc/mapflag lines take the same constant.
        var w = new World();
        w.Run("""{ setmapflag "prontera",mf_guildlock; set $@on, getmapflag("prontera",mf_guildlock); end; }""");
        Assert.Equal(1, w.Flags[("prontera", 45)]); // e_mapflag MF_GUILDLOCK = Core World/MapFlags.GuildLock
        Assert.Equal(1, w.T.Global("$@on"));
    }

    [Fact]
    public void NocommandWithoutALevelOrWithZeroBlocksEveryone()
    {
        // map_setmapflag_sub MF_NOCOMMAND (map.cpp:4891-4897): flag_val 0 or less is 100
        var w = new World();
        w.Run("""{ setmapflag "prontera",mf_nocommand; set $@a, getmapflag("prontera",mf_nocommand); setmapflag "prontera",mf_nocommand,20; set $@b, getmapflag("prontera",mf_nocommand); setmapflag "prontera",mf_nocommand,-5; set $@c, getmapflag("prontera",mf_nocommand); end; }""");
        Assert.Equal((100L, 20L, 100L), (w.T.Global("$@a"), w.T.Global("$@b"), w.T.Global("$@c")));
    }

    [Fact]
    public void SkillDamageMapflagNeedsItsDataAndIsNeverSetByScript()
    {
        // setmapflag MF_SKILL_DAMAGE (script.cpp:13641-13648): without value and type the command fails; with them
        // map_setmapflag_sub refuses for the missing caster type (map.cpp:4969-4973), so nothing is stored.
        // getmapflag MF_SKILL_DAMAGE passes the type, SKILLDMG_MAX (4) when left out (script.cpp:13607-13610).
        var w = new World();
        w.Run("""{ setmapflag "prontera",mf_skill_damage,50,0; set $@a, getmapflag("prontera",mf_skill_damage,0); set $@b, getmapflag("prontera",mf_skill_damage); set $@c, 1; end; }""");
        Assert.Empty(w.Flags);
        Assert.Equal([0, 4], w.SkillDamageTypes);
        Assert.Equal((70, 74, 1), (w.T.Global("$@a"), w.T.Global("$@b"), w.T.Global("$@c")));
        var w2 = new World();
        w2.Run("""{ setmapflag "prontera",mf_skill_damage,50; set $@c, 1; end; }""");
        Assert.Equal(1, w2.T.Global("$@c")); // SCRIPT_CMD_FAILURE is only reported (run_func, script.cpp:4134-4137)
        Assert.Empty(w2.Flags);
    }

    [Fact]
    public void StrnpcinfoSplitsTheName()
    {
        var w = new World();
        w.Run("""{ set $@n0$, strnpcinfo(0); set $@n1$, strnpcinfo(1); set $@n2$, strnpcinfo(2); set $@n3$, strnpcinfo(3); set $@n4$, strnpcinfo(4); end; }""");
        Assert.Equal("Guide#pront", w.T.GlobalStr("$@n0$"));
        Assert.Equal("Guide", w.T.GlobalStr("$@n1$"));
        Assert.Equal("pront", w.T.GlobalStr("$@n2$"));
        Assert.Equal("test_npc", w.T.GlobalStr("$@n3$"));
        Assert.Equal("prontera", w.T.GlobalStr("$@n4$"));
    }

    [Fact]
    public void GetnpcidAndGetcharid()
    {
        var w = new World();
        w.Run("""{ set $@self, getnpcid(0); set $@byname, getnpcid(0,"test_npc"); set $@cid, getcharid(0); set $@aid, getcharid(3); set $@name$, strcharinfo(0); end; }""");
        Assert.Equal(NpcTestApi.NpcId, w.T.Global("$@self"));
        Assert.Equal(NpcTestApi.NpcId, w.T.Global("$@byname"));
        Assert.Equal(NpcTestApi.CharId, w.T.Global("$@cid"));
        Assert.Equal(NpcTestApi.AccountId, w.T.Global("$@aid"));
    }

    [Fact]
    public void GetmapxyOfThePlayerAndTheNpc()
    {
        var w = new World();
        w.Run("""{ getmapxy(.@m$,.@x,.@y); set $@pm$, .@m$; set $@px, .@x; getmapxy(.@m$,.@x,.@y,BL_NPC); set $@nx, .@x; set $@ny, .@y; end; }""");
        Assert.Equal("prontera", w.T.GlobalStr("$@pm$"));
        Assert.Equal(150, w.T.Global("$@px"));
        Assert.Equal((150, 170), ((int)w.T.Global("$@nx"), (int)w.T.Global("$@ny")));
    }

    [Fact]
    public void IsloggedinPlayerattachedDetachridAttachrid()
    {
        var w = new World();
        w.Run($$"""
            {
                set $@in, isloggedin({{NpcTestApi.AccountId}});
                set $@out, isloggedin(1);
                set $@att, playerattached();
                detachrid;
                set $@det, playerattached();
                set $@re, attachrid({{NpcTestApi.AccountId}});
                set $@att2, playerattached();
                end;
            }
            """);
        Assert.Equal(1, w.T.Global("$@in"));
        Assert.Equal(0, w.T.Global("$@out"));
        Assert.Equal(NpcTestApi.AccountId, w.T.Global("$@att"));
        Assert.Equal(0, w.T.Global("$@det"));
        Assert.Equal(1, w.T.Global("$@re"));
        Assert.Equal(NpcTestApi.AccountId, w.T.Global("$@att2"));
    }

    [Fact]
    public void GettimeAndGettimestrUseTheLocalClock()
    {
        var w = new World();
        w.T.Runtime.LocalNow = () => new DateTime(2026, 12, 11, 13, 5, 30);
        w.Run("""{ set $@h, gettime(DT_HOUR); set $@m, gettime(DT_MINUTE); set $@d, gettime(DT_DAYOFWEEK); set $@y, gettime(DT_YEAR); set $@s$, gettimestr("%Y-%m-%d %H:%M:%S",21); end; }""");
        Assert.Equal(13, w.T.Global("$@h"));
        Assert.Equal(5, w.T.Global("$@m"));
        Assert.Equal(5, w.T.Global("$@d")); // FRIDAY
        Assert.Equal(2026, w.T.Global("$@y"));
        Assert.Equal("2026-12-11 13:05:30", w.T.GlobalStr("$@s$"));
    }

    [Fact]
    public void EnablenpcFamilyCallsSetView()
    {
        var w = new World();
        w.Run("""{ disablenpc "test_npc"; enablenpc "test_npc"; hideonnpc "test_npc"; hideoffnpc "test_npc"; cloakonnpc "test_npc"; cloakoffnpc "test_npc"; end; }""");
        var views = w.T.Npc.Calls.Where(c => c.Method == "SetView").Select(c => (NpcView)c.Args[2]!).ToList();
        Assert.Equal([NpcView.Disable, NpcView.Enable, NpcView.HideOn, NpcView.HideOff, NpcView.CloakOn, NpcView.CloakOff], views);
    }

    [Fact]
    public void SpecialeffectAndSpecialeffect2()
    {
        var w = new World();
        w.Run("""{ specialeffect EF_HEAL; specialeffect2 EF_HEAL2,SELF; end; }""");
        var fx = w.T.Npc.Calls.Where(c => c.Method == "Effect").ToList();
        Assert.Equal(2, fx.Count);
        Assert.Equal(NpcTestApi.NpcId, (int)fx[0].Args[1]!);
        Assert.Equal(NpcTestApi.AccountId, (int)fx[1].Args[1]!); // sd->id: the account id
    }

    [Fact]
    public void MinMaxReadArraysAndUseInt64Limits()
    {
        var w = new World();
        w.Run("""{ setarray .@a, 5, -3, 9; set $@min, min(.@a, 4); set $@max, max(1, .@a[1]); set $@one, min(7); end; }""");
        Assert.Equal(-3, w.T.Global("$@min"));
        Assert.Equal(9, w.T.Global("$@max")); // from index 1 to the end
        Assert.Equal(7, w.T.Global("$@one"));
    }

    [Fact]
    public void ReadparamWithoutAPlayerEndsTheScript()
    {
        var w = new World();
        w.Run("""{ detachrid; set $@before, 1; set $@r, readparam(BaseLevel); set $@after, 1; end; }""");
        Assert.Equal(1, w.T.Global("$@before"));
        Assert.Equal(0, w.T.Global("$@after"));
    }

    [Fact]
    public void GetitemGivesNonStackablesOneByOneAndStopsAtTheFirstFailure()
    {
        var w = new World();
        var given = 0;
        w.T.Inventory.Handlers["FindItem"] = a => ApiResult<int>.Success(1201);
        w.T.Inventory.Handlers["ItemInfo"] = _ => ApiResult<ItemInfo>.Success(new ItemInfo(1201, "Knife", "Knife", 5, false, 400, 3));
        w.T.Inventory.Handlers["Give"] = a =>
        {
            Assert.Equal(1, ((ItemAmount)a[1]!).Amount);
            return ++given <= 2 ? ApiResult.Success : (ApiResult)ResultCode.Overweight;
        };
        w.Run("""{ getitem 1201,5; end; }""");
        Assert.Equal(3, given); // two given, the third failed, nothing after
    }

    [Fact]
    public void StringExtras()
    {
        var w = new World();
        w.Run("""
            {
                set $@a1, atoi("  -42abc");
                set $@a2, axtoi("ff");
                set $@a3, strtol("0x1A", 0);
                set $@c1, compare("Hello World", "WORLD");
                set $@c2, compare("Hello", "x");
                set $@s$, substr("abcdef", 1, 3);
                set $@s2$, substr("abc", 2, 5);
                set $@r$, replacestr("aXbxc", "x", "-", 0);
                set $@r2$, replacestr("a.b.c.d", ".", "", 1, 2);
                set $@n, countstr("abAB", "ab", 0);
                set $@cmp, strcmp("a", "b");
                end;
            }
            """);
        Assert.Equal(-42, w.T.Global("$@a1"));
        Assert.Equal(255, w.T.Global("$@a2"));
        Assert.Equal(26, w.T.Global("$@a3"));
        Assert.Equal((1, 0), ((int)w.T.Global("$@c1"), (int)w.T.Global("$@c2")));
        Assert.Equal("bcd", w.T.GlobalStr("$@s$"));
        Assert.Equal("", w.T.GlobalStr("$@s2$"));
        Assert.Equal("a-b-c", w.T.GlobalStr("$@r$"));
        Assert.Equal("abc.d", w.T.GlobalStr("$@r2$"));
        Assert.Equal(2, w.T.Global("$@n"));
        Assert.Equal(-1, w.T.Global("$@cmp"));
    }

    [Fact]
    public void SscanfSetsEachVariableInTurn()
    {
        var w = new World();
        w.Run("""
            {
                set $@n, sscanf("pos 12,34 prontera", "pos %d,%d %s", $@x, $@y, $@map$);
                set $@bad, sscanf("abc", "%d", $@z);
                set $@empty, sscanf("", "%d", $@z);
                end;
            }
            """);
        Assert.Equal(3, w.T.Global("$@n"));
        Assert.Equal((12, 34), ((int)w.T.Global("$@x"), (int)w.T.Global("$@y")));
        Assert.Equal("prontera", w.T.GlobalStr("$@map$"));
        Assert.Equal(-1, w.T.Global("$@bad"));
        Assert.Equal(-1, w.T.Global("$@empty"));
    }

    [Fact]
    public void SetdGetdAndGetvariableofnpc()
    {
        var w = new World();
        w.T.Runtime.Register(new NpcScriptEntry(NpcTestApi.NpcId + 5, "holder", "holder", ScriptTestEnv.Compile("""{ end; OnInit: set .secret, 99; end; }""", Rathena.ParseOptions.UseLabelDb)));
        w.T.Runtime.DoAll("OnInit", 0);
        w.Run("""
            {
                setd "$@dyn_" + 3, 7;
                setd "$@arr[2]", 5;
                set $@g, getd("$@dyn_3") + getd("$@arr[2]");
                set getvariableofnpc(.other, "holder"), 4;
                set $@v, getvariableofnpc(.secret, "holder") + getvariableofnpc(.other, "holder");
                end;
            }
            """);
        Assert.Equal(12, w.T.Global("$@g"));
        Assert.Equal(103, w.T.Global("$@v"));
    }

    [Fact]
    public void GetitemnameAndCheckweight()
    {
        var w = new World();
        w.T.Inventory.Handlers["ItemInfo"] = a => (int)a[1]! == 501
            ? ApiResult<ItemInfo>.Success(new ItemInfo(501, "Red_Potion", "Red Potion", 0, true, 70, 0))
            : (ApiResult<ItemInfo>)ResultCode.NotFound;
        w.T.Inventory.Handlers["CheckWeight"] = a => ApiResult<WeightCheck>.Success(
            new WeightCheck(((IReadOnlyList<ItemAmount>)a[1]!).Sum(i => i.Amount) <= 10, 0, 100, 10));
        w.Run("""
            {
                set $@n$, getitemname(501);
                set $@n2$, getitemname("Red_Potion");
                set $@n3$, getitemname(4242);
                set $@w1, checkweight(501, 5, 909, 5);
                set $@w2, checkweight(501, 11);
                end;
            }
            """);
        Assert.Equal("Red Potion", w.T.GlobalStr("$@n$"));
        Assert.Equal("Red Potion", w.T.GlobalStr("$@n2$"));
        Assert.Equal("null", w.T.GlobalStr("$@n3$"));
        Assert.Equal(1, w.T.Global("$@w1"));
        Assert.Equal(0, w.T.Global("$@w2"));
    }
}
