using RoServer.GameApi;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Tests;

/// <summary>The dialog and town NPC command adapters (M3-1) over NpcRuntime with a fake Game API.</summary>
public sealed class NpcCommandTests
{
    private static readonly object Ok = ApiResult.Success;
    private static object Pick(int n) => ApiResult<int>.Success(n);

    [Fact]
    public void MesNextCloseWaitsForThePlayerEachTime()
    {
        var t = new NpcTestApi();
        t.Click("""{ mes "Hello"; mes "a","b"; next; mes "Again"; close; $@mnc_after = 1; end; }""");
        Assert.Equal(["open 110000001", "mes Hello", "mes a", "mes b", "next"], t.Dialog.Log);
        Assert.True(t.Runtime.IsBusy(NpcTestApi.CharId));

        t.Answer(Ok);
        Assert.Equal("close", t.Dialog.Waiting);
        Assert.Contains("mes Again", t.Dialog.Log);

        t.Answer(Ok);
        Assert.False(t.Runtime.IsBusy(NpcTestApi.CharId));
        Assert.Equal(0, t.Global("$@mnc_after")); // close ends the script
        Assert.Empty(t.Errors);
    }

    [Fact]
    public void NextCancelledEndsTheScript()
    {
        var t = new NpcTestApi();
        t.Click("""{ mes "x"; next; $@nc_after = 1; end; }""");
        t.Answer(ResultCode.Cancelled);
        Assert.Equal(0, t.Global("$@nc_after"));
        Assert.False(t.Runtime.IsBusy(NpcTestApi.CharId));
    }

    [Fact]
    public void NextWithoutMesFailsAndGoesOn()
    {
        var t = new NpcTestApi();
        t.Click("""{ next; $@nm_after = 1; end; }""");
        Assert.Equal(1, t.Global("$@nm_after"));
        Assert.Contains(t.Errors, e => e.Contains("There is no mes active"));
        Assert.Contains("release", t.Dialog.Log); // the end of the script releases the session, nothing sent
    }

    [Fact]
    public void SelectReturnsTheOptionCountingGroupedOptions()
    {
        var t = new NpcTestApi();
        t.Click("""{ mes "?"; .@s = select("A:B", "", "C"); $@sel_r = .@s; $@sel_m = @menu; close; }""");
        Assert.Contains("menu A:B::C", t.Dialog.Log);
        t.Answer(Pick(3)); // the third shown option is C, option 4 of all
        Assert.Equal(4, t.Global("$@sel_r"));
        Assert.Equal(4, t.Global("$@sel_m"));
    }

    [Fact]
    public void SelectCancelEndsTheScript()
    {
        var t = new NpcTestApi();
        t.Click("""{ mes "?"; select("A", "B"); $@selc_after = 1; close; }""");
        t.Dialog.CancelMenu();
        t.Scheduler.RunAll();
        Assert.Equal(0, t.Global("$@selc_after"));
        Assert.False(t.Runtime.IsBusy(NpcTestApi.CharId));
    }

    [Fact]
    public void InvalidMenuAnswerEndsTheScript()
    {
        var t = new NpcTestApi();
        t.Click("""{ mes "?"; select("A", "B"); $@seli_after = 1; close; }""");
        t.Answer(Pick(7));
        Assert.Equal(0, t.Global("$@seli_after"));
        Assert.Contains(t.Errors, e => e.Contains("Invalid menu selection"));
    }

    [Fact]
    public void MenuJumpsToTheLabelOfThePick()
    {
        var t = new NpcTestApi();
        t.Click("""
            {
                mes "?";
                menu "One",L_One,"",L_Two,"Two:Three",L_Two;
            L_One:
                $@menu_r = 1;
                end;
            L_Two:
                $@menu_r = 2;
                $@menu_m = @menu;
                end;
            }
            """);
        Assert.Contains("menu One:Two:Three", t.Dialog.Log);
        t.Answer(Pick(3)); // "Three": the third option of all is the empty one, so @menu is 4
        Assert.Equal(2, t.Global("$@menu_r"));
        Assert.Equal(4, t.Global("$@menu_m"));
    }

    [Fact]
    public void PromptCancelReturns255AndTalksOn()
    {
        var t = new NpcTestApi();
        t.Click("""{ mes "?"; $@pr_r = prompt("A", "B"); mes "after"; close; }""");
        t.Dialog.CancelMenu();
        t.Scheduler.RunAll();
        Assert.Equal(255, t.Global("$@pr_r"));
        Assert.Equal(2, t.Dialog.Log.Count(l => l.StartsWith("open")));
        Assert.Contains("mes after", t.Dialog.Log);
        Assert.Equal("close", t.Dialog.Waiting);
    }

    [Fact]
    public void InputCapsNumbersAndReportsTheRange()
    {
        var t = new NpcTestApi();
        t.Click("""{ mes "?"; $@in_ret = input(.@n, 1, 10); $@in_n = .@n; input .@s$; $@in_s$ = .@s$; close; }""");
        Assert.Equal("number", t.Dialog.Waiting);
        t.Answer(ApiResult<int>.Success(50));
        Assert.Equal(10, t.Global("$@in_n"));
        Assert.Equal(1, t.Global("$@in_ret"));
        Assert.Equal("text", t.Dialog.Waiting);
        t.Answer(ApiResult<TextBytes>.Success(TextBytes.From("Poring")));
        Assert.Equal("Poring", t.GlobalStr("$@in_s$"));
    }

    [Fact]
    public void Close2KeepsTheSessionForCutin()
    {
        var t = new NpcTestApi();
        t.Click("""{ cutin "kafra_01",2; mes "bye"; close2; cutin "",255; $@c2_after = 1; end; }""");
        Assert.Equal("close", t.Dialog.Waiting);
        t.Answer(Ok);
        // end sends clif_scriptclose again unless callshop is set (BUILDIN end, script.cpp:10512-10518)
        Assert.Equal(["open 110000001", "cutin kafra_01,2", "mes bye", "close2", "cutin ,255", "close2", "release"], t.Dialog.Log);
        Assert.Equal(1, t.Global("$@c2_after"));
    }

    [Fact]
    public void Close3ClearsTheCutinWhenClosed()
    {
        var t = new NpcTestApi();
        t.Click("""{ mes "bye"; close3; }""");
        t.Answer(Ok);
        Assert.Contains("cutin ,255", t.Dialog.Log);
        Assert.False(t.Runtime.IsBusy(NpcTestApi.CharId));
    }

    [Fact]
    public void StrcharinfoNameAndMap()
    {
        var t = new NpcTestApi();
        var (social, f) = FakeGroup.Create<ISocialApi>();
        t.Game.Handlers["get_Social"] = _ => social;
        f.Handlers["Of"] = _ => ApiResult<int>.Success(0); // in no party
        t.Click("""{ $@sci_0$ = strcharinfo(0); $@sci_1$ = strcharinfo(1); $@sci_3$ = strcharinfo(3); end; }""");
        Assert.Equal("Tester", t.GlobalStr("$@sci_0$"));
        Assert.Equal("", t.GlobalStr("$@sci_1$"));
        Assert.Equal("prontera", t.GlobalStr("$@sci_3$"));
    }

    [Fact]
    public void NpctalkPassesTargetAndColor()
    {
        var t = new NpcTestApi();
        t.Runtime.Register(new NpcScriptEntry(42, "Other", "Other", ScriptTestEnv.Compile("{ end; }")));
        t.Click("""{ npctalk "Hi"; npctalk "Map","Other",BC_MAP,0xFF0000; npctalk "Nobody","Missing"; end; }""");
        var talks = t.Npc.Calls.Where(c => c.Method == "Talk").ToList();
        Assert.Equal(2, talks.Count);
        Assert.Equal((NpcTestApi.NpcId, "Hi", NpcTalkTarget.Area, 0xFFFFFF), ((int)talks[0].Args[1]!, talks[0].Args[2]!.ToString(), (NpcTalkTarget)talks[0].Args[3]!, (int)talks[0].Args[4]!));
        Assert.Equal((42, "Map", NpcTalkTarget.Map, 0xFF0000), ((int)talks[1].Args[1]!, talks[1].Args[2]!.ToString(), (NpcTalkTarget)talks[1].Args[3]!, (int)talks[1].Args[4]!));
    }

    [Fact]
    public void EmotionOnTheNpcOrATarget()
    {
        var t = new NpcTestApi();
        t.Click("""{ emotion ET_SURPRISE; emotion ET_HELP, 2000001; emotion 200; end; }""");
        var calls = t.Npc.Calls.Where(c => c.Method == "Emotion").Select(c => ((int)c.Args[1]!, (int)c.Args[2]!)).ToList();
        Assert.Equal(NpcTestApi.NpcId, calls[0].Item1);
        Assert.Equal(0, calls[0].Item2);
        Assert.Equal(NpcTestApi.AccountId, calls[1].Item1);
        Assert.Equal(2, calls.Count);
        Assert.Contains(t.Errors, e => e.Contains("Unknown emotion 200"));
    }

    [Fact]
    public void ItemsAreGivenTakenAndCounted()
    {
        var t = new NpcTestApi();
        t.Click("""{ getitem 501, 2; getitem "Jellopy", 1; $@ic = countitem(909); $@ic2 = countitem("Red_Potion"); delitem 909, 3; $@id_after = 1; end; }""");
        var gives = t.Inventory.Calls.Where(c => c.Method == "Give").Select(c => (ItemAmount)c.Args[1]!).ToList();
        Assert.Equal([new ItemAmount(501, 2), new ItemAmount(909, 1)], gives);
        Assert.All(t.Inventory.Calls.Where(c => c.Method == "Give"), c => Assert.Equal(NpcTestApi.CharId, ((CallContext)c.Args[0]!).Subject));
        Assert.Equal(3, t.Global("$@ic"));
        Assert.Equal(0, t.Global("$@ic2"));
        Assert.Contains(t.Inventory.Calls, c => c.Method == "Take" && (ItemAmount)c.Args[1]! == new ItemAmount(909, 3));
        Assert.Equal(1, t.Global("$@id_after"));
    }

    [Fact]
    public void EndAfterCallshopLeavesTheShopWindowOpen()
    {
        // callshop sets sd->state.callshop (script.cpp:18192-18194); end then clears it instead of clif_scriptclose
        // (script.cpp:10512-10518), and the next end closes again
        var t = new NpcTestApi();
        var (unit, f) = FakeGroup.Create<IUnitApi>();
        t.Game.Handlers["get_Unit"] = _ => unit;
        f.Handlers["CallShop"] = _ => ApiResult<bool>.Success(true);
        t.Click("""{ mes "shop"; callshop "Shop", 1; end; }""");
        Assert.DoesNotContain("close2", t.Dialog.Log);
        t.Click("""{ mes "bye"; end; }""");
        Assert.Contains("close2", t.Dialog.Log);
    }

    [Fact]
    public void EndAfterCallshopOfAMarketStillCloses()
    {
        // a marketshop leaves sd->state.callshop unset (script.cpp:18203-18215), so end sends clif_scriptclose: rAthena's
        // second ZC_CLOSE_DIALOG after ZC_NPC_MARKET_OPEN (Hakhim#2 in payon, live comparison 2026-12-15)
        var t = new NpcTestApi();
        var (unit, f) = FakeGroup.Create<IUnitApi>();
        t.Game.Handlers["get_Unit"] = _ => unit;
        f.Handlers["CallShop"] = _ => ApiResult<bool>.Success(false);
        t.Click("""{ mes "market"; close2; callshop "Market", 0; end; }""");
        t.Answer(Ok);
        Assert.Equal(["open 110000001", "mes market", "close2", "close2", "release"], t.Dialog.Log);
    }

    [Fact]
    public void DelitemShortEndsTheScriptAndClosesTheWindow()
    {
        var t = new NpcTestApi();
        t.Click("""{ mes "pay"; delitem 909, 5; $@ids_after = 1; close; }""");
        Assert.Equal(0, t.Global("$@ids_after"));
        // st->state = END; clif_scriptclose: the close button, not ZC_CLEAR_DIALOG (script.cpp:8646-8650)
        Assert.Equal(["open 110000001", "mes pay", "close2", "release"], t.Dialog.Log);
        Assert.False(t.Runtime.IsBusy(NpcTestApi.CharId));
    }

    [Fact]
    public void UnknownItemIsAnError()
    {
        var t = new NpcTestApi();
        t.Click("""{ getitem 99999999, 1; $@gu_after = 1; end; }""");
        Assert.Equal(1, t.Global("$@gu_after"));
        Assert.Contains(t.Errors, e => e.Contains("Nonexistant item 99999999"));
        Assert.DoesNotContain(t.Inventory.Calls, c => c.Method == "Give");
    }

    [Fact]
    public void WarpGoesThroughMovement()
    {
        var t = new NpcTestApi();
        t.Click("""{ warp "geffen",119,59; warp "SavePoint",0,0; warp "Random",0,0; end; }""");
        var to = t.Movement.Calls.Where(c => c.Method == "Warp").Select(c => (MapPosition)c.Args[1]!).ToList();
        Assert.Equal([new MapPosition("geffen", 119, 59), new MapPosition("izlude", 128, 114), new MapPosition("prontera", 0, 0)], to);
    }

    [Fact]
    public void ParamsReadAndZenyIsSet()
    {
        var t = new NpcTestApi();
        t.Click("""{ $@pr_lv = BaseLevel; $@pr_rp = readparam(bStr); $@pr_jl = readparam(JobLevel, "Tester"); $@pr_zeny = Zeny; set Zeny, Zeny - 300; end; }""");
        Assert.Equal(12, t.Global("$@pr_lv"));
        Assert.Equal(9, t.Global("$@pr_rp"));
        Assert.Equal(7, t.Global("$@pr_jl"));
        Assert.Equal(1000, t.Global("$@pr_zeny"));
        Assert.Equal(700, t.Zeny);
        Assert.Empty(t.Errors);
    }

    [Fact]
    public void BaseClassAndOtherParamsComeFromPlayerReadParam()
    {
        // pc.cpp:10218-10220: BaseJob is SP_BASESECOND (119), BaseClass SP_BASEFIRST (120); the thief skill quest reads
        // BaseClass == Job_Thief (npc/quests/skills/thief_skills.txt:20)
        var t = new NpcTestApi();
        t.Player.Handlers["ReadParam"] = a => ApiResult<long>.Success((int)a[2]! switch { 119 => 12, 120 => 6, 21 => 1, _ => 0 });
        t.Click("""{ $@bp_job = BaseJob; $@bp_class = BaseClass; $@bp_sex = Sex; if (BaseClass == Job_Thief) $@bp_thief = 1; end; }""");
        Assert.Equal(12, t.Global("$@bp_job"));
        Assert.Equal(6, t.Global("$@bp_class"));
        Assert.Equal(1, t.Global("$@bp_sex"));
        Assert.Equal(1, t.Global("$@bp_thief"));
        Assert.Empty(t.Errors);
    }

    [Fact]
    public void SkillPermLearnsTheSkillAndATemporaryGrantGoesToAddTemporarySkill()
    {
        // script.cpp:10372-10392 -> pc.cpp:5453-5464 ADDSKILL_PERMANENT: Stone Fling's quest NPC
        // (npc/quests/skills/thief_skills.txt:347) runs skill "TF_THROWSTONE",1,SKILL_PERM
        var t = new NpcTestApi();
        var (unit, uf) = FakeGroup.Create<IUnitApi>();
        var (skill, sf) = FakeGroup.Create<ISkillApi>();
        t.Game.Handlers["get_Unit"] = _ => unit;
        t.Game.Handlers["get_Skill"] = _ => skill;
        uf.Handlers["SkillId"] = a => ApiResult<int>.Success((string)a[1]! switch { "TF_THROWSTONE" or "152" => 152, "AL_TELEPORT" => 26, _ => 0 });
        sf.Handlers["SetSkill"] = _ => ApiResult.Success;
        // ADDSKILL_TEMP outside status_calc_pc: the Game API answers Unavailable and the command logs it (pc.cpp:5466-5475)
        sf.Handlers["AddTemporarySkill"] = _ => (ApiResult)ResultCode.Unavailable;
        t.Click("""{ skill "TF_THROWSTONE",1,SKILL_PERM; skill 152,1,SKILL_PERM_GRANT; skill "AL_TELEPORT",1; skill "NO_SUCH",1,0; end; }""");
        var sets = sf.Calls.Where(c => c.Method == "SetSkill").Select(c => ((int)c.Args[1]!, (int)c.Args[2]!)).ToList();
        Assert.Equal([(152, 1), (152, 1)], sets);
        Assert.Equal([(26, 1, false)], sf.Calls.Where(c => c.Method == "AddTemporarySkill").Select(c => ((int)c.Args[1]!, (int)c.Args[2]!, (bool)c.Args[3]!)).ToList());
        Assert.Equal(2, t.Errors.Count); // AL_TELEPORT not granted outside an equipment script; NO_SUCH not in the skill db
        Assert.Contains("AL_TELEPORT,1,1", t.Errors[0]);
        Assert.Contains("NO_SUCH does not exist", t.Errors[1]);
    }

    [Fact]
    public void NegativeZenyFailsLikePcSetparam()
    {
        var t = new NpcTestApi();
        t.Click("""{ set Zeny, -5; $@zn_after = 1; end; }""");
        Assert.Equal(1000, t.Zeny);
        Assert.Equal(0, t.Global("$@zn_after"));
    }

    [Fact]
    public void EventRunsTheLabelWithThePlayerAttached()
    {
        var t = new NpcTestApi();
        var code = ScriptTestEnv.Compile("""{ $@ev_click = 1; end; OnTouch: $@ev_touch = 1; mes "touched"; close; }""", Rathena.ParseOptions.UseLabelDb);
        t.Runtime.Register(new NpcScriptEntry(NpcTestApi.NpcId, "toucher", "toucher", code));
        Assert.True(t.Runtime.Event(NpcTestApi.NpcId, NpcTestApi.CharId, "OnTouch"));
        Assert.Equal(1, t.Global("$@ev_touch"));
        Assert.Equal(0, t.Global("$@ev_click"));
        Assert.True(t.Runtime.Event(NpcTestApi.NpcId, NpcTestApi.CharId, "OnTouch")); // busy: queued (npc_event_sub)
        Assert.Single(t.Runtime.QueuedEvents(NpcTestApi.CharId));
        Assert.False(t.Runtime.Event(NpcTestApi.NpcId, NpcTestApi.CharId, "OnMissing"));
    }

    [Fact]
    public void LoggingOutWhileWaitingEndsTheScript()
    {
        var t = new NpcTestApi();
        t.Click("""{ mes "x"; next; $@lo_after = 1; end; }""");
        t.Online = false;
        t.Answer(ResultCode.Cancelled);
        Assert.False(t.Runtime.IsBusy(NpcTestApi.CharId));
        Assert.Equal(0, t.Global("$@lo_after"));
    }

    [Fact]
    public void SleepResumesOnTheScheduler()
    {
        var t = new NpcTestApi();
        t.Click("""{ mes "wait"; sleep2 300; $@sl_after = 1; close; }""");
        Assert.Equal([300], t.Scheduler.Sleeps);
        Assert.Equal(0, t.Global("$@sl_after"));
        t.Scheduler.RunAll();
        Assert.Equal(1, t.Global("$@sl_after"));
        Assert.Equal("close", t.Dialog.Waiting);
    }

    // pc_close_npc (rathena pc.cpp:9726-9766) from death (pc_dead, flag 2): the player's script ends even while it
    // sleeps, so sd->npc_id is free again; the sleep timer that fires later does nothing.
    [Fact]
    public void CloseEndsASleepingScript()
    {
        var t = new NpcTestApi();
        t.Click("""{ mes "wait"; sleep2 300; $@cs_after = 1; close; }""");
        Assert.True(t.Runtime.IsBusy(NpcTestApi.CharId));
        t.Runtime.Close(NpcTestApi.CharId);
        Assert.False(t.Runtime.IsBusy(NpcTestApi.CharId));
        t.Scheduler.RunAll();
        Assert.Equal(0, t.Global("$@cs_after"));
        Assert.Contains("release", t.Dialog.Log);
    }

    // pc_close_npc while the script runs (sd->st->state RUN): pc_close_npc_timer ends it 500 ms later. When that script
    // is over by then and the player runs another one, the other one goes on (rathena ends it; 426 §7, code review R8-4c).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACloseWhileTheScriptRunsEndsThatScriptOnly(bool endsItself)
    {
        var t = new NpcTestApi();
        t.Scheduler.Timed = true;
        t.Inventory.Handlers["Give"] = _ => { t.Runtime.Close(NpcTestApi.CharId); return ApiResult.Success; }; // getitem kills the player
        t.Click(endsItself ? """{ mes "a"; getitem 501,1; end; }""" : """{ mes "a"; getitem 501,1; next; $@cr_first = 1; close; }""");
        Assert.Equal(!endsItself, t.Runtime.IsBusy(NpcTestApi.CharId));
        if (endsItself) t.Click("""{ mes "b"; next; $@cr_second = 1; close; }""");
        t.Scheduler.Advance(499);
        Assert.True(t.Runtime.IsBusy(NpcTestApi.CharId));
        t.Scheduler.Advance(1);
        Assert.Equal(endsItself, t.Runtime.IsBusy(NpcTestApi.CharId));
        t.Answer(ApiResult.Success);
        Assert.Equal((endsItself ? 1 : 0, 0), (t.Global("$@cr_second"), t.Global("$@cr_first")));
    }

    // A server-ended session (death, timeout, the window closed at an input box) answers SessionClosed: the script
    // ends at a prompt too, which goes on after the player's own cancel (255) only.
    [Fact]
    public void SessionClosedAtAPromptEndsTheScript()
    {
        var t = new NpcTestApi();
        t.Click("""{ mes "?"; .@p = prompt("A:B"); $@pc_after = 1; end; }""");
        t.Answer(ResultCode.SessionClosed);
        Assert.Equal(0, t.Global("$@pc_after"));
        Assert.False(t.Runtime.IsBusy(NpcTestApi.CharId));
    }

    [Fact]
    public void MenuCounting()
    {
        Assert.Equal(2, MenuOptions.Count("A:B"u8));
        Assert.Equal(0, MenuOptions.Count(""u8));
        Assert.Equal(1, MenuOptions.Count("::C"u8));
        var total = 0;
        Assert.Equal(1, MenuOptions.Count("::C:D"u8, 1, ref total));
        Assert.Equal(3, total);
    }
}
