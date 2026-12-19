// Ported from rathena src/map/script.cpp:10439-10453 (BUILDIN_FUNC(getgdskilllv)) (commit 1c33058), GPL-3.0.
// skill_name2id knows the guild skill names only (Guildskill.GuildSkillNames); another name gives 0 like an unknown id.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getgdskilllv(&lt;guild id&gt;,&lt;skill id&gt;|"&lt;skill name&gt;"): the guild's skill level, -1 for an unknown guild.</summary>
public sealed class Getgdskilllv : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getgdskilllv"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var guildId = st.GetNum(2);
        int id;
        if (st.IsString(3))
        {
            var i = Array.IndexOf(Guildskill.GuildSkillNames, st.GetLatin1(3).ToUpperInvariant());
            id = i < 0 ? 0 : 10000 + i;
        }
        else id = (ushort)st.GetNum(3); // uint16 skill_id
        var r = h.Api!.Guild.SkillLevel(NpcCommand.Ctx(st), guildId, id);
        st.PushInt(r.Ok ? r.Value : -1);
        return true;
    }
}
