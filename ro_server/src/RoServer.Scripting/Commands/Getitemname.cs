// Ported from rathena src/map/script.cpp:14717-14738 (BUILDIN_FUNC(getitemname)) (commit 1c33058), GPL-3.0.
// item_db lookups go through Game API Inventory.FindItem / ItemInfo.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getitemname(&lt;item id&gt;|"&lt;aegis name&gt;"): the item's display name (ename), "null" for an unknown item.</summary>
public sealed class Getitemname : IScriptCommand
{
    /// <summary>ITEM_NAME_LENGTH (mmo.hpp): safestrncpy keeps 49 bytes.</summary>
    public const int ItemNameLength = 50;

    public IReadOnlyList<string> Names { get; } = ["getitemname"];

    public bool Run(ScriptState st)
    {
        var api = st.Vm.Host.Api;
        var ctx = new CallContext(Caller.Npc(st.Oid));
        int id;
        if (st.IsString(2))
            id = api?.Inventory.FindItem(ctx, st.GetLatin1(2)) is { Ok: true } f ? f.Value : 0;
        else id = st.GetNum(2);
        if (id <= 0 || api?.Inventory.ItemInfo(ctx, id) is not { Ok: true, Value: { } info })
        {
            st.PushConstStr("null"u8.ToArray());
            return true;
        }
        var name = CType.Bytes(info.Name);
        st.PushStr(name.Length >= ItemNameLength ? name[..(ItemNameLength - 1)] : name);
        return true;
    }
}
