using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Tests;

/// <summary>NPC events (M3-7): ev_db order, OnInit, OnTimer and the npctimer commands, the clock, player events, the event queue.</summary>
public sealed class NpcEventTests
{
    private static NpcScriptEntry Entry(int id, string name, string body) => new(id, name, name, ScriptTestEnv.Compile(body, ParseOptions.UseLabelDb));

    private static (NpcTestApi T, FakeEvents Events) Started(params NpcScriptEntry[] npcs)
    {
        var t = new NpcTestApi();
        var events = new FakeEvents();
        t.Game.Handlers["get_Events"] = _ => events;
        t.Scheduler.Timed = true;
        t.Runtime.LocalNow = () => new DateTime(2026, 12, 11, 13, 5, 30); // a Friday
        foreach (var n in npcs) t.Runtime.Register(n);
        t.Runtime.Start();
        t.Scheduler.Advance(0);
        return (t, events);
    }

    [Fact]
    public void StrDbForEachVisitsEveryKeyOnceAndInOrderIsSorted()
    {
        var db = new StrDb<int>(77);
        var keys = Enumerable.Range(0, 500).Select(i => $"npc{i * 7919 % 1000}::OnInit").Distinct().ToList();
        foreach (var (k, i) in keys.Select((k, i) => (k, i))) Assert.False(db.Put(Encoding.Latin1.GetBytes(k), i));
        Assert.True(db.Put(Encoding.Latin1.GetBytes(keys[0]), -1)); // an existing key is replaced
        Assert.Equal(keys.Count, db.Count);
        var seen = db.ForEach().Select(e => Encoding.Latin1.GetString(e.Key)).ToList();
        Assert.Equal(keys.Order(StringComparer.Ordinal), seen.Order(StringComparer.Ordinal));
        var inOrder = db.InOrder().Select(e => Encoding.Latin1.GetString(e.Key)).ToList(); // bucket by bucket, each tree in order
        Assert.Equal(keys.Order(StringComparer.Ordinal), inOrder.Order(StringComparer.Ordinal));
        Assert.True(db.TryGet(Encoding.Latin1.GetBytes(keys[0]), out var v) && v == -1);
    }

    [Fact]
    public void OnInitRunsOnceForEveryNpcInEvDbForeachOrder()
    {
        var names = new[] { "init_e", "init_b", "init_d", "init_a", "init_c", "Init_Z" };
        var npcs = names.Select((n, i) => Entry(NpcTestApi.NpcId + 10 + i, n,
            $$"""{ end; OnInit: set $@init$, $@init$ + "{{n}},"; end; }""")).ToArray();
        var (t, _) = Started(npcs);

        var db = new StrDb<int>(77);
        foreach (var n in names) db.Put(Encoding.Latin1.GetBytes(n + "::OnInit"), 0);
        var expected = string.Concat(db.ForEach().Select(e => Encoding.Latin1.GetString(e.Key)[..^"::OnInit".Length] + ","));
        Assert.Equal(expected, t.GlobalStr("$@init$"));
        t.Scheduler.Advance(10_000);
        Assert.Equal(expected, t.GlobalStr("$@init$")); // once
    }

    [Fact]
    public void OnTimerLabelsFireAtTheirTicksAndStopnpctimerStopsThem()
    {
        var (t, _) = Started(Entry(NpcTestApi.NpcId + 1, "timer_npc", """
            {
                end;
            OnInit:
                initnpctimer;
                end;
            OnTimer1000:
                set $@t1, $@t1 + 1;
                end;
            OnTimer2500:
                set $@t2, getnpctimer(0);
                set $@t2s, getnpctimer(1);
                stopnpctimer;
                end;
            OnTimer4000:
                set $@t4, 1;
                end;
            }
            """));
        t.Scheduler.Advance(999);
        Assert.Equal(0, t.Global("$@t1"));
        t.Scheduler.Advance(1);
        Assert.Equal(1, t.Global("$@t1"));
        t.Scheduler.Advance(1500);
        Assert.Equal(2500, t.Global("$@t2"));
        Assert.Equal(1, t.Global("$@t2s")); // still running inside the label
        t.Scheduler.Advance(5000);
        Assert.Equal(0, t.Global("$@t4")); // stopped
        Assert.Equal(1, t.Global("$@t1"));
        Assert.Equal(0, t.Runtime.GetNpcTimer(NpcTestApi.NpcId + 1, 1));
        Assert.DoesNotContain(t.Errors, e => !e.Contains("executed with"));
    }

    [Fact]
    public void SetnpctimerMovesTheTimerAndStartnpctimerResumes()
    {
        var (t, _) = Started(Entry(NpcTestApi.NpcId + 1, "timer_set", """
            {
                end;
            OnInit:
                initnpctimer;
                setnpctimer 3000;
                end;
            OnTimer1000:
                set $@ts1, 1;
                end;
            OnTimer3500:
                set $@ts35, getnpctimer(0);
                end;
            }
            """));
        t.Scheduler.Advance(499);
        Assert.Equal(0, t.Global("$@ts35"));
        t.Scheduler.Advance(1);
        Assert.Equal(3500, t.Global("$@ts35"));
        Assert.Equal(0, t.Global("$@ts1")); // passed over by setnpctimer
    }

    [Fact]
    public void ClockEventsRunOnTheFirstTickAndWhenTheMinuteChanges()
    {
        var (t, _) = Started(Entry(NpcTestApi.NpcId + 1, "clock_npc", """
            {
                end;
            OnClock1305: set $@c1305, $@c1305 + 1; end;
            OnFri1305:   set $@fri, $@fri + 1; end;
            OnHour13:    set $@h13, $@h13 + 1; end;
            OnDay1211:   set $@d1211, $@d1211 + 1; end;
            OnMinute06:  set $@m06, $@m06 + 1; end;
            }
            """));
        t.Scheduler.Advance(100); // the first tick 100 ms after OnInit
        Assert.Equal(1, t.Global("$@c1305"));
        Assert.Equal(1, t.Global("$@fri"));
        Assert.Equal(1, t.Global("$@h13"));
        Assert.Equal(1, t.Global("$@d1211"));
        t.Scheduler.Advance(5000);
        Assert.Equal(1, t.Global("$@c1305")); // same minute: nothing again
        t.Runtime.LocalNow = () => new DateTime(2026, 12, 11, 13, 6, 0);
        t.Scheduler.Advance(1000);
        Assert.Equal(1, t.Global("$@m06"));
        Assert.Equal(1, t.Global("$@h13"));
    }

    [Fact]
    public void PlayerLoginRunsOnPCLoginEventWithThePlayerAttached()
    {
        var (t, events) = Started(Entry(NpcTestApi.NpcId + 1, "login_npc", """
            {
                end;
            OnPCLoginEvent:
                set $@login, getcharid(0);
                set $@login_aid, playerattached();
                end;
            OnPCLogoutEvent:
                set $@logout, $@logout + 1;
                end;
            }
            """));
        events.Publish(new PlayerLogin(NpcTestApi.CharId, NpcTestApi.AccountId, "Tester"));
        t.Scheduler.Advance(0);
        Assert.Equal(NpcTestApi.CharId, t.Global("$@login"));
        Assert.Equal(NpcTestApi.AccountId, t.Global("$@login_aid"));
        events.Publish(new PlayerLogout(NpcTestApi.CharId, NpcTestApi.AccountId, "Tester"));
        t.Scheduler.Advance(0);
        Assert.Equal(1, t.Global("$@logout"));
    }

    /// <summary>skill_identify (skill.cpp:10582-10585): @identify_idx holds the inventory index, then OnPCIdentifyEvent runs.</summary>
    [Fact]
    public void IdentifyRunsOnPCIdentifyEventWithTheIndex()
    {
        var (t, events) = Started(Entry(NpcTestApi.NpcId + 1, "identify_npc", """
            {
                end;
            OnPCIdentifyEvent:
                set $@identified, @identify_idx + 100;
                end;
            }
            """));
        events.Publish(new PlayerIdentifiedItem(NpcTestApi.CharId, 7));
        t.Scheduler.Advance(0);
        Assert.Equal(107, t.Global("$@identified"));
    }

    [Fact]
    public void EventsWaitInTheQueueWhileThePlayerTalksAndRunAfterwards()
    {
        var t = new NpcTestApi();
        t.Runtime.Register(Entry(NpcTestApi.NpcId + 2, "queue_npc", """{ end; OnQ: set $@q, $@q + 1; end; }"""));
        t.Click("""{ mes "busy"; next; close; }""");
        Assert.True(t.Runtime.IsBusy(NpcTestApi.CharId));

        for (var i = 0; i < 3; i++) t.Runtime.Event(NpcTestApi.NpcId + 2, NpcTestApi.CharId, "OnQ");
        Assert.Equal(2, t.Runtime.QueuedEvents(NpcTestApi.CharId).Count); // MAX_EVENTQUEUE
        Assert.Contains(t.Errors, e => e.Contains("event queue is full"));
        Assert.Equal(0, t.Global("$@q"));

        t.Answer(ApiResult.Success); // next
        t.Answer(ApiResult.Success); // close
        t.Scheduler.RunAll();
        Assert.Equal(2, t.Global("$@q"));
        Assert.Empty(t.Runtime.QueuedEvents(NpcTestApi.CharId));
    }

    [Fact]
    public void DonpceventRunsTheLabelWithoutAPlayer()
    {
        var t = new NpcTestApi();
        t.Runtime.Register(Entry(NpcTestApi.NpcId + 2, "other_npc", """{ end; OnDo: set $@do, playerattached() + 10; end; }"""));
        t.Click("""{ donpcevent "other_npc::OnDo"; set $@ret, 1; end; }""");
        t.Scheduler.RunAll();
        Assert.Equal(1, t.Global("$@ret"));
        Assert.Equal(10, t.Global("$@do"));
    }

    /// <summary>
    /// npc/jobs/2-1/wizard.txt "Room of Water#Door": the room's OnDisable (killmonsterall) comes before the door's own
    /// monsters. Run after them it took them away, and nobody could become a wizard (seen live, 2026-12-25).
    /// </summary>
    [Fact]
    public void ALabelCalledWithoutAPlayerRunsInsideTheCommand()
    {
        var t = new NpcTestApi();
        t.Runtime.Register(Entry(NpcTestApi.NpcId + 2, "room", """{ end; OnDisable: set $@monsters, 0; end; }"""));
        t.Runtime.Register(Entry(NpcTestApi.NpcId + 3, "door",
            """{ end; OnEnable: donpcevent "room::OnDisable"; set $@monsters, $@monsters + 5; end; }"""));
        t.Click("""{ set $@monsters, 1; donpcevent "door::OnEnable"; end; }""");
        t.Scheduler.RunAll();
        Assert.Equal(5, t.Global("$@monsters"));
    }

    [Fact]
    public void LabelsThatCallEachOtherWithoutEndDoNotOverflowTheStack()
    {
        var t = new NpcTestApi();
        t.Runtime.Register(Entry(NpcTestApi.NpcId + 2, "ping",
            """{ end; OnGo: set $@n, $@n + 1; if ($@n < 5000) donpcevent "pong::OnGo"; end; }"""));
        t.Runtime.Register(Entry(NpcTestApi.NpcId + 3, "pong", """{ end; OnGo: donpcevent "ping::OnGo"; end; }"""));
        t.Click("""{ donpcevent "ping::OnGo"; end; }""");
        t.Scheduler.RunAll();
        Assert.Equal(5000, t.Global("$@n"));
    }

    [Fact]
    public void SleepWithoutAPlayerGoesOnAfterTheTime()
    {
        var (t, _) = Started(Entry(NpcTestApi.NpcId + 1, "sleep_npc", """{ end; OnInit: set $@s, 1; sleep 2000; set $@s, 2; end; }"""));
        Assert.Equal(1, t.Global("$@s"));
        t.Scheduler.Advance(1999);
        Assert.Equal(1, t.Global("$@s"));
        t.Scheduler.Advance(1);
        Assert.Equal(2, t.Global("$@s"));
    }
}
