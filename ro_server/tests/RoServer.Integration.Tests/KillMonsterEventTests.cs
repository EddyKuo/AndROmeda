// @killmonster runs a killed monster's event label once per kill, like rathena: map_foreachinmap (map.cpp:1601-1641)
// calls atkillmonster_sub (atcommand.cpp:2422-2438) for one monster at a time, and mob_dead runs the label at once
// (mob.cpp:3592-3609, npc_event_do), so each event's mobcount sees the monsters the loop has not reached yet
// (buildin_mobcount_sub counts hp > 0, script.cpp:14369-14376). Found by the third-job walkthrough: the Warlock magic
// room's waves grew to 8, 64, 512 monsters when every label saw mobcount 0 (docs/4-status/43-testing/439-ro-server-local-gates.md, round 4).
using RoServer.GameApi;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection5.Name)]
public sealed class KillMonsterEventTests(ServerFixture f)
{
    private const string Npc = "KillTurn#m6test";
    private const string Map = "prt_fild07";

    private string Seen()
    {
        var vars = f.Server.ScriptVars.Vars;
        return System.Text.Encoding.Latin1.GetString(vars.Server.GetStr(vars.Uid("$@killturn_seen$")) ?? []);
    }

    [Fact]
    public async Task EachKilledMonstersLabelSeesTheMonstersStillAlive()
    {
        var file = Path.Combine(Path.GetTempPath(), $"ro_killturn_{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(file,
            $"prontera,1,1,0\tscript\t{Npc}\t-1,{{\n\tend;\nOnInit:\n" +
            $"\tset $@killturn_seen$, \"\";\n" +
            $"\tmonster \"{Map}\",100,100,\"--ja--\",1002,4,\"{Npc}::OnDied\";\n\tend;\n" +
            $"OnDied:\n\tset $@killturn_seen$, $@killturn_seen$ + mobcount(\"{Map}\",\"{Npc}::OnDied\") + \",\";\n\tend;\n}}\n");
        try
        {
            var admin = Caller.Gm(1, 99);
            var load = await f.Server.Gm.RunAsync(admin, 0, $"@reloadnpcfile {file}");
            Assert.True(load.Ok, load.Message);
            var ctx = new CallContext(Caller.System);
            int Alive() => f.Server.Api.Monster.CountByEvent(ctx, Map, $"{Npc}::OnDied").Value;
            await TestWait.Until(() => Alive() >= 4);
            Assert.Equal(4, Alive());

            var kill = await f.Server.Gm.RunAsync(admin, 0, $"@killmonster {Map}");
            Assert.True(kill.Ok, kill.Message);
            await TestWait.Until(() => Seen().Split(',', StringSplitOptions.RemoveEmptyEntries).Length >= 4);
            // rathena: 3,2,1,0 (before the fix every label ran after the loop and saw 0,0,0,0)
            Assert.Equal("3,2,1,0,", Seen());
            Assert.Equal(0, Alive());
        }
        finally
        {
            await f.Server.Gm.RunAsync(Caller.Gm(1, 99), 0, $"@killmonster2 {Map}");
            if (File.Exists(file)) File.Delete(file);
        }
    }
}
