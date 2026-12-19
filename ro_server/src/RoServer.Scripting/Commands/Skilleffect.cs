// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(skilleffect) 15519-15559,
// BUILDIN_FUNC(npcskilleffect) 15566-15591 and BUILDIN_FUNC(areamobuseskill) 22447-22514. script_skill_effect and
// buildin_mobuseskill_sub are the Unit group's (Core/Units/ScriptUnits.Misc.cs).
// Left out: skilleffect standing a sitting player up first (players do not sit on this server yet).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

internal static class SkillArg
{
    /// <summary>A skill argument as the Game API takes it: the name, or the number as text.</summary>
    public static string Of(ScriptState st, int loc) =>
        st.IsString(loc) ? CType.Latin1(st.GetStr(loc)) : st.GetNum(loc).ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>skilleffect &lt;skill id&gt;,&lt;level&gt;{,&lt;game id&gt;}</summary>
public sealed class Skilleffect : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["skilleffect"];

    public bool Run(ScriptState st)
    {
        if (CommandApi.Api(st) is not { } api) return true;
        CallContext ctx;
        int unitId;
        if (st.HasData(4))
        {
            unitId = UnitCommand.Rid2Bl(st, 4);
            if (unitId == 0) return true;
            ctx = st.Vm.Host.Context(st);
        }
        else
        {
            // target is the character attached (default)
            if (!st.Vm.Rid2Sd(st, "buildin_skilleffect")) return true;
            unitId = 0;
            ctx = CommandApi.Context(st, st.Rid);
        }
        var skill = SkillArg.Of(st, 2);
        if (api.Unit.SkillEffect(ctx, unitId, skill, st.GetNum(3)).Code == ResultCode.InvalidArgument)
        {
            st.Vm.Host.Log($"buildin_skilleffect: Invalid skill defined ({skill})!");
            return false;
        }
        return true;
    }
}

/// <summary>npcskilleffect &lt;skill id&gt;,&lt;level&gt;,&lt;x&gt;,&lt;y&gt; (shown on the NPC; x and y are read but not used)</summary>
public sealed class Npcskilleffect : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["npcskilleffect"];

    public bool Run(ScriptState st)
    {
        if (CommandApi.Api(st) is not { } api) return true;
        if (st.Oid == 0)
        {
            st.Vm.Host.Log("buildin_npcskilleffect: Invalid object attached to NPC.");
            return false;
        }
        var skill = SkillArg.Of(st, 2);
        var r = api.Unit.SkillEffect(st.Vm.Host.Context(st), st.Oid, skill, st.GetNum(3));
        if (r.Code == ResultCode.InvalidArgument)
        {
            st.Vm.Host.Log($"buildin_npcskilleffect: Invalid skill defined ({skill})!");
            return false;
        }
        if (r.Code == ResultCode.NotFound)
        {
            st.Vm.Host.Log("buildin_npcskilleffect: Invalid object attached to NPC.");
            return false;
        }
        return true;
    }
}

/// <summary>
/// areamobuseskill "&lt;map&gt;",&lt;x&gt;,&lt;y&gt;,&lt;range&gt;,&lt;mob id&gt;,&lt;skill id&gt;,&lt;skill level&gt;,&lt;cast time&gt;,&lt;cancelable&gt;,&lt;emotion&gt;,&lt;target type&gt;
/// </summary>
public sealed class Areamobuseskill : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["areamobuseskill"];

    public bool Run(ScriptState st)
    {
        if (CommandApi.Api(st) is not { } api) return true;
        var map = st.GetLatin1(2);
        var mobIsName = st.IsString(6);
        var mob = mobIsName ? st.GetLatin1(6) : st.GetNum(6).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var skillIsName = st.IsString(7);
        var skill = SkillArg.Of(st, 7);
        var r = api.Unit.AreaMobUseSkill(st.Vm.Host.Context(st), map, st.GetNum(3), st.GetNum(4), st.GetNum(5), mob, skill,
            st.GetNum(8), st.GetNum(9), st.GetNum(10) != 0, st.GetNum(11), st.GetNum(12));
        switch (r.Code)
        {
            case ResultCode.NotFound:
                st.Vm.Host.Log("areamobuseskill: invalid map name.");
                return true;
            case ResultCode.InvalidArgument:
                if ((mobIsName ? api.Monster.Template(st.Vm.Host.Context(st), 0, mob) : api.Monster.Template(st.Vm.Host.Context(st), st.GetNum(6))) is not { Ok: true })
                    st.Vm.Host.Log(mobIsName
                        ? $"buildin_areamobuseskill: Attempted to use skill of non-existing monster \"{mob}\""
                        : $"buildin_areamobuseskill: Attempted to use skill of non-existing monster class {mob}");
                else
                    st.Vm.Host.Log(skillIsName ? $"buildin_areamobuseskill: Invalid skill name {skill}." : $"buildin_areamobuseskill: Invalid skill ID {skill}.");
                return false;
        }
        return true;
    }
}
