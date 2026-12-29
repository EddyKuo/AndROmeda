// The map flag table (rathena struct map_data::flag, map_getmapflag / map_setmapflag_sub; src/map/map.cpp, commit
// 1c33058), kept on the world so Core systems can read it without the Game API. World.SetMapFlag / GetMapFlag
// (Api/WorldApiService.cs) and the instance copy/remove hooks write the same table. Keys are lower-case map names
// without ".gat"; a missing key is 0 (flag off). Written for ro_server.
using System.Collections.Concurrent;

namespace RoServer.Core.World;

public sealed class MapFlags
{
    /// <summary>MF_MAX of enum e_mapflag (src/map/map.hpp:614-698).</summary>
    public const int Max = 81;

    // Numbers of enum e_mapflag (src/map/map.hpp:614-698) the Core systems read.
    public const int NoVending = 41, LoadEvent = 42, NoUseCart = 54, NoRodex = 71, NoBuyingStore = 75, NoBank = 77,
        NoDynamicNpc = 76, // MF_NODYNAMICNPC: duplicate_dynamic makes nothing here (npc.cpp:5943-5946)
        Autotrade = 47; // MF_AUTOTRADE (@autotrade compares it with at_mapflag)
    /// <summary>MF_SPECIALPOPUP: the popup id CZ_BLOCKING_PLAY_CANCEL answers with ZC_SPECIALPOPUP (clif.cpp:20018-20022).</summary>
    public const int SpecialPopup = 78;
    /// <summary>MF_NOMACROCHECKER (map.hpp:696): @macrochecker refuses this map (ZC_GM_CHECKER 1).</summary>
    public const int NoMacroChecker = 79;
    // The versus / siege flags (battle_check_target, battle_calc_gvg_damage, pc_job_can_entermap, the castle teleport).
    /// <summary>MF_NOSAVE: logging out here puts the character at the map's return point (Player.SaveTo).</summary>
    public const int NoSave = 2;
    /// <summary>
    /// MF_NOCOMMAND (map.hpp:654): the group level a player needs for @commands here (is_atcommand). Set from a map
    /// flag line or setmapflag, a value of 0 or less is 100: no one (npc.cpp:5505-5515, map.cpp:4891-4897).
    /// </summary>
    public const int NoCommand = 37, NoCommandAll = 100;
    /// <summary>MF_GUILDLOCK (map.hpp:662): guild_break and the other guild changes are refused here (msg 228).</summary>
    public const int GuildLock = 45;
    /// <summary>
    /// MF_PARTYLOCK (map.hpp:631): party creation, leaving, expelling, inviting and leader changes are refused here
    /// (party.cpp:401-404, 701-704, 761-769, 953-956; clif.cpp:13803-13806, 13826-13829). Since local batch 31.
    /// </summary>
    public const int PartyLock = 14;
    /// <summary>MF_NOTOMB (map.hpp:676): a boss_monster line's monster leaves no MvP tomb here (mob.cpp:3648).</summary>
    public const int NoTomb = 59;
    /// <summary>MF_NOICEWALL (map.hpp:632): Ice Wall fails here (skill_isNotOk).</summary>
    public const int NoIceWall = 15;
    public const int NoTeleport = 1, Pvp = 6, PvpNoParty = 7, PvpNoGuild = 8, Gvg = 9, GvgNoParty = 10, NoWarp = 13,
        NoGo = 22, NoWarpTo = 34, GvgCastle = 26, GvgDungeon = 27, Restricted = 36, Battleground = 51, GvgTeCastle = 62, GvgTe = 63;

    /// <summary>MF_NOMEMO, MF_NOBRANCH, MF_NORETURN, MF_MONSTER_NOTELEPORT (map.hpp:617, 620, 650, 666).</summary>
    public const int NoMemo = 0, NoBranch = 3, NoReturn = 33, MonsterNoTeleport = 49;

    /// <summary>MF_RESET (the Neuralizer works here only), MF_NOITEMCONSUMPTION (map.hpp:669, 672; pc_isUseitem).</summary>
    public const int Reset = 52, NoItemConsumption = 55;

    /// <summary>
    /// MF_NORENEWALEXPPENALTY, MF_NORENEWALDROPPENALTY (map.hpp:689-690): the level difference changes neither EXP nor
    /// drops here (pc_level_penalty_mod). The illusion dungeons have both (npc/re/mapflag/norenewalpenalty.txt).
    /// </summary>
    public const int NoRenewalExpPenalty = 72, NoRenewalDropPenalty = 73;

    /// <summary>
    /// What a kill and a death give and take on a map (map.hpp:618-655): "nopenalty" sets the two penalty flags (the towns
    /// and the maps of the job changes, npc/mapflag/nopenalty.txt), "noexp" and "noloot" the two of their kind.
    /// </summary>
    public const int NoZenyPenalty = 5, NoBaseExp = 29, NoJobExp = 30, NoMobLoot = 31, NoMvpLoot = 32, JobExpRate = 39,
        BaseExpRate = 40, NoExpPenalty = 44;

    /// <summary>MF_BEXP / MF_JEXP in %: 100 on a map without the flag (map_flags_init, map.cpp:3773-3779).</summary>
    public int ExpRate(string map, int flag) => Values.GetValueOrDefault((GameWorld.MapName(map).ToLowerInvariant(), flag), 100);

    /// <summary>(map, flag) to value; written by the Game API (WorldApiService, InstanceApiService).</summary>
    public ConcurrentDictionary<(string Map, int Flag), int> Values { get; } = new();

    /// <summary>
    /// mapdata->save for MF_NOSAVE: the "map,x,y" return point; maps flagged "nosave SavePoint" have no entry
    /// (save.map 0: back to the character's own save point). npc_parse_mapflag, src/map/npc.cpp.
    /// </summary>
    public ConcurrentDictionary<string, (string Map, int X, int Y)> NoSavePoints { get; } = new();

    /// <summary>MF_SKILL_DAMAGE (map.hpp:677).</summary>
    public const int SkillDamage = 60;

    /// <summary>mapdata->damage_adjust: the 'skill_damage' mapflag's "all" line (caster mask, rate per target type).</summary>
    public ConcurrentDictionary<string, Data.SkillDamageEntry> SkillDamageAll { get; } = new();

    /// <summary>mapdata->skill_damage: the 'skill_damage' mapflag's lines for single skills, by (map, skill id).</summary>
    public ConcurrentDictionary<(string Map, int SkillId), Data.SkillDamageEntry> SkillDamageBySkill { get; } = new();

    /// <summary>map_getmapflag: the value, 0 when unset.</summary>
    public int Get(string map, int flag) => Values.GetValueOrDefault((GameWorld.MapName(map).ToLowerInvariant(), flag));

    public bool On(string? map, int flag) => map is not null && Get(map, flag) != 0;
}
