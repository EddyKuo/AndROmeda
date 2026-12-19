// Ported from rathena src/map/script.cpp:10399-10415 (BUILDIN_FUNC(guildskill)) (commit 1c33058), GPL-3.0.
// skill_name2id is limited to the guild skills (the names of src/common/mmo.hpp:863-883, as in
// db/re/skill_db.yml); any other name gives an id guild_skillup ignores, as rathena does.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>guildskill &lt;skill id&gt;|"&lt;skill name&gt;",&lt;level&gt;: guild_skillup that many times for the attached player.</summary>
public sealed class Guildskill : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["guildskill"];

    /// <summary>e_guild_skill, GD_SKILLBASE (10000) upwards.</summary>
    internal static readonly string[] GuildSkillNames =
    [
        "GD_APPROVAL", "GD_KAFRACONTRACT", "GD_GUARDRESEARCH", "GD_GUARDUP", "GD_EXTENSION", "GD_GLORYGUILD", "GD_LEADERSHIP",
        "GD_GLORYWOUNDS", "GD_SOULCOLD", "GD_HAWKEYES", "GD_BATTLEORDER", "GD_REGENERATION", "GD_RESTORE", "GD_EMERGENCYCALL",
        "GD_DEVELOPMENT", "GD_ITEMEMERGENCYCALL", "GD_GUILD_STORAGE", "GD_CHARGESHOUT_FLAG", "GD_CHARGESHOUT_BEATING",
        "GD_EMERGENCY_MOVE",
    ];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_guildskill")) return true; // no player attached, report source
        if (NpcCommand.Host(st) is not { } h) return true;
        int id;
        if (st.IsString(2))
        {
            var i = Array.IndexOf(GuildSkillNames, st.GetLatin1(2).ToUpperInvariant());
            id = i < 0 ? 0 : 10000 + i;
        }
        else id = st.GetNum(2);
        var level = st.GetNum(3);
        if (level > 0) h.Api!.Guild.SkillUp(NpcCommand.Ctx(st), id, level);
        return true;
    }
}
