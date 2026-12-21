// ro_server's free teleport NPC outside Prontera's south gate (data/import/npc/warper_tw.txt, made by
// tools/datagen/build_warper_npc.py). ro_server only, not in twRO or rAthena: 227-csharp-server-prd.md 「刻意不同」.
using System.Text;
using System.Text.RegularExpressions;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection2.Name)]
public sealed partial class WarperNpcTests(ServerFixture f)
{
    private const string Map = "prt_fild08";
    private const int NpcX = 166, NpcY = 372;

    private static ushort Id(byte[] p) => BitConverter.ToUInt16(p, 0);

    private string ScriptFile => Path.Combine(f.Config.Resolve("data/import"), "npc", "warper_tw.txt");

    private Npc Warper() =>
        Assert.Single(f.Server.World.Npcs.All, n => n.ExName.EndsWith("#tw_warper", StringComparison.Ordinal));

    private static string[] Options(byte[] packet) =>
        Encoding.UTF8.GetString(UpToNul(ZcMenuList.Decode(packet).Menu)).Split(':');

    private static byte[] UpToNul(byte[] b) => Array.IndexOf(b, (byte)0) is var i and >= 0 ? b[..i] : b;

    private static int Pick(string[] options, string text)
    {
        var i = Array.FindIndex(options, o => o.Contains(text, StringComparison.Ordinal));
        Assert.True(i >= 0, $"no option with {text}: {string.Join(" | ", options)}");
        return i + 1;
    }

    private async Task<(TestClient C, Player P)> StandNextToWarperAsync()
    {
        var user = await f.NewAccountWithCharAsync(Map, NpcX, NpcY - 2);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var p = f.Server.World.OnlineByChar((int)c.CharList!.Characters[0].Gid)!;
        await TestWait.Until(() => p.OnMap && p.Map is not null);
        await c.Map!.DrainAsync(0.5);
        return (c, p);
    }

    /// <summary>The NPC stands outside the south gate, off every warp, with the twRO teleporter sprite.</summary>
    [Fact]
    public async Task TheWarperStandsOutsidePronterasSouthGate()
    {
        var npc = Warper();
        Assert.Equal((Map, NpcX, NpcY), (npc.Map!.Name, npc.X, npc.Y));
        Assert.Equal("免費傳送師#tw_warper", Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(npc.DisplayName))); // the client shows the part before #
        var map = f.Server.World.Map(Map)!;
        Assert.True(map.Cells.Walkable(NpcX, NpcY));
        Assert.False(await map.Actor.Ask(() => map.IsNpcCell(NpcX, NpcY))); // not on prtf004 (167..173 x 376..380)
    }

    /// <summary>城鎮 → 山岳之都 斐揚: free (zeny unchanged), lands on payon 162,233 (@go's Payon cell), and remembers it.</summary>
    [Fact]
    public async Task TownsPayonWarpsThereForFree()
    {
        var npc = Warper();
        var (c, p) = await StandNextToWarperAsync();
        await using var _ = c;
        var zeny = p.Character.Zeny;

        await c.Map!.SendAsync(new CzContactnpc { NpcId = (uint)npc.Id, Type = 1 });
        var main = Options(await c.Map.ExpectAsync(ZcMenuList.PacketId));
        Assert.Equal(["城鎮", "野外", "迷宮", "離開"], main); // no 上次傳送 before the first trip
        await c.Map.SendAsync(new CzChooseMenu { NpcId = (uint)npc.Id, Choice = (byte)Pick(main, "城鎮") });
        var towns = Options(await c.Map.ExpectAsync(ZcMenuList.PacketId));
        Assert.True(towns.Length <= 40, $"{towns.Length} options");
        await c.Map.SendAsync(new CzChooseMenu { NpcId = (uint)npc.Id, Choice = (byte)Pick(towns, "（payon）") });

        var move = ZcNpcackMapmove.Decode(await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId));
        Assert.Equal("payon.gat", Encoding.ASCII.GetString(UpToNul(move.MapName)));
        Assert.Equal((162, 233), (move.X, move.Y));
        await c.Map.SendAsync(new CzNotifyActorinit());
        await c.Map.ExpectAsync(ZcMappropertyR2.PacketId);
        await TestWait.Until(() => p.Map?.Name == "payon");
        Assert.Equal(("payon", 162, 233), (p.Map!.Name, p.X, p.Y));
        Assert.Equal(zeny, p.Character.Zeny);
        await TestWait.Until(() => !f.Server.Npcs!.Runtime.IsBusy(p.CharId));
    }

    /// <summary>離開 says goodbye and closes; the client's close ends the script.</summary>
    [Fact]
    public async Task LeaveClosesTheDialog()
    {
        var npc = Warper();
        var (c, p) = await StandNextToWarperAsync();
        await using var _ = c;

        await c.Map!.SendAsync(new CzContactnpc { NpcId = (uint)npc.Id, Type = 1 });
        var main = Options(await c.Map.ExpectAsync(ZcMenuList.PacketId));
        await c.Map.SendAsync(new CzChooseMenu { NpcId = (uint)npc.Id, Choice = (byte)Pick(main, "離開") });
        await c.Map.ExpectAsync(ZcCloseDialog.PacketId);
        Assert.True(f.Server.Npcs!.Runtime.IsBusy(p.CharId));
        await c.Map.SendAsync(new CzCloseDialog { NpcId = (uint)npc.Id });
        await TestWait.Until(() => !f.Server.Npcs!.Runtime.IsBusy(p.CharId));
        Assert.Equal((Map, NpcX, NpcY - 2), (p.Map!.Name, p.X, p.Y));
    }

    [GeneratedRegex("""\tsetarray \.@m\$, (.*);\n\tsetarray \.@n\$, .*;\n\tsetarray \.@x, (.*);\n\tsetarray \.@y, (.*);""")]
    private static partial Regex DestinationRows();

    /// <summary>
    /// Every destination is a map the server loaded and its cell is walkable and outside every warp and OnTouch area
    /// (a warp there would move the player on at LoadEnd, npc_touch_area_allnpc); every menu stays under 40 options.
    /// </summary>
    [Fact]
    public async Task EveryDestinationIsALoadedMapAndAWalkableCellOffTheWarps()
    {
        var text = (await File.ReadAllTextAsync(ScriptFile)).Replace("\r\n", "\n");
        var dests = new List<(string Map, int X, int Y)>();
        foreach (Match m in DestinationRows().Matches(text))
        {
            var maps = Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\"").Select(g => g.Groups[1].Value).ToArray();
            var xs = m.Groups[2].Value.Split(", ").Select(int.Parse).ToArray();
            var ys = m.Groups[3].Value.Split(", ").Select(int.Parse).ToArray();
            Assert.Equal(maps.Length, xs.Length);
            Assert.Equal(maps.Length, ys.Length);
            dests.AddRange(maps.Select((map, i) => (map, xs[i], ys[i])));
        }
        Assert.True(dests.Count > 300, $"{dests.Count} destinations");
        Assert.Equal(dests.Count, dests.Select(d => d.Map).Distinct().Count());

        var bad = new List<string>();
        foreach (var (name, x, y) in dests)
        {
            var map = f.Server.World.Map(name);
            if (map is null) { bad.Add($"{name}: not loaded"); continue; }
            if (!map.Cells.Walkable(x, y)) bad.Add($"{name},{x},{y}: not walkable");
            else if (await map.Actor.Ask(() => map.IsNpcCell(x, y))) bad.Add($"{name},{x},{y}: in a warp or OnTouch area");
        }
        Assert.Empty(bad);

        foreach (Match m in Regex.Matches(text, "select\\(\"([^\"]*)\""))
            Assert.True(m.Groups[1].Value.Split(':').Length <= 40, m.Groups[1].Value);
    }
}
