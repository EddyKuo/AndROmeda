// Single rathena constants that several subsystems used to redeclare (commit 1c33058).
namespace RoServer.Core.Primitives;

public static class GameConstants
{
    /// <summary>MAX_REFINE, status.hpp:34 (RENEWAL).</summary>
    public const int MaxRefine = 20;
    /// <summary>MAX_AMOUNT, mmo.hpp:81: the most of one item a stack holds.</summary>
    public const int MaxAmount = 30000;
    /// <summary>MIN_WALK_SPEED / MAX_WALK_SPEED, mmo.hpp:95-96.</summary>
    public const int MinWalkSpeed = 20, MaxWalkSpeed = 1000;
    /// <summary>DMGVAL_IGNORE, clif.hpp:58: clif_damage shows no number.</summary>
    public const int DmgvalIgnore = -30000;

    // ---- itemdb.hpp:33-35: card[0] of a forged, created or pet egg item ----
    public const int Card0Forge = 0x00FF;
    public const int Card0Create = 0x00FE;
    public const int Card0Pet = 0x0100;

    // ---- job level bits, map.hpp:88-96 ----
    public const long Jobl21 = 0x100, Jobl22 = 0x200, Jobl2 = 0x300;
    public const long JoblThird = 0x1000;
    public const long JoblFourth = 0x10000;
    public const long JoblUpper = 0x100000;
    public const long JoblBaby = 0x200000;

    /// <summary>INF_SELF_SKILL, skill.hpp:82.</summary>
    public const int InfSelfSkill = 0x04;
    /// <summary>MOBID_EMPERIUM, mob.hpp:64.</summary>
    public const int MobIdEmperium = 1288;

    // ---- ids several files need (skill.hpp e_skill, status.hpp sc_type) ----
    /// <summary>NV_BASIC, skill.hpp:724.</summary>
    public const int NvBasic = 1;
    /// <summary>SU_BASIC_SKILL, skill.hpp:2029.</summary>
    public const int SuBasicSkill = 5018;
    /// <summary>MG_COLDBOLT, skill.hpp:739.</summary>
    public const int MG_COLDBOLT = 14;
    /// <summary>SC_BERSERK, status.hpp:345.</summary>
    public const int ScBerserk = 112;
    /// <summary>SC_NORECOVER_STATE, status.hpp:933.</summary>
    public const int ScNoRecoverState = 627;

    /// <summary>color_table[COLOR_LIGHT_GREEN] (clif.hpp:1375; 0xB5FFB5 as the code sends it).</summary>
    public const uint ColorLightGreen = 0xB5FFB5;
}
