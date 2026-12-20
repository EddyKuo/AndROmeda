// The GM commands of a server (IGmCommands): the command parser (GmCommands), the L2 plugin commands in front of it
// (PluginCommandRouter) and the chat path in front of both (GmChatDispatcher). GameServer gets it from a factory, so the GM commands can live in their own module.
using RoServer.Bootstrap;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed class GmModule : IGmCommands
{
    public GmModule(GameWorld world, IGameApi api)
    {
        var data = world.Data;
        Commands = new GmCommands(api, data.Battle.Get("atcommand_spawn_quantity_limit", 100), data.Messages)
        {
            StatusId = name => data.StatusChanges.IdOf(name),
            CanUseCommand = data.Groups.Loaded ? data.Groups.CanUseCommand : null, // groups.yml by command name
            MaxRate = data.Limits.MaxRateCommand, // @exprate, @droprate
            WallClock = world.WallClock, // @jailfor / @jailtime (GmCommands.Jail.cs)
        };
        Router = new PluginCommandRouter(data.Groups, api, Commands, data.Messages); // L2 plugin commands first (none: GmCommands)
        Chat = new GmChatDispatcher(world, api, Router);
    }

    /// <summary>GameServer's factory for the built-in GM commands.</summary>
    public static IGmCommands Create(GameWorld world, IGameApi api) => new GmModule(world, api);

    public GmCommands Commands { get; }
    /// <summary>The plugin commands in front of Commands (PluginCommandRouter.cs).</summary>
    public PluginCommandRouter Router { get; }
    public GmChatDispatcher Chat { get; }

    public Func<string, bool, bool, Task<(bool Unloaded, bool Loaded)>>? NpcFile
    {
        get => Commands.NpcFile;
        set => Commands.NpcFile = value;
    }

    public IPluginAdmin? Plugins
    {
        get => Commands.Plugins;
        set => Commands.Plugins = value;
    }

    public Task<GmCommandResult> RunAsync(Caller caller, int callerCharId, string text) => Router.RunAsync(caller, callerCharId, text);

    public Task<bool> TryHandleChatAsync(RoServer.Core.Units.Player p, string message) => Chat.TryHandleChatAsync(p, message);
}
