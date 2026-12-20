// The Genetic -> Biolo quest (src/RoServer.Content/Npcs/BioloJobQuest.cs) over the wire, from the first talk to the job
// change: what each NPC refuses, what it takes and gives, and that nothing is given twice.
using System.Text;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection8.Name)]
public sealed class BioloJobQuestTests(ServerFixture f)
{
    private const int GeneticTrans = 4078, Biolo = 4259, Necklace = 490087, Incubator = 1000270;
    private static ushort Id(byte[] p) => BitConverter.ToUInt16(p, 0);

    /// <summary>Clicks the NPC, answers its menus in order (1 when the answers run out) and returns what it said.</summary>
    private async Task<string> TalkAsync(TestClient c, CallContext ctx, string npcName, params byte[] answers)
    {
        var npc = (uint)f.Server.Content!.Runtime.Npcs[npcName];
        var at = f.Server.World.Npcs.Get((int)npc)!;
        Assert.True((await f.Server.Api.Movement.Warp(ctx, new MapPosition(at.Map!.Name, at.X, at.Y))).Ok);
        await c.Map!.SendAsync(new CzNotifyActorinit());
        await c.Map.DrainAsync(0.3);
        await c.Map.SendAsync(new CzContactnpc { NpcId = npc, Type = 1 });
        var said = new StringBuilder();
        var next = 0;
        while (true)
        {
            var p = await c.Map.NextAsync(TimeSpan.FromSeconds(5)) ?? throw new TimeoutException($"{npcName} did not finish: {said}");
            switch (Id(p))
            {
                case ZcSayDialog.PacketId: said.AppendLine(Encoding.UTF8.GetString(ZcSayDialog.Decode(p).Message).TrimEnd('\0')); break;
                case ZcWaitDialog.PacketId: await c.Map.SendAsync(new CzReqNextScript { NpcId = npc }); break;
                case ZcMenuList.PacketId:
                    await c.Map.SendAsync(new CzChooseMenu { NpcId = npc, Choice = next < answers.Length ? answers[next] : (byte)1 });
                    next++;
                    break;
                case ZcCloseDialog.PacketId:
                    await c.Map.SendAsync(new CzCloseDialog { NpcId = npc });
                    await TestWait.Until(() => !f.Server.Content!.Runtime.IsBusy(ctx.Subject));
                    return said.ToString();
                case ZcNpcackMapmove.PacketId: // the doors
                    await c.Map.SendAsync(new CzNotifyActorinit());
                    await TestWait.Until(() => !f.Server.Content!.Runtime.IsBusy(ctx.Subject));
                    return said.ToString();
            }
        }
    }

    private async Task<(TestClient Client, CallContext Ctx)> EnterAsync()
    {
        var user = await f.NewAccountWithCharAsync("verus04", 155, 163);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        return (c, new CallContext(Caller.System, (int)c.CharList!.Characters[0].Gid));
    }

    private void Become(CallContext ctx, int job, int baseLevel, int jobLevel)
    {
        Assert.True(f.Server.Api.Skill.JobChange(ctx, job).Ok);
        f.Server.Api.Player.SetBaseLevel(ctx, baseLevel); // refused when it is that already
        f.Server.Api.Player.SetJobLevel(ctx, jobLevel);
        var p = f.Server.Api.Player.Get(ctx, ctx.Subject).Value!;
        Assert.Equal((job, baseLevel, jobLevel), (p.Class, p.BaseLevel, p.JobLevel));
    }

    private long Step(CallContext ctx) => f.Server.Api.Variables.Get(ctx, "CN_BioloStep").Value;
    private int Count(CallContext ctx, int item) => f.Server.Api.Inventory.Count(ctx, item).Value;
    private int Quest(CallContext ctx, int id) => f.Server.Api.Quest.State(ctx, id, QuestCheckType.HaveQuest).Value;
    private void Give(CallContext ctx, params (int Item, int Amount)[] items)
    {
        foreach (var (item, amount) in items) Assert.True(f.Server.Api.Inventory.Give(ctx, new ItemAmount(item, amount)).Ok);
    }

    [Fact]
    public async Task OnlyATranscendentGeneticOfLevel200StartsIt()
    {
        var (c, ctx) = await EnterAsync();
        await using var _ = c;
        Assert.Contains("臭得不像話", await TalkAsync(c, ctx, "BioloArdina#ver"));
        Become(ctx, 4071, 200, 70);
        Assert.Contains("轉生過", await TalkAsync(c, ctx, "BioloArdina#ver"));
        Become(ctx, GeneticTrans, 199, 70);
        Assert.Contains("還不太行", await TalkAsync(c, ctx, "BioloArdina#ver"));
        Become(ctx, 4071, 200, 69);
        Become(ctx, GeneticTrans, 200, 69);
        Assert.Contains("還不太行", await TalkAsync(c, ctx, "BioloArdina#ver"));
        // the others have nothing to do yet, and the door stays shut
        Assert.Contains("別靠近", await TalkAsync(c, ctx, "BioloDump#ver"));
        Assert.Contains("沒人住", await TalkAsync(c, ctx, "BioloDoor#ver"));
        Assert.Equal(0, Step(ctx));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task TheQuestRunsFromTheSmellToTheJobChange(int set)
    {
        var (c, ctx) = await EnterAsync();
        await using var _ = c;
        var api = f.Server.Api;
        Become(ctx, GeneticTrans, 200, 70);

        Assert.Contains("羨慕", await TalkAsync(c, ctx, "BioloArdina#ver", 2)); // refused: nothing starts
        Assert.Equal(0, Step(ctx));
        await TalkAsync(c, ctx, "BioloArdina#ver", 1);
        Assert.Equal(1, Quest(ctx, 8606));

        // a wrong idea asks again; the right ones end in the list of materials
        Assert.Contains("繡針包^000000 1 個", await TalkAsync(c, ctx, "BioloDump#ver", 1, 2, 1, 1, 1, 1, 1));
        Assert.Contains("材料不夠", await TalkAsync(c, ctx, "BioloDump#ver"));
        Give(ctx, (7205, 20), (7213, 1), (6251, 10));
        Assert.Contains("完成！", await TalkAsync(c, ctx, "BioloDump#ver"));
        Assert.Equal((0, 0, 0, 1, 1), (Count(ctx, 7205), Count(ctx, 7213), Count(ctx, 6251), Count(ctx, 1000268), Count(ctx, 1000269)));
        Assert.Contains("有點可憐", await TalkAsync(c, ctx, "BioloDump#ver", 2));
        await TalkAsync(c, ctx, "BioloDump#ver");
        Assert.Equal((2, 1), (Quest(ctx, 8606), Quest(ctx, 8607)));

        Assert.Contains("三份表格", await TalkAsync(c, ctx, "BioloArdina#ver"));
        Assert.Contains("我是內勤", await TalkAsync(c, ctx, "BioloArdina#ver"));
        Assert.Equal(1, Quest(ctx, 8609));
        Assert.Contains("自己進來", await TalkAsync(c, ctx, "BioloDoor#ver"));
        Assert.Equal("job4_bio", api.Player.Get(ctx, ctx.Subject).Value!.Position.Map);
        await TalkAsync(c, ctx, "BioloExit#bio");
        Assert.Equal("verus04", api.Player.Get(ctx, ctx.Subject).Value!.Position.Map);

        await TalkAsync(c, ctx, "BioloGregor#bio");
        Assert.Contains("再想想", await TalkAsync(c, ctx, "BioloGregor#bio", 1));
        Assert.Contains("剛剛好", await TalkAsync(c, ctx, "BioloGregor#bio", 2));
        await TalkAsync(c, ctx, "BioloGregor#bio");
        // the fourth set is drawn at random: pin the one under test
        Assert.True(api.Variables.Set(ctx, "CN_BioloSet", set).Ok);
        Assert.Contains("還沒齊", await TalkAsync(c, ctx, "BioloGregor#bio"));
        (int, int)[][] sets = [[(604, 1), (6511, 10)], [(7939, 10), (6509, 1)], [(711, 10), (6510, 10)]];
        Give(ctx, [(7221, 10), (7013, 10), .. sets[set]]);
        Assert.Contains("密封箱也給我", await TalkAsync(c, ctx, "BioloGregor#bio"));
        foreach (var (item, _) in sets[set]) Assert.Equal(0, Count(ctx, item));
        Assert.Equal((0, 0, 0, 0), (Count(ctx, 7221), Count(ctx, 7013), Count(ctx, 1000268), Count(ctx, 1000269)));

        Assert.Contains("乾乾淨淨", await TalkAsync(c, ctx, "BioloDesk#bio")); // not before the books
        await TalkAsync(c, ctx, "BioloBook1#bio");
        Assert.Contains("讀過了", await TalkAsync(c, ctx, "BioloBook1#bio"));
        Assert.Contains("讀完 2 本", await TalkAsync(c, ctx, "BioloBook4#bio"));
        Assert.Contains("串起來了", await TalkAsync(c, ctx, "BioloBook5#bio"));
        Assert.Contains("完成了", await TalkAsync(c, ctx, "BioloDesk#bio"));
        Assert.Equal((1, 1), (Count(ctx, Incubator), Quest(ctx, 8622)));

        Assert.True(api.Skill.AddSkillPoints(ctx, 1).Ok);
        Assert.Contains("技能點", await TalkAsync(c, ctx, "BioloGregor#bio"));
        var points = api.Player.GetDetail(ctx, ctx.Subject).Value!.SkillPoint;
        Assert.True(api.Skill.AddSkillPoints(ctx, -points).Ok);
        await TalkAsync(c, ctx, "BioloGregor#bio", 2); // not yet
        Assert.Equal(GeneticTrans, api.Player.Get(ctx, ctx.Subject).Value!.Class);
        var last = await TalkAsync(c, ctx, "BioloGregor#bio");
        Assert.True(last.Contains("沙漏項鍊"), last);
        var player = api.Player.Get(ctx, ctx.Subject).Value!;
        Assert.Equal((Biolo, 200, 1), (player.Class, player.BaseLevel, player.JobLevel));
        Assert.Equal((1, 0, 2), (Count(ctx, Necklace), Count(ctx, Incubator), Quest(ctx, 8622)));

        Assert.Contains("新葉子", await TalkAsync(c, ctx, "BioloGregor#bio"));
        Assert.Equal(1, Count(ctx, Necklace));
        Assert.Contains("他的同行", await TalkAsync(c, ctx, "BioloArdina#ver"));
        Assert.DoesNotContain("他的同行", await TalkAsync(c, ctx, "BioloArdina#ver"));
        Assert.Equal(2, Quest(ctx, 8623));
    }

    [Fact]
    public async Task AFullBagAndALostIncubatorCostNothing()
    {
        var (c, ctx) = await EnterAsync();
        await using var _ = c;
        var api = f.Server.Api;
        Become(ctx, GeneticTrans, 200, 70);
        Assert.True(api.Skill.AllSkills(ctx).Ok);
        Assert.True(api.Skill.AddSkillPoints(ctx, -api.Player.GetDetail(ctx, ctx.Subject).Value!.SkillPoint) is { } r && (r.Ok || r.Code == ResultCode.Unavailable));
        // at the report without the incubator: back to the desk, which makes another one
        Assert.True(api.Variables.Set(ctx, "CN_BioloStep", 13).Ok);
        Assert.Contains("再去書桌", await TalkAsync(c, ctx, "BioloGregor#bio"));
        Assert.Equal((12, 1), (Step(ctx), Quest(ctx, 8621)));
        await TalkAsync(c, ctx, "BioloDesk#bio");
        Assert.Equal(1, Count(ctx, Incubator));

        // every slot taken once the incubator's is refilled: the job changes, the necklace waits
        var filled = 0;
        while (api.Inventory.Give(ctx, new ItemAmount(5909, 1)).Ok) filled++; // a weightless costume that does not stack
        Assert.True(filled > 0);
        Assert.True(api.Variables.Set(ctx, "CN_BioloStep", 14).Ok);
        Assert.Contains("背包滿了", await TalkAsync(c, ctx, "BioloGregor#bio"));
        Assert.Equal((14, 0), (Step(ctx), Count(ctx, Necklace)));
        Assert.True(api.Inventory.Take(ctx, new ItemAmount(5909, 1)).Ok);
        Assert.Contains("沙漏項鍊", await TalkAsync(c, ctx, "BioloGregor#bio"));
        Assert.Equal((15, 1), (Step(ctx), Count(ctx, Necklace)));
    }
}
