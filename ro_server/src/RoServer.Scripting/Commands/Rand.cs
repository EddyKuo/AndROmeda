// Ported from rathena src/map/script.cpp:5579-5625 (BUILDIN_FUNC(rand)) (commit 1c33058), GPL-3.0.
// rnd_value comes from IScriptHost.Random, so tests can seed it; RO_SCRIPT_RAND replaces it for coverage runs (ScriptRand.cs).
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>rand(&lt;range&gt;) / rand(&lt;min&gt;,&lt;max&gt;)</summary>
public sealed class Rand : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["rand"];

    public bool Run(ScriptState st)
    {
        long minimum, maximum;
        if (st.HasData(3))
        {
            // min,max
            minimum = st.GetNum64(2);
            maximum = st.GetNum64(3);
            if (minimum > maximum)
                st.Vm.Host.Log($"buildin_rand: minimum ({minimum}) is bigger than maximum ({maximum}).");
        }
        else
        {
            // range
            minimum = 0;
            maximum = st.GetNum64(2);
            if (maximum < 0)
            {
                st.Vm.Fail(st, $"buildin_rand: range ({maximum}) is negative.");
                return false;
            }
            // The range version is exclusive maximum
            maximum -= 1;
            if (maximum < 1)
            {
                st.Vm.Fail(st, $"buildin_rand: range ({maximum}) is too small. No randomness possible.");
                return false;
            }
        }
        if (minimum == maximum)
        {
            st.Vm.Fail(st, $"buildin_rand: minimum ({minimum}) and maximum ({maximum}) are equal. No randomness possible.");
            return false;
        }
        // RO_SCRIPT_RAND (coverage runs only, Rathena/ScriptRand.cs): a predictable number instead of rnd_value
        st.PushInt(ScriptRand.On ? ScriptRand.Next(st.Script, st.Pos, minimum, maximum, st.RidIsUnit ? 0 : st.Rid) : st.Vm.Host.Random(minimum, maximum));
        return true;
    }
}
