// Regression tests for the fd9ec6c review: I4 (no equip, unequip or item use during an
// NPC dialog), I5 (unidentified, broken, dead), I6 (pc_equippoint_sub: daggers in the
// left hand for Assassins), M5 (the client sends position 0 for arrows).
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class EquipRequestTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    private sealed class BusyScripts(int busyChar) : INpcScripts
    {
        public bool IsBusy(int charId) => charId == busyChar;
        public void Click(int npcId, int charId) { }
        public void Event(int npcId, int charId, string label) { }
    }

    private const int Knife = 1201, RedPotion = 501, Arrow = 1750, Bow = 1701;

    private InventoryItem Give(Player p, int nameId, int amount = 1)
    {
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(p), new ItemAmount(nameId, amount)).Ok);
        return p.Inventory.First(i => i.NameId == nameId);
    }

    private Task Run(Player p, Action<Core.World.MapInstance> job)
    {
        var map = p.Map!;
        return map.Actor.Ask(() => { job(map); return 0; });
    }

    private static List<IPacket> Sent(Player p)
    {
        var sent = ((FakeClient)p.Client).Sent;
        lock (sent) return [.. sent];
    }

    [Fact]
    public async Task NoEquipUnequipOrItemUseInAnNpcDialog()
    {
        var p = _w.AddPlayer("Busy1");
        var knife = Give(p, Knife);
        var potion = Give(p, RedPotion, 2);
        await Run(p, map => EquipRequest.Wear(map, p, _w.World.Data, knife.Index, 2));
        Assert.Equal(2u, knife.Equip);
        _w.World.NpcScripts = new BusyScripts(p.CharId);
        try
        {
            await Run(p, map => EquipRequest.TakeOff(map, p, _w.World.Data, knife.Index));
            Assert.Equal(2u, knife.Equip); // clif.cpp:12174-12176
            await Run(p, map => InventoryOps.Unequip(p, _w.World.Data, knife)); // script commands are not blocked
            await Run(p, map => EquipRequest.Wear(map, p, _w.World.Data, knife.Index, 2));
            Assert.Equal(0u, knife.Equip); // clif.cpp:12126-12128
            Assert.Contains(Sent(p), x => x is ZcMsgColor { MsgId: EquipRequest.MsiCanNotEquipItem });
            var used = await p.Map!.Actor.Ask(() => ItemUse.Use(_w.World, p.Map!, p, potion.Index));
            Assert.False(used); // pc.cpp:6464-6476
            Assert.Equal(2, potion.Amount);
            Assert.Contains(Sent(p), x => x is ZcMsg { MsgId: NpcClick.MsiBusy });
        }
        finally { _w.World.NpcScripts = null; }
    }

    [Fact]
    public async Task UnidentifiedBrokenAndDeadCannotEquip()
    {
        var p = _w.AddPlayer("Eq5");
        var knife = Give(p, Knife);
        knife.Identify = false;
        await Run(p, map => EquipRequest.Wear(map, p, _w.World.Data, knife.Index, 2));
        Assert.Equal(0u, knife.Equip); // clif.cpp:12134-12137
        knife.Identify = true;
        knife.Attribute = 1;
        await Run(p, map => EquipRequest.Wear(map, p, _w.World.Data, knife.Index, 2));
        Assert.Equal(0u, knife.Equip); // pc_isequip: broken (pc.cpp:1889-1891)
        knife.Attribute = 0;
        p.Character.Hp = 40; // AddPlayer leaves Hp at 0, which Kill reads as already dead
        Assert.True(_w.Api.Player.Kill(new CallContext(Caller.System, p.CharId)).Ok);
        await Run(p, map => EquipRequest.Wear(map, p, _w.World.Data, knife.Index, 2));
        Assert.Equal(0u, knife.Equip); // clif.cpp:12115-12118
        Assert.Contains(Sent(p), x => x is ZcNotifyVanish { Type: 1 } v && v.Gid == (uint)p.Id); // CLR_DEAD again
    }

    [Fact]
    public async Task AssassinWearsADaggerInTheLeftHand()
    {
        var p = _w.AddPlayer("Sin1");
        var data = _w.World.Data;
        var knifeData = data.Items.Get(Knife)!;
        // a Novice: the knife only goes in the right hand
        Assert.Equal((uint)Core.Data.EquipPos.HandR, InventoryOps.EquipPoint(p, data, knifeData));
        p.Character.Class = (short)data.Jobs.JobIds["JOB_ASSASSIN"];
        p.Character.BaseLevel = 99;
        Assert.Equal((uint)Core.Data.EquipPos.Arms, InventoryOps.EquipPoint(p, data, knifeData)); // pc.cpp:1474-1478
        var right = Give(p, Knife);
        await Run(p, map => EquipRequest.Wear(map, p, data, right.Index, 2));
        Assert.Equal(2u, right.Equip);
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(p), new ItemAmount(Knife, 1)).Ok);
        var left = p.Inventory.Last(i => i.NameId == Knife);
        await Run(p, map => EquipRequest.Wear(map, p, data, left.Index, 0x20)); // EQP_HAND_L
        Assert.Equal(0x20u, left.Equip);
        Assert.Equal(2u, right.Equip);
    }

    [Fact]
    public async Task ArrowsAreEquippedWithPositionZeroOnlyWithABow()
    {
        var p = _w.AddPlayer("Arc1");
        var data = _w.World.Data;
        p.Character.Class = (short)data.Jobs.JobIds["JOB_ARCHER"];
        p.Character.BaseLevel = 99; // Bow: EquipLevelMin 4
        var arrows = Give(p, Arrow, 10);
        await Run(p, map => EquipRequest.Wear(map, p, data, arrows.Index, 0));
        Assert.Equal(0u, arrows.Equip); // pc_isequip: AMMO_ARROW needs a bow (pc.cpp:1897-1902)
        Assert.Contains(Sent(p), x => x is ZcMsg { MsgId: 1691 });
        var bow = Give(p, Bow);
        await Run(p, map => EquipRequest.Wear(map, p, data, bow.Index, 0x22));
        Assert.NotEqual(0u, bow.Equip);
        await Run(p, map => EquipRequest.Wear(map, p, data, arrows.Index, 0)); // client sends 0 for ammo (clif.cpp:12154-12156)
        Assert.Equal((uint)Core.Data.EquipPos.Ammo, arrows.Equip);
    }
}
