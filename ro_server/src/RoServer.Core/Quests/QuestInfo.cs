// Quest and event icons over NPCs (the "!" and "?" marks), shown per player.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp:20948-21039 BUILDIN_FUNC(questinfo) (icon check for PACKETVER >= 20170315, colour check,
//    the condition wrapped in achievement_condition(...)), 21041-21055 questinfo_refresh
//  - src/map/pc.cpp:15369-15421 pc_show_questinfo, 15426-15446 pc_show_questinfo_reinit
//  - src/map/npc.hpp:132-143 s_questinfo, src/map/pc.hpp:375-380 s_qi_display, src/map/map.cpp:4467-4475 map_remove_questinfo
//  - call sites: clif.cpp:11172-11173 (map load), pc.cpp:6088 pc_additem, 6125 pc_delitem, 8314 pc_baselevelchanged,
//    8356 pc_checkjoblevelup, 11061 pc_jobchange (Skills/SkillTree.cs JobChange, live batch 27), quest.cpp:837 quest_update_objective, script.cpp:21073/21091/21108/21128 setquest,
//    erasequest, completequest, changequest
//
// The NPC's entries and each map's NPC list (map_data qi_npc) are kept here, keyed by the NPC and by the world.
// A condition runs as an achievement condition script (Achievements/AchievementPort.cs IAchievementScripts), as
// rathena's achievement_check_condition does; without the script layer (unit tests) a conditional icon is not shown.
// Left out: npc_unload clearing an NPC's entries
// (map_remove_questinfo; NPCs are not unloaded here yet), the PACKETVER < 20120410 icon mapping.
using System.Runtime.CompilerServices;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Quests;

/// <summary>s_questinfo: one questinfo line of an NPC.</summary>
public sealed record QuestInfoEntry(int Icon, int Color, string? Condition);

public static class QuestInfo
{
    public const int QTypeNone = 9999; // script.hpp e_questinfo_types QTYPE_NONE
    public const int QMarkNone = 0, QMarkMax = 4; // script.hpp e_questinfo_markcolor

    /// <summary>s_qi_display.</summary>
    private sealed class Display
    {
        public bool IsActive;
        public int Icon = QTypeNone, Color = QMarkNone;
    }

    private static readonly ConditionalWeakTable<Npc, List<QuestInfoEntry>> NpcData = new();
    private static readonly ConditionalWeakTable<GameWorld, Dictionary<string, List<int>>> MapNpcs = new();
    private static readonly ConditionalWeakTable<Player, List<Display>> Displays = new();

    /// <summary>
    /// The questinfo icon check for PACKETVER >= 20170315 (script.cpp:20958-20984): QTYPE_QUEST .. QTYPE_JUMPING_PORING
    /// are kept, anything else becomes QTYPE_NONE.
    /// </summary>
    public static int CheckIcon(int icon) => icon is >= 0 and <= 10 ? icon : QTypeNone;

    /// <summary>
    /// questinfo on an NPC: adds the entry and the NPC to its map's list (once). condition is the script text as given; it is
    /// wrapped in achievement_condition( ... ); unless it already calls it.
    /// </summary>
    public static void Register(GameWorld world, Npc nd, int icon, int color, string? condition)
    {
        if (condition is not null && !condition.Contains("achievement_condition", StringComparison.Ordinal))
            condition = "achievement_condition( " + condition + " );";
        var list = NpcData.GetValue(nd, _ => []);
        lock (list) list.Add(new QuestInfoEntry(icon, color, condition));
        var maps = MapNpcs.GetValue(world, _ => new Dictionary<string, List<int>>(StringComparer.Ordinal));
        lock (maps)
        {
            if (!maps.TryGetValue(nd.MapName, out var ids)) maps[nd.MapName] = ids = [];
            if (!ids.Contains(nd.Id)) ids.Add(nd.Id);
        }
    }

    /// <summary>The questinfo entries of an NPC (empty when it has none).</summary>
    public static IReadOnlyList<QuestInfoEntry> Of(Npc nd)
    {
        if (!NpcData.TryGetValue(nd, out var list)) return [];
        lock (list) return list.ToList();
    }

    /// <summary>map_data qi_npc of a map: the ids of its NPCs with questinfo, in the order they were added.</summary>
    public static IReadOnlyList<int> NpcsOn(GameWorld world, string mapName)
    {
        if (!MapNpcs.TryGetValue(world, out var maps)) return [];
        lock (maps) return maps.TryGetValue(mapName, out var ids) ? ids.ToList() : [];
    }

    /// <summary>pc_show_questinfo_reinit: one display slot per questinfo NPC of the player's map.</summary>
    public static void Reinit(Player sd)
    {
        var display = Displays.GetValue(sd, _ => []);
        display.Clear();
        if (sd.Map is not { World: { } world } map) return;
        var count = NpcsOn(world, map.Name).Count;
        for (var i = 0; i < count; i++) display.Add(new Display());
    }

    /// <summary>pc_show_questinfo: shows, changes or hides the icon of every questinfo NPC on the player's map.</summary>
    public static void Show(Player sd)
    {
        if (sd.Map is not { World: { } world } map) return;
        var npcs = NpcsOn(world, map.Name);
        if (npcs.Count == 0) return;
        if (!Displays.TryGetValue(sd, out var display) || display.Count != npcs.Count) return; // init was not called yet
        for (var i = 0; i < npcs.Count; i++)
        {
            if (world.Npcs.Get(npcs[i]) is not { } nd) continue;
            var data = Of(nd);
            if (data.Count == 0) continue;
            var show = false;
            foreach (var qi in data)
            {
                if (qi.Condition is null || CheckCondition(world, sd, qi.Condition))
                {
                    show = true;
                    var d = display[i];
                    if (!d.IsActive || qi.Icon != d.Icon || qi.Color != d.Color) // Check if need to be displayed
                    {
                        d.IsActive = true;
                        d.Icon = qi.Icon;
                        d.Color = qi.Color;
                        QuestPort.ShowEvent(sd, nd, qi.Icon, qi.Color);
                    }
                    break;
                }
            }
            if (!show && display[i].IsActive) // Check if need to be hide
            {
                display[i].IsActive = false;
                display[i].Icon = QTypeNone;
                display[i].Color = QMarkNone;
                QuestPort.ShowEvent(sd, nd, QTypeNone, QMarkNone); // PACKETVER >= 20120410
            }
        }
    }

    /// <summary>achievement_check_condition(qi->condition, sd).</summary>
    private static bool CheckCondition(GameWorld world, Player sd, string condition) =>
        world.Achievements.Scripts is { } scripts && scripts.Condition(sd, condition, []);
}
