// Ported from rathena src/map/script.cpp:22520-22602 (BUILDIN_FUNC(progressbar), BUILDIN_FUNC(progressbar_npc)) and
// src/map/clif.cpp:11322-11350 clif_parse_progressbar (commit 1c33058), GPL-3.0.
// progressbar stops the script until the client reports the bar full (Game API Unit.ProgressBar); a cancelled bar
// ends the script (st->state = CLOSE). progressbar_npc sleeps like rathena's RERUNLINE.
// Left out: the close button rathena offers when a message window was open as the bar was cancelled.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>progressbar "&lt;color&gt;",&lt;seconds&gt;;</summary>
public sealed class Progressbar : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["progressbar"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.Rid2Sd(st, "buildin_progressbar")) return true;
        st.State = ScriptRunState.Stop;
        var color = UnitCommand.StrToL(st.GetLatin1(2));
        var second = st.GetNum(3);
        h.Await(st, h.Api!.Unit.ProgressBar(NpcCommand.Ctx(st), color, second), r =>
        {
            if (!r.Ok || !r.Value) st.State = ScriptRunState.End; // will result in END in npc_scriptcont
        });
        return true;
    }
}

/// <summary>progressbar_npc "&lt;color&gt;",&lt;seconds&gt;{,"&lt;NPC Name&gt;"};</summary>
public sealed class Progressbar_npc : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["progressbar_npc"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var npcId = st.Oid;
        if (st.HasData(4))
        {
            var name = st.GetLatin1(4);
            npcId = NpcCommand.NpcByName(st, h, name);
            if (npcId == 0)
            {
                h.Log($"buildin_progressbar_npc: NPC \"{name}\" was not found.");
                return false;
            }
        }
        var ctx = NpcCommand.Ctx(st);
        if (st.SleepTick == 0)
        {
            // First call(by function call)
            var color = UnitCommand.StrToL(st.GetLatin1(2));
            var second = st.GetNum(3);
            if (second < 0)
            {
                h.Log($"buildin_progressbar_npc: negative amount('{second}') of seconds is not supported");
                return false;
            }
            h.Api!.Unit.NpcProgressBar(ctx, npcId, color, second);
            // sleep for the target amount of time
            st.State = ScriptRunState.RerunLine;
            st.SleepTick = Math.Max(1, second * 1000);
        }
        else
        {
            // Second call(by timer after sleeping time is over)
            h.Api!.Unit.NpcProgressBarEnd(ctx, npcId);
            st.State = ScriptRunState.Run;
            st.SleepTick = 0;
        }
        return true;
    }
}
