// The order a player loading a map is shown the units around (clif_getareachar through map_foreachinallarea,
// upstream/rathena/src/map/clif.cpp:5573-5598 and map.cpp:868-894, commit 1c33058): rathena's map blocks, each block's
// list newest first (map_addblock, map.cpp:442-451). World/MapInstance.Blocks.cs.
using System.Text;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection6.Name)]
public sealed class BlockOrderWireTests(ServerFixture f)
{
    private static ushort Id(byte[] p) => BitConverter.ToUInt16(p, 0);

    private (int X, int Y) Walkable(string map, int x, int y)
    {
        var cells = f.Server.World.Data.Maps[map];
        for (var r = 0; r < 10; r++)
            for (var dy = -r; dy <= r; dy++)
                for (var dx = -r; dx <= r; dx++)
                    if (cells.Walkable(x + dx, y + dy)) return (x + dx, y + dy);
        throw new InvalidOperationException("no walkable cell");
    }

    private async Task<List<uint>> ShownOnEnterAsync(string map, int x, int y)
    {
        var (wx, wy) = Walkable(map, x, y);
        var user = await f.NewAccountWithCharAsync(map, wx, wy);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.5);
        return [.. c.Map.Received.Where(p => Id(p) == ZcNotifyStandentry.PacketId).Select(p => ZcNotifyStandentry.Decode(p).Aid)];
    }

    /// <summary>
    /// geffen 203,146 holds two Citizens: npc/cities/geffen.txt:1409 and npc/quests/lvl4_weapon_quest.txt:1664. The
    /// quest file loads later (npc/scripts_athena.conf:41 and :240), so Citizen#lv4-1 heads the block's list and is
    /// sent first; the client then picks it when the cell is clicked (2026-12-18 npc10).
    /// </summary>
    [Fact]
    public async Task GeffenShowsTheLaterLoadedCitizenFirst()
    {
        var npcs = f.Server.World.Npcs.All.Where(n => n.MapName == "geffen" && n.X == 203 && n.Y == 146).ToList();
        var quest = Assert.Single(npcs, n => n.ExName == "Citizen#lv4-1");
        var city = Assert.Single(npcs, n => n.ExName != "Citizen#lv4-1" && Encoding.Latin1.GetString(n.Spawn.Name).StartsWith("Citizen"));
        var shown = await ShownOnEnterAsync("geffen", 203, 141);
        var iq = shown.IndexOf((uint)quest.Id);
        var ic = shown.IndexOf((uint)city.Id);
        Assert.True(iq >= 0 && ic >= 0, $"{iq} {ic}");
        Assert.True(iq < ic, $"Citizen#lv4-1 at {iq}, Citizen at {ic}");
    }

    /// <summary>
    /// npc_enable_target (npc.cpp:1035-1116) only hides a disabled NPC: it stays in its block (map_delblock is not
    /// called), so enabled again it is sent where it was, not first. Three NPCs in one block loaded A, B, C are found
    /// C, B, A; B disabled and enabled is still between them.
    /// </summary>
    [Fact]
    public async Task ADisabledNpcKeepsItsPlaceInTheBlock()
    {
        var file = Path.Combine(Path.GetTempPath(), $"ro_blockorder_{Guid.NewGuid():N}.txt");
        string[] names = ["BlkA#bo", "BlkB#bo", "BlkC#bo"];
        await File.WriteAllTextAsync(file, string.Concat(names.Select((n, i) =>
            $"geffen,{200 + i},{136 + i},4\tscript\t{n}\t4_F_KAFRA1,{{\n\tend;\n}}\n")));
        var admin = Caller.Gm(1, 99);
        try
        {
            var load = await f.Server.Gm.RunAsync(admin, 0, $"@reloadnpcfile {file}");
            Assert.True(load.Ok, load.Message);
            var ids = names.Select(n => (uint)f.Server.World.Npcs.ByExName(n)!.Id).ToArray();
            Assert.Equal("NPC Disabled.", (await f.Server.Gm.RunAsync(admin, 0, "@hidenpc BlkB#bo")).Message);
            await TestWait.Until(() => f.Server.World.Npcs.ByExName("BlkB#bo")!.IsInvisible);
            Assert.Equal("NPC Enabled.", (await f.Server.Gm.RunAsync(admin, 0, "@shownpc BlkB#bo")).Message);
            await TestWait.Until(() => !f.Server.World.Npcs.ByExName("BlkB#bo")!.IsInvisible);
            var shown = await ShownOnEnterAsync("geffen", 203, 141);
            Assert.Equal([ids[2], ids[1], ids[0]], shown.Where(ids.Contains));
        }
        finally
        {
            File.Delete(file);
            await f.Server.Gm.RunAsync(admin, 0, $"@reloadnpcfile {file}"); // the file is gone: its NPCs are unloaded
        }
    }
}
