// Ported from rathena src/map/script.cpp:27771-27795 (BUILDIN_FUNC(permission_add), BUILDIN_DEF2 permission_remove at
// 28650-28651) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>
/// permission_add(&lt;permission&gt;{,&lt;char id&gt;}) / permission_remove(...): sd->permissions.set / reset, on this
/// character only (until it logs out). The error text for a bad permission is "buildin_permission_check" for both, as
/// in rAthena.
/// </summary>
public sealed class Permission_add : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["permission_add", "permission_remove"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 3, "buildin_permission_add", out var cid)) return false; // __FUNCTION__ for both names
        var permission = st.GetNum(2);
        if (permission is < 0 or >= PermissionIds.Max)
        {
            h.Log($"buildin_permission_check: Invalid permission {permission}");
            return false;
        }
        var on = st.FuncName == "permission_add"; // strcmp(script_getfuncname(st), "permission_add") == 0
        var r = h.Api!.Player.SetPermission(new CallContext(Caller.Npc(st.Oid), cid), cid, permission, on);
        if (!r.Ok) h.Log($"buildin_permission_add: {r.Code}");
        return true;
    }
}
