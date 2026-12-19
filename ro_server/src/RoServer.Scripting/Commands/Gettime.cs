// Ported from rathena src/map/script.cpp:10893-10917 (BUILDIN_FUNC(gettime)) and src/map/date.cpp:11-131
// (date_get) (commit 1c33058), GPL-3.0. The local time comes from the host's clock (NpcRuntime.LocalNow).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>gettime(&lt;type&gt;)</summary>
public sealed class Gettime : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["gettime"];

    /// <summary>enum e_date_type (src/map/date.hpp:34-46).</summary>
    private const int DtMin = 0, DtSecond = 1, DtMinute = 2, DtHour = 3, DtDayOfWeek = 4, DtDayOfMonth = 5, DtMonth = 6,
        DtYear = 7, DtDayOfYear = 8, DtMax = 10;

    internal static DateTime Now(ScriptState st) => st.Vm.Host.Clock.LocalNow();

    public bool Run(ScriptState st)
    {
        var type = st.GetNum(2);
        if (type <= DtMin || type >= DtMax)
        {
            st.Vm.Host.Log($"buildin_gettime: Invalid date type {type}");
            st.PushInt(-1);
            return true;
        }
        var t = Now(st);
        st.PushInt(type switch
        {
            DtSecond => t.Second,
            DtMinute => t.Minute,
            DtHour => t.Hour,
            DtDayOfWeek => (int)t.DayOfWeek,
            DtDayOfMonth => t.Day,
            DtMonth => t.Month,
            DtYear => t.Year,
            DtDayOfYear => t.DayOfYear - 1, // tm_yday
            _ => t.Year * 10000 + t.Month * 100 + t.Day, // DT_YYYYMMDD
        });
        return true;
    }
}
