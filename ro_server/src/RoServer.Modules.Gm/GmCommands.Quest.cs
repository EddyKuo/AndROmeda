// @setquest, @erasequest, @completequest, @checkquest: the quest log of the caller, through the Game API's Quest group
// (the same operations as the script commands setquest / erasequest / completequest / checkquest).
// Ported from rathena src/map/atcommand.cpp:11117-11219 ACMD_FUNC(setquest / erasequest / completequest / checkquest)
// and conf/msg_conf/map_msg.conf 1505-1512 (commit 1c33058), GPL-3.0.
// The NPC dialog crawler and the walkthroughs (tools/RoServer.Diff/Crawl.cs, Walk.cs, tools/gate/npc_seeds.py) put
// quests in the log with them before they talk to an NPC that tests checkquest / isbegin_quest.
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    private enum QuestCommand { Set, Erase, Complete, Check }

    /// <summary>The four ACMD_FUNCs: usage and quest_search first, then the command's own check.</summary>
    private Result QuestLogCommand(CallContext ctx, string typed, QuestCommand command, string message)
    {
        // sscanf(message, "%11d", &quest_id) < 1 || quest_id == 0
        var questId = Scan.Sscanf(message, "%11d", out var v) >= 1 ? Scan.Int(v, 0) : 0;
        if (questId == 0) return new(false, F(1505, typed)); // Usage: %s <quest ID>
        var known = api.Quest.Exists(ctx, questId);
        if (!known.Ok) return Failed(new(known.Code));
        if (!known.Value) return new(false, F(1506, questId)); // Quest %d not found in DB.
        var have = api.Quest.State(ctx, questId, QuestCheckType.HaveQuest);
        if (!have.Ok) return Failed(new(have.Code));
        switch (command)
        {
            case QuestCommand.Set:
            {
                if (have.Value >= 0) return new(false, F(1507, questId)); // Character already has quest %d.
                var r = api.Quest.Set(ctx, questId); // quest_add, pc_show_questinfo
                return r.Ok ? new(true, "") : Failed(r);
            }
            case QuestCommand.Erase:
            {
                if (have.Value < 0) return new(false, F(1508, questId)); // Character doesn't have quest %d.
                var r = api.Quest.Erase(ctx, questId); // quest_delete, pc_show_questinfo
                return r.Ok ? new(true, "") : Failed(r);
            }
            case QuestCommand.Complete:
            {
                // quest_add when missing, quest_update_status(Q_COMPLETE) when not complete yet
                if (have.Value < 0 && api.Quest.Set(ctx, questId) is { Ok: false } added) return Failed(added);
                if (have.Value < 2 && api.Quest.Complete(ctx, questId) is { Ok: false } done) return Failed(done);
                api.Quest.Refresh(ctx);
                return new(true, "");
            }
            default:
            {
                var hunting = api.Quest.State(ctx, questId, QuestCheckType.Hunting);
                var playtime = api.Quest.State(ctx, questId, QuestCheckType.PlayTime);
                return new(true, string.Join('\n',
                    F(1509, questId),        // Checkquest value for quest %d
                    F(1510, have.Value),     // >    HAVEQUEST : %d
                    F(1511, hunting.Value),  // >    HUNTING   : %d
                    F(1512, playtime.Value))); // >    PLAYTIME  : %d
            }
        }
    }
}
