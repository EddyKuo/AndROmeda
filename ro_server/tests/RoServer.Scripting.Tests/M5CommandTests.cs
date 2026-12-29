// The M5 script commands call the Game API with the right subject and arguments: achievementadd,
// achievementremove, achievementcomplete, achievementexists, achievementinfo, achievementupdate, clan_join,
// clan_leave, marriage, wedding, divorce, ispartneron, getpartnerid, getchildid, getmotherid, getfatherid, adopt;
// and achievement conditions run through AchievementScriptRunner.
using RoServer.GameApi;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Tests;

[Collection(SharedEnvWriters.Name)]
public sealed class M5CommandTests
{
    private static (NpcTestApi T, FakeGroup Ach, FakeGroup Clan, FakeGroup Family) Setup()
    {
        var t = new NpcTestApi();
        var (ach, af) = FakeGroup.Create<IAchievementApi>();
        var (clan, cf) = FakeGroup.Create<IClanApi>();
        var (family, ff) = FakeGroup.Create<IFamilyApi>();
        t.Game.Handlers["get_Achievement"] = _ => ach;
        t.Game.Handlers["get_Clan"] = _ => clan;
        t.Game.Handlers["get_Family"] = _ => family;
        return (t, af, cf, ff);
    }

    [Fact]
    public void AchievementCommands()
    {
        var (t, ach, _, _) = Setup();
        var have = new HashSet<int>();
        ApiResult Known(object?[] a, Func<int, ApiResult> f) => (int)a[1]! >= 128000 ? f((int)a[1]!) : ResultCode.NotFound;
        ach.Handlers["Add"] = a => Known(a, id => have.Add(id) ? ApiResult.Success : ResultCode.Unavailable);
        ach.Handlers["Remove"] = a => Known(a, id => have.Remove(id) ? ApiResult.Success : ResultCode.Unavailable);
        ach.Handlers["Complete"] = a => Known(a, id => { have.Add(id); return ApiResult.Success; });
        ach.Handlers["Exists"] = a => (int)a[1]! >= 128000 ? ApiResult<bool>.Success(have.Contains((int)a[1]!)) : (ApiResult<bool>)ResultCode.NotFound;
        ach.Handlers["Info"] = a => ApiResult<int>.Success((int)a[2]! * 10);
        ach.Handlers["Update"] = a => (int)a[2]! == 99 ? ResultCode.InvalidArgument : ApiResult.Success;
        t.Click("""
            {
                $@a1 = achievementadd(128000);
                $@a2 = achievementadd(128000);
                $@a3 = achievementadd(5);
                $@e1 = achievementexists(128000);
                $@r1 = achievementremove(128000);
                $@e2 = achievementexists(128000);
                $@c1 = achievementcomplete(128001);
                $@i1 = achievementinfo(128001, 11);
                $@u1 = achievementupdate(128001, 1, 4);
                $@u2 = achievementupdate(128001, 99, 4);
                end;
            }
            """);
        Assert.Equal((1, 0, 0), (t.Global("$@a1"), t.Global("$@a2"), t.Global("$@a3")));
        Assert.Equal((1, 1, 0), (t.Global("$@e1"), t.Global("$@r1"), t.Global("$@e2")));
        Assert.Equal((1, 110), (t.Global("$@c1"), t.Global("$@i1")));
        Assert.Equal((1, 0), (t.Global("$@u1"), t.Global("$@u2")));
        Assert.Contains(t.Errors, e => e.Contains("Achievement '5' doesn't exist"));
        Assert.Contains(t.Errors, e => e.Contains("Unknown type '99'"));
        var ctx = (CallContext)ach.Calls[0].Args[0]!;
        Assert.Equal((CallerKind.NpcScript, NpcTestApi.CharId), (ctx.Caller.Kind, ctx.Subject));
        var update = ach.Calls.First(c => c.Method == "Update").Args;
        Assert.Equal((128001, 1, 4), ((int)update[1]!, (int)update[2]!, (int)update[3]!));
    }

    /// <summary>What the mercenary potions, the Homun tablet, Union Of Tribe and the cooking kits run.</summary>
    [Fact]
    public void CompanionAndCookingCommands()
    {
        var (t, _, _, _) = Setup();
        var (merc, mf) = FakeGroup.Create<IMercenaryApi>();
        var (homun, hf) = FakeGroup.Create<IHomunculusApi>();
        var (guild, gf) = FakeGroup.Create<IGuildApi>();
        var (unit, uf) = FakeGroup.Create<IUnitApi>();
        t.Game.Handlers["get_Mercenary"] = _ => merc;
        t.Game.Handlers["get_Homunculus"] = _ => homun;
        t.Game.Handlers["get_Guild"] = _ => guild;
        t.Game.Handlers["get_Unit"] = _ => unit;
        mf.Handlers["Heal"] = _ => ApiResult.Success;
        mf.Handlers["Get"] = _ => ApiResult<MercenaryInfo>.Success(new MercenaryInfo(777, 1, 6017, "Mina", 20, 1, 1, 1, 1, 0, 1, 0, 0, null));
        hf.Handlers["AddIntimacy"] = _ => ApiResult.Success;
        gf.Handlers["GiveExp"] = _ => ApiResult.Success;
        uf.Handlers["StartStatus"] = _ => ApiResult<bool>.Success(true);
        uf.Handlers["OpenCookingList"] = _ => ApiResult.Success;
        t.Click("""
            {
                mercenary_heal 1000,0;
                mercenary_sc_start SC_ASPDPOTION1,1800000,0;
                addhomintimacy 100;
                guildgetexp 1000000;
                cooking 11;
                end;
            }
            """);
        Assert.Empty(t.Errors);
        Assert.Equal((1000, 0), ((int)mf.Calls[0].Args[1]!, (int)mf.Calls[0].Args[2]!));
        var sc = uf.Calls.Single(c => c.Method == "StartStatus").Args;
        Assert.Equal((777, 1_800_000, 10_000), ((int)sc[1]!, (int)sc[3]!, (int)sc[8]!)); // the mercenary's unit, never its master
        Assert.Equal(100, (int)hf.Calls.Single().Args[1]!);
        Assert.Equal(1_000_000L, (long)gf.Calls.Single().Args[1]!);
        Assert.Equal(11, (int)uf.Calls.Single(c => c.Method == "OpenCookingList").Args[1]!);
    }

    [Fact]
    public void ClanCommands()
    {
        var (t, _, clan, _) = Setup();
        var member = 0;
        clan.Handlers["Join"] = a => member == 0 && (int)a[1]! is 1 or 2 ? (member = (int)a[1]!) > 0 ? ApiResult.Success : ResultCode.Unavailable : ResultCode.Unavailable;
        clan.Handlers["Leave"] = _ => member != 0 ? (member = 0) == 0 ? ApiResult.Success : ResultCode.Unavailable : ResultCode.Unavailable;
        t.Click("""{ $@j1 = clan_join(2); $@j2 = clan_join(1); $@l1 = clan_leave(); $@l2 = clan_leave(); end; }""");
        Assert.Equal((1, 0, 1, 0), (t.Global("$@j1"), t.Global("$@j2"), t.Global("$@l1"), t.Global("$@l2")));
        Assert.Equal(2, (int)clan.Calls[0].Args[1]!);
    }

    [Fact]
    public void GetcharidFiveIsTheClanId()
    {
        // script.cpp:8902: getcharid(5) is sd->status.clan_id (live batch 43: ro_server said 0 after clan_join)
        var (t, _, clan, _) = Setup();
        clan.Handlers["Of"] = a => ApiResult<int>.Success(((CallContext)a[0]!).Subject == NpcTestApi.CharId ? 3 : 0);
        t.Click("""{ $@c = getcharid(5); end; }""");
        Assert.Equal(3, t.Global("$@c"));
    }

    [Fact]
    public void FamilyCommands()
    {
        var (t, _, _, family) = Setup();
        var info = new FamilyInfo(0, 0, 0, 0, false);
        family.Handlers["Marry"] = a =>
        {
            if ((string)a[1]! != "Partner" || info.PartnerId != 0) return (ApiResult)ResultCode.Unavailable;
            info = info with { PartnerId = 150002, PartnerOnline = true };
            return ApiResult.Success;
        };
        family.Handlers["Get"] = _ => ApiResult<FamilyInfo>.Success(info);
        family.Handlers["Divorce"] = _ =>
        {
            if (info.PartnerId == 0) return ValueTask.FromResult((ApiResult)ResultCode.Unavailable);
            info = info with { PartnerId = 0, PartnerOnline = false };
            return ValueTask.FromResult(ApiResult.Success);
        };
        family.Handlers["WeddingEffect"] = _ => ApiResult.Success;
        family.Handlers["Adopt"] = a => ApiResult<int>.Success((int)a[2]! == NpcTestApi.CharId ? 2 : 0);
        t.Click("""
            {
                $@m0 = marriage("Nobody");
                $@m1 = marriage("Partner");
                wedding;
                $@p1 = getpartnerid();
                $@o1 = ispartneron();
                $@c1 = getchildid();
                $@f1 = getfatherid();
                $@mo = getmotherid();
                $@ad = adopt("Tester", "Tester");
                $@d1 = divorce();
                $@d2 = divorce();
                $@o2 = ispartneron();
                end;
            }
            """);
        Assert.Equal((0, 1), (t.Global("$@m0"), t.Global("$@m1")));
        Assert.Equal((150002, 1), (t.Global("$@p1"), t.Global("$@o1")));
        Assert.Equal((0, 0, 0), (t.Global("$@c1"), t.Global("$@f1"), t.Global("$@mo")));
        Assert.Equal(2, t.Global("$@ad"));
        Assert.Equal((1, 0, 0), (t.Global("$@d1"), t.Global("$@d2"), t.Global("$@o2")));
        var wedding = family.Calls.Single(c => c.Method == "WeddingEffect").Args;
        Assert.Equal((NpcTestApi.CharId, 0), (((CallContext)wedding[0]!).Subject, (int)wedding[1]!)); // around the attached player
        var adopt = family.Calls.Single(c => c.Method == "Adopt").Args;
        Assert.Equal((NpcTestApi.CharId, NpcTestApi.CharId), ((int)adopt[1]!, (int)adopt[2]!));
    }

    [Fact]
    public void ConditionRunnerReadsArgsAndParams()
    {
        var runner = ScriptTestEnv.WithParser(_ => new AchievementScriptRunner(ScriptTestEnv.Env, null));
        long Params(int type) => type switch { 11 => 120, 19 => 4054, _ => 0 }; // SP_BASELEVEL, SP_CLASS
        Assert.True(runner.Condition(7, "achievement_condition(  BaseLevel >= 99  );", [], Params));
        Assert.False(runner.Condition(7, "achievement_condition(  BaseLevel >= 150  );", [], Params));
        Assert.True(runner.Condition(7, "achievement_condition( ARG0 == 1002 && ARG1 >= 3 );", [1002, 3], Params));
        Assert.False(runner.Condition(7, "achievement_condition( ARG0 == 1002 );", [], Params)); // ARGn are cleared after each run
        Assert.True(runner.Condition(7, "achievement_condition( Class == 4054 );", [], Params));
    }
}
