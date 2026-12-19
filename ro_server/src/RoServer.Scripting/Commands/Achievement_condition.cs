// Ported from rathena src/map/script.cpp:26568-26576 (BUILDIN_FUNC(achievement_condition)) (commit 1c33058), GPL-3.0.
// rathena pushes the value and stops the script (RERUNLINE) so achievement_check_condition can read it from the
// stack; here the value goes to the achievement script host (AchievementScripts.cs) and the script ends.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>achievement_condition(&lt;value&gt;): the result of an achievement's Condition.</summary>
public sealed class Achievement_condition : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["achievement_condition"];

    public bool Run(ScriptState st)
    {
        if (st.Vm.Host is IAchievementConditionHost h) h.SetCondition(st.GetNum(2));
        st.PushInt(2);
        st.State = ScriptRunState.End;
        return true;
    }
}
