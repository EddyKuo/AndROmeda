// F1 (docs/2-dev/22-server/227-csharp-server-prd.md §4.4) and A4 (§9.3): which project
// may reference which. Checked on the project files, so an unused reference
// is caught too, and on the built assemblies.
using System.Reflection;
using System.Xml.Linq;

namespace RoServer.Architecture.Tests;

public sealed class ReferenceRules
{
    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        ["RoServer.Protocol"] = [],
        ["RoServer.GameApi"] = [],
        ["RoServer.Scripting"] = ["RoServer.GameApi"],
        ["RoServer.Content"] = ["RoServer.GameApi"],
        ["RoServer.Core"] = ["RoServer.GameApi", "RoServer.Protocol"],
        ["RoServer.Npcs"] = ["RoServer.Core", "RoServer.GameApi", "RoServer.Scripting"], // NpcSetup, InstanceSetup (R6-9)
        ["RoServer.Bootstrap"] = ["RoServer.Core", "RoServer.GameApi", "RoServer.Protocol", "RoServer.Scripting", "RoServer.Content", "RoServer.Npcs"],
        ["RoServer.Modules.Mcp"] = ["RoServer.Bootstrap", "RoServer.Core", "RoServer.GameApi", "RoServer.Protocol", "RoServer.Scripting", "RoServer.Npcs"], // Npcs: GameServer.Npcs.Runtime (R6-9)
        ["RoServer.Modules.Gm"] = ["RoServer.Bootstrap", "RoServer.Core", "RoServer.GameApi", "RoServer.Protocol"],
        ["RoServer.Modules.Persistence"] = ["RoServer.Bootstrap", "RoServer.Core", "RoServer.GameApi", "RoServer.Scripting"], // GameApi: PluginStoreScope of plugin_kv (0.55)
        ["RoServer.Modules.Network"] = ["RoServer.Bootstrap", "RoServer.Core", "RoServer.GameApi", "RoServer.Protocol"],
        ["RoServer.Host"] = ["RoServer.Bootstrap", "RoServer.Modules.Gm", "RoServer.Modules.Mcp", "RoServer.Modules.Network", "RoServer.Modules.Persistence", "RoServer.Core", "RoServer.GameApi", "RoServer.Protocol", "RoServer.Scripting"],
    };

    internal static string ServerRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "ro_server", "RoServer.slnx");
            if (File.Exists(candidate)) return Path.GetDirectoryName(candidate)!;
        }
        throw new DirectoryNotFoundException("ro_server/RoServer.slnx not found");
    }

    public static TheoryData<string> Projects => [.. Allowed.Keys];

    [Theory]
    [MemberData(nameof(Projects))]
    public void ProjectReferencesFollowTheRules(string project)
    {
        var file = Path.Combine(ServerRoot(), "src", project, project + ".csproj");
        var refs = XDocument.Load(file).Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value))
            .ToList();
        var bad = refs.Except(Allowed[project]).ToList();
        Assert.True(bad.Count == 0, $"{project} must not reference {string.Join(", ", bad)}");
    }

    [Fact]
    public void EverySourceProjectHasARule()
    {
        var projects = Directory.GetDirectories(Path.Combine(ServerRoot(), "src")).Select(Path.GetFileName).ToList();
        Assert.Equal(Allowed.Keys.Order(), projects.Order()!);
    }

    [Theory]
    [MemberData(nameof(Projects))]
    public void BuiltAssembliesFollowTheRules(string project)
    {
        var asm = Assembly.Load(AssemblyName(project));
        var bad = asm.GetReferencedAssemblies().Select(a => a.Name!)
            .Where(n => n.StartsWith("RoServer.", StringComparison.Ordinal) && !Allowed[project].Contains(n))
            .ToList();
        Assert.True(bad.Count == 0, $"{project}.dll references {string.Join(", ", bad)}");
    }

    /// <summary>The assembly a project builds: its AssemblyName, else the project name.</summary>
    internal static string AssemblyName(string project) =>
        XDocument.Load(Path.Combine(ServerRoot(), "src", project, project + ".csproj")).Descendants("AssemblyName").FirstOrDefault()?.Value ?? project;

    [Fact] // the gate, ro_diff and the docs start build/ro_server/bin/RoServer.Host/<config>/net10.0/ro_server(.exe)
    public void HostBuildsAsRoServer()
    {
        Assert.Equal("ro_server", AssemblyName("RoServer.Host"));
        foreach (var project in Allowed.Keys.Where(p => p != "RoServer.Host"))
            Assert.Equal(project, AssemblyName(project));
    }

    [Fact] // P1: the Game API hands out values, never game objects (also inside generic arguments, arrays, events, fields)
    public void GameApiExposesNoCoreTypes()
    {
        var leaks = TypeLeaks.Find(Assembly.Load("RoServer.GameApi").GetExportedTypes(), publicOnly: true,
            ns => ns.StartsWith("RoServer.Core", StringComparison.Ordinal));
        Assert.Empty(leaks);
    }
}
