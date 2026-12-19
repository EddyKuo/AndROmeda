// The L1 module loader (code review §5 Wave 3, Bootstrap/ModuleLoader.cs): the MCP module is found by its assembly
// attribute in the build output, a module that is turned on but missing is reported (a -p:EnableMcp=false build), and
// the old McpEnabled / --mcp switches still decide unless conf/ro_server.json "Modules" names "mcp".
using RoServer.Bootstrap;

namespace RoServer.Integration.Tests;

/// <summary>The L1 module loader (no server needed).</summary>
public sealed class ModuleLoaderTests
{
    [Fact]
    public void TheMcpModuleIsFoundInTheBuildOutput()
    {
        var found = ModuleLoader.Discover(AppContext.BaseDirectory, null);
        Assert.Equal(typeof(RoServer.Modules.Mcp.McpModule), found["mcp"].Type);
    }

    [Fact]
    public void AModuleThatIsNotThereIsReportedAndLeftOut()
    {
        var log = new List<string>();
        var none = ModuleLoader.Create(new ServerConfig(), ["mcp", "nosuch"], new Dictionary<string, RoServerModuleAttribute>(), log.Add);
        Assert.Empty(none);
        Assert.Equal(["mcp: not in this build (published with -p:EnableMcp=false)", "module nosuch: turned on but no assembly declares it"], log);
        Assert.Empty(ModuleLoader.Create(new ServerConfig(), [], log.Add));
    }

    [Fact]
    public void McpFollowsTheOldSwitchUnlessModulesSaysOtherwise()
    {
        Assert.Empty(new ServerConfig().EnabledModules(mcpFlag: false));
        Assert.Equal(["mcp"], new ServerConfig { McpEnabled = true }.EnabledModules(mcpFlag: false));
        Assert.Equal(["mcp"], new ServerConfig().EnabledModules(mcpFlag: true));
        var off = new ServerConfig { McpEnabled = true };
        off.Modules["MCP"] = false;
        Assert.Empty(off.EnabledModules(mcpFlag: false));
        Assert.Equal(["mcp"], off.EnabledModules(mcpFlag: true)); // --mcp still turns it on
        var listed = new ServerConfig();
        listed.Modules["mcp"] = true;
        Assert.Equal(["mcp"], listed.EnabledModules(mcpFlag: false));
    }
}
