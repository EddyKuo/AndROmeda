// @reloadnpcfile (ACMD_FUNC(reloadnpcfile), atcommand.cpp:5403-5427): unload the file's NPCs, parse it again, run OnInit.
// The file's monster spawn lines go and come back with it (npc_unloadfile's npc_remove_mob_spawns, npc.cpp:6155-6254;
// npc_parse_mob, npc.cpp:5379-5405).
using RoServer.Core.Battle;
using RoServer.Core.Units;
using RoServer.GameApi;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection5.Name)]
public sealed class ReloadNpcFileTests(ServerFixture f)
{
    private const string Probe = "ReloadProbe#m3test";

    private long ProbeCount()
    {
        var vars = f.Server.ScriptVars.Vars;
        return vars.Server.GetNum(vars.Uid("$@reload_probe_m3"));
    }

    private async Task WaitCount(long expected)
    {
        await TestWait.Until(() => ProbeCount() == expected);
        Assert.Equal(expected, ProbeCount());
    }

    [Fact]
    public async Task ReloadingAFileReplacesItsNpcsAndRunsOnInitAgain()
    {
        var file = Path.Combine(Path.GetTempPath(), $"ro_reloadnpc_{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(file,
            $"prontera,150,150,4\tscript\t{Probe}\t4_F_KAFRA1,{{\n\tend;\nOnInit:\n\tset $@reload_probe_m3, $@reload_probe_m3 + 1;\n\tend;\n}}\n");
        try
        {
            var admin = Caller.Gm(1, 99);
            // only the Admin group has the command (groups.yml)
            Assert.False((await f.Server.Gm.RunAsync(Caller.Gm(1, 10), 0, $"@reloadnpcfile {file}")).Ok);
            Assert.False((await f.Server.Gm.RunAsync(admin, 0, "@reloadnpcfile")).Ok); // msg 733

            // nothing to unload yet: only "Script loaded."
            var first = await f.Server.Gm.RunAsync(admin, 0, $"@reloadnpcfile {file}");
            Assert.True(first.Ok, first.Message);
            Assert.Equal("Script loaded.", first.Message);
            await WaitCount(1);
            Assert.Single(f.Server.World.Npcs.All, n => n.ExName == Probe);

            // the second time the old NPC goes away first (msg 1386) and OnInit runs again on the new one
            var second = await f.Server.Gm.RunAsync(admin, 0, $"@reloadnpcfile {file.Replace('/', '\\')}");
            Assert.True(second.Ok, second.Message);
            Assert.StartsWith("File unloaded.", second.Message);
            Assert.EndsWith("Script loaded.", second.Message);
            await WaitCount(2);
            var npc = Assert.Single(f.Server.World.Npcs.All, n => n.ExName == Probe);
            Assert.True(f.Server.Npcs!.Runtime.FindNpc(Probe) == npc.Id);

            // a file that is gone: unloaded, then "Script could not be loaded."
            File.Delete(file);
            var third = await f.Server.Gm.RunAsync(admin, 0, $"@reloadnpcfile {file}");
            Assert.False(third.Ok);
            Assert.Contains("Script could not be loaded.", third.Message);
            Assert.DoesNotContain(f.Server.World.Npcs.All, n => n.ExName == Probe);
            Assert.Equal(0, f.Server.Npcs.Runtime.FindNpc(Probe));
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
        }
    }

    // @loadnpc (atcommand.cpp:5354-5375) loads a file that is not in npc_src_files yet (npc_addsrcfile, npc.cpp:3618-3620);
    // @unloadnpcfile (atcommand.cpp:10367-10385) is npc_unloadfile alone. Live batch 46 (mv, item 213): ro_server had
    // neither, so "@loadnpc is Unknown Command." and the loaded NPC never showed up.
    [Fact]
    public async Task LoadNpcAndUnloadNpcFileWorkOnTheirOwn()
    {
        const string name = "LoadProbe#m46test";
        var file = Path.Combine(Path.GetTempPath(), $"ro_loadnpc_{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(file, $"prontera,151,150,4\tscript\t{name}\t4_F_KAFRA1,{{\n\tend;\n}}\n");
        try
        {
            var admin = Caller.Gm(1, 99);
            // a refusal also prints msg 154 "%s failed." (is_atcommand)
            Assert.Equal("Please enter a script file name (usage: @loadnpc <file name>).\n@loadnpc failed.", (await f.Server.Gm.RunAsync(admin, 0, "@loadnpc")).Message);
            Assert.Equal("Usage: @unloadnpcfile <file name>\n@unloadnpcfile failed.", (await f.Server.Gm.RunAsync(admin, 0, "@unloadnpcfile")).Message);

            var load = await f.Server.Gm.RunAsync(admin, 0, $"@loadnpc {file}");
            Assert.True(load.Ok, load.Message);
            Assert.Equal("Script loaded.", load.Message);
            Assert.Single(f.Server.World.Npcs.All, n => n.ExName == name);
            var again = await f.Server.Gm.RunAsync(admin, 0, $"@loadnpc {file}");
            Assert.False(again.Ok);
            Assert.Equal("Script could not be loaded.\n@loadnpc failed.", again.Message);
            Assert.Single(f.Server.World.Npcs.All, n => n.ExName == name);

            var unload = await f.Server.Gm.RunAsync(admin, 0, $"@unloadnpcfile {file}");
            Assert.True(unload.Ok, unload.Message);
            Assert.StartsWith("File unloaded.", unload.Message);
            Assert.DoesNotContain(f.Server.World.Npcs.All, n => n.ExName == name);
            var gone = await f.Server.Gm.RunAsync(admin, 0, $"@unloadnpcfile {file}");
            Assert.False(gone.Ok);
            Assert.Equal("File not found.\n@unloadnpcfile failed.", gone.Message);

            // unloaded, so it loads again
            Assert.True((await f.Server.Gm.RunAsync(admin, 0, $"@loadnpc {file}")).Ok);
            Assert.True((await f.Server.Gm.RunAsync(admin, 0, $"@unloadnpcfile {file}")).Ok);
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
        }
    }

    // R6-3: a new file under ro_server/data/import loads by its path relative to that folder (NpcSetup kept only the
    // rAthena root, so "Can't find source file"); a path under the rAthena root still loads from there.
    [Fact]
    public async Task LoadNpcFindsANewFileUnderDataImport()
    {
        const string name = "ImportProbe#r63test";
        var rel = $"r63_loadnpc_{Guid.NewGuid():N}.txt"; // not under npc/: the start does not read it
        var file = Path.Combine(f.Config.Resolve("data/import"), rel);
        await File.WriteAllTextAsync(file, $"prontera,152,150,4\tscript\t{name}\t4_F_KAFRA1,{{\n\tend;\n}}\n");
        try
        {
            var admin = Caller.Gm(1, 99);
            var load = await f.Server.Gm.RunAsync(admin, 0, $"@loadnpc {rel}");
            Assert.True(load.Ok, load.Message);
            Assert.Single(f.Server.World.Npcs.All, n => n.ExName == name);
            Assert.True((await f.Server.Gm.RunAsync(admin, 0, $"@unloadnpcfile {rel}")).Ok);
            Assert.DoesNotContain(f.Server.World.Npcs.All, n => n.ExName == name);
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
        }
    }

    [Fact]
    public async Task ReloadingAFileReplacesItsMonsterSpawnLines()
    {
        // prt_fild01 and pay_fild02: no other test counts their monsters. The shared GameData gets the file's lines back
        // out at the end (the last reload removes them).
        var file = Path.Combine(Path.GetTempPath(), $"ro_reloadmob_{Guid.NewGuid():N}.txt");
        var key = file.Replace('\\', '/'); // spawn_data.filepath: the path after atcommand_normalize_npc_path
        var admin = Caller.Gm(1, 99);
        // dynamic_mobs: a reloaded line is spawned at once only on a map with players (npc.cpp:5391-5400), so a client
        // stays on prt_fild01 for the whole test
        var user = await f.NewAccountWithCharAsync("prt_fild01", 200, 200);
        await using var keep = new TestClient(f);
        await keep.EnterMapAsync(user);
        var map = f.Server.World.Map("prt_fild01")!;
        async Task<List<(int Id, int MobId, string Name, bool Dead, bool Pending)>> Mine() => await map.Actor.Ask(() =>
            map.LineMobs.Where(m => m.Spawn?.File == key).Select(m => (m.Id, m.Data.Id, m.Name, m.IsDead, m.SpawnPending)).ToList());
        int Lines() => f.Server.World.Data.Spawns.Count(s => s.File == key);
        await File.WriteAllTextAsync(file,
            "prt_fild01,100,100,10,10\tmonster\tReloadPoring\t1002,3,5000,0,0\n" +
            "pay_fild02,0,0\tmonster\tReloadLunatic\t1063,2,5000,0,0\n");
        try
        {
            var first = await f.Server.Gm.RunAsync(admin, 0, $"@reloadnpcfile {file}");
            Assert.True(first.Ok, first.Message);
            Assert.Equal("Script loaded.", first.Message); // nothing of the file was there before
            Assert.Equal(2, Lines()); // pay_fild02 is not loaded: its line waits for the map to start
            var mobs = await Mine();
            Assert.Equal(3, mobs.Count);
            Assert.All(mobs, m => Assert.Equal((1002, "ReloadPoring", false), (m.MobId, m.Name, m.Dead)));

            // one of them dies and waits for its respawn timer
            var deadId = mobs[0].Id;
            await map.Actor.Ask(() => { Combat.MobDead(map, map.LineMobs.Single(m => m.Id == deadId), null); return 0; });
            Assert.True((await Mine()).Single(m => m.Id == deadId).Pending);

            // the file now has 2 Fabre: the 3 Poring (the dead one too) are freed, the new line spawns on the loaded map
            await File.WriteAllTextAsync(file, "prt_fild01,100,100,10,10\tmonster\tReloadFabre\t1007,2,5000,0,0\n");
            var second = await f.Server.Gm.RunAsync(admin, 0, $"@reloadnpcfile {file}");
            Assert.True(second.Ok, second.Message);
            Assert.StartsWith("File unloaded.", second.Message); // npc_remove_mob_spawns found the lines
            Assert.Equal(1, Lines());
            mobs = await Mine();
            Assert.Equal(2, mobs.Count);
            Assert.All(mobs, m => Assert.Equal((1007, "ReloadFabre", false), (m.MobId, m.Name, m.Dead)));
            var onMap = await map.Actor.Ask(() => map.Units.OfType<Mob>().Where(m => m.Spawn?.File == key).Select(m => m.Data.Id).ToList());
            Assert.Equal([1007, 1007], onMap);
            Assert.Null(f.Server.World.UnitAt(deadId)); // the dead Poring does not come back

            // the file is gone: its monsters and lines go, nothing is loaded
            File.Delete(file);
            var third = await f.Server.Gm.RunAsync(admin, 0, $"@reloadnpcfile {file}");
            Assert.False(third.Ok);
            Assert.StartsWith("File unloaded.", third.Message);
            Assert.Equal(0, Lines());
            Assert.Empty(await Mine());
            Assert.Empty(await map.Actor.Ask(() => map.Units.OfType<Mob>().Where(m => m.Spawn?.File == key).ToList()));
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
            if (Lines() > 0) await f.Server.Gm.RunAsync(admin, 0, $"@reloadnpcfile {file}");
        }
    }
}
