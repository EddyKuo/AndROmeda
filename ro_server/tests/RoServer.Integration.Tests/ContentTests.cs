// New content (PRD §6.6): the sample C# NPC stands on its map like an rAthena NPC and talks through
// the same dialog session packets; a name defined by an rAthena script too is refused; reloading the
// content folder closes the open dialog, replaces the NPC unit and keeps the server running (§3.2 #31).
using System.Text;
using RoServer.Content.Npcs;
using RoServer.GameApi;
using RoServer.Bootstrap;
using RoServer.Protocol;
using RoServer.Scripting.ContentHost;

namespace RoServer.Integration.Tests;

/// <summary>Declares an NPC with the unique name of an rAthena NPC in prontera (loaded only by the clash test).</summary>
public sealed class ClashingContentModule : IContentModule
{
    public void Register(IContentRegistry content) =>
        content.Npc(new ContentNpcSpec("Imposter::Smile Assistance#prt", "prontera", 150, 150, 0, 92), _ => ValueTask.CompletedTask);
}

[Collection(ServerCollection8.Name)]
public sealed class ContentTests(ServerFixture f)
{
    private const string Greeter = "ContentGreeter#prt";
    private static ushort Id(byte[] p) => BitConverter.ToUInt16(p, 0);
    private static string Utf8(byte[] b) => Encoding.UTF8.GetString(b).TrimEnd('\0');

    private ContentRuntime Runtime => f.Server.Content!.Runtime;

    /// <summary>Clicks the greeter and answers its pages; returns the lines it said after the menu.</summary>
    private static async Task<List<string>> TalkAsync(TestClient c, uint npc, byte choice)
    {
        await c.Map!.SendAsync(new CzContactnpc { NpcId = npc, Type = 1 });
        var first = ZcSayDialog.Decode(await c.Map.ExpectAsync(ZcSayDialog.PacketId));
        Assert.Equal(npc, first.NpcId);
        Assert.Equal("[迎賓員]", Utf8(first.Message));
        await c.Map.ExpectAsync(ZcWaitDialog.PacketId);
        await c.Map.SendAsync(new CzReqNextScript { NpcId = npc });
        var menu = ZcMenuList.Decode(await c.Map.ExpectAsync(ZcMenuList.PacketId));
        Assert.Equal("收下見面禮:不用了", Utf8(menu.Menu));
        await c.Map.SendAsync(new CzChooseMenu { NpcId = npc, Choice = choice });
        var said = new List<string>();
        while (true)
        {
            var p = await c.Map.NextAsync(TimeSpan.FromSeconds(5)) ?? throw new TimeoutException("no close button");
            if (Id(p) == ZcSayDialog.PacketId) said.Add(Utf8(ZcSayDialog.Decode(p).Message));
            if (Id(p) == ZcCloseDialog.PacketId) break;
        }
        await c.Map.SendAsync(new CzCloseDialog { NpcId = npc });
        return said;
    }

    private int GiftCount(int charId) =>
        f.Server.Api.Player.GetDetail(new CallContext(Caller.System), charId).Value!.Items.Where(i => i.ItemId == PronteraGreeter.GiftItem).Sum(i => i.Amount);

    [Fact]
    public async Task TheGreeterTalksLikeAScriptNpcAndGivesItsGiftOnce()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var charId = (int)c.CharList!.Characters[0].Gid;
        var npc = (uint)Runtime.Npcs[Greeter];

        // shown on entering, with the same fields an rAthena NPC gets
        await c.Map!.DrainAsync(0.5);
        var shown = c.Map.Received.Where(p => Id(p) == ZcNotifyStandentry.PacketId).Select(p => ZcNotifyStandentry.Decode(p)).Single(e => e.Aid == npc);
        Assert.Equal(109, shown.Job);
        Assert.Equal(0x6, shown.Objecttype);
        Assert.Equal("迎賓員", Utf8(shown.UnitName));
        var unit = f.Server.World.Npcs.Get((int)npc)!;
        Assert.Equal(Greeter, unit.ExName);
        Assert.Equal(f.Server.World.Npcs.ByExName(Greeter), unit);

        var said = await TalkAsync(c, npc, 1);
        Assert.Equal(["[迎賓員]", "這顆蘋果送你，旅途愉快！"], said);
        Assert.Equal(1, GiftCount(charId));

        said = await TalkAsync(c, npc, 1); // once only
        Assert.Equal(["[迎賓員]", "你已經收過見面禮了。"], said);
        Assert.Equal(1, GiftCount(charId));
        // CZ_CLOSE_DIALOG gets no answer (clif_parse_NpcCloseClicked only resumes the script), so the test cannot wait
        // for a packet: the server reads it from the socket and ends the click on the map queue some time after
        // SendAsync returned. Asserting right away failed now and then in a full run (local batch 25), when GiftCount's
        // map-queue call got there before the packet was read. Wait for the click to end, as the relog test waits for
        // the logout.
        await TestWait.Until(() => !Runtime.IsBusy(charId));
        Assert.False(Runtime.IsBusy(charId));
        Assert.Null(f.Server.Api.Dialogs.Current(charId));
    }

    [Fact]
    public async Task TheGiftFlagIsACharacterVariableThatSurvivesARelog()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        var npc = (uint)Runtime.Npcs[Greeter];
        int charId;
        await using (var c = new TestClient(f))
        {
            await c.EnterMapAsync(user);
            charId = (int)c.CharList!.Characters[0].Gid;
            Assert.Equal(["[迎賓員]", "這顆蘋果送你，旅途愉快！"], await TalkAsync(c, npc, 1));
        }
        // logging out saves the character with its variables (char_var), then frees them
        await TestWait.Until(() => f.Server.World.OnlineByChar(charId) is null && !f.Server.ScriptVars.Vars.IsLoaded(charId));
        Assert.False(f.Server.ScriptVars.Vars.IsLoaded(charId));

        await using var again = new TestClient(f);
        await again.EnterMapAsync(user);
        var ctx = new CallContext(Caller.System, charId);
        Assert.Equal(1, f.Server.Api.Variables.Get(ctx, "contentgreetergift").Value); // read back from the database
        // without the apple only the flag remembers the gift
        Assert.True(f.Server.Api.Inventory.Take(ctx, new ItemAmount(PronteraGreeter.GiftItem, 1)).Ok);
        Assert.Equal(["[迎賓員]", "你已經收過見面禮了。"], await TalkAsync(again, npc, 1));
        Assert.Equal(0, GiftCount(charId));
    }

    [Fact]
    public void ANameDefinedByAnRathenaScriptIsRefused()
    {
        Assert.NotNull(f.Server.World.Npcs.ByExName("Smile Assistance#prt")); // the rAthena NPC
        using var setup = ContentSetup.Create(f.Server.World, f.Server.Api, f.Server.Npcs, _ => { });
        var ex = Assert.Throws<ContentLoadException>(() => setup.Runtime.LoadModules([typeof(ClashingContentModule)], "test"));
        var error = Assert.Single(ex.Errors);
        Assert.Contains("'Smile Assistance#prt' is already defined by the rAthena NPC at npc/", error);
        Assert.Empty(setup.Runtime.Npcs);
        Assert.NotEqual("Imposter", f.Server.World.Npcs.ByExName("Smile Assistance#prt")!.DisplayName);
    }

    [Fact]
    public async Task ReloadingTheContentClosesTheDialogAndReplacesTheNpc()
    {
        // the shared server's content switches to a folder with a copy of RoServer.Content.dll, then back
        var dir = Path.Combine(Path.GetTempPath(), "ro_content_it_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        File.Copy(ContentSetup.BuiltInAssembly().Location, Path.Combine(dir, "RoServer.Content.dll"));
        try
        {
            Runtime.LoadFolder(dir);
            var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
            await using var c = new TestClient(f);
            await c.EnterMapAsync(user);
            var charId = (int)c.CharList!.Characters[0].Gid;
            var before = (uint)Runtime.Npcs[Greeter];
            await c.Map!.DrainAsync(0.3);

            // the player waits on the greeter's first page
            await c.Map.SendAsync(new CzContactnpc { NpcId = before, Type = 1 });
            await c.Map.ExpectAsync(ZcWaitDialog.PacketId);
            Assert.True(Runtime.IsBusy(charId));

            Assert.Null(Runtime.Reload());
            // the server ends the dialog with the close button like pc_close_npc(sd, 1) (user decision 2026-12-21, R7)
            Assert.Equal(before, ZcCloseDialog.Decode(await c.Map.ExpectAsync(ZcCloseDialog.PacketId)).NpcId);
            Assert.Equal(before, ZcNotifyVanish.Decode(await c.Map.ExpectAsync(ZcNotifyVanish.PacketId)).Gid);
            var after = (uint)Runtime.Npcs[Greeter];
            Assert.NotEqual(before, after);
            var appear = await c.Map.ExpectAsync(ZcNotifyStandentry.PacketId);
            Assert.Equal(after, ZcNotifyStandentry.Decode(appear).Aid);
            Assert.Null(f.Server.World.Npcs.Get((int)before));
            Assert.False(Runtime.IsBusy(charId));
            Assert.Null(f.Server.Api.Dialogs.Current(charId));

            // the new NPC talks
            var said = await TalkAsync(c, after, 2);
            Assert.Empty(said);
        }
        finally
        {
            Runtime.Load([ContentSetup.BuiltInAssembly()], "RoServer.Content");
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }
}
