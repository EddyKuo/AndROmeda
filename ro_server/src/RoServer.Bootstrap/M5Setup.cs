// Connects the smaller M5 systems (achievements, cash shop, bank, clans, marriage) to the server:
//  - achievement conditions and reward scripts run through the script layer (AchievementScriptRunner);
//  - level progress comes from Game API events: Player.BaseLevelUp -> AG_GOAL_LEVEL and AG_GOAL_STATUS
//    (pc.cpp:8300-8301), Player.JobLevelUp -> AG_GOAL_LEVEL (pc.cpp:8354); kills (AG_BATTLE) are counted by
//    Core/Battle/Combat.cs for the killer, the other groups by the Core call sites in Core/Achievements/AchievementHooks.cs;
//  - login: clan_member_joined (pc_reg_received, pc.cpp:2450-2451); logout: clan_member_left
//    (map_quit, map.cpp:2260);
//  - clans are read from the database once (inter_clan_fromsql -> clan_load_clandata).
// Events are raised on the player's map queue, so the handlers change the player there.
using RoServer.Core.Achievements;
using RoServer.Core.Api;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Scripting;
using CoreParams = RoServer.Core.Status.PlayerParams;

namespace RoServer.Bootstrap;

public sealed class M5Setup : IDisposable
{
    private readonly List<IDisposable> _subscriptions = [];

    private M5Setup() { }

    /// <summary>SP_ACHIEVEMENT_LEVEL (map.hpp e_params), read by achievement conditions (AchievementLevel).</summary>
    public const int SpAchievementLevel = 135;

    public static M5Setup Connect(GameWorld world, GameApiFacade api, AchievementScriptRunner? scripts)
    {
        var setup = new M5Setup();
        var ach = world.Achievements;
        if (scripts is not null) ach.Scripts = new ScriptBridge(scripts, world.Data);
        var bus = api.Bus;
        void On<T>(Action<T> handler) where T : GameEvent => setup._subscriptions.Add(bus.Subscribe(handler));

        On<PlayerLogin>(e =>
        {
            if (world.OnlineByChar(e.CharId) is not { } p) return;
            // ach.OnLoaded runs before CZ_NOTIFY_ACTORINIT now, where rathena's intif_parse_achievements lands
            // (Host/Network/MapServer.cs OnEnter).
            if (p.Character.ClanId is > 0) world.Clans.MemberJoined(p);
        });
        On<PlayerLogout>(e =>
        {
            if (world.OnlineByChar(e.CharId) is { } p) world.Clans.MemberLeft(p);
        });
        // AG_BATTLE is counted by Battle/Combat.cs (mob_dead's killer, not the loot-priority player of PlayerKilledMonster)
        On<PlayerBaseLevelUp>(e =>
        {
            if (world.OnlineByChar(e.CharId) is not { } p) return;
            ach.UpdateObjective(p, AchievementGroup.GoalLevel, e.BaseLevel);
            ach.UpdateObjective(p, AchievementGroup.GoalStatus, e.BaseLevel, p.Character.Class);
        });
        On<PlayerJobLevelUp>(e =>
        {
            if (world.OnlineByChar(e.CharId) is { } p) ach.UpdateObjective(p, AchievementGroup.GoalLevel, e.JobLevel);
        });
        return setup;
    }

    public void Dispose()
    {
        foreach (var s in _subscriptions) s.Dispose();
        _subscriptions.Clear();
    }

    /// <summary>pc_readparam for achievement scripts: the Core parameters plus SP_ACHIEVEMENT_LEVEL.</summary>
    public static long ReadParam(Player p, GameData data, int type) =>
        type == SpAchievementLevel ? AchievementLog.Of(p).Level : CoreParams.Read(p, data.Jobs, type);

    private sealed class ScriptBridge(AchievementScriptRunner runner, GameData data) : IAchievementScripts
    {
        public bool Condition(Player p, string script, IReadOnlyList<int> args) =>
            runner.Condition(p.CharId, script, args, type => ReadParam(p, data, type));

        public void Reward(Player p, string script) => runner.Reward(p.CharId, script, type => ReadParam(p, data, type));
    }
}
