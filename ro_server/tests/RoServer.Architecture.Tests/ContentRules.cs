// F1, F3 (docs/2-dev/22-server/227-csharp-server-prd.md §4.4) for new content (§3.2 #22, §6.6):
// RoServer.Content sees the game only through RoServer.GameApi, and every content module
// in it can be created by the content host (otherwise the host would skip it silently).
using System.Reflection;
using System.Xml.Linq;
using RoServer.GameApi;

namespace RoServer.Architecture.Tests;

public sealed class ContentRules
{
    private static readonly Assembly Content = Assembly.Load("RoServer.Content");

    [Fact]
    public void ContentReferencesOnlyTheGameApiAndTheFramework()
    {
        var bad = Content.GetReferencedAssemblies().Select(a => a.Name!)
            .Where(n => n != "RoServer.GameApi" && n != "System" && !n.StartsWith("System.", StringComparison.Ordinal) && n != "netstandard")
            .ToList();
        Assert.True(bad.Count == 0, $"RoServer.Content may use only RoServer.GameApi and the framework, not {string.Join(", ", bad)}");
    }

    [Fact] // members, generic arguments, arrays, events and base types (TypeLeaks)
    public void ContentTypesExposeNoServerTypes()
    {
        static bool Server(string ns) => ns.StartsWith("RoServer.Core", StringComparison.Ordinal) || ns.StartsWith("RoServer.Scripting", StringComparison.Ordinal)
            || ns.StartsWith("RoServer.Host", StringComparison.Ordinal) || ns.StartsWith("RoServer.Protocol", StringComparison.Ordinal)
            || ns.StartsWith("RoServer.Bootstrap", StringComparison.Ordinal) || ns.StartsWith("RoServer.Modules", StringComparison.Ordinal);
        Assert.Empty(TypeLeaks.Find(Content.GetTypes(), publicOnly: false, Server));
    }

    [Fact]
    public void EveryContentModuleCanBeCreatedByTheHost()
    {
        var modules = Content.GetTypes().Where(t => typeof(IContentModule).IsAssignableFrom(t) && !t.IsAbstract).ToList();
        Assert.NotEmpty(modules); // the sample NPC at least
        var hidden = modules.Where(t => !RoServer.Scripting.ContentHost.ContentRuntime.IsModule(t)).Select(t => t.FullName).ToList();
        Assert.True(hidden.Count == 0, $"not public or without a public parameterless constructor, so never loaded: {string.Join(", ", hidden)}");
    }

    [Fact] // L2 plugins (plugin-platform §6.3): the tests' plugin is built like an outside one, against the Game API only
    public void TheSamplePluginReferencesOnlyTheGameApi()
    {
        var file = Path.Combine(ReferenceRules.ServerRoot(), "tests", "RoServer.SamplePlugin", "RoServer.SamplePlugin.csproj");
        var refs = XDocument.Load(file).Descendants("ProjectReference").Select(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value));
        Assert.Equal(["RoServer.GameApi"], refs);
    }
}
