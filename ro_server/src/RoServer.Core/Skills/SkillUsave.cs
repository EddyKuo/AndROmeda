// skill_usave: ground skills that come back after a warp on the same map. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skill.cpp:11952-11968 (skill_delunitgroup: a living player warping on the same map, state.warping &&
//     !state.changemap, keeps the group's skill in skillusave_db), 14061-14077 (skill_usave_add),
//     14079-14092 (skill_usave_trigger, from clif_parse_LoadEndAck when the player is alive, clif.cpp:11163);
//   src/map/pc.cpp:6951-6952 (pc_setpos sets state.changemap and state.warping), clif.cpp:10767 (load end clears warping).
// The groups go down through the statuses unit_remove_map ends (Status/StatusMapChange.cs): SC_DANCING (RemoveOnChangeMap)
// takes the dance group with it, SC_NEUTRALBARRIER_MASTER / SC_STEALTHFIELD_MASTER take the Mechanic fields.
// The BA_ / DC_ songs of the list have no unit in Renewal (db/re/skill_db.yml: IsSong, no Unit; skill_castend_song,
// skill.cpp:4313), so in practice only the two Mechanic fields are saved; the list is kept as rathena has it.
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class SkillUsave
{
    private sealed class State
    {
        public bool Warping, SameMap;
        public int SkillId, SkillLv;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, State> States = new();

    /// <summary>The skills skill_delunitgroup saves (skill.cpp:11953-11966).</summary>
    public static bool Saves(int skillId) => skillId is SkillIds.BA_DISSONANCE or SkillIds.BA_POEMBRAGI or SkillIds.BA_WHISTLE
        or SkillIds.BA_ASSASSINCROSS or SkillIds.BA_APPLEIDUN or SkillIds.DC_UGLYDANCE or SkillIds.DC_HUMMING
        or SkillIds.DC_DONTFORGETME or SkillIds.DC_FORTUNEKISS or SkillIds.DC_SERVICEFORYOU
        or MechanicSkills.NC_NEUTRALBARRIER or MechanicSkills.NC_STEALTHFIELD;

    /// <summary>pc_setpos (pc.cpp:6951-6952), before unit_remove_map: state.warping, and state.changemap when the map changes.</summary>
    public static void BeforeWarp(Player p, bool sameMap)
    {
        var st = States.GetOrCreateValue(p);
        st.Warping = true;
        st.SameMap = sameMap;
    }

    /// <summary>skill_delunitgroup (skill.cpp:11952-11968): a living player warping on the same map keeps the skill.</summary>
    public static void OnDelGroup(MapInstance map, SkillUnitGroup g)
    {
        if (!Saves(g.SkillId) || map.Find(g.SrcId) is not Player p || p.IsDead) return;
        if (!States.TryGetValue(p, out var st) || !st.Warping || !st.SameMap) return;
        st.SkillId = g.SkillId; // skill_usave_add: one entry per character, the last one wins
        st.SkillLv = g.SkillLv;
    }

    /// <summary>clif_parse_LoadEndAck: state.warping ends (clif.cpp:10767), then skill_usave_trigger (skill.cpp:14079-14092).</summary>
    public static void LoadEnd(MapInstance map, Player p)
    {
        if (!States.TryGetValue(p, out var st)) return;
        st.Warping = false;
        if (p.IsDead) return; // clif.cpp:11159-11163: no trigger for a dead player, the entry stays
        States.Remove(p); // idb_remove(skillusave_db)
        if (st.SkillId == 0) return;
        if (SkillUnits.Place(map, p, st.SkillId, st.SkillLv, p.X, p.Y, map.Now) is { } g
            && st.SkillId is MechanicSkills.NC_NEUTRALBARRIER or MechanicSkills.NC_STEALTHFIELD)
            StatusChange.ScStart2(map, p, p, st.SkillId == MechanicSkills.NC_NEUTRALBARRIER ? MechanicSc.NeutralBarrierMaster : MechanicSc.StealthFieldMaster,
                100, st.SkillLv, g.GroupId, UnitSkill.Time(map, st.SkillId, st.SkillLv));
    }
}
