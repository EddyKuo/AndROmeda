// GM commands ported in local batch 26 (rathena src/map/atcommand.cpp, commit 1c33058): @go, @load, @recall,
// @recallall, @guildrecall, @partyrecall, @showmobs, @trait_all, @clonestat, and the hide_session / who_display_aid
// checks of @where and @who (with @who2, @who3, @whomap*). Typed in chat they go through conf/groups.yml like the other
// commands; the MCP path (GameServer.Gm) runs them for any character.
using System.Buffers.Binary;
using System.Text;
using RoServer.GameApi;
using RoServer.Bootstrap;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection3.Name)]
public sealed class GmLocalBatch26Tests(ServerFixture f)
{
    private const int MfNoWarp = 13, MfNoWarpTo = 34, MfNoGo = 22, PcPermWarpAnywhere = 10;
    private static readonly CallContext System = new(Caller.System);

    private async Task<(TestClient Client, int CharId)> EnterAsync(int group, string map = "prontera", int x = 156, int y = 191)
    {
        var user = await f.NewAccountWithCharAsync(map, x, y, group);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.5);
        return (c, (int)c.CharList!.Characters[0].Gid);
    }

    private static async Task<List<string>> ChatLinesAsync(TestClient c) =>
        [.. (await c.Map!.DrainAsync(1)).Where(b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcNotifyPlayerchat.PacketId)
            .Select(b => Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(b).Message).TrimEnd('\0'))];

    private MapPosition Pos(int cid) => f.Server.Api.Player.Get(System, cid).Value!.Position;
    private string Name(int cid) => f.Server.Api.Player.Get(System, cid).Value!.Name;
    private Task<GmCommandResult> Run(int cid, string text, int level = 99) => f.Server.Gm.RunAsync(Caller.Gm(1, level), cid, text);

    [Fact]
    public async Task GoUsesTheTownTableAndTheFlagsAndOnlyGroupsWithTheCommand()
    {
        // ACMD_FUNC(go) (atcommand.cpp:2104-2306); groups.yml gives @go to group 1 (Super Player) and up
        var (c, cid) = await EnterAsync(group: 1);
        await using var _ = c;
        await c.SayAsync("@go");
        var lines = await ChatLinesAsync(c);
        Assert.Equal("Invalid location number, or name.", lines[0]);
        Assert.Equal("Params: <city name|number>", lines[1]); // atcommand_help_string (conf/atcommands.yml)
        Assert.Equal("@go failed.", lines[^1]);
        await c.SayAsync("@go izl");
        Assert.Equal(["Warped."], await ChatLinesAsync(c));
        Assert.Equal(new MapPosition("izlude", 128, 146), Pos(cid)); // RENEWAL cell
        await c.Map!.SendAsync(new CzNotifyActorinit());
        await c.Map.DrainAsync(0.5);
        try
        {
            Assert.True(f.Server.Api.World.SetMapFlag(System, "izlude", MfNoGo, 1).Ok);
            await c.SayAsync("@go 0");
            Assert.Equal(["You cannot use @go on this map."], await ChatLinesAsync(c)); // return 0: no "failed."
            Assert.True(f.Server.Api.World.SetMapFlag(System, "izlude", MfNoGo, 0).Ok);
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfNoWarpTo, 1).Ok);
            await c.SayAsync("@go 0");
            Assert.Equal(["You are not authorized to warp to this map.", "@go failed."], await ChatLinesAsync(c));
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfNoWarpTo, 0).Ok);
            Assert.True(f.Server.Api.World.SetMapFlag(System, "izlude", MfNoWarp, 1).Ok);
            await c.SayAsync("@go 0");
            Assert.Equal(["You are not authorized to warp from your current map.", "@go failed."], await ChatLinesAsync(c));
        }
        finally
        {
            f.Server.Api.World.SetMapFlag(System, "izlude", MfNoGo, 0);
            f.Server.Api.World.SetMapFlag(System, "prontera", MfNoWarpTo, 0);
            f.Server.Api.World.SetMapFlag(System, "izlude", MfNoWarp, 0);
        }
        // a name the table does not know keeps atoi's 0: Prontera
        await c.SayAsync("@go nosuchtown");
        Assert.Equal(["Warped."], await ChatLinesAsync(c));
        Assert.Equal(new MapPosition("prontera", 156, 191), Pos(cid));

        // group 0 does not have @go: the line is chat
        var (p, _) = await EnterAsync(group: 0);
        await using var __ = p;
        await p.SayAsync("@go 5");
        Assert.Equal([$"{p.Name} : @go 5"], await ChatLinesAsync(p));
    }

    [Fact]
    public async Task LoadGoesToTheSavePointUnlessAFlagSaysNo()
    {
        // ACMD_FUNC(load) (atcommand.cpp:977-1000): msg 249 for MF_NOWARPTO on the save map, 248 for MF_NOWARP here
        var (c, cid) = await EnterAsync(group: 0);
        await using var _ = c;
        Assert.True(f.Server.Api.Movement.SetSavePoint(new CallContext(Caller.System, cid), new MapPosition("izlude", 128, 114)).Ok);
        try
        {
            Assert.True(f.Server.Api.World.SetMapFlag(System, "izlude", MfNoWarpTo, 1).Ok);
            Assert.Equal("You are not authorized to warp to your save map.\n@load failed.", (await Run(cid, "@load")).Message);
            Assert.True(f.Server.Api.World.SetMapFlag(System, "izlude", MfNoWarpTo, 0).Ok);
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfNoWarp, 1).Ok);
            Assert.Equal("You are not authorized to warp from your current map.\n@return failed.", (await Run(cid, "@return")).Message);
        }
        finally
        {
            f.Server.Api.World.SetMapFlag(System, "izlude", MfNoWarpTo, 0);
            f.Server.Api.World.SetMapFlag(System, "prontera", MfNoWarp, 0);
        }
        var r = await Run(cid, "@load");
        Assert.Equal((true, "Warping to save point."), (r.Ok, r.Message));
        Assert.Equal(new MapPosition("izlude", 128, 114), Pos(cid));
    }

    [Fact]
    public async Task RecallBringsPlayersAndChecksGroupLevelsAndFlags()
    {
        // ACMD_FUNC(recall) (atcommand.cpp:3377-3420), recallall (4181-4221), guildrecall (4226-4281), partyrecall (4286-4340)
        var (gm, gid) = await EnterAsync(group: 10); // Law Enforcement: level 2, any_warp
        await using var _ = gm;
        var (b, bid) = await EnterAsync(group: 0, map: "izlude", x: 128, y: 114);
        await using var __ = b;
        var (ad, adid) = await EnterAsync(group: 99, map: "izlude", x: 130, y: 114);
        await using var ___ = ad;
        var bname = Name(bid);

        Assert.Equal("Please enter a player name (usage: @recall <char name/ID>).\n@recall failed.", (await Run(gid, "@recall")).Message);
        Assert.Equal("Character not found.\n@recall failed.", (await Run(gid, "@recall nobody_here_at_all")).Message);
        Assert.Equal("Your GM level doesn't authorize you to perform this action on the specified player.\n@recall failed.",
            (await Run(gid, $"@recall {Name(adid)}")).Message); // level 2 < 99
        Assert.True(f.Server.Api.Player.SetPermission(System, gid, PcPermWarpAnywhere, false).Ok);
        try
        {
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfNoWarpTo, 1).Ok);
            Assert.Equal("You are not authorized to warp someone to this map.\n@recall failed.", (await Run(gid, $"@recall {bname}")).Message);
            Assert.Equal("You are not authorized to warp someone to your current map.\n@recallall failed.", (await Run(gid, "@recallall")).Message);
            Assert.Equal("You are not authorized to warp someone to your current map.\n@partyrecall failed.", (await Run(gid, "@partyrecall x")).Message);
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfNoWarpTo, 0).Ok);
            Assert.True(f.Server.Api.World.SetMapFlag(System, "izlude", MfNoWarp, 1).Ok);
            Assert.Equal("You are not authorized to warp this player from their map.\n@recall failed.", (await Run(gid, $"@recall {bname}")).Message);
            // @recallall counts the ones it may not move
            var all = (await Run(gid, "@recallall")).Message.Split('\n');
            Assert.Equal("All characters recalled!", all[0]);
            Assert.StartsWith("Because you are not authorized to warp from some maps, ", all[1]);
            Assert.Equal("izlude", Pos(bid).Map);
        }
        finally
        {
            f.Server.Api.World.SetMapFlag(System, "prontera", MfNoWarpTo, 0);
            f.Server.Api.World.SetMapFlag(System, "izlude", MfNoWarp, 0);
        }
        var r = await Run(gid, $"@recall {bname}");
        Assert.Equal((true, $"{bname} recalled!"), (r.Ok, r.Message));
        Assert.Equal(Pos(gid), Pos(bid));
        Assert.Equal("@recall failed.", (await Run(gid, $"@recall {bname}")).Message); // already on the cell

        // @partyrecall: party_searchname without case, then the members of a group level not above the caller's
        var party = "pt" + Guid.NewGuid().ToString("N")[..8];
        Assert.True((await f.Server.Api.Social.Create(new CallContext(Caller.System, bid), party, false, false)).Ok);
        Assert.Equal(0, (await f.Server.Api.Movement.WarpPlayer(System, bid, new MapPosition("izlude", 128, 114), 3)).Value);
        r = await Run(gid, $"@partyrecall {party.ToUpperInvariant()}");
        Assert.Equal((true, $"All online characters of the {party} party have been recalled to your position."), (r.Ok, r.Message));
        Assert.Equal(Pos(gid), Pos(bid));
        Assert.Equal("Incorrect name/ID, or no one from the specified party is online.\n@partyrecall failed.", (await Run(gid, "@partyrecall no_such_party_x")).Message);
        Assert.Equal("Please enter a guild name/ID (usage: @guildrecall <guild_name/ID>).\n@guildrecall failed.", (await Run(gid, "@guildrecall")).Message);
        Assert.Equal("Incorrect name/ID, or no one from the specified guild is online.\n@guildrecall failed.", (await Run(gid, "@guildrecall no_such_guild_x")).Message);
    }

    [Fact]
    public async Task WhereAndWhoHideHigherGroupsWithHideSession()
    {
        // ACMD_FUNC(where) (atcommand.cpp:652-676) and ACMD_FUNC(who) (767-873): hide_session hides a player of a higher
        // group level unless the caller has who_display_aid (@where); @who also hides @hide players of a higher level
        var (p, pid) = await EnterAsync(group: 0);
        await using var _ = p;
        var (le, leid) = await EnterAsync(group: 10); // hide_session, who_display_aid, level 2
        await using var __ = le;
        var (ad, adid) = await EnterAsync(group: 99, x: 150, y: 150);
        await using var ___ = ad;
        string pname = Name(pid), lename = Name(leid), adname = Name(adid);

        Assert.Equal("Character not found.\n@where failed.", (await Run(pid, $"@where {lename}")).Message);
        Assert.Equal($"{pname} prontera 156 191", (await Run(pid, $"@where {pname}")).Message);
        Assert.Equal("Character not found.\n@where failed.", (await Run(pid, $"@where {pname.ToLowerInvariant()}")).Message); // strncmp; the name starts with "C", the rest may be digits only
        Assert.Equal($"{adname} prontera 150 150", (await Run(leid, $"@where {adname}")).Message); // who_display_aid

        Assert.Equal("No player found.", (await Run(pid, $"@who {lename}")).Message);
        var who = (await Run(leid, $"@whois {lename}")).Message.Split('\n');
        Assert.Equal("1 player found.", who[1]);
        Assert.Contains("(Law Enforcement)", who[0]);
        Assert.StartsWith($"Name: {lename}", who[0]);
        var who3 = (await Run(leid, $"@who3 {pname}")).Message.Split('\n');
        Assert.StartsWith($"(CID:{pid}/AID:", who3[0]);
        Assert.Contains("| Location: prontera 156 191", who3[0]);
        Assert.StartsWith("Name: ", (await Run(pid, $"@who3 {pname}")).Message); // no who_display_aid
        var who2 = (await Run(leid, $"@whomap2 prontera {pname}")).Message.Split('\n');
        Assert.Contains("| Lv:1/1 | Job: Novice", who2[0]);
        Assert.Equal("1 player found in map 'prontera'.", who2[1]);
        Assert.Equal("No player found in map 'izlude'.", (await Run(leid, $"@whomap izlude {pname}")).Message);
    }

    [Fact]
    public async Task ShowMobsMarksMonstersOnTheMinimap()
    {
        // ACMD_FUNC(showmobs) (atcommand.cpp:8241-8296)
        var (c, cid) = await EnterAsync(group: 99, x: 60, y: 60);
        await using var _ = c;
        var map = Pos(cid).Map;
        Assert.Equal(2, f.Server.Api.Monster.Spawn(new CallContext(Caller.System, cid), new MonsterSpawn(map, 62, 62, "1002", 2)).Value!.Count);
        await c.Map!.DrainAsync(0.5);
        await c.SayAsync("@showmobs 1002");
        var got = await c.Map.DrainAsync(1);
        var chat = got.Where(b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcNotifyPlayerchat.PacketId)
            .Select(b => Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(b).Message).TrimEnd('\0')).ToList();
        Assert.Equal([$"Mob Search... Poring {map}"], chat);
        var marks = got.Where(b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcCompass.PacketId).Select(b => ZcCompass.Decode(b)).ToList();
        Assert.True(marks.Count >= 2);
        Assert.Equal(Enumerable.Range(1, marks.Count), marks.Select(m => (int)m.MarkId));
        await c.SayAsync("@showmobs 1039"); // Baphomet: the Admin group has no show_bossmobs
        Assert.Equal(["Can't show boss mobs!"], await ChatLinesAsync(c));
        await c.SayAsync("@showmobs nosuchmob");
        Assert.Equal(["Invalid mob id nosuchmob!"], await ChatLinesAsync(c));
        await c.SayAsync("@showmobs");
        Assert.Equal(["@showmobs failed."], await ChatLinesAsync(c));
    }

    [Fact]
    public async Task TraitAllAndCloneStatAnswerLikeRathena()
    {
        // ACMD_FUNC(trait_all) (atcommand.cpp:3090-3157), ACMD_FUNC(clonestat) (10929-11026)
        var (c, cid) = await EnterAsync(group: 99);
        await using var _ = c;
        var (p, pid) = await EnterAsync(group: 0);
        await using var __ = p;
        await c.SayAsync("@trait_all");
        Assert.Equal(["This command is unavailable to non-4th class.", "@trait_all failed."], await ChatLinesAsync(c));
        await c.SayAsync("@alltraits 5");
        Assert.Equal(["This command is unavailable to non-4th class.", "@alltraits failed."], await ChatLinesAsync(c));
        await c.SayAsync("@clonestat");
        Assert.Equal(["Usage: @clonestat <char name/ID>", "@clonestat failed."], await ChatLinesAsync(c));
        await c.SayAsync($"@stclone {c.Name}");
        Assert.Equal(["Cannot clone your own status.", "@stclone failed."], await ChatLinesAsync(c));
        await c.SayAsync($"@clonestat {pid}");
        Assert.Equal(["Clone 'status' is done."], await ChatLinesAsync(c));
        Assert.Equal("Cannot clone status from this player.\n@clonestat failed.", (await Run(pid, $"@clonestat {c.Name}")).Message);
    }
}
