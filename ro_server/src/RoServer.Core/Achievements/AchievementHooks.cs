// The achievement_update_objective calls rathena makes from inside other systems, as one helper. The player's world
// comes from the map it stands on (Unit.Map -> MapInstance.World), so a player that is not on a map (unit tests of
// other systems, a player still loading) changes nothing. Call on the player's map queue.
// Call sites, ported from rathena (commit 1c33058), GPL-3.0:
//  - AG_GET_ZENY      pc.cpp:5853 pc_getzeny            -> Status/Experience.cs GetZeny
//  - AG_SPEND_ZENY    vending.cpp:217 vending_purchasereq -> Items/Vending.cs (the buyer)
//  - AG_GET_ITEM      pc.cpp:6087 pc_additem            -> Items/InventoryOps.cs Add
//  - AG_GOAL_STATUS   pc.cpp:8917 pc_statusup           -> Status/StatPoints.cs Raise
//  - AG_JOB_CHANGE    pc.cpp:11062 pc_jobchange          -> Skills/SkillTree.cs JobChange
//  - AG_TAMING        pet.cpp:1342 pet_catch_process_end -> Units/PetPort.cs CatchEnd
//  - AG_ENCHANT_*     clif.cpp:22773/22802 refine UI, script.cpp:9770/9822/9871 successrefitem / failedrefitem /
//                     downrefitem -> Items/Refine.cs
// AG_ADVENTURE has no call site in rathena: it is only checked with no arguments when the list is loaded
// (intif.cpp:2214), which AchievementSystem.OnLoaded does. Not ported: WS_WEAPONREFINE (skill.cpp:10667/10694, the skill
// is not implemented here).
using RoServer.Core.Units;

namespace RoServer.Core.Achievements;

public static class AchievementHooks
{
    public static void Update(Player p, AchievementGroup group, params int[] args) =>
        p.Map?.World?.Achievements.UpdateObjective(p, group, args);
}
