// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(bindatcmd) 23010-23053,
// BUILDIN_FUNC(unbindatcmd) 23055-23090, BUILDIN_FUNC(addrid) 13390-13502 and BUILDIN_FUNC(atcommand) 15787-15789 with
// atcommand_sub. The binding table and addrid's runs are the runtime's (Runtime/NpcRuntime.AtCommands.cs).
// Left out: addrid's forceflag test of sd->st for players without a dialog (a player who runs a script is always
// skipped here), and atcommand's dummy character for a script without a player (the command needs one).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>bindatcmd "command","&lt;NPC object name&gt;::&lt;event label&gt;"{,&lt;atcommand level&gt;,&lt;charcommand level&gt;}</summary>
public sealed class Bindatcmd : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["bindatcmd"];

    public bool Run(ScriptState st)
    {
        var atcmd = st.GetLatin1(2);
        var eventName = st.GetLatin1(3);
        if (atcmd.Length > 0 && atcmd[0] is '@' or '#') atcmd = atcmd[1..];
        var level = st.GetOptNum(4);
        var level2 = st.GetOptNum(5, 100);
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        if (eventName.Length > 49) eventName = eventName[..49]; // EVENT_NAME_LENGTH
        if (atcmd.Length > 49) atcmd = atcmd[..49];
        rt.BindAtCommand(atcmd, eventName, level, level2);
        return true;
    }
}

/// <summary>unbindatcmd "command"</summary>
public sealed class Unbindatcmd : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["unbindatcmd"];

    public bool Run(ScriptState st)
    {
        var atcmd = st.GetLatin1(2);
        if (atcmd.Length > 0 && atcmd[0] is '@' or '#') atcmd = atcmd[1..];
        if (NpcCommand.Runtime(st) is not { } rt) { st.PushInt(0); return true; }
        st.PushInt(rt.UnbindAtCommand(atcmd) ? 1 : 0);
        return true;
    }
}

/// <summary>addrid(&lt;type&gt;{,&lt;flag&gt;{,&lt;parameters&gt;}})</summary>
public sealed class Addrid : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["addrid"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Runtime(st) is not { } rt) return true;
        var api = rt.Api;
        var ctx = st.Vm.Host.Context(st);
        var self = st.Rid;
        if (self < 1) st.State = ScriptRunState.End;
        var type = st.GetNum(2);
        // bl: the attached player, else the NPC (for its map)
        string? ownMap = self > 0 && api.Player.Get(ctx, self) is { Ok: true, Value: { } me } ? me.Position.Map
            : api.Npc.Get(ctx, st.Oid) is { Ok: true, Value: { } nd } ? nd.Map : null;
        IReadOnlyList<int> online = api.Player.Online(ctx) is { Ok: true, Value: { } o } ? o : [];
        PlayerInfo? Info(int cid) => api.Player.Get(ctx, cid) is { Ok: true, Value: { } p } ? p : null;
        void RunFor(Func<int, bool> match)
        {
            foreach (var cid in online)
                if (cid != self && match(cid)) rt.RunFrom(st, cid); // attached player already runs.
        }
        switch (type)
        {
            case 0:
                RunFor(_ => true);
                break;
            case 1:
                RunFor(cid => ownMap is not null && Info(cid)?.Position.Map == ownMap);
                break;
            case 2:
            {
                var party = st.GetNum(4);
                if (party == 0) { st.PushInt(0); return true; }
                RunFor(cid => api.Social.Of(ctx, cid) is { Ok: true } r && r.Value == party);
                break;
            }
            case 3:
            {
                var guild = st.GetNum(4);
                if (guild == 0) { st.PushInt(0); return true; }
                RunFor(cid => api.Guild.IdOf(ctx, cid) is { Ok: true } r && r.Value == guild);
                break;
            }
            case 4:
            {
                int x0 = st.GetNum(4), y0 = st.GetNum(5), x1 = st.GetNum(6), y1 = st.GetNum(7); // map_foreachinallarea
                if (x0 > x1) (x0, x1) = (x1, x0);
                if (y0 > y1) (y0, y1) = (y1, y0);
                RunFor(cid => Info(cid) is { } p && ownMap is not null && p.Position.Map == ownMap
                    && p.Position.X >= x0 && p.Position.X <= x1 && p.Position.Y >= y0 && p.Position.Y <= y1);
                break;
            }
            case 5:
            {
                var map = st.GetOptLatin1(4, "");
                if (map.Length == 0 || !NpcCommand.MapExists(st, NpcCommand.Host(st)!, map)) { st.PushInt(0); return false; }
                RunFor(cid => Info(cid)?.Position.Map == map);
                break;
            }
            case 6:
            {
                var bg = st.GetNum(4);
                if (bg == 0) { st.PushInt(0); return false; }
                RunFor(cid => api.Battleground.TeamOf(ctx, cid) is { Ok: true } r && r.Value == bg);
                break;
            }
            case 7:
            {
                var clan = st.GetNum(4);
                if (clan == 0) { st.PushInt(0); return false; }
                RunFor(cid => api.Clan.Of(ctx with { Subject = cid }) is { Ok: true } r && r.Value == clan);
                break;
            }
            default:
            {
                var cid = rt.CharOfAccount(type); // an account id
                if (cid == 0) { st.PushInt(0); return true; } // Player not found.
                rt.RunFrom(st, cid);
                st.PushInt(1);
                return true;
            }
        }
        st.PushInt(1);
        return true;
    }
}

/// <summary>atcommand "&lt;command&gt;" and charcommand "&lt;command&gt;": is_atcommand from a script (type 0: no restrictions).</summary>
public sealed class Atcommand : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["atcommand", "charcommand"];

    public bool Run(ScriptState st)
    {
        if (CommandApi.Api(st) is not { } api) return false;
        if (st.Rid != 0 && !st.Vm.Rid2Sd(st, "buildin_" + st.FuncName)) return false;
        var cmd = st.GetLatin1(2);
        var ctx = st.Rid != 0 ? CommandApi.Context(st, st.Rid) : st.Vm.Host.Context(st);
        if (!api.Unit.RunAtCommand(ctx, cmd).Ok)
        {
            st.Vm.Host.Log($"buildin_atcommand: failed to execute command '{cmd}'");
            return false;
        }
        return true;
    }
}
