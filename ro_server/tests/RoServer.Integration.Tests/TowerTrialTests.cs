// The trial of the Endless Tower (data/import/npc/tower_trial_tw.txt and db/instance_db.yml 9001): ro_server's own, not in
// twRO or rAthena: 227-csharp-server-prd.md 「刻意不同」. Rules: docs/5-research/53-server/539-tower-trial.md.
using System.Text;
using System.Text.Json;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;
using static RoServer.Integration.Tests.TestClient;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection2.Name)]
public sealed class TowerTrialTests(ServerFixture f)
{
    private const string Name = "無限之塔試煉", Tick = "tw_tower_run::OnTick";
    private const int Boons = 22, Schools = 5;
    private static readonly JsonSerializerOptions Fields = new() { IncludeFields = true };

    private static string Utf8(string bytes) => Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(bytes));
    private static byte[] UpToNul(byte[] b) => Array.IndexOf(b, (byte)0) is var i and >= 0 ? b[..i] : b;

    private RoServer.Scripting.Runtime.ScriptVariables Vars => f.Server.ScriptVars.Vars;
    private long Var(Player p, string name, uint index = 0) => Vars.GetNum(p.CharId, name, index);

    /// <summary>The last talk warped the player.</summary>
    private bool _moved;

    /// <summary>The login name of the last visitor.</summary>
    private string _user = "";

    /// <summary>A character of level 99 beside the entry NPC, or on another map.</summary>
    private async Task<(TestClient C, Player P)> VisitorAsync(int level = 99)
    {
        var user = _user = await f.NewAccountWithCharAsync("prt_fild08", 160, 370);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var p = f.Server.World.OnlineByChar((int)c.CharList!.Characters[0].Gid)!;
        await TestWait.Until(() => p.OnMap && p.Map is not null);
        p.Character.BaseLevel = (short)level;
        await p.Map!.Actor.Ask(() => p.Skills[1] = 9); // NV_BASIC 9: parties
        await c.Map!.DrainAsync(0.3);
        return (c, p);
    }

    private Npc Entry() => Assert.Single(f.Server.World.Npcs.All, n => Utf8(n.ExName) == "試煉使者#tw");

    /// <summary>Talks to the NPC to the end: answers each menu with the next choice (a text its option contains); the lines it said.</summary>
    private async Task<(string Said, List<string[]> Menus)> TalkAsync(TestClient c, Player p, Npc npc, params string[] choices)
    {
        var said = new StringBuilder();
        var menus = new List<string[]>();
        var next = 0;
        _moved = false;
        Assert.DoesNotContain(await c.Map!.DrainAsync(0.1), b => BitConverter.ToUInt16(b, 0) is ZcCloseDialog.PacketId or ZcSayDialog.PacketId); // the timer is silent
        await c.Map.SendAsync(new CzContactnpc { NpcId = (uint)npc.Id, Type = 1 });
        while (true)
        {
            var b = await c.Map.NextAsync(TimeSpan.FromSeconds(5)) ?? throw new TimeoutException($"the talk stopped after: {said}");
            switch (BitConverter.ToUInt16(b, 0))
            {
                case ZcSayDialog.PacketId:
                    said.AppendLine(Encoding.UTF8.GetString(UpToNul(ZcSayDialog.Decode(b).Message)));
                    break;
                case ZcWaitDialog.PacketId:
                    await c.Map.SendAsync(new CzReqNextScript { NpcId = (uint)npc.Id });
                    break;
                case ZcMenuList.PacketId:
                    var options = Encoding.UTF8.GetString(UpToNul(ZcMenuList.Decode(b).Menu)).Split(':', StringSplitOptions.RemoveEmptyEntries);
                    menus.Add(options);
                    Assert.True(next < choices.Length, $"no answer left for: {string.Join(" | ", options)}");
                    var i = Array.FindIndex(options, o => o.Contains(choices[next], StringComparison.Ordinal));
                    Assert.True(i >= 0, $"no option with {choices[next]}: {string.Join(" | ", options)}");
                    next++;
                    await c.Map.SendAsync(new CzChooseMenu { NpcId = (uint)npc.Id, Choice = (byte)(i + 1) });
                    break;
                case ZcCloseDialog.PacketId:
                    await c.Map.SendAsync(new CzCloseDialog { NpcId = (uint)npc.Id });
                    await TestWait.Until(() => !f.Server.Npcs!.Runtime.IsBusy(p.CharId));
                    return (said.ToString(), menus);
                case ZcNpcackMapmove.PacketId:
                    await c.Map.SendAsync(new CzNotifyActorinit()); // the new map is loaded; the talk goes on to its close
                    _moved = true;
                    break;
            }
        }
    }

    private async Task<int> EnterAloneAsync(TestClient c, Player p, string choice = "單人挑戰")
    {
        await TalkAsync(c, p, Entry(), choice);
        if (!_moved) // the warp came after the end of the talk
        {
            await c.Map!.ExpectAsync(ZcNpcackMapmove.PacketId);
            await c.Map.SendAsync(new CzNotifyActorinit());
        }
        await TestWait.Until(() => p.OnMap && p.Map is { } m && m.Name != "prt_fild08");
        await c.Map!.DrainAsync(0.3);
        return (int)Var(p, "@tw_iid");
    }

    /// <summary>The goddess statues of a dungeon that can be seen, by floor.</summary>
    private Dictionary<int, Npc> Statues(int instance) =>
        f.Server.World.Npcs.All.Where(n => f.Server.World.Instances.OfNpc(n.Id) == instance && Utf8(n.DisplayName).StartsWith("女神像#twt", StringComparison.Ordinal) && !Hidden(n))
            .ToDictionary(n => int.Parse(Utf8(n.DisplayName)["女神像#twt".Length..]));

    private static bool Hidden(Npc n) => (n.Option & 0x42) != 0; // OPTION_HIDE, OPTION_INVISIBLE (disablenpc)

    private async Task GoToAsync(TestClient c, Player p, string map, int x, int y)
    {
        Assert.Equal(ResultCode.Ok, (await f.Server.Api.Movement.Warp(new CallContext(Caller.System, p.CharId), new MapPosition(map, x, y))).Code);
        await c.Map!.SendAsync(new CzNotifyActorinit());
        await TestWait.Until(() => p.OnMap && p.Map?.Name == map);
        await c.Map.DrainAsync(0.2);
    }

    private static string Status(Player p) => JsonSerializer.Serialize(p.Status, Fields);

    /// <summary>The dungeon has a statue where each reward floor lets in, the original tower shows none.</summary>
    [Fact]
    public async Task TheStatuesStandOnlyInTheTrial()
    {
        var (c, p) = await VisitorAsync();
        await using var _ = c;
        var trial = await EnterAloneAsync(c, p);
        Assert.Equal(Name, Utf8(f.Server.Api.Instance.LiveInfo(new CallContext(Caller.System), trial).Value!.Name));
        await TestWait.Until(() => Statues(trial).Count >= 46);
        var statues = Statues(trial);
        Assert.Equal(Enumerable.Range(1, 98).Where(n => n == 1 || (n - 1) % 3 == 0 || (n - 1) % 5 == 0), statues.Keys.Order());
        Assert.All(statues.Values, n => Assert.True(n.Map!.Cells.Walkable(n.X, n.Y), $"{Utf8(n.DisplayName)} {n.X},{n.Y}"));
        foreach (var npc in f.Server.World.Npcs.All.Where(n => Utf8(n.ExName).StartsWith("試煉使者#", StringComparison.Ordinal)))
            Assert.True(f.Server.World.Map(npc.Spawn.Map)!.Cells.Walkable(npc.X, npc.Y), $"{npc.Spawn.Map} {npc.X},{npc.Y}");

        var (c2, p2) = await VisitorAsync();
        await using var __ = c2;
        var original = f.Server.Api.Instance.Create(new CallContext(Caller.System, p2.CharId), "Endless Tower", InstanceMode.Char, 0).Value;
        await c2.Map!.DrainAsync(0.5);
        Assert.Contains(f.Server.World.Npcs.All, n => f.Server.World.Instances.OfNpc(n.Id) == original);
        await TestWait.Until(() => Statues(original).Count == 0); // each hides itself in its OnInstanceInit
    }

    /// <summary>Three different boons, the choice kept when the talk is closed, one for each floor; it works at once and only in the tower.</summary>
    [Fact]
    public async Task AChosenBoonWorksInTheTowerOnly()
    {
        var (c, p) = await VisitorAsync();
        await using var _ = c;
        var trial = await EnterAloneAsync(c, p);
        var statue = Statues(trial)[1];
        await GoToAsync(c, p, statue.Map!.Name, statue.X, statue.Y - 2);
        var plain = Status(p);

        var (_, first) = await TalkAsync(c, p, statue, "等一下");
        Assert.Equal(3, first[0].Take(3).Distinct().Count());
        Assert.Equal(6, first[0].Length);
        var (_, again) = await TalkAsync(c, p, statue, "重抽（剩 3 次）", "看我現在的強化", "等一下");
        Assert.Equal(first[0][..3], again[0][..3]);
        Assert.StartsWith("重抽（剩 2 次）", again[1][3]);
        Assert.Equal(again[1], again[2]);
        Assert.Equal(plain, Status(p));

        Offer(p, trial, 1, 13, 17, 22); // 巨人之心, 戰意, 玻璃大砲
        var hp = p.Status.MaxHp;
        var (said, _) = await TalkAsync(c, p, statue, "巨人之心 Lv 1");
        Assert.Contains("HP 上限 +8%", said);
        await TestWait.Until(() => p.Status.MaxHp > hp);
        Assert.InRange(p.Status.MaxHp, hp * 107 / 100, hp * 109 / 100);
        var (done, menus) = await TalkAsync(c, p, statue);
        Assert.Contains("已經得到", done);
        Assert.Contains("巨人之心 Lv 1", done);
        Assert.Empty(menus);

        // out of the tower: gone within a few seconds; back in: there again, and the statue remembers
        await GoToAsync(c, p, "prt_fild08", 160, 370);
        await TestWait.Until(() => p.Status.MaxHp == hp, TimeSpan.FromSeconds(12));
        Assert.Equal(trial, await EnterAloneAsync(c, p, "回到我的試煉"));
        await TestWait.Until(() => p.Status.MaxHp > hp);
        Assert.Equal(1, Var(p, "TW_TOWER_RUNS")); // coming back is not another run
        await TestWait.Until(() => Var(p, "TW_TOWER_BEST") == 1, TimeSpan.FromSeconds(12));
    }

    /// <summary>Every boon at every level and every echo changes the status of the player, and says what it does.</summary>
    [Fact]
    public async Task EveryBoonAndEchoDoesSomething()
    {
        var (c, p) = await VisitorAsync();
        await using var _ = c;
        var trial = await EnterAloneAsync(c, p);
        var statue = Statues(trial)[1];
        await GoToAsync(c, p, statue.Map!.Name, statue.X, statue.Y - 2);
        var echoes = 0;
        for (var b = 1; b <= Boons; b++)
        {
            var max = (int)Vars.Server.GetNum(Vars.Uid("$@tw_bm", (uint)b));
            Assert.InRange(max, 1, 3);
            for (var lv = 1; lv <= max; lv++)
            {
                Offer(p, trial, 1, b, 0, 0);
                var before = Status(p);
                var (said, menus) = await TalkAsync(c, p, statue, $" Lv {lv}");
                Assert.True(menus[0].Length is 3 or 4, string.Join(" | ", menus[0])); // the boon, 重抽, 看我現在的強化, 等一下再選
                Assert.Equal(lv, Var(p, "@tw_b", (uint)b));
                Assert.True(before != Status(p), $"boon {b} Lv {lv} changes nothing: {said}");
                if (said.Contains("共鳴")) echoes++;
            }
        }
        Assert.Equal(2 * Schools, echoes);
        Assert.Equal(Boons + Schools, BonusScripts.Entries(p).Count(e => e.Script.Contains("@tw_on"))); // the others: scripts of rAthena
        // the skills they cast, at the top level: 冰箭術, 暴風雪, 火箭術, 火球術, 隕石術, 雷擊術, 連鎖電擊; when hit 霜凍之術, 霸邪之陣
        (int, int)[] Casts(int type) => [.. p.Status.Bonus.Deferred.Where(d => d.Type == type).Select(d => (d.Values[0], d.Values[1])).Order()];
        Assert.Equal([(14, 9), (17, 9), (19, 9), (20, 9), (83, 6), (89, 6), (2214, 5)], Casts(1060)); // SP_AUTOSPELL
        Assert.Equal([(73, 9), (88, 9)], Casts(2017)); // SP_AUTOSPELL_WHENHIT
        // all at the top: the statue heals
        Vars.Server.SetNum(Vars.Uid($"$@tw_pk_{trial}_{p.CharId}", 1), 0);
        Vars.Server.SetNum(Vars.Uid($"$@tw_rf_{trial}_{p.CharId}"), 0);
        Assert.Contains("全部滿級", (await TalkAsync(c, p, statue)).Said);
    }

    /// <summary>Three runs a day, not below level 50; giving a run up ends its dungeon.</summary>
    [Fact]
    public async Task TheEntryKeepsItsRules()
    {
        var (low, lowPlayer) = await VisitorAsync(49);
        await using var _ = low;
        Assert.Contains("基本等級 50", (await TalkAsync(low, lowPlayer, Entry())).Said);

        var (c, p) = await VisitorAsync();
        await using var __ = c;
        for (var run = 1; run <= 3; run++)
        {
            var trial = await EnterAloneAsync(c, p);
            Assert.Equal(run, Var(p, "TW_TOWER_RUNS"));
            await GoToAsync(c, p, "prt_fild08", 160, 370);
            await TalkAsync(c, p, Entry(), "放棄單人試煉", "放棄");
            await TestWait.Until(() => f.Server.World.Instances.Get(trial) is null);
        }
        Assert.Contains("明天再來", (await TalkAsync(c, p, Entry(), "單人挑戰")).Said);
    }

    /// <summary>
    /// rAthena's floor controllers run in the trial too: monsters on the first floor, the gate opens when they are dead, and
    /// the second floor is the new record. A lost connection keeps the boons.
    /// </summary>
    [Fact]
    public async Task TheFloorsOpenAndALostConnectionKeepsTheBoons()
    {
        var (c, p) = await VisitorAsync();
        var trial = await EnterAloneAsync(c, p);
        var map = p.Map!;
        var gate = Assert.Single(f.Server.World.Npcs.All, n => f.Server.World.Instances.OfNpc(n.Id) == trial && n.DisplayName == "1FGate102tower");
        await TestWait.Until(() => Hidden(gate)); // its OnInstanceInit runs on the NPC event actor
        Task<int> Alive() => map.Actor.Ask(() => map.Units.OfType<Mob>().Count(m => !m.IsDead));
        Assert.InRange(await Alive(), 36, 60); // F_Tower_Monster 1: 15 + 5 + 5 + 5 + 1 + 5, and Mastering's own
        var kill = await f.Server.Gm.RunAsync(Caller.Gm(1, 99), 0, $"@killmonster {map.Name}");
        Assert.True(kill.Ok, kill.Message);
        await TestWait.Until(() => !Hidden(gate), TimeSpan.FromSeconds(12)); // OnTimer5000
        await TestWait.Until(async () => await Alive() >= 31); // the gate's OnEnable: enablenpc first, then F_Tower_Monster
        Assert.InRange(await Alive(), 31, 60); // F_Tower_Monster 2: 20 + 1 + 10

        var statue = Statues(trial)[1];
        Offer(p, trial, 1, 13, 0, 0);
        await TalkAsync(c, p, statue, "巨人之心");
        var hp = p.Status.MaxHp;
        await GoToAsync(c, p, map.Name, 136, 354); // where F_Tower_Warp lets in
        await TestWait.Until(() => Var(p, "TW_TOWER_BEST") == 2, TimeSpan.FromSeconds(12));

        var (user, id) = (_user, p.CharId);
        await c.DisposeAsync();
        await TestWait.Until(() => f.Server.World.OnlineByChar(id) is null);
        var back = new TestClient(f);
        await using var _ = back;
        await back.EnterMapAsync(user);
        await TestWait.Until(() => f.Server.World.OnlineByChar(id) is { OnMap: true });
        var again = f.Server.World.OnlineByChar(id)!;
        Assert.Equal(map, again.Map);
        await TestWait.Until(() => again.Status.MaxHp == hp);
        Assert.Equal(1, Var(again, "@tw_b", 13));
    }

    /// <summary>The leader opens the party's trial, a member goes in after; each has boons of their own.</summary>
    [Fact]
    public async Task APartyGoesInTogetherWithBoonsOfTheirOwn()
    {
        var (c1, leader) = await VisitorAsync();
        await using var _ = c1;
        var (c2, member) = await VisitorAsync();
        await using var __ = c2;
        await JoinPartyAsync(c1, leader, c2, member);

        Assert.Contains("要由隊長開啟", (await TalkAsync(c2, member, Entry(), "隊伍挑戰")).Said);
        var trial = await EnterAloneAsync(c1, leader, "隊伍挑戰");
        Assert.Equal(trial, await EnterAloneAsync(c2, member, "進入隊伍的試煉"));
        Assert.Equal(leader.Map, member.Map);

        var statue = Statues(trial)[1];
        await GoToAsync(c1, leader, statue.Map!.Name, statue.X, statue.Y - 2);
        await GoToAsync(c2, member, statue.Map!.Name, statue.X, statue.Y - 2);
        Offer(leader, trial, 1, 13, 0, 0);
        Offer(member, trial, 1, 11, 0, 0);
        await TalkAsync(c1, leader, statue, "巨人之心");
        await TalkAsync(c2, member, statue, "順風");
        Assert.Equal((1L, 0L), (Var(leader, "@tw_b", 13), Var(leader, "@tw_b", 11)));
        Assert.Equal((0L, 1L), (Var(member, "@tw_b", 13), Var(member, "@tw_b", 11)));
        Assert.Equal((1L, 1L), (Var(leader, "TW_TOWER_RUNS"), Var(member, "TW_TOWER_RUNS")));
    }

    private static async Task JoinPartyAsync(TestClient a, Player leader, TestClient b, Player member)
    {
        await a.Map!.SendAsync(new CzMakeGroup2 { Name = Str("TT" + Guid.NewGuid().ToString("N")[..10]), ItemPickup = 0, ItemShare = 0 });
        Assert.Equal(0, ZcAckMakeGroup.Decode(await a.Map.ExpectAsync(ZcAckMakeGroup.PacketId)).Result);
        await a.Map.SendAsync(new CzPartyJoinReq { Name = Str(b.Name!) });
        await b.Map!.SendAsync(new CzPartyJoinReqAck { PartyId = (uint)ZcPartyJoinReq.Decode(await b.Map.ExpectAsync(ZcPartyJoinReq.PacketId)).Grid, Flag = 1 });
        await TestWait.Until(() => member.Character.PartyId == leader.Character.PartyId);
    }

    /// <summary>Puts these boons on offer at the statue of the floor, which has not been used yet (0: none).</summary>
    private void Offer(Player p, int instance, int floor, params int[] boons)
    {
        var me = $"_{instance}_{p.CharId}";
        for (var i = 0; i < 3; i++) Vars.Server.SetNum(Vars.Uid("$@tw_ro" + me, (uint)i), boons[i]);
        Vars.Server.SetNum(Vars.Uid("$@tw_rf" + me), floor);
        Vars.Server.SetNum(Vars.Uid("$@tw_pk" + me, (uint)floor), 0);
    }
}
