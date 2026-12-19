// Wave 0 P0-11 (918-code-review-and-refactor-plan.md §2): an unloaded NPC (duplicate_dynamic timeout, instance destroy)
// stops its OnTimer labels and its events leave ev_db, like rathena npc_unload / npc_unload_ev (npc.cpp:3444-3542).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Tests;

public sealed class NpcUnloadTests
{
    private static NpcScriptEntry Entry(int id, string name, string body) => new(id, name, name, ScriptTestEnv.Compile(body, ParseOptions.UseLabelDb));

    [Fact]
    public void AnUnloadedNpcStopsItsTimerAndItsEventsLeaveTheTable()
    {
        var t = new NpcTestApi();
        var events = new FakeEvents();
        t.Game.Handlers["get_Events"] = _ => events;
        t.Scheduler.Timed = true;
        t.Runtime.LocalNow = () => new DateTime(2026, 12, 11, 13, 5, 30);
        const int Gone = NpcTestApi.NpcId + 1, Kept = NpcTestApi.NpcId + 2;
        t.Runtime.Register(Entry(Gone, "dyn_npc", """
            {
                end;
            OnInit:
                initnpctimer;
                end;
            OnTimer1000:
                set $@gone_timer, $@gone_timer + 1;
                end;
            OnPCLoginEvent:
                set $@gone_login, $@gone_login + 1;
                end;
            }
            """));
        t.Runtime.Register(Entry(Kept, "kept_npc", """
            {
                end;
            OnInit:
                initnpctimer;
                end;
            OnTimer1000:
                set $@kept_timer, $@kept_timer + 1;
                end;
            OnPCLoginEvent:
                set $@kept_login, $@kept_login + 1;
                end;
            }
            """));
        t.Runtime.Start();
        t.Scheduler.Advance(500);

        t.Runtime.Unregister(Gone);
        t.Scheduler.Advance(2000);
        Assert.Equal(0, t.Global("$@gone_timer")); // the pending OnTimer1000 was cancelled
        Assert.Equal(1, t.Global("$@kept_timer"));
        Assert.DoesNotContain(t.Runtime.EventNames(), n => n.StartsWith("dyn_npc::", StringComparison.Ordinal));
        Assert.Contains("kept_npc::OnPCLoginEvent", t.Runtime.EventNames());
        Assert.Equal(0, t.Runtime.DoEvent("dyn_npc::OnPCLoginEvent"));

        events.Publish(new PlayerLogin(NpcTestApi.CharId, NpcTestApi.AccountId, "Tester"));
        t.Scheduler.Advance(0);
        Assert.Equal(0, t.Global("$@gone_login"));
        Assert.Equal(1, t.Global("$@kept_login"));

        // the name can be used again by a new NPC (duplicate_dynamic reuses {i}_{map}_{x}_{y})
        t.Runtime.Register(Entry(Gone + 10, "dyn_npc", """{ end; OnAgain: set $@again, 1; end; }"""));
        Assert.Equal(1, t.Runtime.DoEvent("dyn_npc::OnAgain"));
        t.Scheduler.Advance(0);
        Assert.Equal(1, t.Global("$@again"));
    }

    [Fact]
    public void StrDbRemoveWhereKeepsEveryOtherKeyReachable()
    {
        var db = new StrDb<int>(77);
        var keys = Enumerable.Range(0, 2000).Select(i => $"npc{i * 7919 % 5000}::OnInit").Distinct().ToList();
        for (var i = 0; i < keys.Count; i++) db.Put(Encoding.Latin1.GetBytes(keys[i]), i);
        var rnd = new Random(7);
        var gone = keys.Select((_, i) => i).Where(_ => rnd.Next(3) == 0).ToHashSet();
        Assert.Equal(gone.Count, db.RemoveWhere(gone.Contains));
        Assert.Equal(keys.Count - gone.Count, db.Count);
        for (var i = 0; i < keys.Count; i++)
            Assert.Equal(!gone.Contains(i), db.TryGet(Encoding.Latin1.GetBytes(keys[i]), out var v) && v == i);
        var left = keys.Where((_, i) => !gone.Contains(i)).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(left, db.ForEach().Select(e => Encoding.Latin1.GetString(e.Key)).Order(StringComparer.Ordinal));
        Assert.Equal(left, db.InOrder().Select(e => Encoding.Latin1.GetString(e.Key)).Order(StringComparer.Ordinal));
        // removing everything leaves an empty table that takes new keys
        Assert.Equal(left.Count, db.RemoveWhere(_ => true));
        Assert.Empty(db.ForEach());
        Assert.False(db.Put(Encoding.Latin1.GetBytes("x::OnInit"), 1));
        Assert.True(db.TryGet(Encoding.Latin1.GetBytes("x::OnInit"), out _));
    }
}
