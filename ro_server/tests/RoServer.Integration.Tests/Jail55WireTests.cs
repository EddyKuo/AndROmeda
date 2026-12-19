// jail55: @jail, @unjail / @discharge, @jailfor and @jailtime typed in chat, with a relog in jail. Expected answers come
// from rathena (commit 1c33058), GPL-3.0: atcommand.cpp:5554-5722 and conf/msg_conf/map_msg.conf 117-121, 400, 402, 702,
// 1134-1142; pc_jail (pc.cpp:15671-15701) and SC_JAILED (status.cpp:11704-11720, 13769-13772) for the warps; sc_data keeps
// SC_JAILED over the relog (chrif_save_scdata / chrif_load_scdata). Live batch 49 (438-ro-server-acceptance.md, mj) found @unjail missing.
using System.Buffers.Binary;
using System.Text;
using RoServer.Core.Status;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection4.Name)]
public sealed class Jail55WireTests(ServerFixture f)
{
    private static ushort Id(byte[] b) => BinaryPrimitives.ReadUInt16LittleEndian(b);

    private static List<string> Lines(List<byte[]> packets) => packets.Where(b => Id(b) == ZcNotifyPlayerchat.PacketId)
        .Select(b => Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(b).Message).TrimEnd('\0')).ToList();

    /// <summary>Says text and collects the chat lines until one contains <paramref name="expect"/>.</summary>
    private static async Task<List<string>> SayAsync(TestClient c, string text, string expect)
    {
        await c.SayAsync(text);
        return Lines(await c.Map!.DrainAsync(0.5, all => Lines(all).Any(l => l.Contains(expect))));
    }

    /// <summary>The ZC_NPCACK_MAPMOVE and the chat line the player gets, the move answered with CZ_NOTIFY_ACTORINIT.</summary>
    private static async Task<(string Map, int X, int Y, List<string> Lines)> MovedAsync(TestClient c, string expect)
    {
        var all = await c.Map!.DrainAsync(0.5, a => a.Any(b => Id(b) == ZcNpcackMapmove.PacketId) && Lines(a).Contains(expect));
        var move = ZcNpcackMapmove.Decode(all.First(b => Id(b) == ZcNpcackMapmove.PacketId));
        await c.Map.SendAsync(new CzNotifyActorinit());
        var map = Encoding.ASCII.GetString(move.MapName).TrimEnd('\0');
        return (map, move.X, move.Y, Lines(all));
    }

    [Fact]
    public async Task JailCommandsFromChatAndTheJailOutlastsARelog()
    {
        var gmUser = await f.NewAccountWithCharAsync("izlude", 128, 110, 99);
        var plUser = await f.NewAccountWithCharAsync("izlude", 130, 110, 1); // Super Player: @jailtime
        await using var gm = new TestClient(f);
        await gm.EnterMapAsync(gmUser);
        var pl = new TestClient(f);
        await pl.EnterMapAsync(plUser);
        await gm.Map!.DrainAsync(0.5);
        await pl.Map!.DrainAsync(0.5);
        var name = "C" + plUser[1..];
        var cid = (int)pl.CharList!.Characters[0].Gid;

        Assert.Contains("Please enter a player name (usage: @jail <char_name>).", await SayAsync(gm, "@jail", "@jail failed."));
        Assert.Contains("This player is not in jail.", await SayAsync(gm, "@unjail " + name, "failed."));
        Assert.Contains("You are not in jail.", await SayAsync(pl, "@jailtime", "@jailtime failed.")); // groups.yml: group 1 and up

        // @jail: sec_pri 49,75 or 24,75 with no end
        Assert.Contains("Player warped to jail.", await SayAsync(gm, "@jail " + name, "Player warped to jail."));
        var (map, x, y, lines) = await MovedAsync(pl, "You have been placed in jail by a GM.");
        Assert.Equal("sec_pri.gat", map);
        Assert.Contains((x, y), new[] { (49, 75), (24, 75) });
        Assert.Contains("You have been placed in jail by a GM.", lines);
        var again = await SayAsync(gm, "@jail " + name, "@jail failed.");
        Assert.Equal(["Player warped to jail.", "@jail failed."], again); // already jailed
        Assert.Contains("You have been jailed indefinitely.", await SayAsync(pl, "@jailtime", "indefinitely"));

        // @jailfor on a jail with no end: the new time, no lines
        await gm.SayAsync("@jailfor +10mn " + name);
        var none = Lines(await gm.Map.DrainAsync(1));
        Assert.DoesNotContain(none, l => l.Contains("failed"));
        var left = await SayAsync(pl, "@jailtime", "Release date is: ");
        Assert.Equal("You will remain in jail for 0 years, 0 months, 0 days, 0 hours and 10 minutes", left[0]);
        left = await SayAsync(gm, "#jailtime " + name, "Release date is: "); // the charcommand: another character's time
        Assert.Equal("You will remain in jail for 0 years, 0 months, 0 days, 0 hours and 10 minutes", left[0]);
        // @jailfor on a jail with an end adds to it
        var added = await SayAsync(gm, "@jailfor +1h " + name, "Release date is: ");
        Assert.Equal("This player is now in jail for 0 years, 0 months, 0 days, 1 hours and 10 minutes", added[0]);
        Assert.StartsWith("Release date is: ", added[1]);
        var told = Lines(await pl.Map.DrainAsync(0.5, a => Lines(a).Any(l => l.StartsWith("Release date is: "))));
        Assert.Contains("You are now in jail for 0 years, 0 months, 0 days, 1 hours and 10 minutes", told);

        Assert.Equal(["Invalid time for jail command.",
            "Time parameter format is +/-<value> to alter. y/a = Year, m = Month, d/j = Day, h = Hour, n/mn = Minute, s = Second.",
            "@jailfor failed."], await SayAsync(gm, "@jailfor 5 " + name, "@jailfor failed."));
        Assert.Contains("Usage: @jailfor <time> <character name>", await SayAsync(gm, "@jailfor +5mn", "@jailfor failed."));

        // relog: saved in jail with SC_JAILED (sc_data), and still there after the login
        await pl.DisposeAsync();
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is null);
        pl = new TestClient(f);
        await pl.EnterMapAsync(plUser);
        var back = f.Server.World.OnlineByChar(cid)!;
        await TestWait.Until(() => back.OnMap);
        Assert.Equal("sec_pri", back.Map!.Name);
        var jailed = await back.Map.Actor.Ask(() => back.Sc.Get(Sc.Jailed));
        Assert.Equal(70, jailed!.Val1);
        await pl.Map!.DrainAsync(0.5);

        // @discharge (the @unjail alias): back where the jail began
        Assert.Contains("Player unjailed.", await SayAsync(gm, "@discharge " + name, "Player unjailed."));
        (map, x, y, lines) = await MovedAsync(pl, "A GM has discharged you from jail.");
        Assert.Equal(("izlude.gat", 130, 110), (map, x, y));
        Assert.Contains("A GM has discharged you from jail.", lines);
        Assert.Contains("You are not in jail.", await SayAsync(pl, "@jailtime", "@jailtime failed."));
        Assert.Equal(["Invalid time for jail command.", "@jailfor failed."], await SayAsync(gm, "@jailfor -5mn " + name, "@jailfor failed."));
        await pl.DisposeAsync();
    }
}
