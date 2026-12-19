// L2 plugins on the running server (code review §5 Wave 3, docs/9-archive/91-plans/917-plugin-platform-architecture.md §4.1):
// a plugin command typed in chat goes through groups.yml like rAthena's (all_commands or the plugin's groups; a player
// who may not use it just chats), and through MCP / script callers too; an item use hook takes the item's script after
// the consume; a skill hook wraps the built-in effect; a map watcher sees players enter. After the unload every one of
// them is gone and the server answers as before.
using System.Buffers.Binary;
using System.Text;
using RoServer.Bootstrap;
using RoServer.Core.Skills;
using RoServer.GameApi;
using RoServer.Protocol;
using RoServer.Scripting.ContentHost;

namespace RoServer.Integration.Tests;

/// <summary>A plugin of this assembly, loaded by PluginPlatformTests only.</summary>
public sealed class IntegrationPlugin : IRoPlugin
{
    public static readonly List<string> Seen = [];
    /// <summary>The item hook takes the use (the script does not run) while set.</summary>
    public static volatile bool TakeItem = true;

    public PluginMetadata Meta { get; } = new("itest", new Version(1, 0));

    public void Load(IPluginContext plugin)
    {
        plugin.Command(new CommandSpec("itestping", [99]), cmd =>
            ValueTask.FromResult(CommandResult.Done(cmd.Args.Count > 0 ? "pong " + string.Join(' ', cmd.Args) : "pong")));
        plugin.HookItemUse(501, call =>
        {
            lock (Seen) Seen.Add($"item {call.ItemId} {call.CharId} {call.Map}");
            return TakeItem;
        });
        // level 9 is the plugin's own: the built-in heal is skipped; every other level heals as before
        plugin.HookSkill(SkillIds.AL_HEAL, new SkillHook(
            Before: cast => cast.Level == 9,
            After: cast => { lock (Seen) Seen.Add($"heal {cast.Level} {cast.CasterCharId}"); }));
        plugin.OnMapUnit(e => { if (e.Kind == MapUnitKind.Player) lock (Seen) Seen.Add($"enter {e.Map} {e.CharId}"); }, null);
    }

    public void Unload() { }
}

/// <summary>Hooks what the server cannot give a plugin.</summary>
public sealed class ImpossiblePlugin : IRoPlugin
{
    public PluginMetadata Meta { get; } = new("impossible", new Version(1, 0));

    public void Load(IPluginContext plugin)
    {
        plugin.HookSkill(SkillIds.HT_REMOVETRAP, new SkillHook(After: _ => { }));
        plugin.HookItemUse(99_999_999, _ => true);
        plugin.Command(new CommandSpec("heal", [99]), _ => ValueTask.FromResult(CommandResult.Ok));
        plugin.Command(new CommandSpec("accountinfo", [99]), _ => ValueTask.FromResult(CommandResult.Ok)); // conf/atcommands.yml: alias of @accinfo
    }

    public void Unload() { }
}

[Collection(PluginServerCollection.Name)]
public sealed class PluginPlatformTests(PluginServerFixture f)
{
    private PluginHost Host => f.Server.Content!.Runtime;

    private async Task<(TestClient Client, int CharId)> EnterAsync(int group)
    {
        var user = await f.NewAccountWithCharAsync(group: group);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.5);
        return (c, (int)c.CharList!.Characters[0].Gid);
    }

    private static async Task<List<string>> ChatLinesAsync(TestClient c) =>
        [.. (await c.Map!.DrainAsync(1)).Where(b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcNotifyPlayerchat.PacketId)
            .Select(b => Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(b).Message).TrimEnd('\0'))];

    private PlayerDetail Get(int charId) => f.Server.Api.Player.GetDetail(new CallContext(Caller.System), charId).Value!;

    private Task Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    [Fact]
    public async Task APluginCommandFollowsTheGroupsAndGoesAwayWithThePlugin()
    {
        var (gm, gmId) = await EnterAsync(group: 99);
        await using var _g = gm;
        var (player, _) = await EnterAsync(group: 0);
        await using var _p = player;
        Host.LoadPluginTypes("itest", [typeof(IntegrationPlugin)]);
        try
        {
            await gm.SayAsync("@itestping a b");
            Assert.Equal(["pong a b"], await ChatLinesAsync(gm));
            await player.SayAsync("@itestping"); // group 0 may not use it: normal chat (atcommand.cpp:12086-12089)
            Assert.Equal([$"{player.Name} : @itestping"], await ChatLinesAsync(player));
            var r = await f.Server.Gm.RunAsync(Caller.Gm(1, 99), gmId, "@itestping x"); // MCP gm_command, script atcommand
            Assert.Equal(new GmCommandResult(true, "pong x"), r);
        }
        finally { Host.UnloadPlugin("itest"); }

        await gm.SayAsync("@itestping");
        Assert.Equal(["@itestping is Unknown Command."], await ChatLinesAsync(gm));
        Assert.True(f.Server.World.Data.Groups.PluginCommands.IsEmpty);
    }

    [Fact]
    public async Task AnItemHookTakesTheScriptAfterTheConsume()
    {
        var (c, cid) = await EnterAsync(group: 0);
        await using var _c = c;
        await Gm(cid, $"@heal -{Get(cid).Info.Hp - 1}");
        int Potions() => Get(cid).Items.Where(i => i.ItemId == 501).Sum(i => i.Amount);
        async Task UseAsync()
        {
            var index = Get(cid).Items.First(i => i.ItemId == 501).Index;
            await c.Map!.SendAsync(new CzUseItem2 { Index = (ushort)(index + 2), Aid = c.Aid });
            await c.Map.DrainAsync(0.7);
        }
        var before = Potions();
        IntegrationPlugin.TakeItem = true;
        Host.LoadPluginTypes("itest", [typeof(IntegrationPlugin)]);
        try
        {
            await UseAsync();
            Assert.Equal(1, Get(cid).Info.Hp); // the potion's script did not run
            Assert.Equal(before - 1, Potions()); // but the potion was used up
            lock (IntegrationPlugin.Seen) Assert.Contains($"item 501 {cid} prontera", IntegrationPlugin.Seen);
        }
        finally { Host.UnloadPlugin("itest"); }

        Assert.True(f.Server.World.ItemUseHooks.IsEmpty);
        await UseAsync();
        Assert.True(Get(cid).Info.Hp > 1, "without the plugin the potion heals again");
    }

    [Fact]
    public async Task ASkillHookWrapsTheBuiltInEffectAndAMapWatcherSeesPlayersEnter()
    {
        Host.LoadPluginTypes("itest", [typeof(IntegrationPlugin)]);
        try
        {
            var (c, cid) = await EnterAsync(group: 0);
            await using var _c = c;
            lock (IntegrationPlugin.Seen) Assert.Contains($"enter prontera {cid}", IntegrationPlugin.Seen);
            await Gm(cid, $"@heal -{Get(cid).Info.Hp - 1}");

            var impl = SkillImpls.Get(SkillIds.AL_HEAL)!;
            Assert.NotSame(SkillImpls.BuiltIn(SkillIds.AL_HEAL), impl);
            var p = f.Server.World.OnlineByChar(cid)!;
            var map = p.Map!;
            await map.Actor.Ask(() => { impl.CastEndNoDamageId(map, p, p, 9, map.Now, 0); return 0; });
            Assert.Equal(1, Get(cid).Info.Hp); // Before took level 9
            await map.Actor.Ask(() => { impl.CastEndNoDamageId(map, p, p, 1, map.Now, 0); return 0; });
            Assert.True(Get(cid).Info.Hp > 1, "the built-in heal ran for level 1");
            lock (IntegrationPlugin.Seen)
            {
                Assert.Contains($"heal 9 {cid}", IntegrationPlugin.Seen);
                Assert.Contains($"heal 1 {cid}", IntegrationPlugin.Seen);
            }
        }
        finally { Host.UnloadPlugin("itest"); }
        Assert.Same(SkillImpls.BuiltIn(SkillIds.AL_HEAL), SkillImpls.Get(SkillIds.AL_HEAL));
        Assert.DoesNotContain(SkillIds.AL_HEAL, SkillHooks.Hooked);
    }

    [Fact]
    public void WhatTheServerCannotGiveAPluginIsRefused()
    {
        var ex = Assert.Throws<ContentLoadException>(() => Host.LoadPluginTypes("impossible", [typeof(ImpossiblePlugin)]));
        Assert.Contains(ex.Errors, e => e.Contains("trap targets", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("no item 99999999", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("@heal is a rAthena command", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("@accountinfo is an alias of @accinfo", StringComparison.Ordinal));
        Assert.DoesNotContain("impossible", Host.Plugins.Keys);
    }

    [Fact] // every member a skill class can answer is the built-in class's answer, except the three effects
    public void ThePluginSkillWrapperForwardsEveryOverridableMember()
    {
        var wrapper = typeof(PluginSkillImpl); // Core/Skills/PluginSkillImpl.cs (in RoServer.Bootstrap before boot52)
        const System.Reflection.BindingFlags All = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
        var virtuals = typeof(SkillImpl).GetMethods(All).Where(m => m.IsVirtual && !m.IsFinal && m.DeclaringType == typeof(SkillImpl)).ToList();
        Assert.NotEmpty(virtuals);
        var missing = virtuals.Where(m => wrapper.GetMethod(m.Name, All, [.. m.GetParameters().Select(p => p.ParameterType)])?.DeclaringType != wrapper)
            .Select(m => m.Name).ToList();
        Assert.True(missing.Count == 0, $"PluginSkillImpl does not override {string.Join(", ", missing)}");
    }
}
