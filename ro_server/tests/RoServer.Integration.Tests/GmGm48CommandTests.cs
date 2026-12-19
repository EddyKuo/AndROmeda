// gm48: @refineui, @stylist, @autoloot, @alootid, @aloottype, @disguise, @undisguise and @reloadbarterdb with the replies of
// rathena src/map/atcommand.cpp (11228-11271, 6986-7224, 5729-5772, 5859-5873, 4560-4567) and conf/msg_conf/map_msg.conf
// (commit 1c33058).
using System.Buffers.Binary;
using System.Text;
using RoServer.Bootstrap;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Modules.Gm;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection4.Name)]
public sealed class GmGm48CommandTests(ServerFixture f)
{
    private Task<GmCommandResult> Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    private async Task<(TestClient Client, int CharId, Player P)> EnterAsync(int x = 156)
    {
        var user = await f.NewAccountWithCharAsync("prontera", x, 191);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        Player? p = null;
        await TestWait.Until(() => (p = f.Server.World.OnlineByChar(cid)) is { OnMap: true });
        await c.Map!.DrainAsync(0.3);
        return (c, cid, p!);
    }

    [Fact]
    public async Task AutolootSetsTheRateOrTurnsItOff()
    {
        var (c, cid, _) = await EnterAsync();
        await using var _c = c;
        Assert.Equal("Autolooting items with drop rates of 100.00% and below.", (await Gm(cid, "@autoloot")).Message);
        Assert.Equal("Autoloot is now off.", (await Gm(cid, "@autoloot")).Message);
        Assert.Equal("Autolooting items with drop rates of 0.50% and below.", (await Gm(cid, "@autoloot 0.5")).Message);
        Assert.Equal("Autolooting items with drop rates of 100.00% and below.", (await Gm(cid, "@autoloot 250")).Message);
        Assert.Equal("Autoloot is now off.", (await Gm(cid, "@autoloot -3")).Message);
    }

    [Fact]
    public async Task AlootidAddsListsAndRemovesItems()
    {
        var (c, cid, _) = await EnterAsync();
        await using var _c = c;
        const string help = "You can have 10 items on your autolootitem list.\n"
            + "To add an item to the list, use \"@alootid +<item name or ID>\". To remove an item, use \"@alootid -<item name or ID>\".\n"
            + "\"@alootid reset\" will clear your autolootitem list.\n";
        Assert.Equal(help + "Your autolootitem list is empty.", (await Gm(cid, "@alootid")).Message);
        const string link = "<ITEML>000000eF'00)00)00)00)00</ITEML>";
        Assert.Equal($"Autolooting item: 'Jellopy'/'{link}' {{909}}", (await Gm(cid, "@alootid +909")).Message);
        var again = await Gm(cid, "@alootid +Jellopy");
        Assert.False(again.Ok);
        Assert.StartsWith("You're already autolooting this item.", again.Message);
        Assert.Equal(help + $"Items on your autolootitem list:\n'Jellopy'/'{link}' {{909}}", (await Gm(cid, "@autolootitem")).Message);
        Assert.Equal($"Removed item: 'Jellopy'/'{link}' {{909}} from your autolootitem list.", (await Gm(cid, "@alootid -909")).Message);
        Assert.StartsWith("You're currently not autolooting this item.", (await Gm(cid, "@alootid -909")).Message);
        Assert.StartsWith("Item not found.", (await Gm(cid, "@alootid +999999")).Message);
        Assert.Equal("Your autolootitem list has been reset.", (await Gm(cid, "@alootid reset")).Message);
    }

    [Fact]
    public async Task AloottypeTakesTypeNamesAndNumbers()
    {
        var (c, cid, _) = await EnterAsync();
        await using var _c = c;
        Assert.Equal("Autolooting item type: 'Card' {6}", (await Gm(cid, "@aloottype +card")).Message);
        Assert.StartsWith("You're already autolooting this item type.", (await Gm(cid, "@aloottype +6")).Message);
        Assert.Equal("Autolooting item type: 'Pet Egg' {7}", (await Gm(cid, "@autoloottype +petegg")).Message);
        var list = (await Gm(cid, "@aloottype")).Message;
        Assert.EndsWith("Item types on your autoloottype list:\n  'Card' {6}\n  'Pet Egg' {7}", list);
        Assert.StartsWith("To add an item type to the list, use \"@aloottype +<type name or ID>\".", list);
        Assert.Equal("Removed item type: 'Card' {6} from your autoloottype list.", (await Gm(cid, "@aloottype -card")).Message);
        Assert.StartsWith("Item type not found.", (await Gm(cid, "@aloottype +99")).Message);
        Assert.Equal("Your autoloottype list has been reset.", (await Gm(cid, "@aloottype reset")).Message);
        Assert.EndsWith("Your autoloottype list is empty.", (await Gm(cid, "@aloottype")).Message);
    }

    [Fact]
    public async Task DisguiseAndUndisguise()
    {
        var (c, cid, p) = await EnterAsync();
        await using var _c = c;
        var r = await Gm(cid, "@disguise");
        Assert.False(r.Ok);
        Assert.Equal("Please enter a Monster/NPC name/ID (usage: @disguise <name/ID>).\n@disguise failed.", r.Message);
        Assert.StartsWith("Invalid Monster/NPC name/ID specified.", (await Gm(cid, "@disguise 200")).Message);
        Assert.Equal("Disguise applied.", (await Gm(cid, "@disguise 1002")).Message);
        Assert.Equal(1002, p.Disguise);
        // the player itself goes invisible and a Poring with the negative id comes in its place
        Assert.Equal(0x40, ZcStateChange.Decode(await ExpectWhere(c, ZcStateChange.PacketId, b => ZcStateChange.Decode(b).Aid == (uint)p.Id)).EffectState);
        var copy = ZcNotifyNewentry.Decode(await c.Map!.ExpectAsync(ZcNotifyNewentry.PacketId));
        Assert.Equal((unchecked((uint)-p.Id), (byte)5, (short)1002), (copy.Aid, copy.Objecttype, copy.Job));
        Assert.Equal("Cannot mount while in disguise.\n@mount failed.", (await Gm(cid, "@mount")).Message); // atcommand.cpp:5011-5014
        Assert.Equal("Undisguise applied.", (await Gm(cid, "@undisguise")).Message);
        var not = await Gm(cid, "@undisguise");
        Assert.False(not.Ok);
        Assert.Equal("You're not disguised.\n@undisguise failed.", not.Message);
    }

    private static async Task<byte[]> ExpectWhere(TestClient c, ushort id, Func<byte[], bool> match)
    {
        for (var i = 0; i < 10; i++)
        {
            var b = await c.Map!.ExpectAsync(id);
            if (match(b)) return b;
        }
        throw new Xunit.Sdk.XunitException($"no matching 0x{id:x4}");
    }

    [Fact]
    public async Task RefineUiAndStylistOpenTheirWindowsOnce()
    {
        var (c, cid, _) = await EnterAsync();
        await using var _c = c;
        var r = await Gm(cid, "@refineui");
        Assert.True(r.Ok);
        Assert.Equal("", r.Message);
        await c.Map!.ExpectAsync(ZcOpenRefiningUi.PacketId);
        Assert.Equal("You have already opened the refine UI.\n@refineui failed.", (await Gm(cid, "@refineui")).Message);
        Assert.Equal("", (await Gm(cid, "@stylist")).Message);
        Assert.Equal(1, ZcUiOpen.Decode(await c.Map.ExpectAsync(ZcUiOpen.PacketId)).UiType); // OUT_UI_STYLIST
        Assert.Equal("You have already opened the stylist UI.\n@stylist failed.", (await Gm(cid, "@stylist")).Message);
    }

    [Fact]
    public async Task ReloadBarterDbMakesTheBarterNpcsAgain()
    {
        var (c, cid, _) = await EnterAsync();
        await using var _c = c;
        var before = f.Server.World.Npcs.ByExName("barter_Pet_Groomer")!;
        var r = await Gm(cid, "@reloadbarterdb");
        Assert.True(r.Ok);
        Assert.Equal("Barter database has been reloaded.", r.Message);
        var after = f.Server.World.Npcs.ByExName("barter_Pet_Groomer")!;
        Assert.NotSame(before, after);
        Assert.Equal(NpcSubtype.Barter, after.Subtype);
        Assert.Equal(before.Spawn.Barter!.Items.Count, after.Spawn.Barter!.Items.Count);
    }

    private static async Task<List<string>> ChatLinesAsync(TestClient c) =>
        [.. (await c.Map!.DrainAsync(1)).Where(b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcNotifyPlayerchat.PacketId)
            .Select(b => Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(b).Message).TrimEnd('\0'))];

    [Fact]
    public async Task ChatFollowsTheGroupsCommandList()
    {
        // conf/groups.yml: Super Player (1) has autoloot, alootid, autoloottype but not disguise; Event Manager (4) has
        // disguise and undisguise (is_atcommand checks pc_can_use_command, atcommand.cpp:12086-12089)
        var player = await f.NewAccountWithCharAsync(group: 1);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(player);
        var cid = (int)c.CharList!.Characters[0].Gid;
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is { OnMap: true });
        var p = f.Server.World.OnlineByChar(cid)!;
        await c.Map!.DrainAsync(0.5);
        await c.SayAsync("@autoloot");
        Assert.Equal(["Autolooting items with drop rates of 100.00% and below."], await ChatLinesAsync(c));
        await c.SayAsync("@aloottype +card");
        Assert.Equal(["Autolooting item type: 'Card' {6}"], await ChatLinesAsync(c));
        await c.SayAsync("@disguise 1002");
        await c.Map.DrainAsync(0.5);
        Assert.Equal(0, p.Disguise); // sent as normal chat

        var em = await f.NewAccountWithCharAsync(group: 4);
        await using var e = new TestClient(f);
        await e.EnterMapAsync(em);
        var ecid = (int)e.CharList!.Characters[0].Gid;
        await TestWait.Until(() => f.Server.World.OnlineByChar(ecid) is { OnMap: true });
        await e.Map!.DrainAsync(0.5);
        await e.SayAsync("@disguise 1002");
        Assert.Contains("Disguise applied.", await ChatLinesAsync(e));
        Assert.Equal(1002, f.Server.World.OnlineByChar(ecid)!.Disguise);
        await e.SayAsync("@undisguise");
        Assert.Contains("Undisguise applied.", await ChatLinesAsync(e));
    }
}
