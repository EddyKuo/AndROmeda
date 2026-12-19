// M3-7: script variables in PostgreSQL (char, #account, ##global account, $ server) and the NPC events of the
// real Renewal NPC files on a running server.
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Modules.Network;
using RoServer.Modules.Persistence;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection5.Name)]
public sealed class ScriptVariableTests(ServerFixture f)
{
    private static byte[] B(string s) => System.Text.Encoding.Latin1.GetBytes(s);

    [Fact]
    public async Task VariablesSurviveTheSaveAndALoadOnAFreshStore()
    {
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        var live = f.Server.World.OnlineByChar(cid)!;
        var vars = f.Server.ScriptVars.Vars;

        Assert.True(vars.SetNum(cid, "M37_Quest", 42));
        Assert.True(vars.SetNum(cid, "M37_Quest", 7, 3));        // an array element
        Assert.True(vars.SetStr(cid, "M37_Name$", B("Hello")));
        Assert.True(vars.SetNum(cid, "#CASHPOINTS", 1500));
        Assert.True(vars.SetNum(cid, "##M37_GLOBAL", 9));
        Assert.True(vars.SetNum(cid, "@m37_temp", 5));             // never saved
        vars.Server.SetNum(vars.Uid("$M37_Server"), 77);
        vars.Server.SetNum(vars.Uid("$@m37_temp"), 1);             // never saved
        Assert.Equal(1500, vars.GetNum(cid, "#cashpoints"));       // names are case-insensitive

        Assert.True(await f.Server.Map.SaveAllAsync() >= 1);
        await f.Server.ScriptVars.SaveServerAsync();

        // a fresh store on the same database, as after a restart
        var db = new Db(f.Config.Database);
        var fresh = new ScriptVariables(f.Server.Npcs!.Environment.Str, _ => true, _ => live.AccountId);
        var store = new ScriptVarStore(db, fresh);
        await using (var conn = await db.OpenAsync()) await store.LoadCharAsync(conn, cid, live.AccountId);
        await store.LoadServerAsync();

        Assert.Equal(42, fresh.GetNum(cid, "M37_Quest"));
        Assert.Equal(7, fresh.GetNum(cid, "M37_Quest", 3));
        Assert.Equal("Hello", System.Text.Encoding.Latin1.GetString(fresh.GetStr(cid, "M37_Name$")));
        Assert.Equal(1500, fresh.GetNum(cid, "#CASHPOINTS"));
        Assert.Equal(9, fresh.GetNum(cid, "##M37_GLOBAL"));
        Assert.Equal(0, fresh.GetNum(cid, "@m37_temp"));
        Assert.Equal(77, fresh.Server.GetNum(fresh.Uid("$M37_Server")));
        Assert.Equal(0, fresh.Server.GetNum(fresh.Uid("$@m37_temp")));

        // a value set back to 0 is deleted on the next save
        Assert.True(vars.SetNum(cid, "M37_Quest", 0));
        Assert.True(await f.Server.Map.SaveAllAsync() >= 1);
        var again = new ScriptVariables(f.Server.Npcs!.Environment.Str, _ => true, _ => live.AccountId);
        await using (var conn = await db.OpenAsync()) await new ScriptVarStore(db, again).LoadCharAsync(conn, cid, live.AccountId);
        Assert.Equal(0, again.GetNum(cid, "M37_Quest"));
        Assert.Equal(7, again.GetNum(cid, "M37_Quest", 3));
    }

    [Fact] // the NPC coverage crawler's vars_snapshot / vars_restore (test tooling): $@ comes back, $ is left alone
    public void AVariableSnapshotPutsTheServerTempVariablesBack()
    {
        var vars = f.Server.Npcs!.Runtime.Vars;
        var server = vars.Server;
        long U(string name, uint index = 0) => vars.Uid(name, index);
        var snaps = new ScriptVarSnapshots(vars);
        server.SetNum(U("$@m37snap"), 5);
        server.SetStr(U("$@m37snap$"), B("kept"));
        server.SetNum(U("$m37snap_perm"), 1);
        snaps.Take("t");

        server.SetNum(U("$@m37snap"), 6);
        server.SetStr(U("$@m37snap$"), B(""));
        server.SetNum(U("$@m37snap_new"), 9);
        server.SetNum(U("$@m37snap_arr", 2), 3);
        server.SetNum(U("$m37snap_perm"), 2);
        Assert.True(snaps.Restore("t"));
        Assert.False(snaps.Restore("none"));

        Assert.Equal(5, server.GetNum(U("$@m37snap")));
        Assert.Equal("kept", System.Text.Encoding.Latin1.GetString(server.GetStr(U("$@m37snap$"))!));
        Assert.Equal(0, server.GetNum(U("$@m37snap_new")));
        Assert.Equal(0, server.GetNum(U("$@m37snap_arr", 2)));
        Assert.Equal(0u, server.Size(RegDb.VarId(U("$@m37snap_arr"))));
        Assert.Equal(2, server.GetNum(U("$m37snap_perm")));
        server.SetNum(U("$m37snap_perm"), 0);
    }

    [Fact]
    public async Task ItemAndNpcScriptsShareTheCharactersVariables()
    {
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        Assert.Same(f.Server.Npcs!.Runtime.Vars, f.Server.ItemScripts.Runner.Variables);
        f.Server.Npcs.Runtime.Vars.SetNum(cid, "m37_shared", 3);
        Assert.Equal(3, f.Server.ItemScripts.Runner.Variables.Get(RoServer.Scripting.VarScope.Character, cid, 0)!
            .GetNum(f.Server.Npcs.Runtime.Vars.Uid("m37_shared")));
    }

    [Fact]
    public void OnInitOfTheRenewalNpcsRanAtStart()
    {
        // npc_event_do_oninit: every enabled NPC with OnInit; the event names come from ev_db
        var rt = f.Server.Npcs!.Runtime;
        Assert.Contains(rt.EventNames(), n => n.EndsWith("::OnInit", StringComparison.Ordinal));
        Assert.True(SpinWait.SpinUntil(() => rt.InitDone, TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public async Task BarterInitUnloadsTheOldToolDealerAtStart()
    {
        // npc/re/merchants/Dealer_Update.txt:15,88: Barter_Init's OnInit runs unloadnpc "Tool Dealer#prt1" when
        // feature.barter is on, so prt_in 126,76 keeps only the new dealer (name registry and map both)
        var rt = f.Server.Npcs!.Runtime;
        Assert.True(SpinWait.SpinUntil(() => rt.InitDone, TimeSpan.FromSeconds(30)));
        var world = f.Server.World;
        Assert.True(SpinWait.SpinUntil(() => world.Npcs.ByExName("Tool Dealer#prt1") is null, TimeSpan.FromSeconds(30)));
        Assert.NotNull(world.Npcs.ByExName("Tool Dealer#Extended_Prt1")); // the new dealer on the same cell stays
        var map = world.Map("prt_in")!;
        var names = await map.Actor.Ask(() => map.Units.OfType<Npc>().Where(n => n.X == 126 && n.Y == 76).Select(n => n.ExName).ToList());
        Assert.DoesNotContain("Tool Dealer#prt1", names);
        Assert.Equal(0, rt.FindNpc("Tool Dealer#prt1"));
    }

    [Fact]
    public async Task TheTalkativeKidOfIzludeStartsItsNpcTimerInOnInit()
    {
        // npc/re/cities/izlude.txt: "Talkative Kid#iz" runs initnpctimer in OnInit and talks from OnTimer labels
        var rt = f.Server.Npcs!.Runtime;
        Assert.True(SpinWait.SpinUntil(() => rt.InitDone, TimeSpan.FromSeconds(30)));
        Assert.True(rt.InitCount > 100);
        var kid = f.Server.World.Npcs.ByExName("Talkative Kid#iz")!;
        Assert.NotNull(rt.Npc(kid.Id)); // enabled in dev mode
        Assert.Equal(1, rt.GetNpcTimer(kid.Id, 1)); // running
        var t0 = rt.GetNpcTimer(kid.Id, 0)!.Value;
        await TestWait.Until(() => rt.GetNpcTimer(kid.Id, 0) > t0); // the npc timer ticks on
    }
}
