// Numbers from rAthena enums (commit 1c33058) that callers of the Game API pass as arguments, published here so
// RoServer.Scripting and RoServer.Content, which reference only RoServer.GameApi, do not declare them again (Wave 4,
// docs/9-archive/91-plans/918-code-review-and-refactor-plan.md §6.3). Core keeps its own names for the same numbers
// (World/MapFlags.cs, Data/PlayerGroupDb.cs PcPermission); GameApi.Tests ConstantsTests checks that they agree.
namespace RoServer.GameApi;

/// <summary>Numbers of enum e_mapflag (src/map/map.hpp:614-698) for World.SetMapFlag, GetMapFlag and GetSkillDamageMapFlag.</summary>
public static class MapFlagIds
{
    /// <summary>MF_MIN and MF_MAX (map.hpp:616, 698): a flag number is Min .. Max - 1.</summary>
    public const int Min = 0, Max = 81;
    /// <summary>MF_NOCOMMAND (map.hpp:654): the group level a player needs for @commands on the map.</summary>
    public const int NoCommand = 37;
    /// <summary>MF_SKILL_DAMAGE (map.hpp:677).</summary>
    public const int SkillDamage = 60;
    /// <summary>SKILLDMG_MAX of enum e_skill_damage_type (map.hpp:702-709): the damage types are 0 .. SkillDamageTypeMax - 1.</summary>
    public const int SkillDamageTypeMax = 4;
}

/// <summary>Numbers of enum e_pc_permission (src/map/pc_groups.hpp:22-56) for Player.HasPermission and SetPermission.</summary>
public static class PermissionIds
{
    /// <summary>PC_PERM_MAX (pc_groups.hpp:55): the permissions are 0 (PC_PERM_TRADE) .. Max - 1 (PC_PERM_TRADE_UNCONDITIONAL).</summary>
    public const int Max = 31;
}
