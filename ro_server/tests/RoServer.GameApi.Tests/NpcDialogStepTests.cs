// The dialog steps NPC scripts add (M3-1): close2's button keeps the session, the end of a
// script releases it without a packet, and the Npc group's permission.
using RoServer.Core.Api;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class NpcDialogStepTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    [Fact]
    public async Task CloseButtonKeepsTheSessionForCutin()
    {
        var p = _w.AddPlayer("Cid");
        var ctx = TestWorld.Npc(p, _w.Api.Dialog.Open(TestWorld.Npc(p), 1).Value);
        var button = _w.Api.Dialog.CloseButton(ctx).AsTask();
        Assert.Equal(DialogStep.WaitClose, _w.Api.Dialogs.Current(p.CharId)!.Step);
        Assert.True(_w.Api.Dialogs.AnswerClose(p.CharId, 1));
        Assert.Equal(ResultCode.Ok, (await button).Code);
        Assert.True(_w.Api.Dialog.Cutin(ctx, TextBytes.From(""), 255).Ok); // still open
        Assert.True(_w.Api.Dialog.Release(ctx).Ok);
        Assert.Null(_w.Api.Dialogs.Current(p.CharId));
        Assert.Equal([$"close {p.CharId} 1", $"cutin {p.CharId}  255"], _w.DialogOut.Log); // release sends nothing
    }

    [Fact]
    public async Task ReleaseWakesAWaitingStep()
    {
        var p = _w.AddPlayer("Dee");
        var ctx = TestWorld.Npc(p, _w.Api.Dialog.Open(TestWorld.Npc(p), 1).Value);
        var next = _w.Api.Dialog.Next(ctx).AsTask();
        Assert.True(_w.Api.Dialog.Release(ctx).Ok);
        Assert.Equal(ResultCode.SessionClosed, (await next).Code);
        Assert.Equal(ResultCode.SessionClosed, _w.Api.Dialog.Release(ctx).Code);
        Assert.True(_w.Api.Dialog.Open(TestWorld.Npc(p), 2).Ok); // free for the next NPC
    }

    [Fact]
    public void NpcGroupIsForScriptsAndUnknownNpcsAreNotFound()
    {
        var p = _w.AddPlayer("Eve");
        var asGm = new CallContext(Caller.Gm(p.AccountId, 99), p.CharId);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Npc.Talk(asGm, 5, TextBytes.From("x"), NpcTalkTarget.Area, 0xFFFFFF).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Npc.Talk(TestWorld.Npc(p), 123456, TextBytes.From("x"), NpcTalkTarget.Area, 0xFFFFFF).Code);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Npc.Emotion(TestWorld.Npc(p), 0, 88).Code);
    }

    [Fact]
    public void NpcOfAMapNotLoadedTalksAndEmotesToNobody()
    {
        // rathena loads every map: map_id2bl finds the NPC and clif_send AREA reaches nobody (script.cpp:13828-13835).
        var p = _w.AddPlayer("Fay");
        var nd = _w.World.AddNpc(new RoServer.Core.Units.NpcSpawn
        {
            Subtype = RoServer.Core.Units.NpcSubtype.Script, Map = "izlude", X = 120, Y = 120,
            Name = System.Text.Encoding.Latin1.GetBytes("Far"), ExName = "Far#unloaded", Class = 100,
        });
        Assert.Null(nd.Map);
        Assert.Equal(ResultCode.Ok, _w.Api.Npc.Emotion(TestWorld.Npc(p), nd.Id, 1).Code);
        Assert.Equal(ResultCode.Ok, _w.Api.Npc.Talk(TestWorld.Npc(p), nd.Id, TextBytes.From("x"), NpcTalkTarget.Area, 0xFFFFFF).Code);
        Assert.Equal(ResultCode.Ok, _w.Api.Npc.Talk(TestWorld.Npc(p), nd.Id, TextBytes.From("x"), NpcTalkTarget.Map, 0xFFFFFF).Code);
    }

    // script.cpp:13828-13835 (rathena 1c33058, GPL-3.0): emotion's target goes through script_rid2bl / map_id2bl, any unit.
    // npc/quests/quests_rachel.txt:3209-3212 OnTouchNPC runs "emotion ET_KIK, getattachedrid();" with the monster attached;
    // live batch 23: ro_server answered NotFound for the monster and showed nothing.
    [Fact]
    public void EmotionCanTargetAMonster()
    {
        var p = _w.AddPlayer("Gil" + Guid.NewGuid().ToString("N")[..6], "prontera", 150, 150);
        var map = _w.World.Map("prontera")!;
        var md = new RoServer.Core.Units.Mob(_w.World.NewUnitId(), Shared.Data.Mobs.Get(1002)!, null, "Poring", -1, 152, 150);
        OnMap.Run(map, () => { map.Add(md, spawned: true); return 0; });
        var c = (FakeClient)p.Client;
        int before; lock (c.Sent) before = c.Sent.Count;
        Assert.Equal(ResultCode.Ok, _w.Api.Npc.Emotion(TestWorld.Npc(p), md.Id, 29).Code); // ET_KIK
        OnMap.Run(map, () => 0);
        lock (c.Sent) Assert.Contains(c.Sent.Skip(before), x => x is RoServer.Protocol.ZcEmotion { Type: 29 } e && e.Gid == md.Id);
    }
}
