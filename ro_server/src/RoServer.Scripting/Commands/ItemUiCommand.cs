// Shared argument reading for the item-window commands (item_reform, laphine_synthesis): an item given as a name
// (item_db.searchname) or a number (item_db.exists), as rathena's buildins read it.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

internal static class ItemUiCommand
{
    /// <summary>The item id at argument <paramref name="loc"/>, 0 when absent, null (after logging) when unknown.</summary>
    public static int? ItemArg(ScriptState st, IGameApi api, CallContext ctx, int loc, string func)
    {
        if (!st.HasData(loc)) return 0;
        if (st.IsString(loc))
        {
            var name = CType.Latin1(st.GetStr(loc));
            if (api.Inventory.FindItem(ctx, name) is { Ok: true } f) return f.Value;
            st.Vm.Host.Log($"{func}: Item \"{name}\" does not exist.");
            return null;
        }
        var id = st.GetNum(loc);
        if (id > 0 && api.Inventory.FindItem(ctx, id.ToString(System.Globalization.CultureInfo.InvariantCulture)) is { Ok: true }) return id;
        st.Vm.Host.Log($"{func}: Item ID {id} does not exist.");
        return null;
    }
}
