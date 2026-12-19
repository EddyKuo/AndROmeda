// The quest and storage script commands call the Game API with the right subject and arguments
// (setquest, changequest, completequest, erasequest, checkquest, isbegin_quest, showevent, questinfo,
// questinfo_refresh, openstorage).
using RoServer.GameApi;

namespace RoServer.Scripting.Tests;

public sealed class QuestCommandTests
{
    [Fact]
    public void QuestCommandsGoThroughTheQuestGroup()
    {
        var t = new NpcTestApi();
        var state = new Dictionary<int, int>();
        t.Quest.Handlers["Set"] = a => { state[(int)a[1]!] = 1; return ApiResult.Success; };
        t.Quest.Handlers["Change"] = a => { state.Remove((int)a[1]!); state[(int)a[2]!] = 1; return ApiResult.Success; };
        t.Quest.Handlers["Complete"] = a => { state[(int)a[1]!] = 2; return ApiResult.Success; };
        t.Quest.Handlers["Erase"] = a => state.Remove((int)a[1]!) ? ApiResult.Success : (ApiResult)ResultCode.NotFound;
        t.Quest.Handlers["State"] = a => ((QuestCheckType)a[2]!) switch
        {
            QuestCheckType.HaveQuest => ApiResult<int>.Success(state.TryGetValue((int)a[1]!, out var s) ? s : -1),
            _ => ApiResult<int>.Success(0),
        };
        t.Quest.Handlers["ShowEvent"] = _ => ApiResult.Success;
        t.Storage.Handlers["Open"] = _ => ApiResult.Success;
        t.Click("""
            {
                $@q_before = isbegin_quest(4276);
                setquest 4276;
                $@q_have = checkquest(4276);
                $@q_hunt = checkquest(4276, HUNTING);
                changequest 4276, 2069;
                completequest 2069;
                $@q_done = isbegin_quest(2069);
                erasequest 2069;
                $@q_gone = checkquest(2069);
                showevent QTYPE_QUEST, QMARK_YELLOW;
                showevent 7, 9;
                openstorage;
                end;
            }
            """);
        Assert.Equal(["buildin_showevent: Invalid color '9', defaulting to QMARK_NONE."], t.Errors);
        Assert.Equal(0, t.Global("$@q_before"));
        Assert.Equal(1, t.Global("$@q_have"));
        Assert.Equal(0, t.Global("$@q_hunt"));
        Assert.Equal(2, t.Global("$@q_done"));
        Assert.Equal(-1, t.Global("$@q_gone"));
        var calls = t.Quest.Calls.Select(c => c.Method).ToList();
        Assert.Equal(["State", "Set", "State", "State", "Change", "Complete", "State", "Erase", "State", "ShowEvent", "ShowEvent"], calls);
        var ctx = (CallContext)t.Quest.Calls[1].Args[0]!;
        Assert.Equal((CallerKind.NpcScript, NpcTestApi.NpcId, NpcTestApi.CharId), (ctx.Caller.Kind, ctx.Caller.NpcId, ctx.Subject));
        Assert.Equal(QuestCheckType.Hunting, t.Quest.Calls[3].Args[2]);
        var badColour = t.Quest.Calls[10].Args;
        Assert.Equal((7, 0), ((int)badColour[1]!, (int)badColour[2]!)); // an invalid colour becomes QMARK_NONE here; the icon is checked by the API
        Assert.Single(t.Storage.Calls);
    }

    [Fact]
    public void QuestinfoPassesTheIconColourAndCondition()
    {
        var t = new NpcTestApi();
        t.Quest.Handlers["Info"] = _ => ApiResult.Success;
        t.Quest.Handlers["Refresh"] = _ => ApiResult.Success;
        t.Click("""
            {
                questinfo QTYPE_QUEST, QMARK_YELLOW, "BaseLevel >= 10 && checkquest(4276) == -1";
                questinfo QTYPE_EVENT;
                questinfo QTYPE_JOB, 7;
                questinfo_refresh;
                end;
            }
            """);
        Assert.Equal(["buildin_questinfo: invalid color '7', defaulting to QMARK_NONE."], t.Errors);
        Assert.Equal(["Info", "Info", "Info", "Refresh"], t.Quest.Calls.Select(c => c.Method));
        var first = t.Quest.Calls[0].Args;
        Assert.Equal((0, 1, "BaseLevel >= 10 && checkquest(4276) == -1"), ((int)first[1]!, (int)first[2]!, (string?)first[3]));
        Assert.Equal((CallerKind.NpcScript, NpcTestApi.NpcId), (((CallContext)first[0]!).Caller.Kind, ((CallContext)first[0]!).Caller.NpcId));
        Assert.Equal((4, 0, (string?)null), ((int)t.Quest.Calls[1].Args[1]!, (int)t.Quest.Calls[1].Args[2]!, (string?)t.Quest.Calls[1].Args[3]));
        Assert.Equal(0, (int)t.Quest.Calls[2].Args[2]!);
        Assert.Equal(NpcTestApi.CharId, ((CallContext)t.Quest.Calls[3].Args[0]!).Subject);
    }

    [Fact]
    public void QuestinfoWithoutAnNpcOnAMapReportsAFailure()
    {
        var t = new NpcTestApi();
        t.Quest.Handlers["Info"] = _ => (ApiResult)ResultCode.NotFound;
        t.Click("""
            {
                questinfo QTYPE_QUEST;
                $@after = 1;
                end;
            }
            """);
        Assert.Contains("buildin_questinfo: No NPC attached.", t.Errors);
        Assert.Contains("Script command 'questinfo' returned failure.", t.Errors);
        Assert.Equal(1, t.Global("$@after")); // run_func reports SCRIPT_CMD_FAILURE and the script goes on
    }

    [Fact]
    public void FailedSetquestIsReportedAndTheScriptGoesOn()
    {
        var t = new NpcTestApi();
        t.Quest.Handlers["Set"] = _ => (ApiResult)ResultCode.NotFound;
        t.Click("""{ setquest 1; $@sq_after = 1; end; }""");
        Assert.Equal(1, t.Global("$@sq_after"));
        Assert.Contains(t.Errors, e => e.Contains("quest_add: quest 1 not found in DB."));
    }
}
