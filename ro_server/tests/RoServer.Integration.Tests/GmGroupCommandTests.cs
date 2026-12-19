// GM commands typed in chat go through conf/groups.yml (Core/Data/PlayerGroupDb.cs, Host/Network/MapServer.cs OnChat):
// a command the group cannot use is sent as normal chat, like is_atcommand returning false
// (rathena src/map/atcommand.cpp:11976-11982 (MF_NOCOMMAND), 12064-12088, src/map/pc_groups.cpp:325-343, commit 1c33058).
using System.Buffers.Binary;
using System.Text;
using RoServer.GameApi;
using RoServer.Bootstrap;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection2.Name)]
public sealed class GmGroupCommandTests(ServerFixture f)
{
    private async Task<(TestClient Client, int CharId)> EnterAsync(int group)
    {
        var user = await f.NewAccountWithCharAsync(group: group);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.5);
        return (c, (int)c.CharList!.Characters[0].Gid);
    }

    private int Count(int charId, int itemId) =>
        f.Server.Api.Player.GetDetail(new CallContext(Caller.System), charId).Value!.Items.Where(i => i.ItemId == itemId).Sum(i => i.Amount);

    private static async Task<List<string>> ChatLinesAsync(TestClient c) => Lines(await c.Map!.DrainAsync(1));

    /// <summary>The chat lines of a second, waiting on for them when a slow server has not sent enough yet (TestConnection.DrainAsync).</summary>
    private static async Task<List<string>> ChatLinesAsync(TestClient c, Func<List<string>, bool> enough) =>
        Lines(await c.Map!.DrainAsync(1, got => enough(Lines(got))));

    /// <summary>Assert.Equal(expected, ChatLinesAsync(c)) where a late line gets more time than the second.</summary>
    private static async Task ExpectLinesAsync(TestClient c, string[] expected) =>
        Assert.Equal(expected, await ChatLinesAsync(c, got => got.Count >= expected.Length));

    private static List<string> Lines(List<byte[]> packets) =>
        [.. packets.Where(b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcNotifyPlayerchat.PacketId)
            .Select(b => Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(b).Message).TrimEnd('\0'))];

    [Fact]
    public async Task MapflagSetsListsAndRefusesLikeRathena()
    {
        // ACMD_FUNC(mapflag) (atcommand.cpp:9081-9160); ro_server answered msg 153 before live batch 22
        var (c, cid) = await EnterAsync(group: 99);
        await using var _ = c;
        var system = new CallContext(Caller.System);
        var map = f.Server.Api.Player.Get(system, cid).Value!.Position.Map;

        await c.SayAsync("@mapflag nocommand 1");
        await ExpectLinesAsync(c, ["[ @mapflag ] nocommand flag cannot be enabled as it requires unique values."]);
        await c.SayAsync("@mapflag NoTeleport 1");
        await ExpectLinesAsync(c, ["[ @mapflag ] noteleport flag has been set to On value = 1"]);
        Assert.Equal(1, f.Server.Api.World.GetMapFlag(system, map, 1).Value);
        await c.SayAsync("@mapflag");
        var listed = await ChatLinesAsync(c);
        Assert.Equal("Enabled Mapflags in this map:", listed[0]);
        Assert.Contains("noteleport", listed);
        Assert.Equal("@mapflag failed.", listed[^1]);
        await c.SayAsync("@mapflag noteleport 0");
        await ExpectLinesAsync(c, ["[ @mapflag ] noteleport flag has been set to Off value = 0"]);
        Assert.Equal(0, f.Server.Api.World.GetMapFlag(system, map, 1).Value);
        await c.SayAsync("@mapflag nosuchflag 1");
        Assert.Equal(["Invalid flag name or flag.", "Type \"@mapflag available\" to list the available mapflags.", "@mapflag failed."],
            await ChatLinesAsync(c));
        await c.SayAsync("@mapflag available");
        var all = await ChatLinesAsync(c);
        Assert.Equal("Available Flags:", all[0]);
        Assert.Equal("nomemo, noteleport, nosave, nobranch, nopenalty, nozenypenalty, ", all[2]);
        Assert.Equal("invincible_time", all[^2]); // 79 names, six to a line: the last one alone, no ", " (MF_MAX)
    }

    [Fact]
    public async Task JumpMovesOnTheSameMap()
    {
        // ACMD_FUNC(jump) (atcommand.cpp:729-761); ro_server answered msg 153 before live batch 22
        var (c, cid) = await EnterAsync(group: 99);
        await using var _ = c;
        var system = new CallContext(Caller.System);
        var map = f.Server.Api.Player.Get(system, cid).Value!.Position.Map;
        await c.SayAsync("@jump 150 150");
        Assert.Contains("Jump to 150 150", await ChatLinesAsync(c, got => got.Contains("Jump to 150 150")));
        Assert.Equal(new MapPosition(map, 150, 150), f.Server.Api.Player.Get(system, cid).Value!.Position);
    }

    [Fact]
    public async Task JumpOnANoTeleportMapNeedsAnyWarp()
    {
        // ACMD_FUNC(jump) (atcommand.cpp:739-742): MF_NOTELEPORT without PC_PERM_WARP_ANYWHERE answers msg 248, checked
        // before the dead check. groups.yml gives @jump only to all_commands groups (99 inherits any_warp), so the
        // group 0 character runs it through the MCP path (GameServer.Gm) here. Local batch 24.
        const int MfNoTeleport = 1;
        var (c, cid) = await EnterAsync(group: 0);
        await using var _ = c;
        var (a, aid) = await EnterAsync(group: 99);
        await using var __ = a;
        var system = new CallContext(Caller.System);
        var map = f.Server.Api.Player.Get(system, cid).Value!.Position.Map;
        var start = f.Server.Api.Player.Get(system, cid).Value!.Position;
        Assert.True(f.Server.Api.World.SetMapFlag(system, map, MfNoTeleport, 1).Ok);
        try
        {
            var r = await f.Server.Gm.RunAsync(Caller.Gm(1, 99), cid, "@jump 150 150");
            Assert.False(r.Ok);
            Assert.Equal("You are not authorized to warp from your current map.\n@jump failed.", r.Message);
            Assert.Equal(start, f.Server.Api.Player.Get(system, cid).Value!.Position);

            // any_warp: the admin jumps on the same map (typed in chat like rAthena)
            Assert.Equal(map, f.Server.Api.Player.Get(system, aid).Value!.Position.Map);
            await a.SayAsync("@jump 150 150");
            Assert.Contains("Jump to 150 150", await ChatLinesAsync(a, got => got.Contains("Jump to 150 150")));
        }
        finally
        {
            f.Server.Api.World.SetMapFlag(system, map, MfNoTeleport, 0);
        }
        var ok = await f.Server.Gm.RunAsync(Caller.Gm(1, 99), cid, "@jump 150 150");
        Assert.True(ok.Ok, ok.Message);
    }

    private const int MfNoWarp = 13, MfNoWarpTo = 34, PcPermWarpAnywhere = 10;

    [Fact]
    public async Task WarpChecksNoWarpToAndNoWarpInRathenasOrder()
    {
        // ACMD_FUNC(mapmove) (atcommand.cpp:595-646): map not found, msg 2 for a blocked cell, MF_NOWARPTO on the target
        // (msg 247), MF_NOWARP on the current map (msg 248); any_warp skips both. groups.yml gives @warp to group 0's
        // character only through the MCP path (GameServer.Gm). Local batch 25.
        var (c, cid) = await EnterAsync(group: 0);
        await using var _ = c;
        var (a, aid) = await EnterAsync(group: 99);
        await using var __ = a;
        var system = new CallContext(Caller.System);
        var here = f.Server.Api.Player.Get(system, cid).Value!.Position;
        Task<GmCommandResult> Run(string text) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), cid, text);

        // "%15s %6hd %6hd" fills two of three, so "%15[^,],%6hd,%6hd" runs and reads the map "prontera 150"
        Assert.Equal("Map not found.\n@warp failed.", (await Run("@warp prontera 150")).Message);
        Assert.Equal("Please enter a map (usage: @warp/@rura/@mapmove <mapname> <x> <y>).\n@warp failed.", (await Run("@warp")).Message);
        Assert.True(f.Server.Api.World.SetMapFlag(system, "izlude", MfNoWarpTo, 1).Ok);
        Assert.True(f.Server.Api.World.SetMapFlag(system, here.Map, MfNoWarp, 1).Ok);
        try
        {
            Assert.Equal("You are not authorized to warp to this map.\n@warp failed.", (await Run("@warp izlude 128 114")).Message);
            // msg 2 comes before the flag checks (the cell 1,1 is the map's edge)
            Assert.Equal("Invalid coordinates, using random target cell.\nYou are not authorized to warp to this map.\n@warp failed.",
                (await Run("@warp izlude 1 1")).Message);
            Assert.Equal("You are not authorized to warp from your current map.\n@warp failed.", (await Run("@warp geffen 119 59")).Message);
            Assert.Equal(here, f.Server.Api.Player.Get(system, cid).Value!.Position);

            // the admin group has any_warp (typed in chat like rAthena)
            await a.SayAsync("@warp izlude,128,114");
            Assert.Contains("Warped.", await ChatLinesAsync(a, got => got.Contains("Warped.")));
            Assert.Equal(new MapPosition("izlude", 128, 114), f.Server.Api.Player.Get(system, aid).Value!.Position);

            // permission_add on group 0's character (sd->permissions) lets it through as well
            Assert.True(f.Server.Api.Player.SetPermission(system, cid, PcPermWarpAnywhere, true).Ok);
            var ok = await Run("@warp izlude 128 114");
            Assert.Equal((true, "Warped."), (ok.Ok, ok.Message));
        }
        finally
        {
            f.Server.Api.World.SetMapFlag(system, "izlude", MfNoWarpTo, 0);
            f.Server.Api.World.SetMapFlag(system, here.Map, MfNoWarp, 0);
        }
    }

    [Fact]
    public async Task JumpToFindsThePlayerAndChecksTheFlags()
    {
        // ACMD_FUNC(jumpto) (atcommand.cpp:682-724): map_nick2sd(name, true) with partial_name_scan, then a char id;
        // MF_NOWARPTO on the target's map (msg 247), MF_NOWARP on the caller's (msg 248), then the dead check (msg 664).
        // ro_server answered msg 153 before local batch 25.
        var (c, cid) = await EnterAsync(group: 0);
        await using var _ = c;
        var target = await f.NewAccountWithCharAsync(map: "izlude", x: 128, y: 114);
        var t = new TestClient(f);
        await using var __ = t;
        await t.EnterMapAsync(target);
        var tid = (int)t.CharList!.Characters[0].Gid;
        var system = new CallContext(Caller.System);
        var tname = f.Server.Api.Player.Get(system, tid).Value!.Name;
        var here = f.Server.Api.Player.Get(system, cid).Value!.Position;
        Task<GmCommandResult> Run(string text) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), cid, text);

        Assert.Equal("Please enter a player name (usage: @jumpto/@warpto/@goto <char name/ID>).\n@jumpto failed.", (await Run("@jumpto")).Message);
        Assert.Equal("Character not found.\n@goto failed.", (await Run("@goto nobody_here_at_all")).Message);
        Assert.True(f.Server.Api.World.SetMapFlag(system, "izlude", MfNoWarpTo, 1).Ok);
        try
        {
            Assert.Equal("You are not authorized to warp to this map.\n@jumpto failed.", (await Run($"@jumpto {tname}")).Message);
            Assert.True(f.Server.Api.World.SetMapFlag(system, "izlude", MfNoWarpTo, 0).Ok);
            Assert.True(f.Server.Api.World.SetMapFlag(system, here.Map, MfNoWarp, 1).Ok);
            Assert.Equal("You are not authorized to warp from your current map.\n@warpto failed.", (await Run($"@warpto {tname}")).Message);
            Assert.True(f.Server.Api.Player.SetPermission(system, cid, PcPermWarpAnywhere, true).Ok); // permission_add
            // a prefix in another case is enough when only one player matches (partial_name_scan: yes)
            var r = await Run($"@jumpto {tname[..8].ToLowerInvariant()}");
            Assert.Equal((true, $"Jump to {tname}"), (r.Ok, r.Message));
            Assert.Equal(new MapPosition("izlude", 128, 114), f.Server.Api.Player.Get(system, cid).Value!.Position);
        }
        finally
        {
            f.Server.Api.World.SetMapFlag(system, "izlude", MfNoWarpTo, 0);
            f.Server.Api.World.SetMapFlag(system, here.Map, MfNoWarp, 0);
        }
        // map_charid2sd(atoi(name)) when no name matches
        var byId = await Run($"@jumpto {tid}");
        Assert.Equal((true, $"Jump to {tname}"), (byId.Ok, byId.Message));
        // the dead check comes after the flags (finish loading izlude first, so the character is on the map to die). The
        // second jump came while the first was still loading: it only tagged a rewarp (pc.cpp:7115-7120), so the first
        // LoadEnd answers with the map change and the second one places the character (code review round 5, R5-4)
        var caller = f.Server.World.OnlineByChar(cid)!;
        for (var i = 0; i < 3 && !caller.OnMap; i++)
        {
            await c.Map!.SendAsync(new CzNotifyActorinit());
            await c.Map.DrainAsync(0.5);
        }
        Assert.True(caller.OnMap);
        Assert.True(f.Server.Api.Player.Kill(new CallContext(Caller.System, cid)).Ok);
        Assert.Equal("You cannot use this command when dead.\n@jumpto failed.", (await Run($"@jumpto {tname}")).Message);
    }

    [Fact]
    public async Task AddpermAndRmvpermChangeOnlyThisCharacter()
    {
        // ACMD_FUNC(addperm) / ACMD_FUNC(rmvperm) (atcommand.cpp:10274-10365): sd->permissions.set / reset. Local batch 25.
        var (a, aid) = await EnterAsync(group: 99);
        await using var _ = a;
        var (b, bid) = await EnterAsync(group: 99);
        await using var __ = b;
        var system = new CallContext(Caller.System);
        var name = f.Server.Api.Player.Get(system, aid).Value!.Name;
        bool Has(int cid) => f.Server.Api.Player.HasPermission(system, cid, PcPermWarpAnywhere).Value;

        await a.SayAsync("@rmvperm Any_Warp");
        await ExpectLinesAsync(a, [$"User '{name}' permissions updated successfully. The changes are temporary."]);
        Assert.False(Has(aid));
        Assert.True(Has(bid));
        await a.SayAsync("@rmvperm any_warp");
        var lines = await ChatLinesAsync(a);
        Assert.Equal($"User '{name}' doesn't possess the 'any_warp' permission.", lines[0]);
        Assert.Equal($"-- User '{name}' Permissions", lines[1]);
        Assert.Contains("- can_trade", lines);
        Assert.DoesNotContain("- any_warp", lines);
        Assert.Equal("@rmvperm failed.", lines[^1]);
        await a.SayAsync("@addperm any_warp");
        await ExpectLinesAsync(a, [$"User '{name}' permissions updated successfully. The changes are temporary."]);
        Assert.True(Has(aid));
        await a.SayAsync("@addperm any_warp");
        await ExpectLinesAsync(a, [$"User '{name}' already possesses the 'any_warp' permission.", "@addperm failed."]);
        await a.SayAsync("@addperm no_such_perm");
        lines = await ChatLinesAsync(a);
        Assert.Equal(["'no_such_perm' is unknown permission.", "-- Permission List", "- can_trade"], lines[..3]);
        Assert.Equal(["- trade_unconditional", "@addperm failed."], lines[^2..]);
        await a.SayAsync("@addperm");
        lines = await ChatLinesAsync(a);
        Assert.Equal(["Usage: @addperm <permission_name>", "-- Permission List"], lines[..2]);
        Assert.Equal(2 + 31 + 1, lines.Count);
    }

    [Fact]
    public async Task APlayerCannotUseAGmCommandAndItGoesOutAsChat()
    {
        var (c, cid) = await EnterAsync(group: 0);
        await using var _ = c;
        await c.SayAsync("@item 909 1");
        var lines = await ChatLinesAsync(c);
        Assert.Equal([$"{c.Name} : @item 909 1"], lines); // the chat echo, no command reply
        Assert.Equal(0, Count(cid, 909));
    }

    [Fact]
    public async Task AnEventManagerUsesTheCommandsOfItsGroup()
    {
        // groups.yml group 4 (Event Manager, level 1): @item yes, @jailfor no; #item yes, #monster no
        var (c, cid) = await EnterAsync(group: 4);
        await using var _ = c;
        await c.SayAsync("@item 909 2");
        Assert.Contains("Item created.", await ChatLinesAsync(c, got => got.Contains("Item created.")));
        Assert.Equal(2, Count(cid, 909));

        await c.SayAsync("@jailfor 1m x");
        await ExpectLinesAsync(c, [$"{c.Name} : @jailfor 1m x"]);

        await c.SayAsync($"#item \"{c.Name}\" 909 1");
        Assert.Contains("Item created.", await ChatLinesAsync(c, got => got.Contains("Item created.")));
        Assert.Equal(3, Count(cid, 909));

        await c.SayAsync($"#monster \"{c.Name}\" poring");
        await ExpectLinesAsync(c, [$"{c.Name} : #monster \"{c.Name}\" poring"]);
    }

    [Fact]
    public async Task ACharCommandWithoutANameIsChatForAPlayerAndAUsageLineForAGm()
    {
        // is_atcommand (atcommand.cpp:11995-12010): group level 0 that cannot use it: chat; others: msg 1388
        var (p, _) = await EnterAsync(group: 0);
        await using var _p = p;
        await p.SayAsync("#item");
        await ExpectLinesAsync(p, [$"{p.Name} : #item"]);

        var (g, _) = await EnterAsync(group: 99);
        await using var _g = g;
        await g.SayAsync("#item");
        await ExpectLinesAsync(g, ["Charcommand failed (usage: #<command> <char name> <parameters>)."]);
    }

    [Fact]
    public async Task AnUnknownCommandIsMsg153AboveLevelZeroAndChatAtLevelZero()
    {
        // is_atcommand (atcommand.cpp:12062-12071): info == nullptr: level 0 returns false (chat), the others get msg 153
        var (g, _) = await EnterAsync(group: 4); // Event Manager: level 1, no all_commands
        await using var _g = g;
        await g.SayAsync("@nosuchcmd 1");
        await ExpectLinesAsync(g, ["@nosuchcmd is Unknown Command."]);
        await g.SayAsync($"#nosuchcmd \"{g.Name}\" 1");
        await ExpectLinesAsync(g, ["#nosuchcmd is Unknown Command."]);
        // a command rathena has but the group may not use is chat (12085-12088), even one ro_server lacks
        await g.SayAsync("@macrochecker");
        await ExpectLinesAsync(g, [$"{g.Name} : @macrochecker"]);

        var (p, _) = await EnterAsync(group: 0);
        await using var _p = p;
        await p.SayAsync("@nosuchcmd");
        await ExpectLinesAsync(p, [$"{p.Name} : @nosuchcmd"]);
        // a #command names its character first (atcommand.cpp:12013-12018): msg 1389 for every group level
        await p.SayAsync("#item \"NoSuchCharZz\" 909 1");
        await ExpectLinesAsync(p, ["#item failed. Player not found."]);
    }

    [Fact]
    public async Task WithSuggestionsOnAnUnknownCommandListsTheCommandsTheGroupMayUse()
    {
        // atcommand.cpp:12068-12070 and atcommand_get_suggestions (11853-11925): msg 153, then msg 205 and the commands the
        // group can use, each followed by a space (clif_displaymessage sends one packet per line)
        var (g, _) = await EnterAsync(group: 4); // Event Manager: monster, monstersmall, monsterbig, not monsterignore or killmonster
        await using var _g = g;
        var sys = new CallContext(Caller.System);
        Assert.True(f.Server.Api.Unit.SetBattleFlag(sys, "feature.atcommand_suggestions", "on").Ok);
        try
        {
            await g.SayAsync("@monst 1002");
            var lines = await ChatLinesAsync(g);
            Assert.Equal(3, lines.Count);
            Assert.Equal(["@monst is Unknown Command.", "Maybe you meant:"], lines.Take(2));
            Assert.EndsWith(" ", lines[2]);
            var words = lines[2].TrimEnd().Split(' ');
            // prefix matches: atcommand_db first, then the aliases (mobinfo's monsterinfo, from Super Player), then the
            // matches inside a name (killmonster2)
            Assert.Equal(["monster", "monsterbig", "monstersmall"], words.Take(3).Order(StringComparer.Ordinal));
            Assert.Equal(["monsterinfo", "killmonster2"], words.Skip(3));
            await g.SayAsync("@zzzz");
            await ExpectLinesAsync(g, ["@zzzz is Unknown Command."]); // nothing matches: no second message
        }
        finally
        {
            Assert.True(f.Server.Api.Unit.SetBattleFlag(sys, "feature.atcommand_suggestions", "off").Ok);
        }
    }

    [Fact]
    public async Task NocommandBlocksGroupsBelowItsLevelAndTheLineGoesOutAsChat()
    {
        // atcommand.cpp:11976-11982: pc_get_group_level(sd) < map_getmapflag(sd->m, MF_NOCOMMAND): msg 143, return false
        var (g, cid) = await EnterAsync(group: 4); // level 1
        await using var _g = g;
        var sys = new CallContext(Caller.System);
        var map = f.Server.Api.Player.Get(sys, cid).Value!.Position.Map;
        Assert.True(f.Server.Api.World.SetMapFlag(sys, map, MapFlagIds.NoCommand, 2).Ok);
        try
        {
            await g.SayAsync("@item 909 1");
            await ExpectLinesAsync(g, ["Commands are disabled on this map.", $"{g.Name} : @item 909 1"]);
            Assert.Equal(0, Count(cid, 909));

            Assert.True(f.Server.Api.World.SetMapFlag(sys, map, MapFlagIds.NoCommand, 1).Ok); // level 1 is not below 1
            await g.SayAsync("@item 909 1");
            Assert.Contains("Item created.", await ChatLinesAsync(g, got => got.Contains("Item created.")));
            Assert.Equal(1, Count(cid, 909));
        }
        finally
        {
            f.Server.Api.World.SetMapFlag(sys, map, MapFlagIds.NoCommand, 0);
        }
    }

    [Fact]
    public async Task AScriptManagerLoadsAnNpcFileButMayNotReloadOrUnloadIt()
    {
        // groups.yml group 3 (Script Manager, level 1): Commands loadnpc but not reloadnpcfile / unloadnpcfile, which only
        // all_commands has. ACMD_FUNC(loadnpc) (atcommand.cpp:5354-5375) checks nothing itself; is_atcommand's at_groups
        // does (atcommand.cpp:12086-12089). ro_server refused every group below 99 with msg 246 before perm48.
        const string name = "LoadProbe#perm48";
        var file = Path.Combine(Path.GetTempPath(), $"ro_loadnpc_{Guid.NewGuid():N}.txt").Replace('\\', '/');
        await File.WriteAllTextAsync(file, $"prontera,151,150,4\tscript\t{name}\t4_F_KAFRA1,{{\n\tend;\n}}\n");
        var (c, _) = await EnterAsync(group: 3);
        await using var _c = c;
        try
        {
            await c.SayAsync($"@loadnpc {file}");
            await ExpectLinesAsync(c, ["Script loaded."]);
            Assert.Single(f.Server.World.Npcs.All, n => n.ExName == name);
            await c.SayAsync($"@unloadnpcfile {file}");
            await ExpectLinesAsync(c, [$"{c.Name} : @unloadnpcfile {file}"]); // not its command: chat
            await c.SayAsync($"@reloadnpcfile {file}");
            await ExpectLinesAsync(c, [$"{c.Name} : @reloadnpcfile {file}"]);
            Assert.Single(f.Server.World.Npcs.All, n => n.ExName == name);
            // a direct call (the MCP gm_command path) is checked by the command name against the same group
            var direct = await f.Server.Gm.RunAsync(Caller.Gm((int)c.Aid, 10), 0, $"@unloadnpcfile {file}");
            Assert.False(direct.Ok);
            Assert.StartsWith("Your GM level doesn't authorize you to perform this action.", direct.Message);
        }
        finally
        {
            await f.Server.Gm.RunAsync(Caller.Gm(1, 99), 0, $"@unloadnpcfile {file}");
            if (File.Exists(file)) File.Delete(file);
        }
    }

    [Fact]
    public async Task AHiddenCharacterLogsInVisibleWhenItsGroupHasNoHide()
    {
        // pc_authok (pc.cpp:2180-2182): OPTION_INVISIBLE stays only when the group may use @hide
        async Task<int> OptionAfterLogin(int group)
        {
            var user = await f.NewAccountWithCharAsync(group: group);
            await using (var db = await f.Db.OpenAsync())
                await Dapper.SqlMapper.ExecuteAsync(db, "UPDATE \"char\" SET \"option\" = 64 WHERE name = @name", new { name = "C" + user[1..] });
            await using var c = new TestClient(f);
            await c.EnterMapAsync(user);
            var p = f.Server.World.OnlineByAccount((int)c.Aid)!;
            return p.Character.Option;
        }
        Assert.Equal(0, await OptionAfterLogin(0) & 64);  // Player: no @hide
        Assert.Equal(64, await OptionAfterLogin(10) & 64); // Law Enforcement: hide
    }

    [Fact]
    public async Task AnAdminMayTradeFromAfarOnTheSameMap()
    {
        // trade.cpp:79-84: !pc_can_use_command(sd, "trade") && too far -> TRADE_ACK_TOOFAR; Admin has all_commands
        async Task<(TestClient, int)> At(int group, int x)
        {
            var user = await f.NewAccountWithCharAsync("prontera", x, 191, group);
            var c = new TestClient(f);
            await c.EnterMapAsync(user);
            await c.Map!.DrainAsync(0.3);
            var p = f.Server.World.OnlineByAccount((int)c.Aid)!;
            await p.Map!.Actor.Ask(() => p.Skills[1] = 9); // NV_BASIC for basic_skill_check
            return (c, (int)c.Aid);
        }
        var (admin, _) = await At(99, 150);
        await using var _a = admin;
        var (player, playerAid) = await At(0, 160);
        await using var _p = player;
        var (other, _) = await At(0, 140);
        await using var _o = other;

        await other.Map!.SendAsync(new CzReqExchangeItem { Aid = (uint)playerAid });
        var refused = await other.Map.DrainAsync(1);
        Assert.Contains(refused, b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcAckExchangeItem2.PacketId && b[2] == 0); // TRADE_ACK_TOOFAR

        await admin.Map!.SendAsync(new CzReqExchangeItem { Aid = (uint)playerAid });
        Assert.Contains(await player.Map!.DrainAsync(1), b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcReqExchangeItem2.PacketId);
    }
}
