// The L1 module boundaries of code review §6.2 Wave 1 (Step 5) and docs/9-archive/91-plans/917-plugin-platform-architecture.md §6.3:
// RoServer.Bootstrap stays a platform without a database driver or ASP.NET Core, the server MCP is the only project on
// Microsoft.AspNetCore.App and RoServer.Host can be built without it, the GM commands and the MCP do not know each other
// or the database module, and the migrations keep the DbUp journal names they had in ro_server.exe.
using System.Reflection;
using System.Xml.Linq;

namespace RoServer.Architecture.Tests;

public sealed class ModuleRules
{
    private static readonly string[] DatabaseOrWeb = ["Npgsql", "Dapper", "dbup", "DbUp", "Microsoft.AspNetCore", "ModelContextProtocol"];

    private static XDocument Project(string name) => XDocument.Load(Path.Combine(ReferenceRules.ServerRoot(), "src", name, name + ".csproj"));

    private static IEnumerable<string> Includes(XDocument project, string item) =>
        project.Descendants(item).Select(e => e.Attribute("Include")!.Value);

    [Fact]
    public void BootstrapHasNoDatabaseDriverAndNoAspNetCore()
    {
        var project = Project("RoServer.Bootstrap");
        Assert.Empty(Includes(project, "PackageReference"));
        Assert.Empty(Includes(project, "FrameworkReference"));
        var bad = Assembly.Load("RoServer.Bootstrap").GetReferencedAssemblies().Select(a => a.Name!)
            .Where(n => DatabaseOrWeb.Any(p => n.StartsWith(p, StringComparison.Ordinal))).ToList();
        Assert.True(bad.Count == 0, $"RoServer.Bootstrap.dll references {string.Join(", ", bad)}");
    }

    [Fact]
    public void OnlyTheMcpModuleUsesAspNetCore()
    {
        var src = Path.Combine(ReferenceRules.ServerRoot(), "src");
        var users = Directory.GetDirectories(src).Select(Path.GetFileName)
            .Where(p => Includes(Project(p!), "FrameworkReference").Contains("Microsoft.AspNetCore.App")
                     || Includes(Project(p!), "PackageReference").Any(r => r.StartsWith("ModelContextProtocol", StringComparison.Ordinal)))
            .ToList();
        Assert.Equal(["RoServer.Modules.Mcp"], users);
    }

    [Fact] // dotnet publish -p:EnableMcp=false: no reference to the MCP module, so no Microsoft.AspNetCore.App in ro_server.runtimeconfig.json
    public void HostReferencesTheMcpModuleOnlyWhenEnableMcpIsNotFalse()
    {
        var mcp = Project("RoServer.Host").Descendants("ProjectReference")
            .Where(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value) == "RoServer.Modules.Mcp").ToList();
        var reference = Assert.Single(mcp);
        var condition = reference.Attribute("Condition")?.Value ?? reference.Parent?.Attribute("Condition")?.Value;
        Assert.Equal("'$(EnableMcp)' != 'false'", condition);
    }

    [Theory]
    [InlineData("RoServer.Modules.Mcp", "RoServer.Modules.Gm")]
    [InlineData("RoServer.Modules.Mcp", "RoServer.Modules.Persistence")]
    [InlineData("RoServer.Modules.Gm", "RoServer.Modules.Mcp")]
    [InlineData("RoServer.Modules.Gm", "RoServer.Modules.Persistence")]
    [InlineData("RoServer.Bootstrap", "RoServer.Modules.Persistence")]
    [InlineData("RoServer.Bootstrap", "RoServer.Modules.Mcp")]
    [InlineData("RoServer.Bootstrap", "RoServer.Modules.Gm")]
    [InlineData("RoServer.Bootstrap", "RoServer.Modules.Network")]
    [InlineData("RoServer.Modules.Network", "RoServer.Modules.Gm")]
    [InlineData("RoServer.Modules.Network", "RoServer.Modules.Mcp")]
    [InlineData("RoServer.Modules.Network", "RoServer.Modules.Persistence")]
    [InlineData("RoServer.Modules.Mcp", "RoServer.Modules.Network")]
    [InlineData("RoServer.Modules.Gm", "RoServer.Modules.Network")]
    [InlineData("RoServer.Modules.Persistence", "RoServer.Modules.Network")]
    public void AModuleDoesNotReferenceAnother(string project, string forbidden)
    {
        Assert.DoesNotContain(forbidden, Project(project).Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value)));
        Assert.DoesNotContain(forbidden, Assembly.Load(project).GetReferencedAssemblies().Select(a => a.Name));
    }

    /// <summary>The composition root stays small (917-plugin-platform-architecture.md §8 Phase 3, code review §5 Wave 4).</summary>
    private const int BootstrapLineLimit = 1500;

    [Fact] // Wave 4: the ports, the framing and the packet handlers are RoServer.Modules.Network; Bootstrap only wires them
    public void BootstrapOpensNoSocketAndHandlesNoPacket()
    {
        var bootstrap = Path.Combine(ReferenceRules.ServerRoot(), "src", "RoServer.Bootstrap");
        string[] network = ["System.Net.Sockets", "TcpListener", "TcpClient", "NetworkStream", "PacketListener", "PacketConnection", "MapServer"];
        var bad = SourceFiles(bootstrap)
            .SelectMany(f => network.Where(n => CrossActorWaitRules.Strip(File.ReadAllText(f)).Contains(n, StringComparison.Ordinal))
                .Select(n => $"{Path.GetFileName(f)}: {n}"))
            .ToList();
        Assert.True(bad.Count == 0, "RoServer.Bootstrap uses the network layer: " + string.Join(", ", bad));
        var types = Assembly.Load("RoServer.Bootstrap").GetTypes().Where(t => t.Namespace?.Contains("Network", StringComparison.Ordinal) == true).ToList();
        Assert.Empty(types);
    }

    /// <summary>The .cs files of a project folder, without what the build writes into its obj/ and bin/.</summary>
    internal static IEnumerable<string> SourceFiles(string project) =>
        Directory.GetFiles(project, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(project, f).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(part => part is "obj" or "bin"));

    [Fact] // R6-9: a stray obj/ inside the project (a build without Directory.Build.props) is not counted
    public void SourceFilesLeaveOutObjAndBin()
    {
        var root = Directory.CreateTempSubdirectory("ro-modulerules-");
        try
        {
            foreach (var dir in new[] { "", "Sub", "obj/Debug", "bin/Debug", "Sub/obj" })
            {
                Directory.CreateDirectory(Path.Combine(root.FullName, dir));
                File.WriteAllText(Path.Combine(root.FullName, dir, "A.cs"), "class A {}");
            }
            Assert.Equal(["A.cs", Path.Combine("Sub", "A.cs")],
                SourceFiles(root.FullName).Select(f => Path.GetRelativePath(root.FullName, f)).Order(StringComparer.Ordinal));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void BootstrapStaysUnderItsLineLimit()
    {
        var bootstrap = Path.Combine(ReferenceRules.ServerRoot(), "src", "RoServer.Bootstrap");
        // R6-9: generated files under obj/ (or bin/), when the build puts them inside the project, are not Bootstrap's code
        var lines = SourceFiles(bootstrap).Sum(f => File.ReadAllLines(f).Length);
        Assert.True(lines < BootstrapLineLimit, $"RoServer.Bootstrap has {lines} lines (limit {BootstrapLineLimit}): move the work into a module");
    }

    [Fact] // DbUp's journal (schemaversions) holds these names: databases migrated by ro_server.exe before Wave 1 must not run them again
    public void MigrationsKeepTheirJournalNames()
    {
        var names = Assembly.Load("RoServer.Modules.Persistence").GetManifestResourceNames().Where(n => n.EndsWith(".sql", StringComparison.Ordinal)).ToList();
        var files = Directory.GetFiles(Path.Combine(ReferenceRules.ServerRoot(), "db", "migrations"), "*.sql").Select(Path.GetFileName);
        Assert.Equal(files.Select(f => "RoServer.Host.Migrations." + f).Order(StringComparer.Ordinal), names.Order(StringComparer.Ordinal));
    }
}
