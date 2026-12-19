// ScriptCheck-style coverage of item bonuses (M2-2): which "bonusN bType" forms the Renewal
// item_db scripts use and how many of them BonusPort handles. Writes build/item-bonus-coverage.txt.
using System.Text;
using System.Text.RegularExpressions;
using RoServer.Core.Status;

namespace RoServer.Core.Tests;

public sealed partial class BonusCoverageTests
{
    [GeneratedRegex(@"export_constant2\(\s*""(b\w+)""\s*,\s*(SP_\w+)\s*\)")]
    private static partial Regex ExportRegex();

    [GeneratedRegex(@"\bbonus([2-5]?)\s+(b[A-Za-z0-9_]+)")]
    private static partial Regex UseRegex();

    // pc_bonus2..5 types recorded for a later milestone instead of applied (autospell, addeff).
    private static readonly HashSet<(int, int)> Deferred =
    [
        (2, SpType.SP_ADDEFF), (2, SpType.SP_ADDEFF2), (2, SpType.SP_ADDEFF_WHENHIT),
        (3, SpType.SP_AUTOSPELL), (3, SpType.SP_AUTOSPELL_WHENHIT), (3, SpType.SP_ADDEFF), (3, SpType.SP_ADDEFF_WHENHIT), (3, SpType.SP_ADDEFF_ONSKILL),
        (4, SpType.SP_AUTOSPELL), (4, SpType.SP_AUTOSPELL_WHENHIT), (4, SpType.SP_AUTOSPELL_ONSKILL), (4, SpType.SP_ADDEFF), (4, SpType.SP_ADDEFF_WHENHIT), (4, SpType.SP_ADDEFF_ONSKILL),
        (5, SpType.SP_AUTOSPELL), (5, SpType.SP_AUTOSPELL_WHENHIT), (5, SpType.SP_AUTOSPELL_ONSKILL), (5, SpType.SP_ADDEFF_ONSKILL),
    ];

    [Fact]
    public void RenewalItemDbBonusCoverage()
    {
        var root = TestData.Paths.Root;
        var sp = typeof(SpType).GetFields().ToDictionary(f => f.Name, f => (int)f.GetRawConstantValue()!);
        var names = ExportRegex().Matches(File.ReadAllText(Path.Combine(root, "src", "map", "script_constants.hpp")))
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value, StringComparer.OrdinalIgnoreCase); // script names ignore case
        var uses = new Dictionary<(int Arity, string Name), int>();
        foreach (var file in Directory.GetFiles(Path.Combine(root, "db", "re"), "item_db*.yml"))
            foreach (Match m in UseRegex().Matches(File.ReadAllText(file)))
            {
                var key = (m.Groups[1].Value.Length == 0 ? 1 : int.Parse(m.Groups[1].Value), m.Groups[2].Value);
                uses[key] = uses.GetValueOrDefault(key) + 1;
            }

        var handled = Enumerable.Range(1, 5).ToDictionary(a => a, BonusPort.Handled);
        var rows = new List<(int Arity, string Name, int Uses, string State)>();
        foreach (var ((arity, name), count) in uses)
        {
            string state;
            if (!names.TryGetValue(name, out var spName) || !sp.TryGetValue(spName, out var type)) state = "unknown constant";
            else if (Deferred.Contains((arity, type))) state = "recorded (M6)";
            else state = handled[arity].Contains(type) ? "ported" : "not ported";
            rows.Add((arity, name, count, state));
        }
        rows = [.. rows.OrderByDescending(r => r.Uses).ThenBy(r => r.Name, StringComparer.Ordinal)];

        int Forms(string s) => rows.Count(r => r.State == s);
        int Uses(string s) => rows.Where(r => r.State == s).Sum(r => r.Uses);
        var total = rows.Sum(r => r.Uses);
        var sb = new StringBuilder();
        sb.AppendLine("# Item bonus coverage: rathena db/re/item_db*.yml (commit 1c33058) against BonusPort");
        sb.AppendLine($"forms {rows.Count}, uses {total}");
        foreach (var s in new[] { "ported", "recorded (M6)", "not ported", "unknown constant" })
            sb.AppendLine($"{s}: {Forms(s)} forms, {Uses(s)} uses ({100.0 * Uses(s) / total:F1}%)");
        sb.AppendLine();
        foreach (var r in rows)
            sb.AppendLine($"{(r.Arity == 1 ? "bonus" : "bonus" + r.Arity)} {r.Name}\t{r.Uses}\t{r.State}");
        var outDir = Path.Combine(Path.GetDirectoryName(TestData.ServerRoot)!, "build");
        Directory.CreateDirectory(outDir);
        File.WriteAllText(Path.Combine(outDir, "item-bonus-coverage.txt"), sb.ToString());

        // the only unknown form is a typo in item_db ("bonus bonus,..."), which rathena rejects as well
        Assert.Equal(["bonus"], rows.Where(r => r.State == "unknown constant").Select(r => r.Name));
        Assert.True(Uses("ported") * 100 / total >= 90, sb.ToString());
    }
}
