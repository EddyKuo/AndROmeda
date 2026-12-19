using RoServer.Scripting.Rathena;
using Xunit.Abstractions;

namespace RoServer.Scripting.Tests;

public sealed class ConstantTests(ITestOutputHelper output)
{
    [Fact]
    public void HardcodedConstantsAllResolve()
    {
        var list = CppConstantReader.Read(TestPaths.RathenaRoot, 20260219, true, out var unresolved);
        Assert.Empty(unresolved);
        Assert.True(list.Count > 10000, $"only {list.Count} constants");
        var byName = list.GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(0, byName["JOB_NOVICE"].Value);
        Assert.Equal(4001, byName["JOB_NOVICE_HIGH"].Value);
        Assert.True(byName["Zeny"].IsParameter);
        Assert.Equal(-1, byName["INFINITE_TICK"].Value);
        Assert.Equal(45, byName["WARPNPC"].Value); // export_constant_npc(JT_WARPNPC)
    }

    /// <summary>
    /// Compares with the list the reference rAthena build registers. The list is made by
    /// compiling Fixtures/constdump.cpp inside the rAthena container (see the file) and is
    /// kept in build/script-check/rathena-constants.tsv (F8); without it the test only logs.
    /// </summary>
    [Fact]
    public void HardcodedConstantsMatchTheReferenceBuild()
    {
        var truthFile = Path.Combine(TestPaths.BuildDir, "rathena-constants.tsv");
        if (!File.Exists(truthFile))
        {
            output.WriteLine($"{truthFile} not found; skipped");
            return;
        }
        var truth = File.ReadAllLines(truthFile).Select(l => l.Split('\t')).ToList();
        var list = CppConstantReader.Read(TestPaths.RathenaRoot, 20260219, true, out _);
        var diffs = new List<string>();
        for (var i = 0; i < Math.Max(truth.Count, list.Count); i++)
        {
            var t = i < truth.Count ? $"{truth[i][0]}={truth[i][1]} p{truth[i][2]} d{truth[i][3]}" : "-";
            var m = i < list.Count ? $"{list[i].Name}={list[i].Value} p{(list[i].IsParameter ? 1 : 0)} d{(list[i].Deprecated ? 1 : 0)}" : "-";
            if (t != m) diffs.Add($"#{i}: rathena {t} / ours {m}");
        }
        foreach (var d in diffs.Take(50)) output.WriteLine(d);
        Assert.Empty(diffs);
    }
}
