// Ported from rathena src/map/script.cpp:27747-27769 (BUILDIN_FUNC(permission_check)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>
/// permission_check(&lt;permission&gt;{,&lt;char id&gt;}): pc_has_permission, i.e. the player's group permissions
/// (conf/groups.yml) with this character's permission_add / permission_remove on top. A permission outside
/// PC_PERM_TRADE..PC_PERM_MAX-1 is an error that ends the script.
/// </summary>
public sealed class Permission_check : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["permission_check"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 3, "buildin_permission_check", out var cid)) return false;
        var permission = st.GetNum(2);
        if (permission is < 0 or >= PermissionIds.Max)
        {
            h.Log($"buildin_permission_check: Invalid permission {permission}");
            return false;
        }
        var r = h.Api!.Player.HasPermission(new CallContext(Caller.Npc(st.Oid), cid), cid, permission);
        st.PushInt(r is { Ok: true, Value: true } ? 1 : 0);
        return true;
    }
}
