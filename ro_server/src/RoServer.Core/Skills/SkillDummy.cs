// skill_dummy2skill_id: the follow-up hits that count as their parent skill for item bonuses, healing bonuses and
// Plagiarism / Reproduce. Ported from rathena src/map/skill.cpp:371-465 (commit 1c33058), GPL-3.0; used like
// pc.cpp:9577 / 9595 (pc_skillatk_bonus, pc_sub_skillatk_bonus), 9612 / 9641 (pc_skillheal_bonus, pc_skillheal2_bonus)
// and skill.cpp:2547 (skill_do_copy). battle_skill_damage (battle.cpp:2850, Battle/SkillDamageAdjust.cs) uses it too.
using System.Runtime.CompilerServices;
using RoServer.Core.Data;

namespace RoServer.Core.Skills;

public static class SkillDummy
{
    /// <summary>The (follow-up, parent) pairs by skill_db name, in rathena's order.</summary>
    private static readonly (string Dummy, string Parent)[] Pairs =
    [
        ("AB_DUPLELIGHT_MELEE", "AB_DUPLELIGHT"),
        ("AB_DUPLELIGHT_MAGIC", "AB_DUPLELIGHT"),
        ("WL_CHAINLIGHTNING_ATK", "WL_CHAINLIGHTNING"),
        ("WL_TETRAVORTEX_FIRE", "WL_TETRAVORTEX"),
        ("WL_TETRAVORTEX_WATER", "WL_TETRAVORTEX"),
        ("WL_TETRAVORTEX_WIND", "WL_TETRAVORTEX"),
        ("WL_TETRAVORTEX_GROUND", "WL_TETRAVORTEX"),
        ("WL_SUMMON_ATK_FIRE", "WL_SUMMONFB"),
        ("WL_SUMMON_ATK_WIND", "WL_SUMMONBL"),
        ("WL_SUMMON_ATK_WATER", "WL_SUMMONWB"),
        ("WL_SUMMON_ATK_GROUND", "WL_SUMMONSTONE"),
        ("LG_OVERBRAND_BRANDISH", "LG_OVERBRAND"),
        ("LG_OVERBRAND_PLUSATK", "LG_OVERBRAND"),
        ("WM_REVERBERATION_MELEE", "WM_REVERBERATION"),
        ("WM_REVERBERATION_MAGIC", "WM_REVERBERATION"),
        ("WM_SEVERE_RAINSTORM_MELEE", "WM_SEVERE_RAINSTORM"),
        ("GN_CRAZYWEED_ATK", "GN_CRAZYWEED"),
        ("GN_HELLS_PLANT_ATK", "GN_HELLS_PLANT"),
        ("GN_SLINGITEM_RANGEMELEEATK", "GN_SLINGITEM"),
        ("RL_R_TRIP_PLUSATK", "RL_R_TRIP"),
        ("NPC_MAXPAIN_ATK", "NPC_MAXPAIN"),
        ("SU_CN_METEOR2", "SU_CN_METEOR"),
        ("SU_SV_ROOTTWIST_ATK", "SU_SV_ROOTTWIST"),
        ("SU_LUNATICCARROTBEAT2", "SU_LUNATICCARROTBEAT"),
        ("NPC_REVERBERATION_ATK", "NPC_REVERBERATION"),
        ("NPC_MAGMA_ERUPTION_DOTDAMAGE", "NPC_MAGMA_ERUPTION"),
        ("NPC_DANCINGBLADE_ATK", "NPC_DANCINGBLADE"),
        ("DK_SERVANTWEAPON_ATK", "DK_SERVANTWEAPON"),
        ("DK_HACKANDSLASHER_ATK", "DK_HACKANDSLASHER"),
        ("AG_DESTRUCTIVE_HURRICANE_CLIMAX", "AG_DESTRUCTIVE_HURRICANE"),
        ("AG_VIOLENT_QUAKE_ATK", "AG_VIOLENT_QUAKE"),
        ("AG_ALL_BLOOM_ATK", "AG_ALL_BLOOM"),
        ("AG_ALL_BLOOM_ATK2", "AG_ALL_BLOOM"),
        ("AG_CRYSTAL_IMPACT_ATK", "AG_CRYSTAL_IMPACT"),
        ("AG_ASTRAL_STRIKE_ATK", "AG_ASTRAL_STRIKE"),
        ("AG_CRIMSON_ARROW_ATK", "AG_CRIMSON_ARROW"),
        ("CD_ARBITRIUM_ATK", "CD_ARBITRIUM"),
        ("ABC_CHAIN_REACTION_SHOT_ATK", "ABC_CHAIN_REACTION_SHOT"),
        ("ABC_FROM_THE_ABYSS_ATK", "ABC_FROM_THE_ABYSS"),
        ("ABC_ABYSS_FLAME_ATK", "ABC_ABYSS_FLAME"),
        ("BO_ACIDIFIED_ZONE_WATER_ATK", "BO_ACIDIFIED_ZONE_WATER"),
        ("BO_ACIDIFIED_ZONE_GROUND_ATK", "BO_ACIDIFIED_ZONE_GROUND"),
        ("BO_ACIDIFIED_ZONE_WIND_ATK", "BO_ACIDIFIED_ZONE_WIND"),
        ("BO_ACIDIFIED_ZONE_FIRE_ATK", "BO_ACIDIFIED_ZONE_FIRE"),
        ("TR_ROSEBLOSSOM_ATK", "TR_ROSEBLOSSOM"),
        ("EM_ELEMENTAL_BUSTER_FIRE", "EM_ELEMENTAL_BUSTER"),
        ("EM_ELEMENTAL_BUSTER_WATER", "EM_ELEMENTAL_BUSTER"),
        ("EM_ELEMENTAL_BUSTER_WIND", "EM_ELEMENTAL_BUSTER"),
        ("EM_ELEMENTAL_BUSTER_GROUND", "EM_ELEMENTAL_BUSTER"),
        ("EM_ELEMENTAL_BUSTER_POISON", "EM_ELEMENTAL_BUSTER"),
    ];

    private static readonly ConditionalWeakTable<SkillDb, Dictionary<int, int>> Cache = new();

    /// <summary>skill_dummy2skill_id: the parent skill of a follow-up hit, else the skill itself.</summary>
    public static int ToSkillId(SkillDb db, int skillId)
    {
        var map = Cache.GetValue(db, d =>
        {
            var m = new Dictionary<int, int>();
            foreach (var (dummy, parent) in Pairs)
                if (d.IdOf(dummy) is var a and > 0 && d.IdOf(parent) is var b and > 0) m[a] = b;
            return m;
        });
        return map.GetValueOrDefault(skillId, skillId);
    }
}
