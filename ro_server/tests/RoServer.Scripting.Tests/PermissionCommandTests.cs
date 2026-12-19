// permission_check / permission_add / permission_remove (Commands/Permission_check.cs, Permission_add.cs) over a fake
// Player group: rathena src/map/script.cpp:27747-27795 (commit 1c33058). Local batch 25.
using RoServer.GameApi;

namespace RoServer.Scripting.Tests;

public sealed class PermissionCommandTests
{
    private sealed class Env
    {
        public NpcTestApi T { get; } = new();
        /// <summary>The fake character's permissions (bit per e_pc_permission); starts with PC_PERM_TRADE and PC_PERM_PARTY.</summary>
        public ulong Bits { get; set; } = 0b11;
        public List<(int CharId, int Permission, bool On)> Sets { get; } = [];

        public Env()
        {
            T.Player.Handlers["HasPermission"] = a => (int)a[1]! == NpcTestApi.CharId
                ? ApiResult<bool>.Success((Bits & (1UL << (int)a[2]!)) != 0)
                : (ApiResult<bool>)ResultCode.NotFound;
            T.Player.Handlers["SetPermission"] = a =>
            {
                var (cid, perm, on) = ((int)a[1]!, (int)a[2]!, (bool)a[3]!);
                Sets.Add((cid, perm, on));
                if (on) Bits |= 1UL << perm;
                else Bits &= ~(1UL << perm);
                return ApiResult.Success;
            };
        }
    }

    [Fact]
    public void CheckAddAndRemoveTheAttachedPlayersPermission()
    {
        var e = new Env();
        e.T.Click("""
            {
                $@trade = permission_check(PC_PERM_TRADE);
                $@warp = permission_check(PC_PERM_WARP_ANYWHERE);
                permission_add PC_PERM_WARP_ANYWHERE;
                $@warp2 = permission_check(PC_PERM_WARP_ANYWHERE);
                permission_remove PC_PERM_TRADE, getcharid(0);
                $@trade2 = permission_check(PC_PERM_TRADE, getcharid(0));
                end;
            }
            """);
        Assert.Equal((1, 0, 1, 0), (e.T.Global("$@trade"), e.T.Global("$@warp"), e.T.Global("$@warp2"), e.T.Global("$@trade2")));
        Assert.Equal([(NpcTestApi.CharId, 10, true), (NpcTestApi.CharId, 0, false)], e.Sets);
        Assert.Empty(e.T.Errors);
    }

    [Fact]
    public void APermissionOutOfRangeIsAFailureWithRathenasMessage()
    {
        // permission < PC_PERM_TRADE || permission >= PC_PERM_MAX: ShowError("buildin_permission_check: ...") for all three
        // and SCRIPT_CMD_FAILURE, which run_func (script.cpp:4134-4138) only reports: the script goes on
        var e = new Env();
        e.T.Click("""
            {
                $@a = 1;
                permission_add PC_PERM_MAX;
                $@a = 2;
                end;
            }
            """);
        Assert.Equal(2, e.T.Global("$@a"));
        Assert.Contains(e.T.Errors, m => m.Contains("buildin_permission_check: Invalid permission 31"));
        Assert.Contains(e.T.Errors, m => m.Contains("Script command 'permission_add' returned failure."));
        Assert.Empty(e.Sets);

        var f = new Env();
        f.T.Click("""
            {
                $@b = permission_check(-1);
                $@b = 5;
                end;
            }
            """);
        Assert.Equal(5, f.T.Global("$@b"));
        Assert.Contains(f.T.Errors, m => m.Contains("buildin_permission_check: Invalid permission -1"));
    }

    [Fact]
    public void AnUnknownCharIdIsAnError()
    {
        // script_charid2sd (script.cpp:109-121): "Player with char id '%d' is not found.", then SCRIPT_CMD_FAILURE
        var e = new Env();
        e.T.Click("""
            {
                $@c = 1;
                permission_remove PC_PERM_TRADE, 42;
                $@c = 2;
                end;
            }
            """);
        Assert.Equal(2, e.T.Global("$@c"));
        Assert.Contains(e.T.Errors, m => m.Contains("buildin_permission_add: Player with char id '42' is not found."));
        Assert.Empty(e.Sets);
    }
}
