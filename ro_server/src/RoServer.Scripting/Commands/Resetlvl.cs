// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(setoption) 10589-10616,
// BUILDIN_FUNC(resetlvl) 12897-12908, BUILDIN_FUNC(resetstatus) 12914-12921, BUILDIN_FUNC(resetskill) 12927-12934,
// BUILDIN_FUNC(get_reputation_points) 27281-27303, BUILDIN_FUNC(add_reputation_points) 27305-27332,
// BUILDIN_FUNC(mercenary_get_faith) 20864-20889, BUILDIN_FUNC(mercenary_set_faith) 20891-20924 and
// BUILDIN_FUNC(openbank) 27080-27099 (PACKETVER 20260219: the clif_ui_open branch).
// pc_setoption, pc_resetlvl, pc_resetstate, pc_resetskill and the reputation, faith and bank rules are the Unit and
// Skill groups' (Core/Units/ScriptUnits.Misc.cs, Core/Status/PlayerCommands.cs, Core/Skills/SkillTree.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>setoption &lt;option&gt;{,&lt;flag&gt;{,&lt;char id&gt;}}</summary>
public sealed class Setoption : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setoption"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 4, "buildin_setoption", out var cid) || CommandApi.Api(st) is not { } api) return false;
        int? flag = st.HasData(3) ? st.GetNum(3) : null;
        api.Unit.SetOption(CommandApi.Context(st, cid), st.GetNum(2), flag);
        return true;
    }
}

/// <summary>resetlvl &lt;action type&gt;{,&lt;char_id&gt;}</summary>
public sealed class Resetlvl : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["resetlvl"];

    public bool Run(ScriptState st)
    {
        var type = st.GetNum(2);
        if (!st.Vm.CharId2Sd(st, 3, "buildin_resetlvl", out var cid) || CommandApi.Api(st) is not { } api) return false;
        api.Unit.ResetLevel(CommandApi.Context(st, cid), type);
        return true;
    }
}

/// <summary>resetstatus({&lt;char_id&gt;})</summary>
public sealed class Resetstatus : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["resetstatus"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 2, "buildin_resetstatus", out var cid) || CommandApi.Api(st) is not { } api) return false;
        api.Unit.ResetStats(CommandApi.Context(st, cid));
        return true;
    }
}

/// <summary>resetskill({&lt;char_id&gt;})</summary>
public sealed class Resetskill : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["resetskill"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 2, "buildin_resetskill", out var cid) || CommandApi.Api(st) is not { } api) return false;
        api.Skill.ResetSkills(CommandApi.Context(st, cid)); // pc_resetskill(sd, 1)
        return true;
    }
}

/// <summary>get_reputation_points(&lt;type&gt;{,&lt;char id&gt;})</summary>
public sealed class GetReputationPoints : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["get_reputation_points"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_get_reputation_points", out var cid) || CommandApi.Api(st) is not { } api) return false;
        var type = st.GetNum64(2);
        var r = api.Unit.ReputationPoints(CommandApi.Context(st, cid), type);
        if (r.Code == ResultCode.NotFound)
        {
            st.Vm.Host.Log($"buildin_set_reputation_points: Unknown reputation type {type}.");
            return false;
        }
        st.PushInt(r.Ok ? r.Value : 0);
        return true;
    }
}

/// <summary>add_reputation_points(&lt;type&gt;,&lt;points&gt;{,&lt;char id&gt;})</summary>
public sealed class AddReputationPoints : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["add_reputation_points"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 4, "buildin_add_reputation_points", out var cid) || CommandApi.Api(st) is not { } api) return false;
        var type = st.GetNum64(2);
        var r = api.Unit.AddReputationPoints(CommandApi.Context(st, cid), type, st.GetNum64(3));
        if (r.Code == ResultCode.NotFound)
        {
            st.Vm.Host.Log($"buildin_set_reputation_points: Unknown reputation type {type}.");
            return false;
        }
        return r.Ok;
    }
}

/// <summary>mercenary_get_faith &lt;guild&gt;</summary>
public sealed class MercenaryGetFaith : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["mercenary_get_faith"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_mercenary_get_faith") || CommandApi.Api(st) is not { } api) return true;
        var r = api.Unit.MercenaryFaith(CommandApi.Context(st, st.Rid), st.GetNum(2));
        st.PushInt(r.Ok ? r.Value : 0);
        return true;
    }
}

/// <summary>mercenary_set_faith &lt;guild&gt;,&lt;value&gt;</summary>
public sealed class MercenarySetFaith : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["mercenary_set_faith"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_mercenary_set_faith") || CommandApi.Api(st) is not { } api) return true;
        var guild = st.GetNum(2);
        if (api.Unit.AddMercenaryFaith(CommandApi.Context(st, st.Rid), guild, st.GetNum(3)).Code == ResultCode.InvalidArgument)
            st.Vm.Host.Log($"buildin_mercenary_set_faith: Invalid guild '{guild}'.");
        return true;
    }
}

/// <summary>openbank({&lt;char id&gt;})</summary>
public sealed class Openbank : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["openbank"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 2, "buildin_openbank", out var cid) || CommandApi.Api(st) is not { } api) return false;
        if (api.Unit.OpenBank(CommandApi.Context(st, cid)).Code == ResultCode.Unavailable)
        {
            st.Vm.Host.Log("buildin_openbank: banking is disabled.");
            return false;
        }
        return true;
    }
}
