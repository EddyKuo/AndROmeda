using Xunit.Abstractions;

namespace RoServer.Scripting.Tests;

/// <summary>
/// V2 (PRD §9.4, M0-9): our disassembly of every Renewal script/function definition against
/// rAthena's DEBUG_DISASM output, stored as a digest (Fixtures/rathena-disasm-digest.txt, one
/// hash per definition, no rAthena text). Regenerating it needs docker:
/// docs/4-status/42-coverage/427-script-disassembly.md.
/// </summary>
public sealed class RathenaDisassemblyTests(ITestOutputHelper output)
{
    private static string DigestPath => Path.Combine(TestPaths.ServerRoot, "tests", "RoServer.Scripting.Tests", "Fixtures", "rathena-disasm-digest.txt");

    [Fact]
    public void EveryDefinitionMatchesRathena()
    {
        var rathena = ScriptDisassemblyDump.ReadDigest(File.ReadAllText(DigestPath));
        var ours = ScriptDisassemblyDump.FromLoad(ScriptCheck.Load(TestPaths.RathenaRoot, null));
        var cmp = ScriptDisassemblyDump.Compare(rathena, ours);

        output.WriteLine($"compared {cmp.Compared} definitions ({rathena.Count} in the digest, {ours.Count} ours)");
        foreach (var k in cmp.Different.Take(20)) output.WriteLine($"  different: {k}");
        foreach (var k in cmp.OnlyRathena.Take(20)) output.WriteLine($"  only rathena: {k}");
        foreach (var k in cmp.OnlyOurs.Take(20)) output.WriteLine($"  only ours: {k}");

        Assert.True(rathena.Count > 1000, $"digest has only {rathena.Count} entries");
        Assert.Empty(cmp.Different);
        Assert.Empty(cmp.OnlyRathena);
        Assert.Empty(cmp.OnlyOurs);
    }

    [Fact]
    public void RathenaLogBlocksAreSplitAtHeaderAndNop()
    {
        var log = "[Status] loading\n@@DISASM npc/a.txt:3\n000001 C_NAME End\x1b[K\n000005 C_ARG\x1b[K\n000006 C_STR a\nb\x1b[K\n000009 C_FUNC\x1b[K\n00000a C_NOP\x1b[K\n[Info] x\n" +
                  "@@DISASM db/re/item_db.yml:9\n000001 C_NOP\n@@DISASM npc/b.txt:7\n000001 C_NOP\n";
        var blocks = ScriptDisassemblyDump.ParseRathenaLog(System.Text.Encoding.Latin1.GetBytes(log));
        Assert.Equal(["npc/a.txt:3", "npc/b.txt:7"], blocks.Select(b => b.Key));
        Assert.Equal("000001 C_NAME end\n000005 C_ARG\n000006 C_STR a\nb\n000009 C_FUNC\n00000a C_NOP\n", blocks[0].Text);
    }

    /// <summary>
    /// Opt-in tool (set RO_DISASM_OUT): writes ours.txt, and with RO_DISASM_RATHENA_LOG
    /// rathena.txt, diff.txt and, when RO_DISASM_WRITE_DIGEST=1, the digest fixture.
    /// </summary>
    [Fact]
    public void WriteDumpsWhenAsked()
    {
        var outDir = Environment.GetEnvironmentVariable("RO_DISASM_OUT");
        if (string.IsNullOrEmpty(outDir)) return;
        var log = new StringWriter();
        var digest = Environment.GetEnvironmentVariable("RO_DISASM_WRITE_DIGEST") == "1" ? DigestPath : null;
        ScriptDisassemblyDump.Run(TestPaths.RathenaRoot, outDir, Environment.GetEnvironmentVariable("RO_DISASM_RATHENA_LOG"), digest, log);
        output.WriteLine(log.ToString());
    }
}
