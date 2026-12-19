// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(gethominfo) 15998-16026,
// BUILDIN_FUNC(checkhomcall) 12816-12832, BUILDIN_FUNC(morphembryo) 12760-12793, BUILDIN_FUNC(homunculus_mutate)
// 12721-12754 and BUILDIN_FUNC(getfreecell) 20657-20724. hom_vaporize, hom_mutate and map_search_freecell are the
// Unit group's (Core/Units/ScriptUnits.Misc.cs, Core/Units/HomunculusPort.cs).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>gethominfo(&lt;type&gt;{,&lt;char_id&gt;})</summary>
public sealed class Gethominfo : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["gethominfo"];

    public bool Run(ScriptState st)
    {
        var type = st.GetNum(2);
        HomunculusInfo? hd = null;
        if (st.Vm.CharId2Sd(st, 3, "buildin_gethominfo", out var cid) && CommandApi.Api(st) is { } api
            && api.Homunculus.Get(CommandApi.Context(st, cid), cid) is { Ok: true, Value: { } h })
            hd = h;
        if (hd is null)
        {
            if (type == 2) st.PushConstStr("null"u8.ToArray());
            else st.PushInt(0);
            return true;
        }
        switch (type)
        {
            case 0: st.PushInt(hd.HomunId); break;
            case 1: st.PushInt(hd.Class); break;
            case 2: st.PushStr(Encoding.Latin1.GetBytes(hd.Name)); break;
            case 3: st.PushInt(hd.Intimacy); break;
            case 4: st.PushInt(hd.Hunger); break;
            case 5: st.PushInt(hd.Renamed ? 1 : 0); break;
            case 6: st.PushInt(hd.Level); break;
            case 7: st.PushInt(hd.UnitId); break;
            default: st.PushInt(0); break;
        }
        return true;
    }
}

/// <summary>checkhomcall(): -1 without a homunculus, else its state (0 called, 1 resting, 2 morphed).</summary>
public sealed class Checkhomcall : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["checkhomcall"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_checkhomcall") || CommandApi.Api(st) is not { } api) return true;
        var r = api.Homunculus.Get(CommandApi.Context(st, st.Rid), st.Rid);
        st.PushInt(r is { Ok: true, Value: { } hd } ? (int)hd.State : -1);
        return true;
    }
}

/// <summary>morphembryo(): 1 when the homunculus became a Strange Embryo, else 0.</summary>
public sealed class Morphembryo : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["morphembryo"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_morphembryo") || CommandApi.Api(st) is not { } api) return true;
        var ctx = CommandApi.Context(st, st.Rid);
        if (api.Homunculus.Get(ctx, st.Rid) is not { Ok: true }) return true; // sd->hd == nullptr: nothing pushed
        st.PushInt(api.Unit.MorphEmbryo(ctx) is { Ok: true, Value: true } ? 1 : 0);
        return true;
    }
}

/// <summary>hommutate({&lt;ID&gt;}): 1 when the morphed homunculus mutated, else 0.</summary>
public sealed class Hommutate : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["hommutate"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_homunculus_mutate") || CommandApi.Api(st) is not { } api) return true;
        var ctx = CommandApi.Context(st, st.Rid);
        if (api.Homunculus.Get(ctx, st.Rid) is not { Ok: true }) return true; // sd->hd == nullptr: nothing pushed
        var homunId = st.GetOptNum(2); // 0: rnd_value(MER_EIRA, MER_ELEANOR)
        st.PushInt(api.Unit.MutateHomunculus(ctx, homunId) is { Ok: true, Value: true } ? 1 : 0);
        return true;
    }
}

/// <summary>getfreecell("&lt;map name&gt;",&lt;rX&gt;,&lt;rY&gt;{,&lt;x&gt;,&lt;y&gt;,&lt;rangeX&gt;,&lt;rangeY&gt;,&lt;flag&gt;})</summary>
public sealed class Getfreecell : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getfreecell"];

    private static bool NotServerVariable(byte[] name) => name.Length > 0 && name[0] is not ((byte)'$' or (byte)'.' or (byte)'\'');

    public bool Run(ScriptState st)
    {
        var mapn = st.GetLatin1(2);
        if (!st.GetData(3).IsReference) { st.Vm.Host.Log("script: buildin_getfreecell: rX is not a variable."); return false; }
        if (!st.GetData(4).IsReference) { st.Vm.Host.Log("script: buildin_getfreecell: rY is not a variable."); return false; }
        var nameX = st.Vm.Env.Str.GetStr(st.GetData(3).RefId);
        var nameY = st.Vm.Env.Str.GetStr(st.GetData(4).RefId);
        if (ScriptVm.IsStringVariable(nameX)) { st.Vm.Host.Log("script: buildin_getfreecell: rX is a string, must be an INT."); return false; }
        if (ScriptVm.IsStringVariable(nameY)) { st.Vm.Host.Log("script: buildin_getfreecell: rY is a string, must be an INT."); return false; }
        var rid = 0;
        if (NotServerVariable(nameX) || NotServerVariable(nameY))
        {
            if (!st.Vm.Rid2Sd(st, "buildin_getfreecell"))
            {
                st.Vm.Host.Log(NotServerVariable(nameX)
                    ? $"buildin_getfreecell: variable '{CType.Latin1(nameX)}' for mapX is not a server variable, but no player is attached!"
                    : $"buildin_getfreecell: variable '{CType.Latin1(nameY)}' for mapY is not a server variable, but no player is attached!");
                return false;
            }
            rid = st.Rid;
        }
        int x = st.GetOptNum(5), y = st.GetOptNum(6);
        int rx = st.GetOptNum(7, -1), ry = st.GetOptNum(8, -1);
        var flag = st.GetOptNum(9, 1);
        // the references are read before setting: a set can move the stack
        long uidX = st.GetData(3).Num, uidY = st.GetData(4).Num;
        RegDb? refX = st.GetRef(3), refY = st.GetRef(4);
        if (CommandApi.Api(st) is { } api)
        {
            var ctx = st.Rid != 0 && st.Vm.Host.IsAttached(st.Rid) ? CommandApi.Context(st, st.Rid) : st.Vm.Host.Context(st);
            if (api.Unit.FreeCell(ctx, mapn, x, y, rx, ry, flag) is { Ok: true, Value: { } cell }) (x, y) = (cell.X, cell.Y);
        }
        st.Vm.SetRegNum(st, rid, uidX, nameX, x, refX);
        st.Vm.SetRegNum(st, rid, uidY, nameY, y, refY);
        return true;
    }
}
