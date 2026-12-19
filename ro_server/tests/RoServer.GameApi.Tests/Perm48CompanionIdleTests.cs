// perm48: sd->idletime_hom / sd->idletime_mer (Core/Units/PlayerIdle.cs). Expected values follow rathena (commit 1c33058),
// GPL-3.0: pc.hpp:512-513 and 1153-1154, battle.cpp:8818-8819 / 8837-8838 (off, option 0x1F), the update sites
// (clif.cpp:10569-10572, 11419-11422, ..., atcommand.cpp:12028-12031; none for the NPC answers or unit.cpp:3334) and
// script.cpp:18823-18842 (checkidlehom / checkidlemer).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed partial class Feat46Tests
{
    private static BattleConfig Bc(params (string Key, int Value)[] values) =>
        BattleConfig.FromValues(values.ToDictionary(v => v.Key, v => v.Value));

    [Fact]
    public void TheHomunculusClockMovesOnlyWithHomIdleNoShareAHomunculusAndItsOption()
    {
        var p = _w.AddPlayer("HomIdle48");
        Assert.Equal(0, PlayerIdle.HomIdleTime(p)); // never set at login (pc_authok)
        var on = Bc(("hom_idle_no_share", 60));

        PlayerIdle.Touch(p, PlayerIdle.Walk, on, 1000); // no homunculus: sd->hd is null
        Assert.Equal(0, PlayerIdle.HomIdleTime(p));
        p.Homun = new Homunculus(910_000_001, p, new HomunculusData());
        PlayerIdle.Touch(p, PlayerIdle.Walk, Bc(), 1000); // hom_idle_no_share off (the default)
        Assert.Equal(0, PlayerIdle.HomIdleTime(p));
        PlayerIdle.Touch(p, PlayerIdle.Walk, on, 1000);
        Assert.Equal(1000, PlayerIdle.HomIdleTime(p));
        PlayerIdle.Touch(p, PlayerIdle.Chat, on, 1100); // 0x20 is not in idletime_hom_option 0x1F
        Assert.Equal(1000, PlayerIdle.HomIdleTime(p));
        PlayerIdle.Touch(p, PlayerIdle.NpcNext, Bc(("hom_idle_no_share", 60), ("idletime_hom_option", 0xFFF)), 1200); // no NPC site
        Assert.Equal(1000, PlayerIdle.HomIdleTime(p));
        PlayerIdle.Touch(p, PlayerIdle.Attack, on, 1300, companions: false); // unit.cpp:3334: sd->idletime only
        Assert.Equal(1000, PlayerIdle.HomIdleTime(p));
        Assert.Equal(1300, PlayerIdle.IdleTime(p));
        PlayerIdle.Touch(p, PlayerIdle.Chat, Bc(("hom_idle_no_share", 60), ("idletime_hom_option", PlayerIdle.Chat)), 1400);
        Assert.Equal(1400, PlayerIdle.HomIdleTime(p));
        Assert.Equal(0, PlayerIdle.MerIdleTime(p)); // no mercenary

        // pc_isidle_hom: hom_idle_no_share seconds since the clock
        Assert.False(PlayerIdle.IdleForHom(p, on, 1459));
        Assert.True(PlayerIdle.IdleForHom(p, on, 1460));
        p.Homun = null;
        Assert.False(PlayerIdle.IdleForHom(p, on, 99_999));
    }

    [Fact]
    public void CheckidlehomCountsFromTheEpochUntilTheFirstCountedAction()
    {
        var p = _w.AddPlayer("HomCheck48");
        var ctx = TestWorld.Npc(p);
        var before = _w.Api.Player.IdleSeconds(ctx, p.CharId, IdleClock.Homunculus);
        Assert.True(before.Ok);
        Assert.InRange(before.Value, PlayerIdle.Now(p) - 2, PlayerIdle.Now(p) + 2); // DIFF_TICK(last_tick, 0)
        p.Homun = new Homunculus(910_000_002, p, new HomunculusData());
        PlayerIdle.Touch(p, PlayerIdle.Walk, Bc(("hom_idle_no_share", 60)), PlayerIdle.Now(p) - 10);
        Assert.InRange(_w.Api.Player.IdleSeconds(ctx, p.CharId, IdleClock.Homunculus).Value, 10, 12);
        Assert.InRange(_w.Api.Player.IdleSeconds(ctx, p.CharId, IdleClock.Mercenary).Value, PlayerIdle.Now(p) - 2, PlayerIdle.Now(p) + 2);
        Assert.Equal(ResultCode.NotFound, _w.Api.Player.IdleSeconds(ctx, 987654, IdleClock.Mercenary).Code);
    }
}
