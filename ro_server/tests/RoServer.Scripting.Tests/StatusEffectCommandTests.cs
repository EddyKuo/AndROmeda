// Status changes, effects, positions, resets and monster info: Scripting/Commands/ScStart.cs, Removespecialeffect.cs,
// Getmapxy.cs, Resetlvl.cs and Getmonsterinfo.cs over fake Game API groups (CommandEnv). Expected values follow rathena
// src/map/script.cpp (commit 1c33058); BUILDIN_FUNC lines next to each test.
using RoServer.GameApi;

namespace RoServer.Scripting.Tests;

public sealed class StatusEffectCommandTests
{
    // field n of the template is n (2..28), so getmonsterinfo(type) reads back its type
    private static readonly MonsterTemplate Poring = new(1002, "Poring", 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18,
        19, 20, 21, 22, 23, 24, 25, 26, 27, 28);

    private static ApiResult<MonsterTemplate> Template(object?[] a) =>
        (int)a[1]! == 1002 || (string?)a[2] == "PORING" ? ApiResult<MonsterTemplate>.Success(Poring) : (ApiResult<MonsterTemplate>)ResultCode.NotFound;

    [Fact]
    public void ScStartFormsAndTargets()
    {
        var e = new CommandEnv()
            .On("Skill", "StartStatus", a => (int)a[1]! == 999 ? (ApiResult<bool>)ResultCode.InvalidArgument : ApiResult<bool>.Success(true))
            .On("Unit", "StartStatus", a => (int)a[1]! == 1 ? (ApiResult<bool>)ResultCode.NotFound : ApiResult<bool>.Success(true));
        e.Click("""
            {
                sc_start SC_BLESSING, 1000, 10;
                sc_start SC_BLESSING, 1000, 10, 5000, 2; // SCSTART_NOTICKDEF
                sc_start2 SC_POISON, 2000, 1, 2, 20000;
                sc_start4 SC_ENDURE, 3000, 1, 2, 3, 4, 9000, 0, 5000;
                sc_start SC_BLESSING, 1000, 10, 10000, 0, 1;
                sc_start 999, 1, 1;
                end;
            }
            """);
        // script.cpp:12401-12466: rate 10000 and SCSTART_NOAVOID unless given; a unit id after the flag
        var skill = e.Calls("Skill", "StartStatus");
        Assert.Equal((1000, 10, 0, 10000, 1), ((int)skill[0][2]!, (int)skill[0][3]!, (int)skill[0][4]!, (int)skill[0][7]!, (int)skill[0][8]!));
        Assert.Equal((5000, 2), ((int)skill[1][7]!, (int)skill[1][8]!));
        Assert.Equal((1, 2, 10000), ((int)skill[2][3]!, (int)skill[2][4]!, (int)skill[2][7]!)); // rate min(20000, 10000)
        var unit = e.Calls("Unit", "StartStatus");
        Assert.Equal((5000, 1, 2, 3, 4, 9000, 0), ((int)unit[0][1]!, (int)unit[0][4]!, (int)unit[0][5]!, (int)unit[0][6]!, (int)unit[0][7]!,
            (int)unit[0][8]!, (int)unit[0][9]!));
        Assert.Equal(1, (int)unit[1][1]!); // not found: nothing more
        Assert.Contains(e.Errors, m => m.Contains("buildin_sc_start: InvalidArgument"));
    }

    [Fact]
    public void ScEndAndScEndClass()
    {
        var e = new CommandEnv()
            .On("Unit", "EndStatus", a => (int)a[2]! switch { 1 => (ApiResult)ResultCode.InvalidArgument, 2 => ResultCode.Unavailable, _ => ApiResult.Success })
            .On("Unit", "EndClassStatuses", a => (int)a[1]! == 9999 ? (ApiResult)ResultCode.InvalidArgument : ApiResult.Success);
        e.Click("""
            {
                sc_end SC_BLESSING;
                sc_end SC_BLESSING, 5000;
                sc_end 1;
                sc_end 2;
                sc_end_class;
                sc_end_class getcharid(0), 9999;
                end;
            }
            """);
        // script.cpp:12471-12519: the attached player (unit 0 here) or the unit given
        Assert.Equal([0, 5000, 0, 0], e.Calls("Unit", "EndStatus").Select(a => (int)a[1]!));
        Assert.Contains(e.Errors, m => m.Contains("buildin_sc_end: Unknown status change 1."));
        Assert.Contains(e.Errors, m => m.Contains("buildin_sc_end: Status 2 cannot be cleared."));
        Assert.Equal([0, 9999], e.Calls("Unit", "EndClassStatuses").Select(a => (int)a[1]!)); // 12525-12547
        Assert.Contains(e.Errors, m => m.Contains("buildin_sc_end_class: Invalid job ID '9999' given."));
    }

    [Fact]
    public void WithoutAPlayerStatusChangesDoNothing()
    {
        var e = new CommandEnv();
        e.Click("""{ detachrid; sc_start SC_BLESSING, 1000, 10; sc_end SC_BLESSING; $@done = 1; end; }""");
        Assert.Equal(1L, e.Num("$@done"));
        Assert.Empty(e.Calls("Skill", "StartStatus"));
        Assert.Empty(e.Calls("Unit", "EndStatus"));
    }

    [Fact]
    public void TransformByNameOrId()
    {
        var e = new CommandEnv().On("Monster", "Template", a => Template(a))
            .On("Unit", "Transform", a => (int)a[2]! == 1 ? (ApiResult)ResultCode.InvalidArgument : ApiResult.Success);
        e.Click("""
            {
                transform "PORING", 5000;
                active_transform 1002, 6000, SC_BLESSING, 1, 2, 3, 4;
                transform 1002, 0;
                transform 1002, 1;
                transform "NOPE", 5000;
                transform 9, 5000;
                end;
            }
            """);
        var calls = e.Calls("Unit", "Transform"); // tick 0: nothing (BUILDIN_FUNC(montransform))
        Assert.Equal(3, calls.Count);
        Assert.Equal((1002, 5000, -1, false), ((int)calls[0][1]!, (int)calls[0][2]!, (int)calls[0][3]!, (bool)calls[0][8]!));
        Assert.Equal((6000, 1, 4, true), ((int)calls[1][2]!, (int)calls[1][4]!, (int)calls[1][7]!, (bool)calls[1][8]!));
        Assert.Contains(e.Errors, m => m.Contains("buildin_montransform: InvalidArgument"));
        Assert.Contains(e.Errors, m => m.Contains("Attempted to use non-existing monster 'NOPE'."));
        Assert.Contains(e.Errors, m => m.Contains("Attempted to use non-existing monster of ID '9'."));
    }

    [Fact]
    public void TransformNeedsAPlayer()
    {
        var e = new CommandEnv();
        e.Click("""{ detachrid; transform 1002, 5000; end; }""");
        Assert.Contains(e.Errors, m => m.Contains("buildin_transform: fatal error ! player not attached!"));
    }

    [Fact]
    public void RemovespecialeffectBothForms()
    {
        var e = new CommandEnv().Ok("Unit", "RemoveEffect")
            .On("Npc", "Find", a => (string)a[1]! == "other" ? ApiResult<int>.Success(9001) : (ApiResult<int>)ResultCode.NotFound);
        e.Click("""
            {
                removespecialeffect EF_HIT1;
                removespecialeffect EF_HIT1, SELF, "other";
                removespecialeffect EF_HIT1, ALL_CLIENT;
                removespecialeffect2 EF_HIT2;
                removespecialeffect2 EF_HIT2, SELF, "Tester";
                removespecialeffect -1;
                removespecialeffect EF_HIT1, AREA, "nobody";
                removespecialeffect2 EF_HIT2, AREA, "Nobody";
                end;
            }
            """);
        var calls = e.Calls("Unit", "RemoveEffect");
        // script.cpp:15652-15719: the NPC (or the named one) for removespecialeffect, the player for removespecialeffect2
        Assert.Equal([(NpcTestApi.NpcId, NpcTalkTarget.Area), (9001, NpcTalkTarget.Self), (NpcTestApi.NpcId, NpcTalkTarget.All),
            (NpcTestApi.AccountId, NpcTalkTarget.Area), (NpcTestApi.AccountId, NpcTalkTarget.Self)],
            calls.Select(a => ((int)a[1]!, (NpcTalkTarget)a[3]!)));
        Assert.Contains(e.Errors, m => m.Contains("buildin_removespecialeffect: unsupported effect id -1."));
        Assert.Contains(e.Errors, m => m.Contains("buildin_removespecialeffect: unknown npc nobody."));
        Assert.Contains(e.Errors, m => m.Contains("Player with nick 'Nobody' is not found."));
    }

    [Fact]
    public void SelfIsSendTarget24()
    {
        // clif.hpp:80-112 enum send_target: ..., DUEL 22, DUEL_WOS 23, SELF 24; script_constants.hpp:3745 export_constant(SELF).
        // specialeffect EF_..., SELF is used by rathena's NPCs (npc/re/jobs/3-1/rune_knight.txt) to show the effect to the
        // player alone (clif_specialeffect with SELF).
        var e = new CommandEnv().Ok("Npc", "Effect");
        e.Click("""{ specialeffect EF_HEAL, SELF; specialeffect2 EF_HEAL2, SELF; specialeffect EF_HEAL, 22; end; }""");
        Assert.Equal([NpcTalkTarget.Self, NpcTalkTarget.Self, NpcTalkTarget.Area], e.Calls("Npc", "Effect").Select(a => (NpcTalkTarget)a[3]!));
    }

    [Fact]
    public void IsnpccloakedItemUseAndIsequippedcnt()
    {
        var e = new CommandEnv()
            .On("Npc", "Find", a => (string)a[1]! == "other" ? ApiResult<int>.Success(9001) : (ApiResult<int>)ResultCode.NotFound)
            .On("Unit", "IsNpcCloaked", a => ApiResult<bool>.Success((int)a[1]! == 9001))
            .Ok("Unit", "SetItemUse")
            .On("Unit", "EquippedCount", a => ApiResult<int>.Success(((IReadOnlyList<int>)a[1]!).Count));
        e.Click("""
            {
                $@a = isnpccloaked(); $@b = isnpccloaked("other"); $@c = isnpccloaked("other", getcharid(0));
                disable_items; enable_items;
                $@n = isequippedcnt(4001, 4001, 0, -3, 4002);
                $@d = isnpccloaked("nobody");
                end;
            }
            """);
        Assert.Equal((0L, 1L, 1L), (e.Num("$@a"), e.Num("$@b"), e.Num("$@c")));
        Assert.Equal([false, true], e.Calls("Unit", "SetItemUse").Select(a => (bool)a[1]!));
        Assert.Equal(2L, e.Num("$@n")); // script.cpp:16722-16764: each id once, 0 and below skipped
        Assert.Contains(e.Errors, m => m.Contains("buildin_isnpccloaked: nobody is a non-existing NPC."));
    }

    [Fact]
    public void IsequippedcntAndItemUseWithoutAPlayer()
    {
        var e = new CommandEnv();
        e.Click("""{ detachrid; disable_items; $@n = 5; $@n = isequippedcnt(4001); end; }""");
        Assert.Equal(0L, e.Num("$@n"));
        Assert.Empty(e.Calls("Unit", "SetItemUse"));
    }

    [Fact]
    public void GetmapxyOfPlayersAndNpcs()
    {
        var e = new CommandEnv()
            .On("Npc", "Find", a => (string)a[1]! == "other" ? ApiResult<int>.Success(9001) : (ApiResult<int>)ResultCode.NotFound)
            .On("Npc", "Get", a => (int)a[1]! == 9001
                ? ApiResult<NpcInfo>.Success(new NpcInfo(9001, TextBytes.From("Other"), "other", "a_very_long_map_name_x", 33, 44, 0, 111, true, false, false))
                : (ApiResult<NpcInfo>)ResultCode.NotFound);
        e.Click("""
            {
                $@r1 = getmapxy($@m1$, $@x1, $@y1);
                $@r2 = getmapxy(@m2$, @x2, @y2, BL_PC, "Tester");
                $@m2$ = @m2$; $@x2 = @x2;
                $@r3 = getmapxy(.@m3$, .@x3, .@y3, BL_PC, getcharid(3));
                $@r4 = getmapxy($@m4$, $@x4, $@y4, BL_PC, "Nobody");
                $@r5 = getmapxy($@m5$, $@x5, $@y5, BL_PET);
                $@r6 = getmapxy($@m6$, $@x6, $@y6, BL_NPC, "other");
                end;
            }
            """);
        e.T.Scheduler.RunAll();
        // script.cpp:16451-16596: 0 found, -1 not found; the map name is cut to MAP_NAME_LENGTH - 1
        Assert.Equal((0L, "prontera", 150L, 180L), (e.Num("$@r1"), e.Str("$@m1$"), e.Num("$@x1"), e.Num("$@y1")));
        Assert.Equal((0L, "prontera", 150L), (e.Num("$@r2"), e.Str("$@m2$"), e.Num("$@x2")));
        Assert.Equal((0L, -1L, -1L), (e.Num("$@r3"), e.Num("$@r4"), e.Num("$@r5")));
        Assert.Equal(("a_very_long_map", 33L, 44L), (e.Str("$@m6$"), e.Num("$@x6"), e.Num("$@y6")));
    }

    [Theory]
    [InlineData("$@r = getmapxy(1, $@x, $@y);", "mapname value is not a variable.")]
    [InlineData("$@r = getmapxy($@m$, 1, $@y);", "mapx value is not a variable.")]
    [InlineData("$@r = getmapxy($@m$, $@x, 1);", "mapy value is not a variable.")]
    [InlineData("$@r = getmapxy($@m, $@x, $@y);", "$@m is not a string variable.")]
    [InlineData("$@r = getmapxy($@m$, $@x$, $@y);", "$@x$ is a string variable, should be an INT.")]
    [InlineData("$@r = getmapxy($@m$, $@x, $@y, 12345);", "buildin_getmapxy: Invalid type 12345.")]
    public void GetmapxyChecksItsArguments(string line, string message)
    {
        var e = new CommandEnv();
        e.Click("{ " + line + " end; }");
        Assert.Contains(e.Errors, m => m.Contains(message));
        Assert.Equal(-1L, e.Num("$@r"));
    }

    [Fact]
    public void ResetsReputationFaithAndBank()
    {
        var e = new CommandEnv()
            .Ok("Unit", "SetOption", "ResetLevel", "ResetStats")
            .On("Skill", "ResetSkills", ApiResult<int>.Success(3))
            .On("Unit", "ReputationPoints", a => (long)a[1]! == 1 ? ApiResult<long>.Success(40) : (ApiResult<long>)ResultCode.NotFound)
            .On("Unit", "AddReputationPoints", a => (long)a[1]! == 1 ? ApiResult<long>.Success(50) : (ApiResult<long>)ResultCode.NotFound)
            .On("Unit", "MercenaryFaith", a => (int)a[1]! == 1 ? ApiResult<int>.Success(12) : (ApiResult<int>)ResultCode.InvalidArgument)
            .On("Unit", "AddMercenaryFaith", a => (int)a[1]! == 1 ? ApiResult.Success : (ApiResult)ResultCode.InvalidArgument)
            .On("Unit", "OpenBank", ApiResult.Success);
        e.Click("""
            {
                setoption Option_Cart;
                setoption Option_Cart, 0;
                resetlvl 1;
                resetstatus;
                resetskill;
                $@rep = get_reputation_points(1);
                add_reputation_points 1, 10;
                add_reputation_points 7, 10;
                $@f = mercenary_get_faith(1); $@g = mercenary_get_faith(9);
                mercenary_set_faith 1, 5;
                mercenary_set_faith 9, 5;
                openbank;
                end;
            }
            """);
        var opts = e.Calls("Unit", "SetOption"); // script.cpp:10589-10616: no flag means "set"
        Assert.Equal([(int?)null, 0], opts.Select(a => (int?)a[2]));
        Assert.Equal(1, (int)e.Single("Unit", "ResetLevel")[1]!);
        Assert.Single(e.Calls("Unit", "ResetStats"));
        Assert.Single(e.Calls("Skill", "ResetSkills"));
        Assert.Equal((40L, 12L, 0L), (e.Num("$@rep"), e.Num("$@f"), e.Num("$@g")));
        Assert.Contains(e.Errors, m => m.Contains("buildin_set_reputation_points: Unknown reputation type 7.")); // 27281-27332
        Assert.Contains(e.Errors, m => m.Contains("buildin_mercenary_set_faith: Invalid guild '9'.")); // 20891-20924
        Assert.Single(e.Calls("Unit", "OpenBank"));
    }

    [Fact]
    public void OpenbankWhenBankingIsOff()
    {
        var e = new CommandEnv().On("Unit", "OpenBank", (ApiResult)ResultCode.Unavailable);
        e.Click("""{ openbank; end; }""");
        Assert.Contains(e.Errors, m => m.Contains("buildin_openbank: banking is disabled.")); // script.cpp:27080-27099
    }

    [Fact]
    public void GetmonsterinfoReadsEveryField()
    {
        var e = new CommandEnv().On("Monster", "Template", a => Template(a));
        e.Click("""
            {
                for (.@i = 2; .@i <= 29; .@i++) $@v[.@i] = getmonsterinfo(1002, .@i);
                $@name$ = getmonsterinfo("PORING", MOB_NAME);
                $@none$ = getmonsterinfo(9, MOB_NAME);
                $@none = getmonsterinfo(9, MOB_LV);
                $@bad = 5;
                $@bad = getmonsterinfo(1002, 99);
                $@after = 1;
                end;
            }
            """);
        // script.cpp:18705-18768 with e_monsterinfo_types (script.hpp:360-390)
        Assert.Equal(Enumerable.Range(2, 27).Select(i => (long)i).Append(1002L), Enumerable.Range(2, 28).Select(i => e.Num("$@v", (uint)i)));
        Assert.Equal(("Poring", "null", -1L), (e.Str("$@name$"), e.Str("$@none$"), e.Num("$@none")));
        Assert.Contains(e.Errors, m => m.Contains("buildin_getmonsterinfo: Invalid getmonsterinfo type '99'."));
        Assert.Equal(0L, e.Num("$@after")); // st->state = END
    }
}
