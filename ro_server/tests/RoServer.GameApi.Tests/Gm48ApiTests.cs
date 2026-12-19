// gm48: the Game API under @refineui, @stylist, @autoloot / @alootid / @aloottype, @disguise / @undisguise, the item link of
// the @alootid lines and @reloadbarterdb (0.49). Expected values follow rathena (commit 1c33058), GPL-3.0:
// atcommand.cpp:11228-11271 (refineui, stylist), 6986-7224 (autoloot, autolootitem, autoloottype), 5729-5772 and
// 5859-5873 (disguise, undisguise), 4560-4567 (reloadbarterdb); itemdb.cpp:1283-1382 (create_item_link).
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class Gm48ApiTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    private static List<IPacket> Sent(Player p)
    {
        var sent = ((FakeClient)p.Client).Sent;
        lock (sent) return [.. sent];
    }

    [Fact]
    public void AutolootSettingsKeepTheirLimits()
    {
        var p = _w.AddPlayer("Loot48");
        var ctx = TestWorld.Npc(p);
        var start = _w.Api.Unit.GetAutoloot(ctx).Value!;
        Assert.Equal((0, 0), (start.Rate, start.Types)); // item_auto_get: no (conf/battle/items.conf)
        Assert.Empty(start.Items);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Unit.SetAutolootRate(ctx, 10001).Code);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Unit.SetAutolootRate(ctx, -1).Code);
        Assert.True(_w.Api.Unit.SetAutolootRate(ctx, 250).Ok);
        Assert.Equal(250, _w.Api.Unit.GetAutoloot(ctx).Value!.Rate);

        Assert.Equal(ResultCode.NotFound, _w.Api.Unit.ChangeAutolootItem(ctx, 999999, true).Code);
        Assert.Equal(AutolootChange.Done, _w.Api.Unit.ChangeAutolootItem(ctx, 909, true).Value);
        Assert.Equal(AutolootChange.Already, _w.Api.Unit.ChangeAutolootItem(ctx, 909, true).Value);
        Assert.Equal([909], _w.Api.Unit.GetAutoloot(ctx).Value!.Items);
        Assert.True(_w.Api.Unit.ResetAutoloot(ctx, items: true).Ok);
        Assert.Empty(_w.Api.Unit.GetAutoloot(ctx).Value!.Items);

        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Unit.ChangeAutolootType(ctx, 19, true).Code); // IT_MAX
        Assert.Equal(AutolootChange.Done, _w.Api.Unit.ChangeAutolootType(ctx, 6, true).Value);
        Assert.Equal(1 << 6, _w.Api.Unit.GetAutoloot(ctx).Value!.Types);
        Assert.Equal(AutolootChange.Done, _w.Api.Unit.ChangeAutolootType(ctx, 6, false).Value);
        Assert.Equal(AutolootChange.NotListed, _w.Api.Unit.ChangeAutolootType(ctx, 6, false).Value);
    }

    [Fact]
    public void DisguiseFindsMonstersAndNpcsAndChangesTheLook()
    {
        var p = _w.AddPlayer("Disguise48");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(1002, _w.Api.Unit.FindDisguise(ctx, "1002").Value);
        Assert.Equal(1063, _w.Api.Unit.FindDisguise(ctx, "Lunatic").Value); // mobdb_searchname
        Assert.Equal(111, _w.Api.Unit.FindDisguise(ctx, "111").Value); // npcdb_checkid
        Assert.Equal(ResultCode.NotFound, _w.Api.Unit.FindDisguise(ctx, "200").Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Unit.FindDisguise(ctx, "NoSuchThing48").Code);

        Assert.False(_w.Api.Unit.Undisguise(ctx).Value); // msg 125
        Assert.Equal(DisguiseResult.Done, _w.Api.Unit.Disguise(ctx, 1002).Value);
        Assert.Equal(1002, p.Disguise);
        Assert.Contains(Sent(p), x => x is ZcStateChange { EffectState: 0x40 } s && s.Aid == (uint)p.Id);
        Assert.True(_w.Api.Unit.Undisguise(ctx).Value); // msg 124
        Assert.Equal(0, p.Disguise);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Unit.Disguise(ctx, 0).Code);
    }

    [Fact]
    public void RefineAndStylistWindowsOpenOnce()
    {
        var p = _w.AddPlayer("Windows48");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(UiWindowOpen.Opened, _w.Api.Unit.OpenRefineUiCommand(ctx).Value);
        Assert.Contains(Sent(p), x => x is ZcOpenRefiningUi);
        Assert.Equal(UiWindowOpen.AlreadyOpen, _w.Api.Unit.OpenRefineUiCommand(ctx).Value); // msg 775
        Assert.Equal(UiWindowOpen.Opened, _w.Api.Unit.OpenStylistCommand(ctx).Value);
        Assert.Contains(Sent(p), x => x is ZcUiOpen { UiType: 1 }); // OUT_UI_STYLIST
        Assert.Equal(UiWindowOpen.AlreadyOpen, _w.Api.Unit.OpenStylistCommand(ctx).Value); // msg 799
    }

    [Fact]
    public async Task ItemLinkAndBarterReload()
    {
        var ctx = new CallContext(Caller.System);
        Assert.Equal("<ITEML>000000eF'00)00)00)00)00</ITEML>", _w.Api.Inventory.ItemLink(ctx, 909).Value);
        Assert.Equal(ResultCode.NotFound, _w.Api.Inventory.ItemLink(ctx, 999999).Code);
        // the test world never made the barter NPCs: nothing to reload
        Assert.Equal(ResultCode.Unavailable, (await _w.Api.World.ReloadBarterDbAsync(ctx)).Code);
        Assert.Equal(ResultCode.NotPermitted, (await _w.Api.World.ReloadBarterDbAsync(new CallContext(Caller.Gm(1, 1)))).Code);
    }
}
