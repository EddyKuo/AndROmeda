// job_name: the msg_txt line that names a job, and pc_mapid2jobid (roclass). Ported from rathena src/map/pc.cpp
// (commit 1c33058), GPL-3.0: job_name 7874-8167, pc_mapid2jobid 7701-7869.
// Each row is one group of case labels of the switch: the message is Msg - JOB_<Base> + class_ when Base is given, else
// Msg itself; anything else is msg_txt 655. The JOB_* values come from the job constants (JobDb.JobIds).
using System.Runtime.CompilerServices;

namespace RoServer.Core.Data;

public static class JobNames
{
    private static readonly (string[] Jobs, int Msg, string? Base)[] Rows =
    [
        (["NOVICE", "SWORDMAN", "MAGE", "ARCHER", "ACOLYTE", "MERCHANT", "THIEF"], 550, "NOVICE"),
        (["KNIGHT", "PRIEST", "WIZARD", "BLACKSMITH", "HUNTER", "ASSASSIN"], 557, "KNIGHT"),
        (["KNIGHT2"], 557, null),
        (["CRUSADER", "MONK", "SAGE", "ROGUE", "ALCHEMIST", "BARD", "DANCER"], 563, "CRUSADER"),
        (["CRUSADER2"], 563, null),
        (["WEDDING", "SUPER_NOVICE", "GUNSLINGER", "NINJA", "XMAS"], 570, "WEDDING"),
        (["SUMMER", "SUMMER2"], 621, null),
        (["HANBOK"], 694, null),
        (["OKTOBERFEST"], 696, null),
        (["NOVICE_HIGH", "SWORDMAN_HIGH", "MAGE_HIGH", "ARCHER_HIGH", "ACOLYTE_HIGH", "MERCHANT_HIGH", "THIEF_HIGH"], 575, "NOVICE_HIGH"),
        (["LORD_KNIGHT", "HIGH_PRIEST", "HIGH_WIZARD", "WHITESMITH", "SNIPER", "ASSASSIN_CROSS"], 582, "LORD_KNIGHT"),
        (["LORD_KNIGHT2"], 582, null),
        (["PALADIN", "CHAMPION", "PROFESSOR", "STALKER", "CREATOR", "CLOWN", "GYPSY"], 588, "PALADIN"),
        (["PALADIN2"], 588, null),
        (["BABY", "BABY_SWORDMAN", "BABY_MAGE", "BABY_ARCHER", "BABY_ACOLYTE", "BABY_MERCHANT", "BABY_THIEF"], 595, "BABY"),
        (["BABY_KNIGHT", "BABY_PRIEST", "BABY_WIZARD", "BABY_BLACKSMITH", "BABY_HUNTER", "BABY_ASSASSIN"], 602, "BABY_KNIGHT"),
        (["BABY_KNIGHT2"], 602, null),
        (["BABY_CRUSADER", "BABY_MONK", "BABY_SAGE", "BABY_ROGUE", "BABY_ALCHEMIST", "BABY_BARD", "BABY_DANCER"], 608, "BABY_CRUSADER"),
        (["BABY_CRUSADER2"], 608, null),
        (["SUPER_BABY"], 615, null),
        (["TAEKWON"], 616, null),
        (["STAR_GLADIATOR", "STAR_GLADIATOR2"], 617, null),
        (["SOUL_LINKER"], 618, null),
        (["GANGSI", "DEATH_KNIGHT", "DARK_COLLECTOR"], 622, "GANGSI"),
        (["RUNE_KNIGHT", "WARLOCK", "RANGER", "ARCH_BISHOP", "MECHANIC", "GUILLOTINE_CROSS"], 625, "RUNE_KNIGHT"),
        (["RUNE_KNIGHT_T", "WARLOCK_T", "RANGER_T", "ARCH_BISHOP_T", "MECHANIC_T", "GUILLOTINE_CROSS_T"], 681, "RUNE_KNIGHT_T"),
        (["ROYAL_GUARD", "SORCERER", "MINSTREL", "WANDERER", "SURA", "GENETIC", "SHADOW_CHASER"], 631, "ROYAL_GUARD"),
        (["ROYAL_GUARD_T", "SORCERER_T", "MINSTREL_T", "WANDERER_T", "SURA_T", "GENETIC_T", "SHADOW_CHASER_T"], 687, "ROYAL_GUARD_T"),
        (["RUNE_KNIGHT2", "RUNE_KNIGHT_T2"], 625, null),
        (["ROYAL_GUARD2", "ROYAL_GUARD_T2"], 631, null),
        (["RANGER2", "RANGER_T2"], 627, null),
        (["MECHANIC2", "MECHANIC_T2"], 629, null),
        (["BABY_RUNE_KNIGHT", "BABY_WARLOCK", "BABY_RANGER", "BABY_ARCH_BISHOP", "BABY_MECHANIC", "BABY_GUILLOTINE_CROSS", "BABY_ROYAL_GUARD", "BABY_SORCERER", "BABY_MINSTREL", "BABY_WANDERER", "BABY_SURA", "BABY_GENETIC", "BABY_SHADOW_CHASER"], 638, "BABY_RUNE_KNIGHT"),
        (["BABY_RUNE_KNIGHT2"], 638, null),
        (["BABY_ROYAL_GUARD2"], 644, null),
        (["BABY_RANGER2"], 640, null),
        (["BABY_MECHANIC2"], 642, null),
        (["SUPER_NOVICE_E", "SUPER_BABY_E"], 651, "SUPER_NOVICE_E"),
        (["KAGEROU", "OBORO"], 653, "KAGEROU"),
        (["REBELLION"], 695, null),
        (["SUMMONER"], 697, null),
        (["BABY_SUMMONER"], 698, null),
        (["BABY_NINJA"], 699, null),
        (["BABY_KAGEROU", "BABY_OBORO", "BABY_TAEKWON", "BABY_STAR_GLADIATOR", "BABY_SOUL_LINKER", "BABY_GUNSLINGER", "BABY_REBELLION"], 753, "BABY_KAGEROU"),
        (["BABY_STAR_GLADIATOR2"], 756, null),
        (["STAR_EMPEROR", "SOUL_REAPER", "BABY_STAR_EMPEROR", "BABY_SOUL_REAPER"], 782, "STAR_EMPEROR"),
        (["STAR_EMPEROR2"], 782, null),
        (["BABY_STAR_EMPEROR2"], 784, null),
        (["DRAGON_KNIGHT", "MEISTER", "SHADOW_CROSS", "ARCH_MAGE", "CARDINAL", "WINDHAWK", "IMPERIAL_GUARD", "BIOLO", "ABYSS_CHASER", "ELEMENTAL_MASTER", "INQUISITOR", "TROUBADOUR", "TROUVERE"], 800, "DRAGON_KNIGHT"),
        (["WINDHAWK2"], 805, null),
        (["MEISTER2"], 801, null),
        (["DRAGON_KNIGHT2"], 800, null),
        (["IMPERIAL_GUARD2"], 806, null),
        (["SKY_EMPEROR", "SOUL_ASCETIC", "SHINKIRO", "SHIRANUI", "NIGHT_WATCH", "HYPER_NOVICE", "SPIRIT_HANDLER"], 813, "SKY_EMPEROR"),
        (["SKY_EMPEROR2"], 813, null),
    ];

    private const int Unknown = 655; // default

    private static readonly ConditionalWeakTable<JobDb, Dictionary<int, int>> Tables = new();

    private static Dictionary<int, int> Table(JobDb jobs) => Tables.GetValue(jobs, db =>
    {
        var t = new Dictionary<int, int>();
        foreach (var (names, msg, baseJob) in Rows)
        {
            var offset = 0;
            if (baseJob is not null)
            {
                if (!db.JobIds.TryGetValue("JOB_" + baseJob, out var b)) continue;
                offset = -b;
            }
            foreach (var name in names)
                if (db.JobIds.TryGetValue("JOB_" + name, out var id))
                    t.TryAdd(id, baseJob is null ? msg : msg + offset + id);
        }
        return t;
    });

    /// <summary>The msg_txt id of the job's name (655 for an unknown class).</summary>
    public static int MsgId(JobDb jobs, int classId) => Table(jobs).GetValueOrDefault(classId, Unknown);

    /// <summary>job_name.</summary>
    public static string Name(World.GameData data, int classId) => data.Msg(MsgId(data.Jobs, classId));

    // pc_mapid2jobid: MAPID_<Map> -> JOB_<Male> for sex 1, JOB_<Female> for sex 0; -1 for anything else.
    private static readonly (string Map, string Male, string Female)[] MapRows =
    [
        ("NOVICE", "NOVICE", "NOVICE"),
        ("SWORDMAN", "SWORDMAN", "SWORDMAN"),
        ("MAGE", "MAGE", "MAGE"),
        ("ARCHER", "ARCHER", "ARCHER"),
        ("ACOLYTE", "ACOLYTE", "ACOLYTE"),
        ("MERCHANT", "MERCHANT", "MERCHANT"),
        ("THIEF", "THIEF", "THIEF"),
        ("TAEKWON", "TAEKWON", "TAEKWON"),
        ("GUNSLINGER", "GUNSLINGER", "GUNSLINGER"),
        ("NINJA", "NINJA", "NINJA"),
        ("SUMMONER", "SUMMONER", "SUMMONER"),
        ("GANGSI", "GANGSI", "GANGSI"),
        ("WEDDING", "WEDDING", "WEDDING"),
        ("XMAS", "XMAS", "XMAS"),
        ("SUMMER", "SUMMER", "SUMMER"),
        ("HANBOK", "HANBOK", "HANBOK"),
        ("OKTOBERFEST", "OKTOBERFEST", "OKTOBERFEST"),
        ("SUMMER2", "SUMMER2", "SUMMER2"),
        ("SUPER_NOVICE", "SUPER_NOVICE", "SUPER_NOVICE"),
        ("KNIGHT", "KNIGHT", "KNIGHT"),
        ("WIZARD", "WIZARD", "WIZARD"),
        ("HUNTER", "HUNTER", "HUNTER"),
        ("PRIEST", "PRIEST", "PRIEST"),
        ("BLACKSMITH", "BLACKSMITH", "BLACKSMITH"),
        ("ASSASSIN", "ASSASSIN", "ASSASSIN"),
        ("STAR_GLADIATOR", "STAR_GLADIATOR", "STAR_GLADIATOR"),
        ("REBELLION", "REBELLION", "REBELLION"),
        ("KAGEROUOBORO", "KAGEROU", "OBORO"),
        ("SPIRIT_HANDLER", "SPIRIT_HANDLER", "SPIRIT_HANDLER"),
        ("DEATH_KNIGHT", "DEATH_KNIGHT", "DEATH_KNIGHT"),
        ("CRUSADER", "CRUSADER", "CRUSADER"),
        ("SAGE", "SAGE", "SAGE"),
        ("BARDDANCER", "BARD", "DANCER"),
        ("MONK", "MONK", "MONK"),
        ("ALCHEMIST", "ALCHEMIST", "ALCHEMIST"),
        ("ROGUE", "ROGUE", "ROGUE"),
        ("SOUL_LINKER", "SOUL_LINKER", "SOUL_LINKER"),
        ("DARK_COLLECTOR", "DARK_COLLECTOR", "DARK_COLLECTOR"),
        ("NOVICE_HIGH", "NOVICE_HIGH", "NOVICE_HIGH"),
        ("SWORDMAN_HIGH", "SWORDMAN_HIGH", "SWORDMAN_HIGH"),
        ("MAGE_HIGH", "MAGE_HIGH", "MAGE_HIGH"),
        ("ARCHER_HIGH", "ARCHER_HIGH", "ARCHER_HIGH"),
        ("ACOLYTE_HIGH", "ACOLYTE_HIGH", "ACOLYTE_HIGH"),
        ("MERCHANT_HIGH", "MERCHANT_HIGH", "MERCHANT_HIGH"),
        ("THIEF_HIGH", "THIEF_HIGH", "THIEF_HIGH"),
        ("LORD_KNIGHT", "LORD_KNIGHT", "LORD_KNIGHT"),
        ("HIGH_WIZARD", "HIGH_WIZARD", "HIGH_WIZARD"),
        ("SNIPER", "SNIPER", "SNIPER"),
        ("HIGH_PRIEST", "HIGH_PRIEST", "HIGH_PRIEST"),
        ("WHITESMITH", "WHITESMITH", "WHITESMITH"),
        ("ASSASSIN_CROSS", "ASSASSIN_CROSS", "ASSASSIN_CROSS"),
        ("PALADIN", "PALADIN", "PALADIN"),
        ("PROFESSOR", "PROFESSOR", "PROFESSOR"),
        ("CLOWNGYPSY", "CLOWN", "GYPSY"),
        ("CHAMPION", "CHAMPION", "CHAMPION"),
        ("CREATOR", "CREATOR", "CREATOR"),
        ("STALKER", "STALKER", "STALKER"),
        ("BABY", "BABY", "BABY"),
        ("BABY_SWORDMAN", "BABY_SWORDMAN", "BABY_SWORDMAN"),
        ("BABY_MAGE", "BABY_MAGE", "BABY_MAGE"),
        ("BABY_ARCHER", "BABY_ARCHER", "BABY_ARCHER"),
        ("BABY_ACOLYTE", "BABY_ACOLYTE", "BABY_ACOLYTE"),
        ("BABY_MERCHANT", "BABY_MERCHANT", "BABY_MERCHANT"),
        ("BABY_THIEF", "BABY_THIEF", "BABY_THIEF"),
        ("BABY_TAEKWON", "BABY_TAEKWON", "BABY_TAEKWON"),
        ("BABY_GUNSLINGER", "BABY_GUNSLINGER", "BABY_GUNSLINGER"),
        ("BABY_NINJA", "BABY_NINJA", "BABY_NINJA"),
        ("BABY_SUMMONER", "BABY_SUMMONER", "BABY_SUMMONER"),
        ("SUPER_BABY", "SUPER_BABY", "SUPER_BABY"),
        ("BABY_KNIGHT", "BABY_KNIGHT", "BABY_KNIGHT"),
        ("BABY_WIZARD", "BABY_WIZARD", "BABY_WIZARD"),
        ("BABY_HUNTER", "BABY_HUNTER", "BABY_HUNTER"),
        ("BABY_PRIEST", "BABY_PRIEST", "BABY_PRIEST"),
        ("BABY_BLACKSMITH", "BABY_BLACKSMITH", "BABY_BLACKSMITH"),
        ("BABY_ASSASSIN", "BABY_ASSASSIN", "BABY_ASSASSIN"),
        ("BABY_STAR_GLADIATOR", "BABY_STAR_GLADIATOR", "BABY_STAR_GLADIATOR"),
        ("BABY_REBELLION", "BABY_REBELLION", "BABY_REBELLION"),
        ("BABY_KAGEROUOBORO", "BABY_KAGEROU", "BABY_OBORO"),
        ("BABY_CRUSADER", "BABY_CRUSADER", "BABY_CRUSADER"),
        ("BABY_SAGE", "BABY_SAGE", "BABY_SAGE"),
        ("BABY_BARDDANCER", "BABY_BARD", "BABY_DANCER"),
        ("BABY_MONK", "BABY_MONK", "BABY_MONK"),
        ("BABY_ALCHEMIST", "BABY_ALCHEMIST", "BABY_ALCHEMIST"),
        ("BABY_ROGUE", "BABY_ROGUE", "BABY_ROGUE"),
        ("BABY_SOUL_LINKER", "BABY_SOUL_LINKER", "BABY_SOUL_LINKER"),
        ("SUPER_NOVICE_E", "SUPER_NOVICE_E", "SUPER_NOVICE_E"),
        ("RUNE_KNIGHT", "RUNE_KNIGHT", "RUNE_KNIGHT"),
        ("WARLOCK", "WARLOCK", "WARLOCK"),
        ("RANGER", "RANGER", "RANGER"),
        ("ARCH_BISHOP", "ARCH_BISHOP", "ARCH_BISHOP"),
        ("MECHANIC", "MECHANIC", "MECHANIC"),
        ("GUILLOTINE_CROSS", "GUILLOTINE_CROSS", "GUILLOTINE_CROSS"),
        ("STAR_EMPEROR", "STAR_EMPEROR", "STAR_EMPEROR"),
        ("NIGHT_WATCH", "NIGHT_WATCH", "NIGHT_WATCH"),
        ("SHINKIROSHIRANUI", "SHINKIRO", "SHIRANUI"),
        ("ROYAL_GUARD", "ROYAL_GUARD", "ROYAL_GUARD"),
        ("SORCERER", "SORCERER", "SORCERER"),
        ("MINSTRELWANDERER", "MINSTREL", "WANDERER"),
        ("SURA", "SURA", "SURA"),
        ("GENETIC", "GENETIC", "GENETIC"),
        ("SHADOW_CHASER", "SHADOW_CHASER", "SHADOW_CHASER"),
        ("SOUL_REAPER", "SOUL_REAPER", "SOUL_REAPER"),
        ("RUNE_KNIGHT_T", "RUNE_KNIGHT_T", "RUNE_KNIGHT_T"),
        ("WARLOCK_T", "WARLOCK_T", "WARLOCK_T"),
        ("RANGER_T", "RANGER_T", "RANGER_T"),
        ("ARCH_BISHOP_T", "ARCH_BISHOP_T", "ARCH_BISHOP_T"),
        ("MECHANIC_T", "MECHANIC_T", "MECHANIC_T"),
        ("GUILLOTINE_CROSS_T", "GUILLOTINE_CROSS_T", "GUILLOTINE_CROSS_T"),
        ("ROYAL_GUARD_T", "ROYAL_GUARD_T", "ROYAL_GUARD_T"),
        ("SORCERER_T", "SORCERER_T", "SORCERER_T"),
        ("MINSTRELWANDERER_T", "MINSTREL_T", "WANDERER_T"),
        ("SURA_T", "SURA_T", "SURA_T"),
        ("GENETIC_T", "GENETIC_T", "GENETIC_T"),
        ("SHADOW_CHASER_T", "SHADOW_CHASER_T", "SHADOW_CHASER_T"),
        ("SUPER_BABY_E", "SUPER_BABY_E", "SUPER_BABY_E"),
        ("BABY_RUNE_KNIGHT", "BABY_RUNE_KNIGHT", "BABY_RUNE_KNIGHT"),
        ("BABY_WARLOCK", "BABY_WARLOCK", "BABY_WARLOCK"),
        ("BABY_RANGER", "BABY_RANGER", "BABY_RANGER"),
        ("BABY_ARCH_BISHOP", "BABY_ARCH_BISHOP", "BABY_ARCH_BISHOP"),
        ("BABY_MECHANIC", "BABY_MECHANIC", "BABY_MECHANIC"),
        ("BABY_GUILLOTINE_CROSS", "BABY_GUILLOTINE_CROSS", "BABY_GUILLOTINE_CROSS"),
        ("BABY_STAR_EMPEROR", "BABY_STAR_EMPEROR", "BABY_STAR_EMPEROR"),
        ("BABY_ROYAL_GUARD", "BABY_ROYAL_GUARD", "BABY_ROYAL_GUARD"),
        ("BABY_SORCERER", "BABY_SORCERER", "BABY_SORCERER"),
        ("BABY_MINSTRELWANDERER", "BABY_MINSTREL", "BABY_WANDERER"),
        ("BABY_SURA", "BABY_SURA", "BABY_SURA"),
        ("BABY_GENETIC", "BABY_GENETIC", "BABY_GENETIC"),
        ("BABY_SHADOW_CHASER", "BABY_SHADOW_CHASER", "BABY_SHADOW_CHASER"),
        ("BABY_SOUL_REAPER", "BABY_SOUL_REAPER", "BABY_SOUL_REAPER"),
        ("HYPER_NOVICE", "HYPER_NOVICE", "HYPER_NOVICE"),
        ("DRAGON_KNIGHT", "DRAGON_KNIGHT", "DRAGON_KNIGHT"),
        ("ARCH_MAGE", "ARCH_MAGE", "ARCH_MAGE"),
        ("WINDHAWK", "WINDHAWK", "WINDHAWK"),
        ("CARDINAL", "CARDINAL", "CARDINAL"),
        ("MEISTER", "MEISTER", "MEISTER"),
        ("SHADOW_CROSS", "SHADOW_CROSS", "SHADOW_CROSS"),
        ("SKY_EMPEROR", "SKY_EMPEROR", "SKY_EMPEROR"),
        ("IMPERIAL_GUARD", "IMPERIAL_GUARD", "IMPERIAL_GUARD"),
        ("ELEMENTAL_MASTER", "ELEMENTAL_MASTER", "ELEMENTAL_MASTER"),
        ("TROUBADOURTROUVERE", "TROUBADOUR", "TROUVERE"),
        ("INQUISITOR", "INQUISITOR", "INQUISITOR"),
        ("BIOLO", "BIOLO", "BIOLO"),
        ("ABYSS_CHASER", "ABYSS_CHASER", "ABYSS_CHASER"),
        ("SOUL_ASCETIC", "SOUL_ASCETIC", "SOUL_ASCETIC"),
    ];

    private static readonly ConditionalWeakTable<JobDb, Dictionary<long, (int Male, int Female)>> MapTables = new();

    /// <summary>pc_mapid2jobid (roclass): the job of a MAPID_* class for sex (1 male, 0 female); -1 when none.</summary>
    public static int JobOfMapId(JobDb jobs, long mapId, int sex)
    {
        var t = MapTables.GetValue(jobs, db =>
        {
            var d = new Dictionary<long, (int, int)>();
            foreach (var (map, male, female) in MapRows)
                if (db.MapIdOf(map) is { } m && db.JobIds.TryGetValue("JOB_" + male, out var a) && db.JobIds.TryGetValue("JOB_" + female, out var b))
                    d.TryAdd(m, (a, b));
            return d;
        });
        return t.TryGetValue(mapId, out var j) ? (sex != 0 ? j.Male : j.Female) : -1;
    }
}
