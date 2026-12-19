// status_calc_pc against rathena: rebuild the character from the recorded
// login (tests/golden/rathena-login-tester.jsonl) and compare every value
// rathena sent in ZC_STATUS, ZC_COUPLESTATUS and ZC_PAR_CHANGE.
using System.Buffers.Binary;
using System.Text.Json;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class StatusGoldenTests
{
    private sealed class NoClient : IClient { public void Send(IPacket p) { } public void Disconnect() { } }

    private static List<(string Server, string Dir, byte[] Bytes)> Trace() =>
        File.ReadLines(Path.Combine(TestData.ServerRoot, "tests", "golden", "rathena-login-tester.jsonl"))
            .Select(l => JsonDocument.Parse(l).RootElement)
            .Select(r => (r.GetProperty("server").GetString()!, r.GetProperty("dir").GetString()!, Convert.FromHexString(r.GetProperty("hex").GetString()!)))
            .ToList();

    private static ushort Id(byte[] b) => BinaryPrimitives.ReadUInt16LittleEndian(b);

    [Fact]
    public void NoviceMatchesWhatRathenaSent()
    {
        var trace = Trace();
        var map = trace.Where(t => t.Server == "map" && t.Dir == "s2c").Select(t => t.Bytes).ToList();
        var chars = trace.Where(t => t.Server == "char" && t.Dir == "s2c" && Id(t.Bytes) == HcAcceptEnter.PacketId)
            .SelectMany(t => HcAcceptEnter.Decode(t.Bytes).Characters).ToList();
        var info = chars.Single(c => c.CharNum == 0);

        var row = new CharacterRow
        {
            Class = info.Job, BaseLevel = info.Level, JobLevel = (short)info.Joblevel,
            Str = info.Str, Agi = info.Agi, Vit = info.Vit, Int = info.Int, Dex = info.Dex, Luk = info.Luk,
        };
        var p = new Player(new NoClient(), 1, 0, row);
        var equip = map.Where(b => Id(b) == ZcInventoryItemlistEquip.PacketId).SelectMany(b => ZcInventoryItemlistEquip.Decode(b).Items);
        var normal = map.Where(b => Id(b) == ZcInventoryItemlistNormal.PacketId).SelectMany(b => ZcInventoryItemlistNormal.Decode(b).Items);
        foreach (var e in equip) p.Inventory.Add(new InventoryItem { NameId = (int)e.Itid, Amount = 1, Equip = e.WearState, Refine = e.RefiningLevel });
        foreach (var n in normal) p.Inventory.Add(new InventoryItem { NameId = (int)n.Itid, Amount = n.Count });

        var st = TestData.Status.Calc(p);

        var s = ZcStatus.Decode(map.Single(b => Id(b) == ZcStatus.PacketId));
        Assert.Equal((s.Str, s.Agi, s.Vit, s.Int, s.Dex, s.Luk), ((byte)row.Str, (byte)row.Agi, (byte)row.Vit, (byte)row.Int, (byte)row.Dex, (byte)row.Luk));
        Assert.Equal(
            new { s.StandardStr, s.StandardAgi, s.StandardVit, s.StandardInt, s.StandardDex, s.StandardLuk },
            new
            {
                StandardStr = (byte)StatusCalcPort.RaiseCost(row.Str), StandardAgi = (byte)StatusCalcPort.RaiseCost(row.Agi),
                StandardVit = (byte)StatusCalcPort.RaiseCost(row.Vit), StandardInt = (byte)StatusCalcPort.RaiseCost(row.Int),
                StandardDex = (byte)StatusCalcPort.RaiseCost(row.Dex), StandardLuk = (byte)StatusCalcPort.RaiseCost(row.Luk),
            });
        Assert.Equal(
            new { s.AttPower, s.RefiningPower, s.MaxMattPower, s.MinMattPower, s.ItemdefPower, s.PlusdefPower, s.MdefPower, s.PlusmdefPower, s.HitSuccessValue, s.AvoidSuccessValue, s.PlusAvoidSuccessValue, s.CriticalSuccessValue, s.Aspd },
            new
            {
                AttPower = (short)st.LeftAtk, RefiningPower = (short)st.RightAtk, MaxMattPower = (short)st.RightMatk, MinMattPower = (short)st.LeftMatk,
                ItemdefPower = (short)st.Def2, PlusdefPower = (short)st.Def, MdefPower = (short)st.Mdef2, PlusmdefPower = (short)st.Mdef,
                HitSuccessValue = (short)st.Hit, AvoidSuccessValue = (short)st.Flee, PlusAvoidSuccessValue = (short)(st.Flee2 / 10),
                CriticalSuccessValue = (short)(st.Cri / 10), Aspd = (short)st.Amotion,
            });

        // ZC_COUPLESTATUS after ZC_STATUS: base and bonus per stat
        var afterStatus = map.SkipWhile(b => Id(b) != ZcStatus.PacketId).Where(b => Id(b) == ZcCouplestatus.PacketId).Take(6).Select(b => ZcCouplestatus.Decode(b)).ToList();
        int[] totals = [st.Str, st.Agi, st.Vit, st.Int, st.Dex, st.Luk];
        for (var i = 0; i < 6; i++)
            Assert.Equal(totals[i], afterStatus[i].DefaultStatus + afterStatus[i].PlusStatus);

        int Par(ushort id) => map.Where(b => Id(b) == ZcParChange.PacketId).Select(b => ZcParChange.Decode(b)).Last(x => x.VarId == id).Count;
        Assert.Equal(st.MaxHp, Par(6));
        Assert.Equal(st.MaxSp, Par(8));
        Assert.Equal(st.MaxWeight, Par(25));
        Assert.Equal(st.Weight, Par(24));
        Assert.Equal(st.Rhw.Range, ZcAttackRange.Decode(map.Last(b => Id(b) == ZcAttackRange.PacketId)).CurrentAttRange);
        Assert.Equal(580, st.Amotion); // the recorded value, so this test cannot pass on empty data
        Assert.Equal(63, st.MaxHp);
    }

    [Fact] // the status block we send has the same packets in the same order as rathena's
    public void StatusBlockHasTheSamePacketSequence()
    {
        var map = Trace().Where(t => t.Server == "map" && t.Dir == "s2c").Select(t => t.Bytes).ToList();
        var theirs = map.SkipWhile(b => Id(b) != ZcStatus.PacketId).TakeWhile(b => Id(b) != ZcCloseDialog.PacketId)
            .Select(b => Id(b) == ZcParChange.PacketId ? $"b0:{ZcParChange.Decode(b).VarId}" : Id(b) == ZcCouplestatus.PacketId ? $"141:{ZcCouplestatus.Decode(b).StatusType}" : $"{Id(b):x4}").ToList();
        var client = new Recorder();
        var p = new Player(client, 1, 0, new CharacterRow { Str = 5, Agi = 5, Vit = 5, Int = 5, Dex = 5, Luk = 5 });
        World.EnterSequence.SendStatus(p, TestData.Status.Calc(p));
        var ours = client.Sent.Select(x => x switch { ZcParChange pc => $"b0:{pc.VarId}", ZcCouplestatus cs => $"141:{cs.StatusType}", _ => $"{BinaryPrimitives.ReadUInt16LittleEndian(x.Encode()):x4}" }).ToList();
        Assert.Equal(theirs, ours);
    }

    private sealed class Recorder : IClient
    {
        public List<IPacket> Sent { get; } = [];
        public void Send(IPacket p) => Sent.Add(p);
        public void Disconnect() { }
    }
}
