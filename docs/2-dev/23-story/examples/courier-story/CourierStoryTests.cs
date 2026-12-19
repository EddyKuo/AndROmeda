using System.Text;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection8.Name)]
public sealed class CourierStoryTests(ServerFixture f)
{
    private static ushort Id(byte[] p) => BitConverter.ToUInt16(p, 0);

    /// <summary>點 NPC，選單一律選 choice，回傳它說過的話。</summary>
    private async Task<string> TalkAsync(TestClient c, string npcName, byte choice = 1)
    {
        var npc = (uint)f.Server.Content!.Runtime.Npcs[npcName];
        await c.Map!.DrainAsync(0.3); // 進地圖時送來的封包先讀完
        await c.Map.SendAsync(new CzContactnpc { NpcId = npc, Type = 1 });
        var said = new StringBuilder();
        while (true)
        {
            var p = await c.Map.NextAsync(TimeSpan.FromSeconds(5)) ?? throw new TimeoutException("對話沒有走到關閉");
            switch (Id(p))
            {
                case ZcSayDialog.PacketId: said.AppendLine(Encoding.UTF8.GetString(ZcSayDialog.Decode(p).Message).TrimEnd('\0')); break;
                case ZcWaitDialog.PacketId: await c.Map.SendAsync(new CzReqNextScript { NpcId = npc }); break;
                case ZcMenuList.PacketId: await c.Map.SendAsync(new CzChooseMenu { NpcId = npc, Choice = choice }); break;
                case ZcCloseDialog.PacketId:
                    await c.Map.SendAsync(new CzCloseDialog { NpcId = npc });
                    return said.ToString();
            }
        }
    }

    [Fact]
    public async Task TheStoryRunsFromStartToReward()
    {
        var captainUser = await f.NewAccountWithCharAsync("prontera", 156, 191);
        int charId;
        CallContext ctx;
        long Stage() => f.Server.Api.Variables.Get(ctx, "CN_CourierStage").Value;
        int Potions() => f.Server.Api.Inventory.Count(ctx, 501).Value;

        await using var c = new TestClient(f);
        await c.EnterMapAsync(captainUser);
        charId = (int)c.CharList!.Characters[0].Gid;
        ctx = new CallContext(Caller.System, charId);

        Assert.Contains("願意去找", await TalkAsync(c, "CourierCaptain#prt", 2)); // 拒絕：進度不動
        Assert.Equal(0, Stage());
        await TestWait.Until(() => !f.Server.Content!.Runtime.IsBusy(charId));
        await TalkAsync(c, "CourierCaptain#prt");
        Assert.Equal(1, Stage());
        await TestWait.Until(() => !f.Server.Content!.Runtime.IsBusy(charId));

        Assert.True((await f.Server.Api.Movement.Warp(ctx, new MapPosition("prt_fild08", 163, 358))).Ok);
        await c.Map!.SendAsync(new CzNotifyActorinit());
        await c.Map.DrainAsync(0.5);
        Assert.Contains("5 隻", await TalkAsync(c, "LostCourier#prt_f08"));
        Assert.Equal(2, Stage());
        await TestWait.Until(() => !f.Server.Content!.Runtime.IsBusy(charId));
        Assert.Contains("還沒打完", await TalkAsync(c, "LostCourier#prt_f08"));
        await TestWait.Until(() => !f.Server.Content!.Runtime.IsBusy(charId));

        // 測試工具：把討伐數填滿
        Assert.True(f.Server.Api.Quest.SetProgress(ctx, 900001, QuestStateValue.Active, hunted: true, expired: false).Ok);
        Assert.Contains("交給隊長", await TalkAsync(c, "LostCourier#prt_f08"));
        Assert.Equal(3, Stage());
        await TestWait.Until(() => !f.Server.Content!.Runtime.IsBusy(charId));

        Assert.True((await f.Server.Api.Movement.Warp(ctx, new MapPosition("prontera", 156, 191))).Ok);
        await c.Map.SendAsync(new CzNotifyActorinit());
        await c.Map.DrainAsync(0.5);
        var before = Potions();
        Assert.Contains("謝禮", await TalkAsync(c, "CourierCaptain#prt"));
        Assert.Equal(4, Stage());
        Assert.Equal(before + 5, Potions());
        await TestWait.Until(() => !f.Server.Content!.Runtime.IsBusy(charId));
        Assert.Contains("準時送到", await TalkAsync(c, "CourierCaptain#prt")); // 不會再給一次
        Assert.Equal(before + 5, Potions());
    }
}
