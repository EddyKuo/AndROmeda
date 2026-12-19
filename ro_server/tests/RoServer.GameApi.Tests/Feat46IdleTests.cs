// feat46: sd->idletime (Core/Units/PlayerIdle.cs). Expected values follow rathena (commit 1c33058), GPL-3.0:
// pc.hpp:1018-1034 (idletime_option bits), battle.cpp:8743 (default 0x7C1F: walk, skills, items, attack and the NPC
// answers; not chat, sit, emotion, drop or commands), clif.cpp:11650 (IDLE_EMOTION after the flood check),
// pc.hpp:1152 (pc_isidle_party), script.cpp:18812-18820 (checkidle).
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed partial class Feat46Tests
{
    [Fact]
    public void TheDefaultIdletimeOptionCountsWalkingButNotEmotions()
    {
        var p = _w.AddPlayer("Idle46");
        PlayerIdle.Set(p, 1000);
        PlayerIdle.Touch(p, PlayerIdle.Emotion, null, 1100); // 0x80 is not in 0x7C1F
        PlayerIdle.Touch(p, PlayerIdle.Chat, null, 1100);
        PlayerIdle.Touch(p, PlayerIdle.Sit, null, 1100);
        Assert.Equal(1000, PlayerIdle.IdleTime(p));
        PlayerIdle.Touch(p, PlayerIdle.Walk, null, 1200);
        Assert.Equal(1200, PlayerIdle.IdleTime(p));
        PlayerIdle.Touch(p, PlayerIdle.NpcNext, null, 1300);
        Assert.Equal(1300, PlayerIdle.IdleTime(p));
        Assert.Equal(50, PlayerIdle.Seconds(p, 1350));

        // idletime_option 0x80: an emotion counts
        var bc = BattleConfig.FromValues(new Dictionary<string, int> { ["idletime_option"] = PlayerIdle.Emotion });
        PlayerIdle.Touch(p, PlayerIdle.Emotion, bc, 1400);
        Assert.Equal(1400, PlayerIdle.IdleTime(p));
        PlayerIdle.Touch(p, PlayerIdle.Walk, bc, 1500);
        Assert.Equal(1400, PlayerIdle.IdleTime(p));
    }

    [Fact]
    public async Task AnEmotionPastTheFloodCheckIsCountedWithIdleEmotion()
    {
        var p = _w.AddPlayer("IdleEmo46");
        p.Skills[1] = 9; // NV_BASIC
        PlayerIdle.Set(p, 1000);
        var bc = BattleConfig.FromValues(new Dictionary<string, int> { ["idletime_option"] = PlayerIdle.Emotion, ["basic_skill_check"] = 1 });
        await Run(p, map => PlayerEmotion.Request(map, p, 1, 5000, bc, map.Random));
        Assert.Equal(5000, PlayerIdle.IdleTime(p));
        await Run(p, map => PlayerEmotion.Request(map, p, 1, 5001, bc, map.Random)); // refused by the flood check: not counted
        Assert.Equal(5000, PlayerIdle.IdleTime(p));
    }

    [Fact]
    public void CheckidleIsTheSecondsSinceTheLastCountedAction()
    {
        var p = _w.AddPlayer("IdleCheck46");
        PlayerIdle.Set(p, PlayerIdle.Now(p) - 30);
        var s = _w.Api.Player.IdleSeconds(TestWorld.Npc(p), p.CharId);
        Assert.True(s.Ok);
        Assert.InRange(s.Value, 30, 32);
        Assert.Equal(ResultCode.NotFound, _w.Api.Player.IdleSeconds(TestWorld.Npc(p), 987654).Code);
    }

    [Fact]
    public void IdleNoShareCountsChatRoomsShopsAndIdleTime()
    {
        var p = _w.AddPlayer("IdleParty46");
        PlayerIdle.Set(p, 1000);
        var off = BattleConfig.FromValues(new Dictionary<string, int>());
        Assert.False(PlayerIdle.IdleForParty(p, off, 99_999)); // idle_no_share: no
        var on = BattleConfig.FromValues(new Dictionary<string, int> { ["idle_no_share"] = 60 });
        Assert.False(PlayerIdle.IdleForParty(p, on, 1059));
        Assert.True(PlayerIdle.IdleForParty(p, on, 1060)); // DIFF_TICK(last_tick, idletime) >= idle_no_share
        PlayerIdle.Set(p, 1060);
        VendingState.Of(p).Open = true; // sd->state.vending
        Assert.True(PlayerIdle.IdleForParty(p, on, 1061));
        VendingState.Of(p).Open = false;
        Assert.False(PlayerIdle.IdleForParty(p, on, 1061));
    }
}
