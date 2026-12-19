// The unit script commands (Scripting/Commands/Getexp.cs, Setpcblock.cs, Progressbar.cs, Unittalk.cs, Getunitdata.cs,
// PlayBGM.cs, Getgmlevel.cs, Rentalcountitem.cs, Pushpc.cs, Npcskill.cs, Navigateto.cs, Makeitem.cs, Getstatus.cs)
// over a fake Unit group. Expected values follow rathena src/map/script.cpp (commit 1c33058).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Tests;

[Collection(SharedEnvWriters.Name)]
public sealed class UnitCommandTests
{
    private static (NpcTestApi T, FakeGroup Unit) New()
    {
        var t = new NpcTestApi();
        var (unit, f) = FakeGroup.Create<IUnitApi>();
        t.Game.Handlers["get_Unit"] = _ => unit;
        foreach (var m in new[] { "GainExp", "SetPcBlock", "NpcProgressBar", "NpcProgressBarEnd", "Talk", "Kill", "SetData", "PlayBgm",
                     "PlayBgmAll", "LogNpc", "Push", "SetCell", "NpcSkill", "NavigateTo", "MakeItem", "EndStatus", "EndClassStatuses",
                     "Transform", "Sound", "SoundAll", "ViewPoint", "ShowMessage", "ShowDigit", "RemoveEffect", "SetItemUse", "WarpParty",
                     "WarpGuild", "AreaWarp", "NpcDisplay", "NpcSpeed", "NpcWalkTo", "NpcStop", "ShopUpdate", "CallShop", "SavePoint",
                     "SkillUseId", "SkillUsePos", "ShopDelete", "MoveNpc", "ConsumeItem", "SetTitle", "GiveItem", "ChangeBase" })
            f.Handlers[m] = _ => ApiResult.Success;
        f.Handlers["CallShop"] = _ => ApiResult<bool>.Success(true);
        f.Handlers["GetPcBlock"] = _ => ApiResult<int>.Success(0x41);
        f.Handlers["GroupLevel"] = _ => ApiResult<int>.Success(99);
        f.Handlers["CountRental"] = a => ApiResult<int>.Success((int)a[1]! == 501 ? 2 : 0);
        return (t, f);
    }

    private static long Num(NpcTestApi t, string name, uint index) =>
        t.Runtime.Variables.Get(VarScope.GlobalTemp, 0, 0)!.GetNum(RegDb.Uid(ScriptTestEnv.Env.Str.Search(name), index));

    private static object?[] Single(FakeGroup f, string method) => Assert.Single(f.Calls, c => c.Method == method).Args;

    [Fact]
    public void GetexpChecksItsArguments()
    {
        var (t, f) = New();
        t.Click("""{ getexp 100, 50; end; }""");
        var a = Single(f, "GainExp");
        Assert.Equal((100L, 50L), ((long)a[1]!, (long)a[2]!));
        Assert.Equal(NpcTestApi.CharId, ((CallContext)a[0]!).Subject);

        t.Click("""{ getexp -1, 5; $@after = 1; end; }""", "test_npc2");
        t.Click("""{ getexp 0, 0; $@after2 = 1; end; }""", "test_npc3");
        Assert.Single(f.Calls, c => c.Method == "GainExp");
        Assert.Equal(1, t.Global("$@after")); // SCRIPT_CMD_FAILURE is reported, the script goes on (run_func)
        Assert.Equal(1, t.Global("$@after2"));
        Assert.Contains(t.Errors, e => e.Contains("negative base exp"));
    }

    [Fact]
    public void PcBlockSetAndGet()
    {
        var (t, f) = New();
        t.Click("""{ setpcblock PCBLOCK_MOVE|PCBLOCK_SKILL, true; setpcblock PCBLOCK_CHAT, 0; $@b = getpcblock(); end; }""");
        var calls = f.Calls.Where(c => c.Method == "SetPcBlock").ToList();
        Assert.Equal((0x5, true), ((int)calls[0].Args[1]!, (bool)calls[0].Args[2]!));
        Assert.Equal((0x10, false), ((int)calls[1].Args[1]!, (bool)calls[1].Args[2]!));
        Assert.Equal(0x41, t.Global("$@b"));
    }

    [Fact]
    public void ChangebaseTakesTheViewClassAndAnAccount()
    {
        // BUILDIN_FUNC(changebase) (script.cpp:12978-13007): script_mapid2sd(3, sd), then the view class
        var (t, f) = New();
        t.Click("""{ changebase Job_Knight; $@after = 1; end; }""");
        var a = Single(f, "ChangeBase");
        Assert.Equal((NpcTestApi.CharId, 7), (((CallContext)a[0]!).Subject, (int)a[1]!));
        Assert.Equal(1, t.Global("$@after"));
    }

    [Fact]
    public void ProgressbarWaitsForTheClient()
    {
        var (t, f) = New();
        var done = new TaskCompletionSource<ApiResult<bool>>();
        f.Handlers["ProgressBar"] = _ => new ValueTask<ApiResult<bool>>(done.Task);
        t.Click("""{ $@a = 1; progressbar "0x00ff00", 3; $@b = 1; end; }""");
        var a = Single(f, "ProgressBar");
        Assert.Equal((0x00ff00, 3), ((int)a[1]!, (int)a[2]!));
        Assert.Equal(0, t.Global("$@b"));
        done.SetResult(ApiResult<bool>.Success(true));
        t.Scheduler.RunAll();
        Assert.Equal(1, t.Global("$@b"));

        var cancel = new TaskCompletionSource<ApiResult<bool>>();
        f.Handlers["ProgressBar"] = _ => new ValueTask<ApiResult<bool>>(cancel.Task);
        t.Click("""{ progressbar "", 3; $@c = 1; end; }""", "test_npc2");
        cancel.SetResult(ApiResult<bool>.Success(false)); // moved: the script ends
        t.Scheduler.RunAll();
        Assert.Equal(0, t.Global("$@c"));
    }

    [Fact]
    public void ProgressbarNpcSleepsThenEnds()
    {
        var (t, f) = New();
        t.Click("""{ progressbar_npc "0xff0000", 2; $@done = 1; end; }""");
        var a = Single(f, "NpcProgressBar");
        Assert.Equal((NpcTestApi.NpcId, 0xff0000, 2), ((int)a[1]!, (int)a[2]!, (int)a[3]!));
        Assert.Equal(0, t.Global("$@done"));
        t.Scheduler.Advance(2000);
        t.Scheduler.RunAll();
        Assert.Single(f.Calls, c => c.Method == "NpcProgressBarEnd");
        Assert.Equal(1, t.Global("$@done"));
    }

    [Fact]
    public void UnittalkAndUnitkillUseTheGameId()
    {
        var (t, f) = New();
        t.Click("""{ unittalk 5000, "Hello"; unittalk getcharid(3), "Me", BC_SELF; unitkill 5000; end; }""");
        var talks = f.Calls.Where(c => c.Method == "Talk").ToList();
        Assert.Equal((5000, "Hello", false), ((int)talks[0].Args[1]!, ((TextBytes)talks[0].Args[2]!).ToString(), (bool)talks[0].Args[3]!));
        Assert.Equal((NpcTestApi.AccountId, true), ((int)talks[1].Args[1]!, (bool)talks[1].Args[3]!));
        Assert.Equal(5000, (int)Single(f, "Kill")[1]!);
    }

    [Fact]
    public void GetunitdataFillsTheArrayAndSetunitdataPassesTheField()
    {
        var (t, f) = New();
        f.Handlers["GetData"] = a => (int)a[1]! == 5000
            ? ApiResult<UnitData>.Success(new UnitData(UnitKind.Monster, [new UnitField(2, 777), new UnitField(6, 12), new UnitField(7, 34)]))
            : (ApiResult<UnitData>)ResultCode.NotFound;
        t.Click("""
            {
                getunitdata 5000, $@d;
                $@hp = $@d[UMOB_HP];
                setunitdata 5000, UMOB_MODE, 0x81;
                $@r = getunitdata(6000, $@e);
                end;
            }
            """);
        Assert.Equal(777, t.Global("$@hp"));
        Assert.Equal(12, Num(t, "$@d", 6));
        Assert.Equal(34, Num(t, "$@d", 7));
        var s = Single(f, "SetData");
        Assert.Equal((5000, 9, 0x81), ((int)s[1]!, (int)s[2]!, (int)s[3]!));
        Assert.Equal(-1, t.Global("$@r")); // not found: -1 pushed (SCRIPT_CMD_FAILURE)
    }

    [Fact]
    public void BgmNavigationGmLevelAndLog()
    {
        var (t, f) = New();
        t.Click("""
            {
                playBGM "bgm_01";
                playBGMall "bgm_02";
                playBGMall "bgm_03", "prontera";
                playBGMall "bgm_04", "prontera", 1, 2, 3, 4;
                navigateto "payon", 100, 120;
                $@lv = getgmlevel();
                logmes "talked";
                end;
            }
            """);
        Assert.Equal("bgm_01", Single(f, "PlayBgm")[1]);
        var all = f.Calls.Where(c => c.Method == "PlayBgmAll").Select(c => (c.Args[1], c.Args[2], c.Args[5])).ToList();
        Assert.Equal([("bgm_02", null, -1), ("bgm_03", "prontera", -1), ("bgm_04", "prontera", 3)], all);
        var n = Single(f, "NavigateTo");
        Assert.Equal(("payon", 100, 120, 101, true, 0), ((string)n[1]!, (int)n[2]!, (int)n[3]!, (int)n[4]!, (bool)n[5]!, (int)n[6]!));
        Assert.Equal(99, t.Global("$@lv"));
        Assert.Equal("talked", ((TextBytes)Single(f, "LogNpc")[1]!).ToString());
    }

    [Fact]
    public void RentalPushCellAndNpcSkill()
    {
        var (t, f) = New();
        t.Click("""
            {
                $@r = rentalcountitem(501);
                $@r2 = rentalcountitem("Jellopy");
                pushpc DIR_NORTH, -2;
                setcell "prontera", 10, 10, 5, 5, cell_walkable, false;
                npcskill "AL_HEAL", 10, 99, 60;
                end;
            }
            """);
        Assert.Equal(2, t.Global("$@r"));
        Assert.Equal(0, t.Global("$@r2"));
        var p = Single(f, "Push");
        Assert.Equal((0, -2), ((int)p[1]!, (int)p[2]!));
        var c = Single(f, "SetCell");
        Assert.Equal(("prontera", 10, 10, 5, 5, 0, false), ((string)c[1]!, (int)c[2]!, (int)c[3]!, (int)c[4]!, (int)c[5]!, (int)c[6]!, (bool)c[7]!));
        var s = Single(f, "NpcSkill");
        Assert.Equal(("AL_HEAL", 10, 99, 60), ((string)s[1]!, (int)s[2]!, (int)s[3]!, (int)s[4]!));
    }

    [Fact]
    public void MakeitemAndMakeitem2()
    {
        var (t, f) = New();
        t.Inventory.Handlers["ItemInfo"] = a => (int)a[1]! is 501 or 1201
            ? ApiResult<ItemInfo>.Success(null!)
            : (ApiResult<ItemInfo>)ResultCode.NotFound;
        t.Click("""
            {
                makeitem "Red_Potion", 3, "prontera", 10, 11;
                makeitem -1201, 1, "this", 5, 6, 1;
                makeitem2 1201, 1, "prontera", 7, 8, 0, 25, 1, 4001, 0, 0, 0;
                end;
            }
            """);
        var specs = f.Calls.Where(c => c.Method == "MakeItem").Select(c => (FloorItemSpec)c.Args[1]!).ToList();
        Assert.Equal(3, specs.Count);
        Assert.Equal((501, 3, "prontera", 10, 11, false, false), (specs[0].ItemId, specs[0].Amount, specs[0].Map, specs[0].X, specs[0].Y, specs[0].CanShowEffect, specs[0].AppraiseByType));
        Assert.Equal((1201, "this", true, true), (specs[1].ItemId, specs[1].Map, specs[1].CanShowEffect, specs[1].AppraiseByType));
        Assert.Equal(new ItemDetails(0, 25, 1, 4001, 0, 0, 0), specs[2].Details);
    }

    [Fact]
    public void GetstatusReadsTheActiveStatus()
    {
        var (t, _) = New();
        var (skill, sf) = FakeGroup.Create<ISkillApi>();
        t.Game.Handlers["get_Skill"] = _ => skill;
        sf.Handlers["GetStatuses"] = _ => ApiResult<IReadOnlyList<StatusEntry>>.Success([new StatusEntry(10, 5, 6, 7, 8, 4500), new StatusEntry(11, 1, 0, 0, 0, -1)]);
        t.Click("""
            {
                $@on = getstatus(10);
                $@v2 = getstatus(10, 2);
                $@v4 = getstatus(10, 4);
                $@t = getstatus(10, 5);
                $@inf = getstatus(11, 5);
                $@off = getstatus(12);
                end;
            }
            """);
        Assert.Equal((1, 6, 8, 4500, -1, 0), (t.Global("$@on"), t.Global("$@v2"), t.Global("$@v4"), t.Global("$@t"), t.Global("$@inf"), t.Global("$@off")));
    }

    [Fact]
    public void ScStartFromAnNpcIsUnavoidableAndCanTargetAUnit()
    {
        var (t, f) = New();
        var (skill, sf) = FakeGroup.Create<ISkillApi>();
        t.Game.Handlers["get_Skill"] = _ => skill;
        sf.Handlers["StartStatus"] = _ => ApiResult<bool>.Success(true);
        f.Handlers["StartStatus"] = _ => ApiResult<bool>.Success(true);
        t.Click("""{ sc_start SC_STUN,5000,1; sc_start2 SC_STUN,1000,1,2,10000,0,5000; sc_end SC_ALL; sc_end SC_STUN,5000; sc_end_class; end; }""");
        var s1 = Assert.Single(sf.Calls).Args;
        Assert.Equal(new object?[] { 2, 5000, 1, 0, 0, 0, 10000, 1 }, s1[1..]); // SC_STUN, SCSTART_NOAVOID
        var s2 = Single(f, "StartStatus");
        Assert.Equal(new object?[] { 5000, 2, 1000, 1, 2, 0, 0, 10000, 0 }, s2[1..]);
        var ends = f.Calls.Where(c => c.Method == "EndStatus").Select(c => ((int)c.Args[1]!, (int)c.Args[2]!)).ToList();
        Assert.Equal([(0, -1), (5000, 2)], ends);
        Assert.Equal(0, (int)Single(f, "EndClassStatuses")[1]!);
    }

    [Fact]
    public void OnTouchNpcRunsWithTheMonsterAsTheAttachedUnit()
    {
        // npc_touch_areanpc2 (npc.cpp:2047-2052): run_script(..., md->id, nd->id). getattachedrid gives the monster's game
        // id, sc_start / sc_end without a target go to it (script_rid2bl), script_rid2sd commands find no player.
        var (t, f) = New();
        f.Handlers["StartStatus"] = _ => ApiResult<bool>.Success(true);
        const int mobId = 140_000_123;
        var code = ScriptTestEnv.Compile("""{ end; OnTouchNPC: $@rid = getattachedrid(); sc_start SC_WALKSPEED,10000,60; sc_end SC_STUN; $@done = 1; end; }""",
            ParseOptions.UseLabelDb);
        t.Runtime.Register(new NpcScriptEntry(NpcTestApi.NpcId, "race_runner", "race_runner", code));
        Assert.True(t.Runtime.UnitEvent(NpcTestApi.NpcId, mobId, "OnTouchNPC"));
        Assert.Equal(((long)mobId, 1L), (t.Global("$@rid"), t.Global("$@done")));
        var s = Single(f, "StartStatus");
        Assert.Equal(mobId, (int)s[1]!);
        Assert.Equal((mobId, 2), ((int)Single(f, "EndStatus")[1]!, (int)Single(f, "EndStatus")[2]!)); // SC_STUN
        Assert.False(t.Runtime.IsBusy(mobId)); // no dialog, no player state
        Assert.False(t.Runtime.UnitEvent(NpcTestApi.NpcId, mobId, "OnMissing")); // No OnTouchNPC Event
    }

    [Fact]
    public void SoundViewpointMessageAndDigits()
    {
        var (t, f) = New();
        t.Npc.Handlers["Get"] = _ => ApiResult<NpcInfo>.Success(null!);
        t.Game.Handlers["get_World"] = _ => FakeGroup.Create<IWorldApi>().Api;
        t.Click("""
            {
                soundeffect "a.wav", 0;
                soundeffectall "b.wav", 1;
                soundeffectall "c.wav", 1, "prontera";
                soundeffectall "d.wav", 1, "prontera", 1, 2, 3, 4;
                viewpoint 1, 100, 120, 2, 0xFF0000;
                dispbottom "hi";
                dispbottom "red", 0xFF0000;
                showdigit 120, 3;
                showdigit 5, 1;
                end;
            }
            """);
        Assert.Equal("a.wav", Single(f, "Sound")[1]);
        var all = f.Calls.Where(c => c.Method == "SoundAll").Select(c => ((string)c.Args[1]!, c.Args[3], (int)c.Args[6]!)).ToList();
        Assert.Equal([("b.wav", null, -1), ("c.wav", "prontera", -1), ("d.wav", "prontera", 3)], all);
        var v = Single(f, "ViewPoint");
        Assert.Equal((null, 1, 100, 120, 2, 0xFF0000), (v[1], (int)v[2]!, (int)v[3]!, (int)v[4]!, (int)v[5]!, (int)v[6]!));
        var msgs = f.Calls.Where(c => c.Method == "ShowMessage").Select(c => (((TextBytes)c.Args[1]!).ToString(), (bool)c.Args[2]!, (int)c.Args[3]!)).ToList();
        Assert.Equal([("hi", false, 0), ("red", true, 0xFF0000)], msgs);
        var digits = f.Calls.Where(c => c.Method == "ShowDigit").Select(c => ((int)c.Args[1]!, (int)c.Args[2]!)).ToList();
        Assert.Equal([(3, 99), (1, -5)], digits);
    }

    [Fact]
    public void WarpsNpcDisplayAndWalking()
    {
        var (t, f) = New();
        t.Npc.Handlers["Find"] = a => (string)a[1]! == "Guide" ? ApiResult<int>.Success(77) : (ApiResult<int>)ResultCode.NotFound;
        f.Handlers["Walk"] = _ => ApiResult<bool>.Success(true);
        f.Handlers["GetData"] = a => (int)a[1]! == 5000 ? ApiResult<UnitData>.Success(new UnitData(UnitKind.Monster, [])) : (ApiResult<UnitData>)ResultCode.NotFound;
        t.Click("""
            {
                warpparty "prontera", 150, 150, 9, "payon", 2, 3;
                warpguild "Random", 0, 0, 4;
                areawarp "prontera", 10, 10, 20, 20, "payon", 50, 50, 40, 60;
                $@r = setnpcdisplay("Guide", "New Name", 111, 2);
                $@missing = setnpcdisplay("Nobody", 111);
                npcspeed 300, "Guide";
                npcwalkto 10, 12, "Guide";
                npcstop "Guide";
                $@walk = unitwalk(5000, 20, 21, "Guide::OnDone");
                $@e1 = unitexists(5000);
                $@e2 = unitexists(6000);
                end;
            }
            """);
        var wp = Single(f, "WarpParty");
        Assert.Equal((9, "prontera", 150, 150, "payon", 2, 3), ((int)wp[1]!, (string)wp[2]!, (int)wp[3]!, (int)wp[4]!, (string)wp[5]!, (int)wp[6]!, (int)wp[7]!));
        Assert.Equal((4, "Random"), ((int)Single(f, "WarpGuild")[1]!, (string)Single(f, "WarpGuild")[2]!));
        var aw = Single(f, "AreaWarp");
        Assert.Equal((40, 50, 50, 60), ((int)aw[7]!, (int)aw[8]!, (int)aw[9]!, (int)aw[10]!)); // x3 < x2: swapped
        var d = Single(f, "NpcDisplay");
        Assert.Equal((77, "New Name", 111, 2), ((int)d[1]!, (string)d[2]!, (int)d[3]!, (int)d[4]!));
        Assert.Equal((0, 1), (t.Global("$@r"), t.Global("$@missing")));
        Assert.Equal((77, 300), ((int)Single(f, "NpcSpeed")[1]!, (int)Single(f, "NpcSpeed")[2]!));
        Assert.Equal((77, -1), ((int)Single(f, "NpcStop")[1]!, (int)Single(f, "NpcStop")[2]!));
        var w = Single(f, "Walk");
        Assert.Equal((5000, 20, 21, 0, "Guide::OnDone"), ((int)w[1]!, (int)w[2]!, (int)w[3]!, (int)w[4]!, (string)w[5]!));
        Assert.Equal((1, 1, 0), (t.Global("$@walk"), t.Global("$@e1"), t.Global("$@e2")));
    }

    [Fact]
    public void ArraysDistanceAttachedRidAndVip()
    {
        var (t, _) = New();
        t.Click("""
            {
                setarray $@a, 10, 20, 30, 40, 50;
                deletearray $@a[1], 2;
                $@n = getarraysize($@a);
                $@i = inarray($@a, 50);
                $@no = inarray($@a, 20);
                setarray $@s$, "x", "y";
                $@si = inarray($@s$, "y");
                deletearray $@s$;
                $@sn = getarraysize($@s$);
                $@d = distance(1, 1, 4, 9);
                $@rid = getattachedrid();
                $@vip = vip_status(1);
                end;
            }
            """);
        Assert.Equal((3, 2, -1), (t.Global("$@n"), t.Global("$@i"), t.Global("$@no")));
        Assert.Equal((10, 40, 50), (Num(t, "$@a", 0), Num(t, "$@a", 1), Num(t, "$@a", 2)));
        Assert.Equal((1, 0), (t.Global("$@si"), t.Global("$@sn")));
        Assert.Equal((8, NpcTestApi.AccountId, 0), (t.Global("$@d"), t.Global("$@rid"), t.Global("$@vip")));
    }

    [Fact]
    public void EventTimersRunUnlessDeleted()
    {
        var (t, _) = New();
        t.Game.Handlers["get_Events"] = _ => new FakeEvents();
        t.Scheduler.Timed = true;
        t.Runtime.Register(new NpcScriptEntry(NpcTestApi.NpcId + 1, "timed", "timed",
            ScriptTestEnv.Compile("""{ end; OnA: set $@a, 1; end; OnB: set $@b, 1; end; }""", ParseOptions.UseLabelDb)));
        t.Runtime.Start();
        t.Scheduler.Advance(0);
        t.Click("""{ addtimer 1000, "timed::OnA"; addtimer 1000, "timed::OnB"; deltimer "timed::OnB"; end; }""");
        t.Scheduler.Advance(999);
        Assert.Equal(0, t.Global("$@a"));
        t.Scheduler.Advance(1);
        Assert.True((1, 0) == (t.Global("$@a"), t.Global("$@b")), string.Join("\n", t.Errors));
    }

    [Fact]
    public void MercInfoItemsAndCloak()
    {
        var (t, f) = New();
        var (merc, mf) = FakeGroup.Create<IMercenaryApi>();
        t.Game.Handlers["get_Mercenary"] = _ => merc;
        mf.Handlers["Get"] = _ => ApiResult<MercenaryInfo>.Success(new MercenaryInfo(9001, 12, 6017, "Merc", 30, 1, 1, 1, 1, 4, 60000, 7, 2, null));
        f.Handlers["EquippedCount"] = a => ApiResult<int>.Success(((IReadOnlyList<int>)a[1]!).Count);
        f.Handlers["IsNpcCloaked"] = _ => ApiResult<bool>.Success(true);
        t.Click("""
            {
                $@id = getmercinfo(0);
                $@name$ = getmercinfo(2);
                $@life = getmercinfo(6);
                $@gid = getmercinfo(8);
                $@cnt = isequippedcnt(4001, 4001, 4002, 0);
                $@cl = isnpccloaked();
                disable_items;
                enable_items;
                end;
            }
            """);
        Assert.Equal((12, "Merc", 60000, 9001), (t.Global("$@id"), t.GlobalStr("$@name$"), t.Global("$@life"), t.Global("$@gid")));
        Assert.Equal((2, 1), (t.Global("$@cnt"), t.Global("$@cl")));
        Assert.Equal([false, true], f.Calls.Where(c => c.Method == "SetItemUse").Select(c => (bool)c.Args[1]!));
    }

    [Fact]
    public void CheckreBattleFlagAndEaclass()
    {
        var (t, _) = New();
        var (world, wf) = FakeGroup.Create<IWorldApi>();
        t.Game.Handlers["get_World"] = _ => world;
        wf.Handlers["BattleFlag"] = a => (string)a[1]! == "base_exp_rate" ? ApiResult<int>.Success(100) : (ApiResult<int>)ResultCode.NotFound;
        wf.Handlers["JobMapId"] = a => ApiResult<long>.Success((int)a[1]! == 4008 ? 0x4101 : -1);
        t.Click("""
            {
                $@re = checkre(0) + checkre(5);
                $@rate = getbattleflag("base_exp_rate");
                $@none = getbattleflag("nothing");
                $@ea = eaclass(4008);
                $@bad = eaclass(99999);
                end;
            }
            """);
        Assert.Equal((2, 100, 0), (t.Global("$@re"), t.Global("$@rate"), t.Global("$@none")));
        Assert.Equal((0x4101, -1), (t.Global("$@ea"), t.Global("$@bad")));
    }

    [Fact]
    public void ItemCommandsReadTheItemDatabase()
    {
        var (t, f) = New();
        t.Inventory.Handlers["FindItem"] = a => (string)a[1]! is "1201" or "Knife" ? ApiResult<int>.Success(1201) : (ApiResult<int>)ResultCode.NotFound;
        var (world, wf) = FakeGroup.Create<IWorldApi>();
        t.Game.Handlers["get_World"] = _ => world;
        wf.Handlers["BattleFlag"] = _ => (ApiResult<int>)ResultCode.NotFound;
        f.Handlers["ItemDetail"] = _ => ApiResult<ItemDetail>.Success(new ItemDetail(1201, "Knife", "Knife", 50, 25, 5, 9000, 2, 2, 400,
            17, 0, 1, 3, 1, 1, 1, 0, 1, 0, 0, 0));
        f.Handlers["IsEquipped"] = a => ApiResult<int>.Success(((IReadOnlyList<int>)a[1]!).Count);
        f.Handlers["EquipCard"] = a => ApiResult<int>.Success((int)a[1]! * 10 + (int)a[2]!);
        t.Click("""
            {
                $@w = getiteminfo(1201, 6);
                $@v = getiteminfo("Knife", 11);
                $@aegis$ = getiteminfo(1201, 18);
                $@bad = getiteminfo(999, 0);
                $@badname$ = getiteminfo(999, 18);
                $@link$ = mesitemlink(1201);
                $@plain$ = mesitemlink("Knife", false, "Blade");
                $@eq = isequipped(1201, 4001, 0, 5);
                $@card = getequipcardid(9, 2);
                end;
            }
            """);
        Assert.Equal((400, 1, -1), (t.Global("$@w"), t.Global("$@v"), t.Global("$@bad")));
        Assert.Equal(("Knife", ""), (t.GlobalStr("$@aegis$"), t.GlobalStr("$@badname$")));
        Assert.Equal("<ITEM>[Knife]<INFO>1201</INFO></ITEM>", t.GlobalStr("$@link$"));
        Assert.Equal("<ITEM>Blade<INFO>1201</INFO></ITEM>", t.GlobalStr("$@plain$"));
        Assert.Equal((3, 92), (t.Global("$@eq"), t.Global("$@card"))); // the ids up to the first 0
    }

    [Fact]
    public void ShopSavepointUnloadAndSkillUse()
    {
        var (t, f) = New();
        f.Handlers["ShopUpdate"] = a => (string)a[1]! == "Shop" ? ApiResult.Success : ResultCode.NotFound;
        f.Handlers["UnloadNpc"] = _ => ApiResult<IReadOnlyList<int>>.Success([]);
        t.Click("""
            {
                $@u = npcshopupdate("Shop", 501, 10);
                $@n = npcshopupdate("Nope", 501, 10);
                $@c = callshop("Shop", 1);
                savepoint "prontera", 150, 160;
                savepoint "prontera", 150, 160, 3, 4;
                unloadnpc "Other";
                unitskilluseid 5000, "AL_HEAL", 3, 6000;
                unitskillusepos 5000, 28, 2, 10, 11, 1, 0;
                $@d = npcshopdelitem("Shop", 501, 502);
                movenpc "Shop", 20, 21, 4;
                end;
            }
            """);
        Assert.Equal((1, 0, 1), (t.Global("$@u"), t.Global("$@n"), t.Global("$@c")));
        var upd = f.Calls.First(c => c.Method == "ShopUpdate").Args;
        Assert.Equal((501, 10), ((int)upd[2]!, (int)upd[3]!));
        var saves = f.Calls.Where(c => c.Method == "SavePoint").Select(c => ((int)c.Args[4]!, (int)c.Args[5]!)).ToList();
        Assert.Equal([(-1, -1), (3, 4)], saves);
        Assert.Equal("Other", Single(f, "UnloadNpc")[1]);
        var id = Single(f, "SkillUseId");
        Assert.Equal((5000, "AL_HEAL", 3, 6000, 0, -1), ((int)id[1]!, (string)id[2]!, (int)id[3]!, (int)id[4]!, (int)id[5]!, (int)id[6]!));
        Assert.Equal([501, 502], (IReadOnlyList<int>)Single(f, "ShopDelete")[2]!);
        var mv = Single(f, "MoveNpc");
        Assert.Equal(("Shop", 20, 21, 4), ((string)mv[1]!, (int)mv[2]!, (int)mv[3]!, (int)mv[4]!));
        Assert.Equal(1, t.Global("$@d"));
        var pos = Single(f, "SkillUsePos");
        Assert.Equal((5000, "28", 2, 10, 11, 1, 0), ((int)pos[1]!, (string)pos[2]!, (int)pos[3]!, (int)pos[4]!, (int)pos[5]!, (int)pos[6]!, (int)pos[7]!));
    }

    [Fact]
    public void ConsumeitemOptionChecksTitleAndUnitwarp()
    {
        var (t, f) = New();
        t.Inventory.Handlers["FindItem"] = a => (string)a[1]! is "501" or "Red_Potion" ? ApiResult<int>.Success(501) : (ApiResult<int>)ResultCode.NotFound;
        // OPTION_FALCON | OPTION_DRAGON2 | OPTION_WUGRIDER, a cart, no mount
        f.Handlers["Options"] = _ => ApiResult<PlayerOptions>.Success(new PlayerOptions(0x10 | 0x00800000 | 0x00200000, true, false));
        f.Handlers["Warp"] = a => (string?)a[2] == "nomap" ? (ApiResult<int>)ResultCode.NotFound
            : (string?)a[2] == "other" ? (ApiResult<int>)ResultCode.Unavailable : ApiResult<int>.Success((int)a[3]! < 0 ? 2 : 0);
        t.Click("""
            {
                consumeitem "Red_Potion";
                consumeitem 999;
                $@cart = checkcart();
                $@falcon = checkfalcon();
                $@riding = checkriding();
                $@wug = checkwug();
                $@mado = checkmadogear();
                $@dragon = checkdragon();
                $@mount = ismounting();
                $@opt = checkoption(0x20 | 0x10);
                $@opt2 = checkoption(0x40);
                setunittitle 5000, "Boss";
                $@w = unitwarp(0, "this", 10, 11);
                $@w2 = unitwarp(5000, "prontera", -1, -1);
                $@w3 = unitwarp(5000, "nomap", 1, 1);
                $@w4 = unitwarp(5000, "other", 1, 1);
                end;
            }
            """);
        Assert.Equal(501, (int)Single(f, "ConsumeItem")[1]!); // 999 is not an item: logged, no call
        Assert.Contains(t.Errors, e => e.Contains("Nonexistant item 999"));
        Assert.Equal((1, 1, 0, 1), (t.Global("$@cart"), t.Global("$@falcon"), t.Global("$@riding"), t.Global("$@wug")));
        Assert.Equal((0, 1, 0), (t.Global("$@mado"), t.Global("$@dragon"), t.Global("$@mount")));
        Assert.Equal((1, 0), (t.Global("$@opt"), t.Global("$@opt2")));
        var title = Single(f, "SetTitle");
        Assert.Equal((5000, "Boss"), ((int)title[1]!, (string)title[2]!));
        var warps = f.Calls.Where(c => c.Method == "Warp").Select(c => ((int)c.Args[1]!, (string?)c.Args[2])).ToList();
        Assert.Equal([(0, null), (5000, "prontera"), (5000, "nomap"), (5000, "other")], warps);
        Assert.Equal((0, 2, 0, 1), (t.Global("$@w"), t.Global("$@w2"), t.Global("$@w3"), t.Global("$@w4")));
    }

    [Fact]
    public void Getitem2RentitemAndJobchange()
    {
        var (t, f) = New();
        t.Inventory.Handlers["FindItem"] = a => (string)a[1]! is "1201" or "Knife" ? ApiResult<int>.Success(1201) : (ApiResult<int>)ResultCode.NotFound;
        var (skill, sf) = FakeGroup.Create<ISkillApi>();
        t.Game.Handlers["get_Skill"] = _ => skill;
        sf.Handlers["JobChange"] = _ => ApiResult.Success;
        t.Click("""
            {
                getitem2 1201, 2, 1, 4, 0, 4001, 0, 0, 0;
                getitembound2 "Knife", 1, 0, 0, 0, 0, 0, 0, 0, 4;
                getitembound2 1201, 1, 0, 0, 0, 0, 0, 0, 0, 7;
                getitem2 999, 1, 1, 0, 0, 0, 0, 0, 0;
                rentitem 1201, 3600;
                rentitem2 "Knife", 60, 1, 7, 0, 0, 0, 0, 0;
                jobchange 4008;
                jobchange 7, 1;
                end;
            }
            """);
        var gives = f.Calls.Where(c => c.Method == "GiveItem").Select(c => (ItemGrant)c.Args[1]!).ToList();
        Assert.Equal(4, gives.Count); // bound 7 is not a bound type; 999 is no item
        Assert.Equal(new ItemGrant(1201, 2, new ItemDetails(1, 4, 0, 4001, 0, 0, 0), 0), gives[0]);
        Assert.Equal(4, gives[1].Bound);
        Assert.Equal(new ItemGrant(1201, 1, null, 0, 3600), gives[2]);
        Assert.Equal((60, 7), (gives[3].RentSeconds, gives[3].Details!.Refine));
        Assert.Contains(t.Errors, e => e.Contains("Not a correct bound type! Type=7"));
        Assert.Contains(t.Errors, e => e.Contains("Nonexistant item 999 requested (by conv_num)"));
        var jobs = sf.Calls.Where(c => c.Method == "JobChange").Select(c => ((int)c.Args[1]!, (int)c.Args[2]!)).ToList();
        Assert.Equal([(4008, -1), (7, 1)], jobs);
    }

    [Fact]
    public void MountRefineCostNudeDelequipWallsMailAndClasschange()
    {
        var (t, f) = New();
        foreach (var m in new[] { "Nude", "SetWall", "OpenAuction" }) f.Handlers[m] = _ => ApiResult.Success;
        f.Handlers["SetMount"] = a => ApiResult<bool>.Success((Mount)a[1]! != Mount.Dragon || (int)a[3]! != 0);
        f.Handlers["EquipRefineCost"] = a => (int)a[3]! switch
        {
            0 => ApiResult<int>.Success(1010),
            1 => ApiResult<int>.Success(50),
            _ => (ApiResult<int>)ResultCode.InvalidArgument,
        };
        f.Handlers["DeleteEquip"] = a => (int)a[1]! == 9 ? ApiResult<bool>.Success(true) : (ApiResult<bool>)ResultCode.NotFound;
        f.Handlers["WallExists"] = a => ApiResult<bool>.Success((string)a[1]! == "W1");
        f.Handlers["RemoveWall"] = a => (string)a[1]! == "W1" ? ApiResult.Success : (ApiResult)ResultCode.NotFound;
        t.Npc.Handlers["Find"] = a => (string)a[1]! == "Guide" ? ApiResult<int>.Success(77) : (ApiResult<int>)ResultCode.NotFound;
        t.Npc.Handlers["ClassChange"] = _ => ApiResult.Success;
        t.Click("""
            {
                setfalcon;
                setriding 0;
                setmadogear 1, 1;
                setmadogear 1, MADO_SUIT;
                $@d0 = setdragon();
                $@d3 = setdragon(3);
                setdragon 8;
                $@mat = getequiprefinecost(EQI_HAND_R, REFINE_COST_NORMAL, REFINE_MATERIAL_ID);
                $@zeny = getequiprefinecost(EQI_HAND_R, REFINE_COST_NORMAL, REFINE_ZENY_COST);
                $@bad = getequiprefinecost(EQI_HAND_R, REFINE_COST_NORMAL, 5);
                nude;
                $@del = delequip(EQI_HAND_R);
                setwall "prontera", 150, 185, 3, 6, 0, "W1";
                $@w1 = checkwall("W1");
                $@w2 = checkwall("W2");
                delwall "W1";
                delwall "W2";
                openmail;
                openauction;
                classchange 1002;
                classchange 1002, "Guide", BC_SELF;
                classchange 1002, "Nobody";
                $@after = 1;
                delequip EQI_HEAD_TOP;
                $@ended = 1;
                end;
            }
            """);
        var mounts = f.Calls.Where(c => c.Method == "SetMount").Select(c => ((Mount)c.Args[1]!, (bool)c.Args[2]!, (int)c.Args[3]!)).ToList();
        Assert.Equal([(Mount.Falcon, true, 0), (Mount.Riding, false, 0), (Mount.Madogear, true, 0), (Mount.Madogear, true, 2),
            (Mount.Dragon, true, 0), (Mount.Dragon, true, 3), (Mount.Dragon, true, 8)], mounts);
        Assert.Contains(t.Errors, e => e.Contains("Invalid mado gear type 1, defaulting to robot"));
        Assert.Contains(t.Errors, e => e.Contains("Unknown Color 8 used; changing to green (1)"));
        Assert.Equal((0L, 1L), (Num(t, "$@d0", 0), Num(t, "$@d3", 0)));
        Assert.Equal((1010L, 50L, -1L), (Num(t, "$@mat", 0), Num(t, "$@zeny", 0), Num(t, "$@bad", 0)));
        Assert.Single(f.Calls, c => c.Method == "Nude");
        Assert.Equal(1L, Num(t, "$@del", 0));
        var wall = Single(f, "SetWall");
        Assert.Equal(("prontera", 150, 185, 3, 6, false, "W1"),
            ((string)wall[1]!, (int)wall[2]!, (int)wall[3]!, (int)wall[4]!, (int)wall[5]!, (bool)wall[6]!, (string)wall[7]!));
        Assert.Equal((1L, 0L), (Num(t, "$@w1", 0), Num(t, "$@w2", 0)));
        Assert.Contains(t.Errors, e => e.Contains("buildin_delwall: wall \"W2\" does not exist."));
        Assert.Contains(t.Errors, e => e.Contains("buildin_openmail: This command is not supported for PACKETVER 2015-05-13 or newer."));
        Assert.Single(f.Calls, c => c.Method == "OpenAuction");
        var looks = t.Npc.Calls.Where(c => c.Method == "ClassChange").Select(c => ((int)c.Args[1]!, (int)c.Args[2]!, (bool)c.Args[3]!)).ToList();
        Assert.Equal([(NpcTestApi.NpcId, 1002, false), (77, 1002, true)], looks); // "Nobody" is no NPC: no call
        Assert.Equal(1L, Num(t, "$@after", 0));
        Assert.Contains(t.Errors, e => e.Contains("buildin_delequip: No item equipped at pos 6"));
        Assert.Equal(0L, Num(t, "$@ended", 0)); // the script ended
    }

    [Fact]
    public void JobnameRoclassReadbookQuestUiStopwalkGetexp2AndConvertpcinfo()
    {
        var (t, f) = New();
        foreach (var m in new[] { "ReadBook", "ChangeExp" }) f.Handlers[m] = _ => ApiResult.Success;
        f.Handlers["JobName"] = a => ApiResult<TextBytes>.Success(TextBytes.From((int)a[1]! == 4054 ? "Rune Knight" : "Unknown Job"));
        f.Handlers["JobOfMapId"] = a => ApiResult<int>.Success((long)a[1]! == 0x4 ? ((int)a[2]! == 0 ? 20 : (int)a[2]! == 1 ? 19 : 99) : -1);
        f.Handlers["OpenQuestUi"] = a => ApiResult<bool>.Success((int)a[1]! is 0 or 1000);
        f.Handlers["StopWalk"] = a => (int)a[1]! == 5 ? (ApiResult<bool>)ResultCode.NotFound : ApiResult<bool>.Success((int)a[2]! == 8);
        t.Player.Handlers["GetByName"] = a => (string)a[1]! == "Alice"
            ? ApiResult<PlayerInfo>.Success(new PlayerInfo(7, 2000007, "Alice", 0, 1, 1, 0, 0, 0, 1, 1, 1, 1, new MapPosition("prontera", 1, 1), new MapPosition("prontera", 1, 1), 0))
            : (ApiResult<PlayerInfo>)ResultCode.NotFound;
        t.Click("""
            {
                .@a$ = jobname(4054);
                $@b = roclass(4, 0);
                $@c = roclass(4);
                readbook 7, 2;
                open_quest_ui;
                open_quest_ui 2000;
                $@s1 = unitstopwalk(5);
                unitstopwalk 0, USW_FORCE_STOP;
                unitstopwalk 0;
                getexp2 -5, 10;
                getexp2 0, 0;
                $@cid = convertpcinfo("Alice", CPC_CHAR);
                $@aid = convertpcinfo("Alice", CPC_ACCOUNT);
                $@none = convertpcinfo("Bob", CPC_CHAR);
                $@a$ = .@a$;
                $@after = 1;
                convertpcinfo("Alice", 9);
                $@ended = 1;
                end;
            }
            """);
        Assert.Equal("Rune Knight", t.GlobalStr("$@a$"));
        Assert.Equal((20L, 99L), (Num(t, "$@b", 0), Num(t, "$@c", 0))); // no gender: the attached player's (-1)
        Assert.Equal((7, 2), ((int)Single(f, "ReadBook")[1]!, (int)Single(f, "ReadBook")[2]!));
        Assert.Contains(t.Errors, e => e.Contains($"buildin_open_quest_ui: Character {NpcTestApi.CharId} doesn't have quest 2000."));
        var stops = f.Calls.Where(c => c.Method == "StopWalk").Select(c => ((int)c.Args[1]!, (int)c.Args[2]!)).ToList();
        Assert.Equal([(5, 0), (0, 8), (0, 0)], stops);
        Assert.Single(t.Errors, e => e.Contains("buildin_unitstopwalk: Unable to find unit or unit is not walking."));
        var exp = Single(f, "ChangeExp");
        Assert.Equal((-5L, 10L), ((long)exp[1]!, (long)exp[2]!));
        Assert.Contains(t.Errors, e => e.Contains("buildin_getexp2: Called with base and job exp 0."));
        Assert.Equal((7L, 2000007L, 0L), (Num(t, "$@cid", 0), Num(t, "$@aid", 0), Num(t, "$@none", 0)));
        Assert.Equal(1L, Num(t, "$@after", 0));
        Assert.Contains(t.Errors, e => e.Contains("buildin_convertpcinfo: Unknown type 9."));
        Assert.Equal(0L, Num(t, "$@ended", 0));
    }

    [Fact]
    public void GetgroupitemEquipLevelsAndGetnameditem()
    {
        var (t, f) = New();
        f.Handlers["GiveItemGroup"] = a => (int)a[1]! == 5 ? ApiResult.Success : (ApiResult)ResultCode.NotFound;
        f.Handlers["ItemDetail"] = a => (int)a[1]! switch
        {
            1201 => ApiResult<ItemDetail>.Success(new ItemDetail(1201, "Knife", "Knife", 50, 25, 5, 0, 2, 2, 40, 17, 0, 1, 3, 1, 1, 1, 0, 1, 0, 0, 0)),
            2301 => ApiResult<ItemDetail>.Success(new ItemDetail(2301, "Cotton_Shirt", "Cotton Shirt", 10, 5, 4, 0, 2, 16, 10, 0, 10, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0)),
            _ => (ApiResult<ItemDetail>)ResultCode.NotFound,
        };
        var (market, mf) = FakeGroup.Create<IMarketApi>();
        t.Game.Handlers["get_Market"] = _ => market;
        mf.Handlers["GetEquip"] = a => (int)a[1]! switch
        {
            9 => ApiResult<EquipSlotInfo>.Success(new EquipSlotInfo(1201, "Knife", 0, true)),
            7 => ApiResult<EquipSlotInfo>.Success(new EquipSlotInfo(2301, "Cotton Shirt", 0, true)),
            _ => (ApiResult<EquipSlotInfo>)ResultCode.NotFound,
        };
        t.Inventory.Handlers["FindItem"] = a => (string)a[1]! is "1201" or "Knife" ? ApiResult<int>.Success(1201) : (ApiResult<int>)ResultCode.NotFound;
        t.Player.Handlers["GetByName"] = a => (string)a[1]! == "Alice"
            ? ApiResult<PlayerInfo>.Success(new PlayerInfo(0x10002, 2000007, "Alice", 0, 1, 1, 0, 0, 0, 1, 1, 1, 1, new MapPosition("prontera", 1, 1), new MapPosition("prontera", 1, 1), 0))
            : (ApiResult<PlayerInfo>)ResultCode.NotFound;
        t.Click("""
            {
                getgroupitem 5, 1;
                getgroupitem 6;
                $@w = getequipweaponlv(EQI_HAND_R);
                $@w2 = getequipweaponlv(EQI_ARMOR);
                $@a = getequiparmorlv(EQI_ARMOR);
                $@a2 = getequiparmorlv(99);
                $@n = getnameditem("Knife", "Alice");
                $@n2 = getnameditem(1201, "Bob");
                $@n3 = getnameditem(999, "Alice");
                end;
            }
            """);
        var groups = f.Calls.Where(c => c.Method == "GiveItemGroup").Select(c => ((int)c.Args[1]!, (bool)c.Args[2]!)).ToList();
        Assert.Equal([(5, true), (6, false)], groups);
        Assert.Contains(t.Errors, e => e.Contains("buildin_getgroupitem: Invalid group id '6' specified."));
        Assert.Equal((1L, 0L, 1L, 0L), (Num(t, "$@w", 0), Num(t, "$@w2", 0), Num(t, "$@a", 0), Num(t, "$@a2", 0)));
        Assert.Contains(t.Errors, e => e.Contains("buildin_getequiparmorlv: unsupported equip index 99."));
        Assert.Equal((1L, 0L, 0L), (Num(t, "$@n", 0), Num(t, "$@n2", 0), Num(t, "$@n3", 0)));
        var named = (ItemGrant)Single(f, "GiveItem")[1]!;
        Assert.Equal(new ItemGrant(1201, 1, new ItemDetails(1, 0, 0, 0xFE, 0, 0x0002, 0x0001)), named); // CARD0_CREATE, GetWord(char_id)
    }

    [Fact]
    public void CheckcellAndGetbaseexpRatio()
    {
        var (t, f) = New();
        f.Handlers["GetCell"] = a => ApiResult<int>.Success((string)a[1]! == "prontera" && (int)a[4]! == 1 ? 1 : 0);
        f.Handlers["BaseExpRatio"] = a => (int)a[2]! switch
        {
            0 => ApiResult<long>.Success(4_000_000_000L * (int)a[1]! / 100),
            200 => (ApiResult<long>)ResultCode.InvalidArgument,
            _ => (ApiResult<long>)ResultCode.NotFound,
        };
        t.Click("""
            {
                $@c = checkcell("prontera", 150, 150, cell_chkwall);
                $@c2 = checkcell("prontera", 150, 150, cell_chkpass);
                $@r = getbaseexp_ratio(50);
                getbaseexp_ratio(101);
                getbaseexp_ratio(10, 0);
                getbaseexp_ratio(10, 200);
                getbaseexp_ratio(10, 5);
                end;
            }
            """);
        Assert.Equal((1L, 0L, 2_000_000_000L), (Num(t, "$@c", 0), Num(t, "$@c2", 0), Num(t, "$@r", 0)));
        Assert.Contains(t.Errors, e => e.Contains("getbaseexp_ratio: percentage is out of range."));
        Assert.Contains(t.Errors, e => e.Contains("getbaseexp_ratio: level cannot be below 1."));
        Assert.Contains(t.Errors, e => e.Contains("is above maximum base level"));
        Assert.Contains(t.Errors, e => e.Contains("No base experience defined"));
        Assert.Equal(3, f.Calls.Count(c => c.Method == "BaseExpRatio")); // 50, then levels 200 and 5 (101 and 0 stop before)
    }

    [Fact]
    public void DuplicateMakesACopyThatRunsTheSameScriptAndItsOnInit()
    {
        // BUILDIN_FUNC(duplicate) (script.cpp:25685-25789) and npc_duplicate_npc's OnInit (npc.cpp:5876-5881)
        var (t, f) = New();
        var (world, wf) = FakeGroup.Create<IWorldApi>();
        t.Game.Handlers["get_World"] = _ => world;
        wf.Handlers["GetMap"] = a => (string)a[1]! == "prontera"
            ? ApiResult<GameApi.MapInfo>.Success(new GameApi.MapInfo("prontera", 312, 392, true, 0, 0))
            : (ApiResult<GameApi.MapInfo>)ResultCode.NotFound;
        const int copyId = 110_000_077;
        f.Handlers["DuplicateNpc"] = a => ((NpcDuplicateSpec)a[1]!).X < 312
            ? ApiResult<NpcCopy>.Success(new NpcCopy(copyId, "0_3_150_160", NpcTestApi.NpcId))
            : (ApiResult<NpcCopy>)ResultCode.InvalidArgument;
        var code = ScriptTestEnv.Compile("""
            {
                set $@n$, duplicate("test_npc", "prontera", 150, 160, "Copy#2", 111, 4, 2, 3);
                set $@bad$, duplicate("test_npc", "prontera", 400, 160);
                set $@none$, duplicate("nobody", "prontera", 1, 1);
                set $@nomap$, duplicate("test_npc", "nowhere", 1, 1);
                end;
            OnInit:
                set $@init, $@init + 1;
                end;
            }
            """, ParseOptions.UseLabelDb);
        t.Runtime.Register(new NpcScriptEntry(NpcTestApi.NpcId, "test_npc", "test_npc", code));
        Assert.True(t.Runtime.Click(NpcTestApi.NpcId, NpcTestApi.CharId));
        t.Scheduler.RunAll();

        Assert.Equal(("0_3_150_160", "", "", ""), (t.GlobalStr("$@n$"), t.GlobalStr("$@bad$"), t.GlobalStr("$@none$"), t.GlobalStr("$@nomap$")));
        var specs = f.Calls.Where(c => c.Method == "DuplicateNpc").Select(c => (NpcDuplicateSpec)c.Args[1]!).ToList();
        Assert.Equal(new NpcDuplicateSpec("test_npc", "prontera", 150, 160, "Copy#2", 111, 4, 2, 3), specs[0]);
        Assert.Equal(new NpcDuplicateSpec("test_npc", "prontera", 400, 160), specs[1]); // the rest from the source NPC
        Assert.Equal(2, specs.Count); // no call for an unknown NPC or map
        Assert.Same(code, t.Runtime.Npc(copyId)!.Code); // the copy runs its source's script
        Assert.Equal(1, t.Global("$@init")); // only the copy's OnInit ran
        Assert.Contains(t.Errors, e => e.Contains("buildin_duplicate: x coordinate 400 is out of bounds for map prontera[0-312]!"));
        Assert.Contains(t.Errors, e => e.Contains("buildin_duplicate: No such NPC 'nobody'."));
        Assert.Contains(t.Errors, e => e.Contains("buildin_duplicate: map 'nowhere' in not found!"));
    }
    [Fact]
    public void DuplicateDynamicMakesTheAttachedPlayersCopyAndReturnsItsName()
    {
        // BUILDIN_FUNC(duplicate_dynamic) (script.cpp:25790-25821): npc_name2id, script_charid2sd(3), then
        // npc_duplicate_npc_for_player; "" when no copy was made (still SCRIPT_CMD_SUCCESS)
        var (t, f) = New();
        const int copyId = 110_000_078;
        var made = 0;
        f.Handlers["DuplicateNpcForPlayer"] = _ => made++ == 0
            ? ApiResult<NpcCopy>.Success(new NpcCopy(copyId, "0_3_151_160", NpcTestApi.NpcId))
            : (ApiResult<NpcCopy>)ResultCode.Unavailable;
        var code = ScriptTestEnv.Compile("""
            {
                set $@a$, duplicate_dynamic("test_npc");
                set $@b$, duplicate_dynamic("test_npc", getcharid(0));
                set $@c$, duplicate_dynamic("nobody");
                set $@after, 1;
                end;
            OnInit:
                set $@init, $@init + 1;
                end;
            }
            """, ParseOptions.UseLabelDb);
        t.Runtime.Register(new NpcScriptEntry(NpcTestApi.NpcId, "test_npc", "test_npc", code));
        Assert.True(t.Runtime.Click(NpcTestApi.NpcId, NpcTestApi.CharId));
        t.Scheduler.RunAll();

        Assert.Equal(("0_3_151_160", ""), (t.GlobalStr("$@a$"), t.GlobalStr("$@b$")));
        var calls = f.Calls.Where(c => c.Method == "DuplicateNpcForPlayer").ToList();
        Assert.Equal(2, calls.Count); // no call for an unknown NPC
        Assert.All(calls, c => Assert.Equal((NpcTestApi.CharId, "test_npc"), (((CallContext)c.Args[0]!).Subject, (string)c.Args[1]!)));
        Assert.Same(code, t.Runtime.Npc(copyId)!.Code); // the copy runs its source's script
        Assert.Equal(1, t.Global("$@init")); // and its OnInit ran once
        Assert.Contains(t.Errors, e => e.Contains("buildin_duplicate_dynamic: No such NPC 'nobody'."));
        Assert.Equal(1, t.Global("$@after")); // SCRIPT_CMD_FAILURE only reports the source, the script goes on
    }

    [Fact]
    public void DuplicateDynamicFromAnItemScriptFindsTheMapsNpcs()
    {
        // item 23278 (Help Me Shorty): duplicate_dynamic("Shorty#fgtg01") runs with run_script(script, 0, sd->id, 0), and
        // npc_name2id still finds the map's NPCs (script.cpp:25790-25821). ro_server's item host answered "No such NPC"
        // before live batch 22.
        var (t, f) = New();
        const int copyId = 110_000_079;
        f.Handlers["DuplicateNpcForPlayer"] = _ => ApiResult<NpcCopy>.Success(new NpcCopy(copyId, "0_3_128_98", NpcTestApi.NpcId));
        var code = ScriptTestEnv.Compile("""
            {
                end;
            OnInit:
                set $@init, $@init + 1;
                end;
            }
            """, ParseOptions.UseLabelDb);
        t.Runtime.Register(new NpcScriptEntry(NpcTestApi.NpcId, "Shorty#fgtg01", "Shorty#fgtg01", code));
        var runner = ScriptTestEnv.WithParser(_ => new ItemScriptRunner(ScriptTestEnv.Env, (IGameApi)(object)t.Game));
        runner.Share(ScriptTestEnv.Env, t.Runtime.Vars, t.Runtime);
        var log = new List<string>();
        runner.Log = log.Add;
        runner.Run(new ItemScriptContext(NpcTestApi.CharId, 23278, ItemScriptRunKind.Use, "duplicate_dynamic(\"Shorty#fgtg01\");"));
        t.Scheduler.RunAll();

        Assert.DoesNotContain(log, l => l.Contains("No such NPC"));
        var call = Assert.Single(f.Calls, c => c.Method == "DuplicateNpcForPlayer");
        Assert.Equal((NpcTestApi.CharId, "Shorty#fgtg01"), (((CallContext)call.Args[0]!).Subject, (string)call.Args[1]!));
        Assert.Same(code, t.Runtime.Npc(copyId)!.Code);
        Assert.Equal(1, t.Global("$@init"));
    }

    [Fact]
    public void DuplicateDynamicForACharacterThatIsNotOnlineIsAnError()
    {
        var (t, f) = New();
        var code = ScriptTestEnv.Compile("""
            {
                set $@a$, duplicate_dynamic("test_npc", 424242);
                end;
            }
            """, ParseOptions.UseLabelDb);
        t.Runtime.Register(new NpcScriptEntry(NpcTestApi.NpcId, "test_npc", "test_npc", code));
        Assert.True(t.Runtime.Click(NpcTestApi.NpcId, NpcTestApi.CharId));
        t.Scheduler.RunAll();
        Assert.Equal("", t.GlobalStr("$@a$"));
        Assert.DoesNotContain(f.Calls, c => c.Method == "DuplicateNpcForPlayer");
        Assert.Contains(t.Errors, e => e.Contains("buildin_duplicate_dynamic: Player with char id '424242' is not found."));
    }
    [Fact]
    public void EndTellsTheHostTheNpcWasUsed()
    {
        // BUILDIN_FUNC(end) (script.cpp:10503-10507): a dynamic NPC's last_interaction; the host decides whether the NPC is one
        var (t, _) = New();
        var used = new List<int>();
        t.Runtime.Interacted = used.Add;
        var code = ScriptTestEnv.Compile("""
            {
                end;
            }
            """, ParseOptions.UseLabelDb);
        t.Runtime.Register(new NpcScriptEntry(NpcTestApi.NpcId, "test_npc", "test_npc", code));
        Assert.True(t.Runtime.Click(NpcTestApi.NpcId, NpcTestApi.CharId));
        t.Scheduler.RunAll();
        Assert.Equal([NpcTestApi.NpcId], used);
        Assert.Equal(0, t.Runtime.TalkingTo(NpcTestApi.CharId)); // the script ended: sd->npc_id is 0
    }
}
