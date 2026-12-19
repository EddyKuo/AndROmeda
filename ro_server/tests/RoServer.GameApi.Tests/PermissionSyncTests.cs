// Permissions.Rules and the operations of IGameApi stay in step (918-code-review-and-refactor-plan.md axis B 5; PRD §5.11
// P8). Operation names are "Group.Operation" strings on both sides, so nothing but these checks notices a rule for an
// operation that was renamed or removed, or an implementation that checks another operation's name:
//  1. every rule names a group of IGameApi and an operation of that group (or the group's "*");
//  2. every "Group.Operation" string in Core/Api names an operation;
//  3. every operation checks its own name first (ApiServiceBase.Denied, seen through Core.Api.PermissionTrace).
// The operations come from ApiOperations, the list ApiContractSweepTests walks.
using System.Text.RegularExpressions;
using RoServer.Core.Api;

namespace RoServer.GameApi.Tests;

// System calls with neutral arguments may change the GameData all TestWorlds share (see ApiContractSweepTests).
[Collection(SharedDataWriters.Name)]
public sealed class PermissionSyncTests
{
    public static IEnumerable<object[]> Operations() => ApiOperations.All().Select(o => new object[] { o.Name });

    private static HashSet<string> OperationNames() => ApiOperations.All().Select(o => o.PermissionName).ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> Groups() => ApiOperations.PermissionGroups().ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void EveryRuleNamesAnOperation()
    {
        var ops = OperationNames();
        var groups = Groups();
        var stale = Permissions.Operations
            .Where(key => key.EndsWith(".*", StringComparison.Ordinal) ? !groups.Contains(key[..^2]) : !ops.Contains(key))
            .Order(StringComparer.Ordinal).ToList();
        Assert.True(stale.Count == 0, "rules for no operation: " + string.Join(", ", stale));
    }

    [Fact]
    public void EveryOperationNameInTheImplementationIsAnOperation()
    {
        var ops = OperationNames();
        var groups = string.Join("|", Groups().Order(StringComparer.Ordinal));
        var literal = new Regex($"\"((?:{groups})\\.[A-Za-z0-9]+)\"");
        var dir = Path.Combine(Shared.ServerRoot, "src", "RoServer.Core", "Api");
        var unknown = new List<string>();
        foreach (var file in Directory.EnumerateFiles(dir, "*.cs"))
            foreach (Match m in literal.Matches(File.ReadAllText(file)))
                if (!ops.Contains(m.Groups[1].Value)) unknown.Add($"{Path.GetFileName(file)}: {m.Groups[1].Value}");
        Assert.True(unknown.Count == 0, "names no operation has: " + string.Join(", ", unknown));
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public void EachOperationChecksItsOwnNameFirst(string name)
    {
        // progressbar waits for the client's CZ_PROGRESS (ApiContractSweepTests); its check runs before the wait
        var op = ApiOperations.All().Single(o => o.Name == name);
        using var w = new TestWorld();
        var p = w.AddPlayer("Perm" + Guid.NewGuid().ToString("N")[..6]);
        using var rec = PermissionTrace.Record();
        if (name == "Unit.ProgressBar")
            _ = op.Method.Invoke(op.Api.GetValue(w.Api), [new CallContext(Caller.System, p.CharId), 0, 0]);
        else
            ApiContractSweepTests.Call(w, op, new CallContext(Caller.System, p.CharId));
        Assert.True(rec.Checks.Count > 0, $"{name} checked no permission");
        Assert.Equal(op.PermissionName, rec.Checks[0]);
    }
}
