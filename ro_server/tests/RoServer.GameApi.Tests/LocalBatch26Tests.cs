// Game API 0.39 (local batch 26): Player.AdjustAllTraits (@trait_all), Player.CloneStats (@clonestat),
// Monster.ShowOnMinimap (@showmobs), Movement.WarpPlayer (pc_setpos for @go / @load / @recall), PlayerInfo.GroupLevel /
// GroupName / Invisible, and the disable_pvm / disable_pvp check of battle_check_target (rathena commit 1c33058).
using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class LocalBatch26Tests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    private static readonly CallContext System = new(Caller.System);

    /// <summary>e_pc_permission (pc_groups.hpp): bypass_stat_onclone, bypass_max_stat, disable_pvm, disable_pvp.</summary>
    private const int PermBypassStatOnClone = 25, PermBypassMaxStat = 26, PermDisablePvm = 18, PermDisablePvp = 19;

    private Player Live(string name, int job = 0, int group = 0, int x = 156, int y = 191)
    {
        var p = _w.AddPlayer(name, "prontera", x, y, group);
        var m = _w.World.Map("prontera")!;
        OnMap.Run(m, () =>
        {
            p.Character.Class = (short)job;
            StatusNotify.Recalc(p, _w.World.Data);
            p.Character.Hp = p.Character.MaxHp;
            return 0;
        });
        return p;
    }

    [Fact]
    public void AllTraitsNeedsAFourthClassAndStaysWithinZeroAndTheMaximum()
    {
        // ACMD_FUNC(trait_all) (atcommand.cpp:3090-3157)
        var novice = Live("Trait0");
        Assert.Equal(ResultCode.NotFound, _w.Api.Player.AdjustAllTraits(TestWorld.Npc(novice), 0).Code); // msg 797
        var p = Live("Trait1", job: 4252); // JOB_DRAGON_KNIGHT
        var ctx = TestWorld.Npc(p);
        var max = _w.World.Data.Jobs.MaxParameter(_w.World.Data.Jobs.Get(4252)!, Core.Data.Param.Pow, _w.World.Data.Battle);
        Assert.True(max > 5);
        Assert.Equal(6, _w.Api.Player.AdjustAllTraits(ctx, 0).Value); // no value: the maximum
        Assert.Equal((max, max), (p.Character.Pow, p.Character.Crt));
        Assert.Equal(ResultCode.Unavailable, _w.Api.Player.AdjustAllTraits(ctx, 1).Code); // msg 178
        Assert.Equal(6, _w.Api.Player.AdjustAllTraits(ctx, -5).Value);
        Assert.Equal(max - 5, p.Character.Wis);
        Assert.Equal(6, _w.Api.Player.AdjustAllTraits(ctx, -1000).Value); // down to 0, not 1
        Assert.Equal(0, p.Character.Sta);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Player.AdjustAllTraits(ctx, -1).Code); // msg 177
        // bypass_max_stat lifts the maximum for a given value only
        Assert.True(_w.Api.Player.SetPermission(System, p.CharId, PermBypassMaxStat, true).Ok);
        Assert.Equal(6, _w.Api.Player.AdjustAllTraits(ctx, max + 3).Value);
        Assert.Equal(max + 3, p.Character.Spl);
        Assert.Contains(((FakeClient)p.Client).Sent, x => x is ZcStatusChange { StatusId: 247 }); // SP_UPOW
    }

    [Fact]
    public void CloneStatsCopiesWithinTheMaximumAndListsWhatWasCut()
    {
        // ACMD_FUNC(clonestat) (atcommand.cpp:10929-11026)
        var src = Live("CloneSrc");
        Assert.True(_w.Api.Player.SetPermission(System, src.CharId, PermBypassMaxStat, true).Ok);
        Assert.Equal(6, _w.Api.Player.AdjustAllStats(TestWorld.Npc(src), 150).Value); // 151 each, over the novice maximum
        var me = Live("CloneMe");
        var ctx = TestWorld.Npc(me);
        Assert.True(_w.Api.Player.SetPermission(System, me.CharId, PermBypassStatOnClone, false).Ok);
        var max = StatPoints.MaxParameter(me, _w.World.Data, Core.World.Sp.Str);
        var cut = _w.Api.Player.CloneStats(ctx, src.CharId).Value!;
        Assert.Equal(["str", "agi", "vit", "int_", "dex", "luk"], cut.Select(c => c.Stat));
        Assert.All(cut, c => Assert.Equal((151, max), (c.Value, c.Limit)));
        Assert.Equal((max, max), (me.Character.Str, me.Character.Luk));
        // with bypass_stat_onclone the values are copied whole; pc_resetstate gave the stat points back first
        Assert.True(_w.Api.Player.SetPermission(System, me.CharId, PermBypassStatOnClone, true).Ok);
        Assert.Empty(_w.Api.Player.CloneStats(ctx, src.CharId).Value!);
        Assert.Equal(151, me.Character.Dex);
        Assert.Equal((int)_w.World.Data.StatPoints.TablePoint(me.Character.BaseLevel), me.Character.StatusPoint);
        Assert.Equal(ResultCode.NotFound, _w.Api.Player.CloneStats(ctx, 999_999).Code);
    }

    [Fact]
    public void ShowOnMinimapMarksTheFreeMonstersOfThatId()
    {
        // ACMD_FUNC(showmobs) (atcommand.cpp:8270-8293): clif_viewpoint(*sd, 1, 0, x, y, ++number, 0xFFFFFF)
        var p = Live("Show1");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(2, _w.Api.Monster.Spawn(ctx, new MonsterSpawn("prontera", 150, 150, "1002", 2)).Value!.Count);
        Assert.Single(_w.Api.Monster.Spawn(ctx, new MonsterSpawn("prontera", 150, 150, "1113")).Value!); // DROPS
        var client = (FakeClient)p.Client;
        lock (client.Sent) client.Sent.Clear();
        Assert.Equal(2, _w.Api.Monster.ShowOnMinimap(ctx, 1002).Value);
        var marks = client.Sent.OfType<ZcCompass>().ToList();
        Assert.Equal([1, 2], marks.Select(m => (int)m.MarkId));
        Assert.All(marks, m => Assert.Equal((1u, 0u, 0xFFFFFFu), (m.NpcId, m.Type, m.Color)));
        Assert.Equal(ResultCode.NoSubject, _w.Api.Monster.ShowOnMinimap(System, 1002).Code);
    }

    [Fact]
    public void PlayerInfoCarriesTheGroupLevelNameAndHide()
    {
        var gm = Live("Group10", group: 10);
        var info = _w.Api.Player.Get(System, gm.CharId).Value!;
        Assert.Equal((10, 2, "Law Enforcement", false), (info.GmLevel, info.GroupLevel, info.GroupName, info.Invisible));
        Assert.True(_w.Api.Admin.Hide(new CallContext(Caller.System, gm.CharId)).Value);
        Assert.True(_w.Api.Player.Get(System, gm.CharId).Value!.Invisible);
    }

    [Fact]
    public async Task WarpPlayerMovesAnyOnlineCharacter()
    {
        var gm = Live("WarpGm");
        var p = Live("WarpMe", x: 150, y: 150);
        var ctx = new CallContext(Caller.Gm(gm.AccountId, 99), gm.CharId);
        Assert.Equal(0, (await _w.Api.Movement.WarpPlayer(ctx, p.CharId, new MapPosition("prontera", 156, 191), 2)).Value); // SETPOS_OK
        Assert.Equal(new MapPosition("prontera", 156, 191), _w.Api.Player.Get(System, p.CharId).Value!.Position);
        Assert.Equal(1, (await _w.Api.Movement.WarpPlayer(ctx, p.CharId, new MapPosition("nowhere", 1, 1), 2)).Value); // SETPOS_MAPINDEX
        Assert.Equal(ResultCode.NotFound, (await _w.Api.Movement.WarpPlayer(ctx, 999_999, new MapPosition("prontera", 1, 1), 2)).Code);
        Assert.Equal(ResultCode.NotPermitted,
            (await _w.Api.Movement.WarpPlayer(new CallContext(Caller.McpTool(McpLevel.Observe)), p.CharId, new MapPosition("prontera", 156, 191), 3)).Code);
    }

    [Fact]
    public void DisablePvmAndDisablePvpMakeTargetsInvalid()
    {
        // battle_check_target (battle.cpp:7894-7908): the master of the source is a player with the permission
        var p = Live("Pvm1");
        var other = Live("Pvm2");
        var map = _w.World.Map("prontera")!;
        var mobId = _w.Api.Monster.Spawn(TestWorld.Npc(p), new MonsterSpawn("prontera", 155, 191, "1002")).Value![0];
        var mob = OnMap.Run(map, () => map.Find(mobId)!);
        OnMap.Run(map, () => other.Killable = true); // @killable: anyone may attack it
        Assert.True(OnMap.Run(map, () => Combat.IsEnemy(p, mob)));
        Assert.True(OnMap.Run(map, () => Combat.IsEnemy(p, other)));
        Assert.True(_w.Api.Player.SetPermission(System, p.CharId, PermDisablePvm, true).Ok);
        Assert.False(OnMap.Run(map, () => Combat.IsEnemy(p, mob)));
        Assert.False(OnMap.Run(map, () => SkillAttack.CheckTarget(p, mob, SkillFlag.BctAll))); // 0 for every flag
        Assert.True(OnMap.Run(map, () => Combat.IsEnemy(p, other)));
        Assert.True(_w.Api.Player.SetPermission(System, p.CharId, PermDisablePvp, true).Ok);
        Assert.False(OnMap.Run(map, () => Combat.IsEnemy(p, other)));
        Assert.True(OnMap.Run(map, () => Combat.IsEnemy(mob, p))); // the monster is not a player's: it still attacks
    }
}
