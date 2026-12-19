// Ported from rathena src/map/script.cpp:6130-6192 (BUILDIN_FUNC(input)) and
// src/map/clif.cpp:13359-13400 clif_parse_NpcAmountInput / clif_parse_NpcStringInput (commit 1c33058), GPL-3.0.
// The input box goes through Game API Dialog.InputNumber / InputText; the script reruns this line
// with the answer. script_config input_min_value / input_max_value come from conf/script_athena.conf
// (ScriptConfig: 0 and 10000000 as shipped).
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>input(&lt;var&gt;{,&lt;min&gt;{,&lt;max&gt;}}) -&gt; &lt;int&gt;</summary>
public sealed class Input : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["input"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h || NpcCommand.Dialog(st, h) is not { } d) return true;
        var data = st.GetData(2);
        if (!data.IsReference)
        {
            st.Vm.Fail(st, "script:input: not a variable");
            return false;
        }
        var uid = data.Num;
        var name = st.RefName(data);
        var min = st.HasData(3) ? st.GetNum(3) : st.Vm.Env.Config.InputMinValue;
        var max = st.HasData(4) ? st.GetNum(4) : st.Vm.Env.Config.InputMaxValue;
        var isString = ScriptVm.IsStringVariable(name);

        if (!d.MenuOrInput)
        {
            // first invocation, display npc input box
            d.MenuOrInput = true;
            st.State = ScriptRunState.RerunLine;
            if (isString)
                h.Await(st, h.Api!.Dialog.InputText(d.Context), r =>
                {
                    if (r.Ok) d.NpcStr = r.Value!.Bytes;
                    else Lost(st, d);
                });
            else
                h.Await(st, h.Api!.Dialog.InputNumber(d.Context), r =>
                {
                    if (r.Ok) d.NpcAmount = r.Value;
                    else Lost(st, d);
                });
        }
        else
        {
            // take received text/value and store it in the designated variable
            d.MenuOrInput = false;
            if (isString)
            {
                var len = Array.IndexOf(d.NpcStr, (byte)0) is var z and >= 0 ? z : d.NpcStr.Length; // strlen
                st.Vm.SetRegStr(st, st.Rid, uid, name, d.NpcStr.AsSpan(0, len), st.GetRef(2));
                st.PushInt(len > max ? 1 : len < min ? -1 : 0);
            }
            else
            {
                var amount = d.NpcAmount;
                st.Vm.SetRegNum(st, st.Rid, uid, name, Math.Clamp(amount, min, Math.Max(min, max)), st.GetRef(2));
                st.PushInt(amount > max ? 1 : amount < min ? -1 : 0);
            }
            st.State = ScriptRunState.Run;
        }
        return true;
    }

    private static void Lost(ScriptState st, NpcDialog d)
    {
        d.MenuOrInput = false;
        st.State = ScriptRunState.End;
    }
}
