using Xunit.Abstractions;

namespace RoServer.Scripting.Tests;

/// <summary>V1 over the real Renewal tree (through the ro_server/rathena junction).</summary>
public sealed class ScriptCheckTests(ITestOutputHelper output)
{
    [Fact]
    public void EveryRenewalFileParses()
    {
        var report = ScriptCheck.Run(TestPaths.RathenaRoot, TestPaths.ImportRoot, ScriptMode.Dev);

        Directory.CreateDirectory(TestPaths.BuildDir);
        File.WriteAllText(Path.Combine(TestPaths.BuildDir, "script-check-dev.json"), report.ToJson());

        output.WriteLine($"files {report.FilesParsed}/{report.FileCount}, parse {report.ParseSeconds}s, environment {report.EnvironmentSeconds}s");
        output.WriteLine($"done loading: {report.DoneLoading}");
        foreach (var (k, v) in report.Definitions) output.WriteLine($"  {k}: {v}");
        foreach (var (k, v) in report.SkippedLines) output.WriteLine($"  skipped {k}: {v}");
        output.WriteLine($"commands used {report.CommandsUsed} (adapted {report.CommandsUsedAdapted}), registered {report.CommandsRegistered} (adapted {report.CommandsAdapted})");
        output.WriteLine($"npcs {report.NpcsChecked}, disabled in dev mode {report.NpcsDisabled}");
        foreach (var e in report.Files.SelectMany(f => f.Errors).Take(30)) output.WriteLine("  " + e);
        foreach (var w in report.Warnings.Take(20)) output.WriteLine("  warning: " + w);

        Assert.Empty(report.Files.Where(f => !f.Parsed).Select(f => f.Path));
        Assert.True(report.FileCount >= 835, $"only {report.FileCount} files");
        Assert.True(report.Passed);

        // rAthena's "Done loading" in the reference container is 24186 NPCs: 4149 warps, 374 shops,
        // 19663 scripts, 3889 spawn sets. That includes npc/custom/ro_client_test.txt (14 shops,
        // 3 scripts) from conf/import/map_conf.txt; ro_server loads the same file through
        // data/import/npc/ro_client_test.conf (M3-5), so the counts are the container's, plus ro_server's own free
        // warper outside Prontera's south gate and its fourth-job NPC (1 script each) and the door to Prontera's new library (library_tw.txt, 2 warps; data/import/npc/*_tw.conf, not in the container on purpose,
        // 227-csharp-server-prd.md 「刻意不同」), and the keeper of the Rune Knight trial room (rune_room_tw.txt, 1 script), and the
        // trial of the Endless Tower (tower_trial_tw.txt, 49 scripts: the timer, 46 statues, 2 entries), and the engraver of wedding rings
        // (ring_engraving_tw.txt, 1 script).
        Assert.Equal(new DoneLoadingCounts(24186 + 55, 4149 + 2, 374, 19663 + 53, 3889), report.DoneLoading);
    }

    [Fact]
    public void StrictModeFailsWhileCommandsAreMissing()
    {
        var load = ScriptCheck.Load(TestPaths.RathenaRoot, TestPaths.ImportRoot);
        var strict = ScriptCheck.Report(load, CommandRegistry.CreateDefault(), ScriptMode.Strict);
        Directory.CreateDirectory(TestPaths.BuildDir);
        File.WriteAllText(Path.Combine(TestPaths.BuildDir, "script-check-strict.json"), strict.ToJson());
        Assert.False(strict.Passed);
        Assert.Equal(strict.FileCount, strict.FilesParsed);
        // Every used command has an adapter now; the one NPC left is kaf_izlu2dun, which calls the pre-renewal
        // F_MercKafra (baseline.json disabledAllow)
        Assert.Equal(1, strict.NpcsDisabled);
        Assert.DoesNotContain(strict.Commands, c => !c.Adapted && c.Uses > 0);
        Assert.Contains(strict.Commands, c => c.Name == "monster" && c.Adapted && c.Uses > 1000); // M3-7
        Assert.Contains(strict.Commands, c => c.Name == "mes" && c.Adapted && c.Uses > 1000); // M3-1
        Assert.Contains(strict.Commands, c => c.Name == "jump_zero" && c.Adapted);

        // local batch 37: the import NPC files come where rAthena reads conf/import/map_conf.txt's npc: lines, before
        // npc/re/scripts_main.conf (map.cpp:4172-4173, 5359-5365), so prontera's map_data.npc[] starts out the same
        var paths = load.FileList.Files.Select(f => f.Path).ToList();
        var clientTest = paths.FindIndex(p => p.EndsWith("ro_client_test.txt", StringComparison.Ordinal));
        var globalFunctions = paths.FindIndex(p => p.EndsWith("npc/other/Global_Functions.txt", StringComparison.Ordinal));
        Assert.InRange(clientTest, 0, globalFunctions - 1);
    }
}
