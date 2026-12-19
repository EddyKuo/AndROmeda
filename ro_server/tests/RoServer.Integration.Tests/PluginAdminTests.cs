// Game API 0.55 on the running server (917-plugin-platform-architecture.md §11): the plugin folders through the GM commands
// (@plugins, @loadplugin, @reloadplugin, @unloadplugin; who may: groups.yml, like @reloadnpcfile) and the MCP tools
// (plugin_list for every level, plugin_load / plugin_reload / plugin_unload for admin); IPluginContext.Store in
// plugin_kv, kept over a reload and an unload, a character's values deleted with the character; and a plugin's Game
// API calls refused outside what it declared.
using System.Text.Json;
using RoServer.Bootstrap;
using RoServer.GameApi;
using RoServer.Modules.Mcp;
using RoServer.Scripting.ContentHost;

namespace RoServer.Integration.Tests;

[Collection(PluginServerCollection.Name)]
public sealed class PluginAdminTests(PluginServerFixture f) : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ro_itest_plugins_" + Guid.NewGuid().ToString("N")[..8]);

    private PluginHost Host => f.Server.Content!.Runtime;

    public void Dispose()
    {
        Host.UnloadPlugin("sample");
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>plugins/sample with the test plugin; ids that IntegrationPlugin (item 501, AL_HEAL) does not hook.</summary>
    private void SampleFolder(string extra = "")
    {
        var folder = Path.Combine(_dir, "sample");
        Directory.CreateDirectory(folder);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "RoServer.SamplePlugin.dll"), Path.Combine(folder, "RoServer.SamplePlugin.dll"), overwrite: true);
        File.WriteAllText(Path.Combine(folder, "config.json"),
            $$"""{ "ItemId": "502", "SkillId": "29", "NpcName": "Sample#admin"{{extra}} }""");
    }

    private void LoadDirectory()
    {
        SampleFolder();
        Assert.Empty(Host.LoadPluginDirectory(_dir));
    }

    private Task<GmCommandResult> Gm(string command, int group = 99, int charId = 0) =>
        f.Server.Gm.RunAsync(Caller.Gm(9_999_999, group), charId, command);

    [Fact]
    public async Task GmCommandsListReloadUnloadAndLoadAPluginFolder()
    {
        LoadDirectory();
        var list = await Gm("@plugins");
        Assert.True(list.Ok);
        Assert.Contains("sample: sample 1.0.0", list.Message);

        Assert.Equal(new GmCommandResult(true, "Plugin 'sample' reloaded."), await Gm("@reloadplugin sample"));
        Assert.Equal(new GmCommandResult(false, "Plugin 'sample' is already loaded (use @reloadplugin).\n@loadplugin failed."), await Gm("@loadplugin sample")); // msg 154 after a failure
        Assert.Equal(new GmCommandResult(true, "Plugin 'sample' unloaded."), await Gm("@unloadplugin sample"));
        Assert.Empty(Host.Plugins);
        Assert.Equal(new GmCommandResult(false, "Plugin 'sample' is not loaded (use @loadplugin).\n@reloadplugin failed."), await Gm("@reloadplugin sample"));
        Assert.Equal(new GmCommandResult(true, "Plugin 'sample' loaded."), await Gm("@loadplugin sample"));
        Assert.Equal(["sample"], Host.Plugins.Keys);

        // a broken version is refused and the running one stays
        SampleFolder(", \"FailLoad\": \"true\"");
        var refused = await Gm("@reloadplugin sample");
        Assert.False(refused.Ok);
        Assert.StartsWith("Plugin 'sample' could not be reloaded; the running version stays:", refused.Message);
        Assert.Equal(["sample"], Host.Plugins.Keys);

        // not a folder name; a group without the command in groups.yml (msg 246)
        Assert.False((await Gm("@unloadplugin ../sample")).Ok);
        Assert.StartsWith("Your GM level doesn't authorize you to perform this action.", (await Gm("@unloadplugin sample", group: 1)).Message); // msg 246
        Assert.Equal(["sample"], Host.Plugins.Keys);
    }

    [Fact]
    public async Task McpToolsListForEveryoneAndChangeForAdminOnly()
    {
        LoadDirectory();
        var tools = new McpTools(f.Server.Api, f.Server.Gm, new McpEventLog(f.Server.Api.Events), plugins: f.Server.Gm.Plugins);
        var list = tools.PluginList(McpLevel.Observe);
        Assert.Equal(ResultCode.Ok, list.Code);
        Assert.Contains("sample 1.0.0", JsonSerializer.Serialize(list.Value));

        Assert.Equal(ResultCode.NotPermitted, (await tools.PluginLoadAsync(McpLevel.Control, "sample")).Code);
        Assert.Equal(ResultCode.NotPermitted, (await tools.PluginUnloadAsync(McpLevel.Control, "sample")).Code);
        Assert.Equal(ResultCode.InvalidArgument, (await tools.PluginUnloadAsync(McpLevel.Admin, "..")).Code);
        Assert.Equal(ResultCode.NotFound, (await tools.PluginUnloadAsync(McpLevel.Admin, "nothing")).Code);
        Assert.Equal(ResultCode.Ok, (await tools.PluginLoadAsync(McpLevel.Admin, "sample")).Code); // a reload
        Assert.Equal(ResultCode.Ok, (await tools.PluginUnloadAsync(McpLevel.Admin, "sample")).Code);
        Assert.Empty(Host.Plugins);
        Assert.Equal(ResultCode.Ok, (await tools.PluginLoadAsync(McpLevel.Admin, "sample")).Code);
        Assert.Equal(["sample"], Host.Plugins.Keys);

        // without a plugin folder the tools are off
        var off = new McpTools(f.Server.Api, f.Server.Gm, new McpEventLog(f.Server.Api.Events));
        Assert.Equal(ResultCode.Unavailable, off.PluginList(McpLevel.Admin).Code);
    }

    [Fact]
    public async Task TheStoreIsInPostgresAndOutlivesAReloadAndAnUnload()
    {
        LoadDirectory();
        Assert.True((await Gm("@samplekv set note {\"n\": [1, 2]}")).Ok);
        Assert.True((await Gm("@reloadplugin sample")).Ok);
        Assert.Equal(new GmCommandResult(true, "{\"n\": [1, 2]}"), await Gm("@samplekv get note")); // the text as written (json, not jsonb)
        Assert.True((await Gm("@unloadplugin sample")).Ok);
        Assert.True((await Gm("@loadplugin sample")).Ok);
        Assert.Equal(new GmCommandResult(true, "{\"n\": [1, 2]}"), await Gm("@samplekv get note"));

        // in the table, under the plugin's id; a character's values go with the character
        var values = f.Store.PluginValues;
        Assert.Equal("{\"n\": [1, 2]}", await values.GetAsync("sample", PluginStoreScope.Server, 0, "note"));
        var user = await f.NewAccountWithCharAsync();
        var aid = (await f.Server.Accounts.FindAsync(user))!.AccountId;
        var charId = (await f.Server.Chars.ListAsync(aid)).Single().CharId;
        await values.SetAsync("sample", PluginStoreScope.Character, charId, "seen", "true");
        await values.SetAsync("sample", PluginStoreScope.Account, aid, "seen", "1");
        Assert.Equal([KeyValuePair.Create("seen", "true")], await values.ListAsync("sample", PluginStoreScope.Character, charId));
        await f.Store.Chars.DeleteAsync(charId);
        Assert.Empty(await values.ListAsync("sample", PluginStoreScope.Character, charId));
        Assert.Equal("1", await values.GetAsync("sample", PluginStoreScope.Account, aid, "seen")); // the account's stay
        Assert.True(await values.DeleteAsync("sample", PluginStoreScope.Server, 0, "note"));
    }

    [Fact]
    public async Task APluginCallsOnlyWhatItDeclared()
    {
        LoadDirectory();
        var user = await f.NewAccountWithCharAsync();
        var c = new TestClient(f);
        await using var _ = c;
        await c.EnterMapAsync(user);
        var charId = (int)c.CharList!.Characters[0].Gid;

        // SamplePlugin declares Player.Get only: Player.AddZeny is refused even for a command typed by a GM 99
        Assert.Equal(new GmCommandResult(true, "Ok"), await Gm($"@samplecall get {charId}"));
        Assert.Equal(new GmCommandResult(true, "NotPermitted"), await Gm($"@samplecall zeny {charId}"));
        // config.json "Permissions" replaces the declaration
        SampleFolder(""", "Permissions": ["Player"]""");
        Assert.True((await Gm("@reloadplugin sample")).Ok);
        Assert.Equal(new GmCommandResult(true, "Ok"), await Gm($"@samplecall zeny {charId}"));
    }
}
