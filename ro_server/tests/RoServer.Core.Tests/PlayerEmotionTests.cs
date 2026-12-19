// clif_parse_Emotion (rathena src/map/clif.cpp:11624-11668, commit 1c33058): Core/Units/PlayerEmotion.cs.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class PlayerEmotionTests
{
    private const byte FailLevel = 0; // USESKILL_FAIL_LEVEL

    private static (MapInstance Map, Player P, FakeClient C, FakeClient Other) Setup(int nvBasic = 9)
    {
        var map = new MapInstance(TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()), new ManualClock(10_000));
        var c = new FakeClient();
        var p = new Player(c, 2100000, 0, new CharacterRow { CharId = 2100000, AccountId = 2100000, Name = "emo", LastMap = "test", LastX = 10, LastY = 10 });
        var o = new FakeClient();
        var other = new Player(o, 2100001, 0, new CharacterRow { CharId = 2100001, AccountId = 2100001, Name = "see", LastMap = "test", LastX = 12, LastY = 12 });
        if (nvBasic > 0) p.Skills[1] = nvBasic; // NV_BASIC
        map.Actor.Post(() => { map.Add(p); map.Add(other); });
        map.Actor.Pump();
        c.Clear();
        o.Clear();
        return (map, p, c, o);
    }

    private static BattleConfig Bc(params (string Key, int Value)[] values) => BattleConfig.FromValues(values.ToDictionary(v => v.Key, v => v.Value));

    private static void Request(MapInstance map, Player p, int emotion, long now, BattleConfig bc, IRandom? rnd = null)
    {
        map.Actor.Post(() => PlayerEmotion.Request(map, p, emotion, now, bc, rnd ?? new SeededRandom(1)));
        map.Actor.Pump();
    }

    private static void AssertFailed(FakeClient c) =>
        Assert.Single(c.Of<ZcAckTouseskill>(), f => f is { SkillId: 1, Btype: 1, Flag: 0, Cause: FailLevel });

    [Fact]
    public void AnEmotionGoesToTheArea()
    {
        var (map, p, c, o) = Setup();
        Request(map, p, 5, 1000, Bc());
        Assert.Single(o.Of<ZcEmotion>(), e => e.Gid == p.Id && e.Type == 5);
        Assert.Single(c.Of<ZcEmotion>());
        Assert.Empty(c.Of<ZcAckTouseskill>());
    }

    [Fact]
    public void BasicSkillLevelTwoIsNeededWhenBasicSkillCheckIsOn()
    {
        var (map, p, c, o) = Setup(nvBasic: 1);
        Request(map, p, 5, 1000, Bc()); // basic_skill_check defaults to 1 (battle.cpp:8348)
        AssertFailed(c);
        Assert.Empty(o.Of<ZcEmotion>());

        c.Clear();
        Request(map, p, 5, 1000, Bc(("basic_skill_check", 0)));
        Assert.Single(o.Of<ZcEmotion>()); // the refused one did not set emotionlasttime

        var (map2, p2, c2, o2) = Setup(nvBasic: 0);
        p2.Skills[5018] = 1; // SU_BASIC_SKILL
        Request(map2, p2, 5, 1000, Bc());
        Assert.Single(o2.Of<ZcEmotion>());
        Assert.Empty(c2.Of<ZcAckTouseskill>());
    }

    [Fact]
    public void TheMuteEmoteAndUnknownEmotionsAreRefused()
    {
        var (map, p, c, o) = Setup();
        Request(map, p, PlayerEmotion.EtChatProhibit, 1000, Bc());
        AssertFailed(c);
        c.Clear();
        Request(map, p, PlayerEmotion.EtMax, 1000, Bc()); // p->emotion_type >= ET_MAX: no answer at all
        Assert.Empty(c.Sent);
        Request(map, p, PlayerEmotion.EtMax - 1, 1000, Bc()); // neither set emotionlasttime
        Assert.Single(o.Of<ZcEmotion>(), e => e.Type == PlayerEmotion.EtMax - 1);
    }

    [Fact]
    public void NotMoreThanOnePerSecondAndARefusalCounts()
    {
        var (map, p, c, o) = Setup();
        Request(map, p, 1, 1000, Bc());
        Request(map, p, 2, 1001, Bc()); // emotionlasttime + 1 >= now
        AssertFailed(c);
        Request(map, p, 3, 1002, Bc()); // 1001 + 1 >= 1002: still refused, the refusal moved emotionlasttime
        Assert.Equal(2, c.Of<ZcAckTouseskill>().Count());
        Request(map, p, 4, 1004, Bc());
        Assert.Equal([1, 4], o.Of<ZcEmotion>().Select(e => (int)e.Type));
    }

    [Fact]
    public void PcBlockEmotionIsCheckedAfterTheFloodCheck()
    {
        var (map, p, c, o) = Setup();
        ScriptUnits.SetBlock(p, ScriptUnits.PcBlockEmotion, true);
        Request(map, p, 1, 1000, Bc());
        AssertFailed(c);
        ScriptUnits.SetBlock(p, ScriptUnits.PcBlockEmotion, false);
        Request(map, p, 1, 1001, Bc()); // the blocked one set emotionlasttime
        Assert.Equal(2, c.Of<ZcAckTouseskill>().Count());
        Assert.Empty(o.Of<ZcEmotion>());
    }

    private sealed class FixedRandom(int value) : IRandom
    {
        public int Next(int maxExclusive) => value;
        public int Between(int min, int max) => min + value;
    }

    [Fact]
    public void DiceAreRerolledOnlyWithClientReshuffleDice()
    {
        var (map, p, _, o) = Setup();
        Request(map, p, PlayerEmotion.EtDice1, 1000, Bc(), new FixedRandom(4));
        Request(map, p, PlayerEmotion.EtDice1, 1002, Bc(("client_reshuffle_dice", 1)), new FixedRandom(4)); // rnd()%6+ET_DICE1
        Request(map, p, 5, 1004, Bc(("client_reshuffle_dice", 1)), new FixedRandom(4)); // not a die
        Assert.Equal([PlayerEmotion.EtDice1, PlayerEmotion.EtDice1 + 4, 5], o.Of<ZcEmotion>().Select(e => (int)e.Type));
    }
}
