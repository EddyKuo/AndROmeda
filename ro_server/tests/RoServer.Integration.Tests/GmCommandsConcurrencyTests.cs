// Wave 0 P0-1 (918-code-review-and-refactor-plan.md §2): the server has one GmCommands for every player and MCP call, so
// a command that waits inside the Game API must not see the name another call typed meanwhile. No server needed: the
// Game API is a proxy whose GetByName holds the first call until the second one has finished.
using System.Reflection;
using RoServer.Core.Data;
using RoServer.GameApi;
using RoServer.Modules.Gm;

namespace RoServer.Integration.Tests;

public sealed class GmCommandsConcurrencyTests
{
    /// <summary>IGameApi whose Player.GetByName("hold") blocks until Release; every other call answers NotFound.</summary>
    public class HoldingApi : DispatchProxy
    {
        public readonly ManualResetEventSlim Entered = new(), Release = new();
        private object? _player;

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name == "get_Player")
                return _player ??= CreatePlayer(this);
            throw new NotSupportedException(method.Name);
        }

        private static object CreatePlayer(HoldingApi owner)
        {
            var p = Create<IPlayerApi, HoldingPlayer>();
            ((HoldingPlayer)(object)p).Owner = owner;
            return p;
        }
    }

    public class HoldingPlayer : DispatchProxy
    {
        public HoldingApi Owner = null!;

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name == nameof(IPlayerApi.GetByName) && (string)args![1]! == "hold")
            {
                Owner.Entered.Set();
                Assert.True(Owner.Release.Wait(TimeSpan.FromSeconds(30)));
            }
            if (method.ReturnType == typeof(ApiResult<PlayerInfo>)) return new ApiResult<PlayerInfo>(ResultCode.NotFound, null);
            throw new NotSupportedException(method.Name);
        }
    }

    [Fact]
    public async Task ACommandWaitingInTheApiKeepsItsOwnName()
    {
        var api = DispatchProxy.Create<IGameApi, HoldingApi>();
        var holder = (HoldingApi)(object)api;
        var msgs = MsgTable.FromText("3: Character not found.\n153: %s is Unknown Command.\n154: %s failed.\n");
        var gm = new GmCommands(api, messages: msgs);

        var first = Task.Run(() => gm.RunAsync(Caller.Gm(1, 99), 0, "@kick hold"));
        Assert.True(holder.Entered.Wait(TimeSpan.FromSeconds(30)));
        // a second command runs to the end while the first one waits inside GetByName
        var second = await gm.RunAsync(Caller.Gm(2, 99), 0, "@nosuchcommand");
        Assert.Equal("@nosuchcommand is Unknown Command.", second.Message);
        holder.Release.Set();
        var r = await first;
        Assert.False(r.Ok);
        Assert.Equal("Character not found.\n@kick failed.", r.Message);
    }
}
