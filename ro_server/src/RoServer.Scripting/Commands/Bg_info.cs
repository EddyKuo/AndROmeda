// Ported from rathena src/map/script.cpp:21592-21641 (BUILDIN_FUNC(bg_info)) (commit 1c33058), GPL-3.0.
// Game API Battleground.Info (battleground_db).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>bg_info("&lt;battleground name&gt;",&lt;type&gt;) -&gt; BG_INFO_ID 0 .. BG_INFO_DESERTER_TIME 6</summary>
public sealed class Bg_info : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["bg_info"];

    private static readonly byte[] MapsVar = CType.Bytes(".@bgmaps$"), CountVar = CType.Bytes(".@bgmapscount");

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var name = st.GetLatin1(2);
        if (h.Api!.Battleground.Info(NpcCommand.Ctx(st), name) is not { Ok: true, Value: { } bg })
        {
            h.Log($"bg_info: Invalid Battleground name {name}.");
            return false;
        }
        var type = st.GetNum(3);
        switch (type)
        {
            case 0: st.PushInt(bg.Id); break; // BG_INFO_ID
            case 1: st.PushInt(bg.RequiredPlayers); break;
            case 2: st.PushInt(bg.MaxPlayers); break;
            case 3: st.PushInt(bg.MinLevel); break;
            case 4: st.PushInt(bg.MaxLevel); break;
            case 5: // BG_INFO_MAPS
            {
                var vm = st.Vm;
                var id = vm.Env.Str.Add(MapsVar);
                for (var i = 0; i < bg.Maps.Count; i++) vm.SetRegStr(st, 0, RegDb.Uid(id, (uint)i), MapsVar, Encoding.Latin1.GetBytes(bg.Maps[i]), null);
                vm.SetRegNum(st, 0, RegDb.Uid(vm.Env.Str.Add(CountVar), 0), CountVar, bg.Maps.Count, null);
                st.PushInt(bg.Maps.Count);
                break;
            }
            case 6: st.PushInt(bg.DeserterTime); break; // BG_INFO_DESERTER_TIME
            default:
                h.Log($"bg_info: Unknown battleground info type {type} given.");
                return false;
        }
        return true;
    }
}
