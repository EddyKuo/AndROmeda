// @addperm / @rmvperm <permission_name>: add or remove one permission on the character only (sd->permissions), until
// it logs out. Ported from rathena src/map/atcommand.cpp:10274-10365 ACMD_FUNC(addperm), ACMD_FUNC(rmvperm) and
// src/map/pc_groups.hpp:58-92 pc_g_permission_name (commit 1c33058), GPL-3.0. Local batch 25.
using RoServer.Core.Data;
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    private Result ChangePermission(CallContext ctx, string message, string typed, bool add)
    {
        var names = PlayerGroupDb.PermissionNameList;
        var lines = new List<string>();
        void List()
        {
            lines.Add(M(1379)); // -- Permission List
            foreach (var n in names) lines.Add("- " + n);
        }
        if (message.Length == 0)
        {
            lines.Add(F(1378, typed)); // Usage: %s <permission_name>
            List();
            return new(false, string.Join('\n', lines));
        }
        // ARR_FIND(0, perm_size, i, strcmpi(pc_g_permission_name[i].name, message) == 0)
        var i = 0;
        while (i < names.Count && !string.Equals(names[i], message, StringComparison.OrdinalIgnoreCase)) i++;
        if (i == names.Count)
        {
            lines.Add(F(1380, message)); // '%s' is unknown permission.
            List();
            return new(false, string.Join('\n', lines));
        }
        if (api.Player.Get(ctx, ctx.Subject) is not { Ok: true, Value: { } me }) return new(false, M(3)); // Character not found.
        bool Has(int p) => api.Player.HasPermission(ctx, ctx.Subject, p) is { Ok: true, Value: true };
        if (add && Has(i))
            return new(false, F(1381, me.Name, names[i])); // User '%s' already possesses the '%s' permission.
        if (!add && !Has(i))
        {
            lines.Add(F(1382, me.Name, names[i])); // User '%s' doesn't possess the '%s' permission.
            lines.Add(F(1383, me.Name)); // -- User '%s' Permissions
            for (var p = 0; p < names.Count; p++)
                if (Has(p)) lines.Add("- " + names[p]);
            return new(false, string.Join('\n', lines));
        }
        var r = api.Player.SetPermission(ctx, ctx.Subject, i, add); // sd->permissions.set / reset
        if (!r.Ok) return Failed(r);
        return new(true, F(1384, me.Name)); // User '%s' permissions updated successfully. The changes are temporary.
    }
}
