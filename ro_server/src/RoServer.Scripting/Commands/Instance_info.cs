// Ported from rathena src/map/script.cpp:22225-22293 (BUILDIN_FUNC(instance_info)) and script.hpp:741-750
// (instance_info_type) (commit 1c33058), GPL-3.0. An IIT_MAP index past the list pushes "" (rathena reads past it).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>instance_info("&lt;instance name&gt;",&lt;info type&gt;{,&lt;instance_db map index&gt;})</summary>
public sealed class Instance_info : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["instance_info"];

    private const int IitId = 0, IitTimeLimit = 1, IitIdleTimeout = 2, IitEnterMap = 3, IitEnterX = 4, IitEnterY = 5, IitMapCount = 6, IitMap = 7;

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var name = st.GetLatin1(2);
        var type = st.GetNum(3);
        if (h.Api!.Instance.Info(new CallContext(Caller.Npc(st.Oid)), name) is not { Ok: true, Value: { } db })
        {
            h.Log($"buildin_instance_info: Unknown instance name \"{name}\".");
            st.PushInt(-1);
            return false;
        }
        switch (type)
        {
            case IitId: st.PushInt(db.Id); break;
            case IitTimeLimit: st.PushInt(db.TimeLimit); break;
            case IitIdleTimeout: st.PushInt(db.IdleTimeout); break;
            case IitEnterMap: st.PushStr(CType.Bytes(db.EnterMap)); break;
            case IitEnterX: st.PushInt(db.EnterX); break;
            case IitEnterY: st.PushInt(db.EnterY); break;
            case IitMapCount: st.PushInt(db.AdditionalMaps.Count); break;
            case IitMap:
                if (!st.HasData(4) || st.IsString(4))
                {
                    h.Log("buildin_instance_info: Type IIT_MAP requires a numeric index argument.");
                    st.PushConstStr([]);
                    return false;
                }
                var index = st.GetNum(4);
                if (index < 0)
                {
                    h.Log("buildin_instance_info: Type IIT_MAP does not support a negative index argument.");
                    st.PushConstStr([]);
                    return false;
                }
                if (index > byte.MaxValue)
                {
                    h.Log($"buildin_instance_info: Type IIT_MAP does only support up to index {byte.MaxValue}.");
                    st.PushConstStr([]);
                    return false;
                }
                st.PushStr(index < db.AdditionalMaps.Count ? CType.Bytes(db.AdditionalMaps[index]) : []);
                break;
            default:
                h.Log($"buildin_instance_info: Unknown instance information type \"{type}\".");
                st.PushInt(-1);
                return false;
        }
        return true;
    }
}
