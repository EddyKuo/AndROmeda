// Ported from rathena src/map/script.cpp:19065-19393 (BUILDIN_FUNC(getunitdata)) and 19398-19861
// (BUILDIN_FUNC(setunitdata)) (commit 1c33058), GPL-3.0. The fields are the server's (Units/ScriptUnits.cs: monsters
// and NPCs; the fields it does not keep are not written).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getunitdata &lt;GID&gt;,&lt;arrayname&gt;;</summary>
public sealed class Getunitdata : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getunitdata"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var gid = UnitCommand.Rid2Bl(st, 2);
        // the arguments are read now: when the unit is on another map's queue the script waits (PRD §5.12)
        var data = st.GetData(3);
        var reference = data.IsReference ? st.GetRef(3) : null;
        var task = gid != 0 ? h.Api!.Unit.GetDataAsync(NpcCommand.Ctx(st), gid) : new ValueTask<ApiResult<UnitData>>(ResultCode.NotFound);
        return NpcCommand.Wait(st, h, task, r => Store(st, h, r, data, reference));
    }

    private static bool Store(ScriptState st, INpcScriptHost h, ApiResult<UnitData> r, ScriptData data, RegDb? reference)
    {
        if (r.Code == ResultCode.NotFound)
        {
            st.PushInt(-1);
            return false;
        }
        if (!data.IsReference)
        {
            h.Log("buildin_getunitdata: Error in argument! Please give a variable to store values in.");
            return false;
        }
        var name = st.Vm.Env.Str.GetStr(data.RefId);
        var rid = 0;
        if (name[0] is not ((byte)'$' or (byte)'.' or (byte)'\''))
        {
            if (!st.Vm.Rid2Sd(st, "buildin_getunitdata"))
            {
                h.Log($"buildin_getunitdata: Cannot use a player variable '{CType.Latin1(name)}' if no player is attached.");
                return false;
            }
            rid = st.Rid;
        }
        if (!r.Ok)
        {
            h.Log("buildin_getunitdata: Unknown object type!");
            return false;
        }
        var id = st.Vm.Env.Str.Add(name);
        foreach (var f in r.Value!.Fields)
            st.Vm.SetRegNum(st, rid, RegDb.Uid(id, (uint)f.Index), name, f.Value, reference); // setd_sub_num(st, sd, name, idx, var, ref)
        return true;
    }
}

/// <summary>setunitdata &lt;GID&gt;,&lt;parameter&gt;,&lt;new value&gt;;</summary>
public sealed class Setunitdata : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setunitdata"];

    // UMOB_MAPID 5, UHOM_MAPID 7, UPET_MAPID 4, UMER_MAPID 5, UELE_MAPID 7, UNPC_MAPID 3 (script.hpp)
    private static readonly HashSet<int> MapIds = [5, 7, 4, 3];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var gid = UnitCommand.Rid2Bl(st, 2);
        var type = st.GetNum(3);
        string? map = null;
        var value = 0;
        if (MapIds.Contains(type) && st.IsString(4)) map = st.GetLatin1(4);
        else value = st.GetNum(4);
        var r = gid != 0 ? h.Api!.Unit.SetData(NpcCommand.Ctx(st), gid, type, value, map) : ResultCode.NotFound;
        if (r.Code == ResultCode.NotFound)
        {
            st.PushInt(-1);
            return false;
        }
        if (!r.Ok)
        {
            h.Log($"buildin_setunitdata: Unknown data identifier {type}.");
            return false;
        }
        return true;
    }
}
