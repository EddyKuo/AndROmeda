// Wave 2 (docs/9-archive/91-plans/918-code-review-and-refactor-plan.md §4.3 axis B 1): the folders of RoServer.Core that
// must not depend back on the game subsystems. Read from the source text the same way the RFC counts its cycle
// pairs: a file in Core/A that names RoServer.Core.B (a using, a using static or a qualified name) depends on B.
using System.Text.RegularExpressions;

namespace RoServer.Architecture.Tests;

public sealed partial class CoreLayerRules
{
    [GeneratedRegex(@"\bRoServer\.Core\.([A-Z][A-Za-z]+)\b")]
    private static partial Regex CoreNamespace();

    private static string CoreRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "ro_server", "src", "RoServer.Core");
            if (Directory.Exists(candidate)) return candidate;
        }
        throw new DirectoryNotFoundException("ro_server/src/RoServer.Core not found");
    }

    /// <summary>Folder of Core -> the other Core folders its .cs files name.</summary>
    private static SortedSet<string> DependenciesOf(string folder)
    {
        var deps = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(CoreRoot(), folder), "*.cs", SearchOption.AllDirectories))
            foreach (Match m in CoreNamespace().Matches(File.ReadAllText(file)))
                if (m.Groups[1].Value != folder) deps.Add(m.Groups[1].Value);
        return deps;
    }

    [Fact]
    public void PrimitivesDependOnNoOtherCoreFolder() => Assert.Empty(DependenciesOf("Primitives"));

    [Fact]
    public void DataDoesNotDependOnTheGameSubsystems()
    {
        // StatusData and BonusState (MobData.Status) live in Data since Wave 4 (Data/StatusData.cs, Data/BonusState.cs),
        // so Data names no game subsystem at all.
        var allowed = new[] { "Primitives" };
        Assert.Empty(DependenciesOf("Data").Except(allowed));
    }
}
