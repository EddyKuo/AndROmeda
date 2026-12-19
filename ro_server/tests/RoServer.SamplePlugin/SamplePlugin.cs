// An L2 plugin for the plugin host tests (docs/9-archive/91-plans/917-plugin-platform-architecture.md §4.2): one of each
// declaration, its behaviour set by config.json, so a test can change the plugin by rewriting that file:
//   "Greeting": what @sampleping answers (default "pong"); "ItemId", "SkillId": the hooked ids (default 501, 28);
//   "NpcName": the NPC (default "Sample#plugin"); "FailLoad": "true" makes Load throw;
//   "CommandDelayMs": @sampleping waits this long before it answers (an unload has to wait for it).
// Game API 0.55: it declares the Game API areas it calls (Meta.Permissions; config.json "Permissions" replaces them),
// @samplekv keeps values in IPluginContext.Store ("@samplekv set <key> <json>", "@samplekv get <key>"), and
// @samplecall answers the result code of a Game API call ("@samplecall get|zeny <char id>": Player.Get, or
// Player.AddZeny, which only "Player" or "Player.AddZeny" in the declaration allows).
// Written for ro_server.
using System.Globalization;
using RoServer.GameApi;

namespace RoServer.SamplePlugin;

public sealed class SamplePlugin : IRoPlugin
{
    public PluginMetadata Meta { get; } = new("sample", new Version(1, 0, 0), "plugin host test plugin") { Permissions = ["Player.Get"] };

    public void Load(IPluginContext plugin)
    {
        string Get(string key, string fallback) => plugin.Config.TryGetValue(key, out var v) ? v : fallback;
        if (Get("FailLoad", "false") == "true") throw new InvalidOperationException("FailLoad is set");
        var greeting = Get("Greeting", "pong");
        var delay = int.Parse(Get("CommandDelayMs", "0"), CultureInfo.InvariantCulture);

        plugin.Npc(new ContentNpcSpec(Get("NpcName", "Sample#plugin"), "prontera", 152, 180, 4, 111), async click =>
        {
            plugin.Api.Dialog.Say(click.Context, TextBytes.From(greeting));
            await plugin.Api.Dialog.Close(click.Context);
        });
        plugin.Command(new CommandSpec("sampleping", [99], "answers the configured greeting"), async cmd =>
        {
            if (delay > 0) await Task.Delay(delay);
            return CommandResult.Done(cmd.Args.Count > 0 ? $"{greeting} {string.Join(' ', cmd.Args)}" : greeting);
        });
        plugin.Command(new CommandSpec("samplekv", [99], "keeps a value in the plugin store"), async cmd =>
        {
            if (cmd.Args.Count >= 3 && cmd.Args[0] == "set")
            {
                await plugin.Store.SetAsync(PluginStoreScope.Server, 0, cmd.Args[1], string.Join(' ', cmd.Args.Skip(2)));
                return CommandResult.Ok;
            }
            if (cmd.Args.Count == 2 && cmd.Args[0] == "get")
                return CommandResult.Done(await plugin.Store.GetAsync(PluginStoreScope.Server, 0, cmd.Args[1]) ?? "(none)");
            return CommandResult.Fail("usage: @samplekv set <key> <json> | get <key>");
        });
        plugin.Command(new CommandSpec("samplecall", [99], "calls the Game API"), cmd =>
        {
            if (cmd.Args.Count != 2 || !int.TryParse(cmd.Args[1], CultureInfo.InvariantCulture, out var charId))
                return ValueTask.FromResult(CommandResult.Fail("usage: @samplecall get|zeny <char id>"));
            var code = cmd.Args[0] == "zeny"
                ? plugin.Api.Player.AddZeny(new CallContext(cmd.Context.Caller, charId), 1).Code
                : plugin.Api.Player.Get(cmd.Context, charId).Code;
            return ValueTask.FromResult(CommandResult.Done(code.ToString()));
        });
        plugin.HookItemUse(int.Parse(Get("ItemId", "501"), CultureInfo.InvariantCulture), _ => true);
        plugin.HookSkill(int.Parse(Get("SkillId", "28"), CultureInfo.InvariantCulture), new SkillHook(After: _ => { }));
        plugin.OnMapUnit(_ => { }, null);
        plugin.On<PlayerLogin>(_ => { });
        plugin.Every(TimeSpan.FromMilliseconds(20), () => ValueTask.CompletedTask);
        plugin.Background(async stop =>
        {
            try { await Task.Delay(Timeout.Infinite, stop); }
            catch (OperationCanceledException) { }
        });
    }

    public void Unload() { }
}
