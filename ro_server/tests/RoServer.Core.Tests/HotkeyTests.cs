// clif_parse_Hotkey / clif_parse_HotkeyRowShift (rathena src/map/clif.cpp:11247-11291, commit 1c33058):
// the 0x0b21 / 0x0b22 forms of PACKETVER 20260219, then clif_hotkeys_send on the next login.
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class HotkeyTests
{
    private static Player NewPlayer(out FakeClient client)
    {
        client = new FakeClient();
        var row = new CharacterRow { CharId = 7101, AccountId = 2_700_101, Name = "Hk", LastMap = "test", BaseLevel = 1, JobLevel = 1 };
        return new Player(client, row.AccountId, 0, row);
    }

    [Fact]
    public void SetKeysOnBothTabsAndSendThemBack()
    {
        var p = NewPlayer(out var client);
        Assert.True(HotkeyOps.Set(p, 0, 0, isSkill: true, id: 5, count: 10));   // F1: SM_BASH 10
        Assert.True(HotkeyOps.Set(p, 1, 2, isSkill: false, id: 501, count: 0)); // tab 1, key 2: Red Potion
        Assert.True(HotkeyOps.Set(p, 0, 0, isSkill: true, id: 7, count: 3));    // replaced
        Assert.False(HotkeyOps.Set(p, 1, 38, isSkill: true, id: 5, count: 1));  // idx 76 >= MAX_HOTKEYS_DB
        Assert.Equal([0, 40], p.Hotkeys.Select(h => h.Slot).Order());

        HotkeyOps.RowShift(p, 1, 2);
        EnterSequence.SendHotkeys(p, 0);
        EnterSequence.SendHotkeys(p, 1);
        var lists = client.Of<ZcShortcutKeyList>().ToList();
        Assert.Equal((1, 7u, (short)3), (lists[0].Hotkey[0].IsSkill, lists[0].Hotkey[0].Id, lists[0].Hotkey[0].Count));
        Assert.Equal((0, 501u), (lists[1].Hotkey[2].IsSkill, lists[1].Hotkey[2].Id));
        Assert.Equal(2, lists[1].Rotate);

        Assert.True(HotkeyOps.Set(p, 1, 2, isSkill: false, id: 0, count: 0)); // dragged off the bar
        Assert.Equal([0], p.Hotkeys.Select(h => h.Slot));
    }
}
