// Ported from rathena src/map/script.cpp:10923-10954 (BUILDIN_FUNC(gettimestr)) (commit 1c33058), GPL-3.0.
// strftime is done here for the C locale conversions (%Y %y %m %d %e %H %I %M %S %j %w %a %A %b %B %p %F %T %D %%);
// other conversions are copied as they are.
using System.Globalization;
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>gettimestr(&lt;"time_format"&gt;,&lt;max_length&gt;{,&lt;time_tick&gt;})</summary>
public sealed class Gettimestr : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["gettimestr"];

    public bool Run(ScriptState st)
    {
        var fmt = st.GetLatin1(2);
        var maxlen = st.GetNum(3);
        DateTime now;
        if (st.HasData(4))
        {
            if (st.GetNum(4) < 0)
            {
                st.Vm.Host.Log("buildin_gettimestr: a positive value must be supplied to be valid.");
                return false;
            }
            now = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(st.GetNum(4)), st.Vm.Host.Clock.WallClock.LocalTimeZone).DateTime; // localtime
        }
        else now = Gettime.Now(st);
        var s = StrFTime(fmt, now);
        // strftime(tmpstr, maxlen, ...) writes nothing when the result and its zero do not fit in maxlen
        st.PushStr(maxlen <= 0 || s.Length + 1 > maxlen ? [] : CType.Bytes(s));
        return true;
    }

    internal static string StrFTime(string fmt, DateTime t)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        for (var i = 0; i < fmt.Length; i++)
        {
            if (fmt[i] != '%' || i + 1 >= fmt.Length) { sb.Append(fmt[i]); continue; }
            var c = fmt[++i];
            sb.Append(c switch
            {
                'Y' => t.Year.ToString(inv),
                'y' => (t.Year % 100).ToString("00", inv),
                'm' => t.Month.ToString("00", inv),
                'd' => t.Day.ToString("00", inv),
                'e' => t.Day.ToString(inv).PadLeft(2),
                'H' => t.Hour.ToString("00", inv),
                'I' => ((t.Hour + 11) % 12 + 1).ToString("00", inv),
                'M' => t.Minute.ToString("00", inv),
                'S' => t.Second.ToString("00", inv),
                'j' => t.DayOfYear.ToString("000", inv),
                'w' => ((int)t.DayOfWeek).ToString(inv),
                'a' => t.ToString("ddd", inv),
                'A' => t.ToString("dddd", inv),
                'b' or 'h' => t.ToString("MMM", inv),
                'B' => t.ToString("MMMM", inv),
                'p' => t.Hour < 12 ? "AM" : "PM",
                'F' => t.ToString("yyyy-MM-dd", inv),
                'T' => t.ToString("HH:mm:ss", inv),
                'D' => t.ToString("MM/dd/yy", inv),
                '%' => "%",
                _ => "%" + c,
            });
        }
        return sb.ToString();
    }
}
