// Ported from rathena src/map/script.cpp:10252-10340 (BUILDIN_FUNC(petautobonus), petautobonus2, petautobonus3) (commit 1c33058), GPL-3.0.
// pet_addautobonus, the triggers and the timed bonus are Core's (Core/Status/AutoBonus.cs), through Game API Status.AddPetAutoBonus.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>
/// petautobonus / petautobonus2 "&lt;bonus script&gt;",&lt;rate&gt;,&lt;duration&gt;{,&lt;flag&gt;{,"&lt;other script&gt;"}};
/// petautobonus3 "&lt;bonus script&gt;",&lt;rate&gt;,&lt;duration&gt;,&lt;skill id or name&gt;{,"&lt;other script&gt;"};
/// </summary>
public sealed class Petautobonus : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["petautobonus", "petautobonus2", "petautobonus3"];

    public bool Run(ScriptState st)
    {
        var three = st.FuncName == "petautobonus3";
        if (!st.Vm.Rid2Sd(st, $"buildin_{st.FuncName}")) return three; // No player attached
        if (CommandApi.Api(st) is not { } api) return true;
        var ctx = st.Vm.Host.Context(st);
        var bonusScript = st.GetLatin1(2);
        var rate = (short)st.GetNum(3);
        var dur = (uint)st.GetNum(4);
        var skipped = rate == 0 || dur == 0 || bonusScript.Length == 0; // petautobonus fails, petautobonus3 succeeds
        var flag = 0;
        if (three && !skipped)
        {
            if (st.IsString(5))
            {
                var name = st.GetLatin1(5);
                if (api.Unit.SkillId(ctx, name) is not { Ok: true, Value: not 0 } sid)
                {
                    st.Vm.Host.Log($"buildin_petautobonus3: Invalid skill name {name} passed to item bonus. Skipping.");
                    return false;
                }
                flag = sid.Value;
            }
            else flag = st.GetNum(5);
        }
        else if (!three && st.HasData(5)) flag = (ushort)st.GetNum(5);
        string? other = st.GetOptLatin1(6);
        var kind = three ? 3 : st.FuncName == "petautobonus2" ? 2 : 1;
        // Core checks the pet first, then skips a zero rate or duration (Success), as the command does
        var r = api.Status.AddPetAutoBonus(ctx, kind, bonusScript, rate, dur, flag, other);
        switch (r.Code)
        {
            case ResultCode.NoSubject:
                st.Vm.Host.Log($"buildin_{st.FuncName}: Requires an active pet.");
                return false; // No pet attached to player
            case ResultCode.NotFound:
                st.Vm.Host.Log($"buildin_petautobonus3: Invalid skill ID {flag} passed to item bonus. Skipping.");
                return false;
            case ResultCode.Ok:
                return !skipped || three;
            default:
                st.Vm.Host.Log($"{st.FuncName}: {r.Code}");
                return true;
        }
    }
}
