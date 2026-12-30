// Script NPCs over the wire. A script's warp that lands inside another NPC's OnTouch_ area (clif_parse_LoadEndAck -> npc_touch_area_allnpc,
// clif.cpp:11149-11153). The player is still in the warping script, so the touch event waits in sd->eventqueue
// (npc_event_sub, npc.cpp:1744-1760) and runs once that script ends (npc_event_dequeue).
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection8.Name)]
public sealed class NpcScriptWireTests(ServerFixture f)
{
    private static ushort Id(byte[] p) => BitConverter.ToUInt16(p, 0);

    private long Probe(string name)
    {
        var vars = f.Server.ScriptVars.Vars;
        return vars.Server.GetNum(vars.Uid(name));
    }

    private async Task WaitProbe(string name, long expected)
    {
        await TestWait.Until(() => Probe(name) == expected);
        Assert.Equal(expected, Probe(name));
    }

    /// <summary>
    /// #3rdgc_battleroom01 (npc/re/jobs/3-1/guillotine_cross.txt:2332-2353) warps into job3_guil02 34,44, on top of
    /// #3rdgc_room01_mag01's 2x2 OnTouch_ (:2371-2392), then reaches close. pc_setpos sends ZC_NPCACK_MAPMOVE before
    /// the script goes on, so the client loads the map first; its CZ_CLOSE_DIALOG would be dropped while it is off
    /// the map (clif.cpp:25791-25792). ro_server used to send the close first (the warp ran after the script's map
    /// job), so a client closing at once lost the close and the touch never ran.
    /// Arriving ends the script that still waits for that close (clif_parse_LoadEndAck, clif.cpp:11002-11011), before
    /// the touch areas are looked at further down in the same function: the touch runs without any answer.
    /// </summary>
    [Fact]
    public async Task AScriptWarpOntoAnOnTouchAreaRunsItOnArrival()
    {
        const string door = "TouchDoor#twtest", room = "#touchroom_twtest", probe = "$@touchwarp_probe";
        var file = Path.Combine(Path.GetTempPath(), $"ro_touchwarp_{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(file,
            $"prontera,140,120,4\tscript\t{door}\t4_F_KAFRA1,{{\n\tmes \"go\";\n\tnext;\n\tselect(\"Go inside.\");\n"
            + $"\twarp \"prontera\",150,130;\n\tset {probe}, 1;\n\tclose;\n}}\n"
            + $"prontera,150,130,0\tscript\t{room}\t139,2,2,{{\n\tend;\nOnTouch_:\n\tset {probe}, {probe} + 10;\n\tend;\n}}\n");
        try
        {
            var load = await f.Server.Gm.RunAsync(Caller.Gm(1, 99), 0, $"@reloadnpcfile {file}");
            Assert.True(load.Ok, load.Message);
            var doorNpc = f.Server.World.Npcs.All.Single(n => n.ExName == door);

            var user = await f.NewAccountWithCharAsync("prontera", 140, 118);
            await using var c = new TestClient(f);
            await c.EnterMapAsync(user);
            var p = f.Server.World.OnlineByChar((int)c.CharList!.Characters[0].Gid)!;
            await TestWait.Until(() => p.OnMap && p.Map is not null);
            await c.Map!.DrainAsync(0.5);

            await c.Map.SendAsync(new CzContactnpc { NpcId = (uint)doorNpc.Id, Type = 1 });
            await c.Map.ExpectAsync(ZcWaitDialog.PacketId);
            await c.Map.SendAsync(new CzReqNextScript { NpcId = (uint)doorNpc.Id });
            await c.Map.ExpectAsync(ZcMenuList.PacketId);
            await c.Map.SendAsync(new CzChooseMenu { NpcId = (uint)doorNpc.Id, Choice = 1 });
            var order = new List<ushort>();
            while (!order.Contains(ZcCloseDialog.PacketId))
            {
                var r = await c.Map.NextAsync(TimeSpan.FromSeconds(5)) ?? throw new TimeoutException(string.Join(",", order));
                if (Id(r) is var id && (id == ZcNpcackMapmove.PacketId || id == ZcCloseDialog.PacketId)) order.Add(id);
            }
            Assert.Equal([ZcNpcackMapmove.PacketId, ZcCloseDialog.PacketId], order);
            await WaitProbe(probe, 1);

            // the client loads: the door's script ends, the touch runs
            await c.Map.SendAsync(new CzNotifyActorinit());
            await c.Map.ExpectAsync(ZcMappropertyR2.PacketId);
            await WaitProbe(probe, 11);
            // the answer to the window that is gone does nothing any more
            await c.Map.SendAsync(new CzCloseDialog { NpcId = (uint)doorNpc.Id });
            await c.Map.DrainAsync(0.5);
            Assert.Equal(11, Probe(probe));
            Assert.Equal(("prontera", 150, 130), (p.Map!.Name, p.X, p.Y));
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
        }
    }

    /// <summary>A CZ_INPUT_EDITDLGSTR made of the 8-byte head only.</summary>
    private sealed class HeadOnlyTextInput(uint npcId) : IPacket
    {
        public ushort Id => CzInputEditdlgstr.PacketId;
        public byte[] Encode()
        {
            var b = new byte[8];
            BitConverter.TryWriteBytes(b.AsSpan(0), CzInputEditdlgstr.PacketId);
            BitConverter.TryWriteBytes(b.AsSpan(2), (ushort)8);
            BitConverter.TryWriteBytes(b.AsSpan(4), npcId);
            return b;
        }
    }

    /// <summary>
    /// clif_parse_NpcStringInput (clif.cpp:13384-13393) drops a text answer without any text bytes; an empty answer is a
    /// lone NUL and reads as "". Moonho Ahn's Odd / Even game (npc/quests/quests_nameless.txt:7311-7313) compares it.
    /// </summary>
    [Fact]
    public async Task ATextAnswerWithoutBytesIsDroppedAndOthersAreRead()
    {
        const string npcName = "TextProbe#twtest", probe = "$@textinput_probe";
        var file = Path.Combine(Path.GetTempPath(), $"ro_textinput_{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(file,
            $"prontera,146,120,4\tscript\t{npcName}\t4_F_KAFRA1,{{\n\tinput .@s$;\n"
            + $"\tif (.@s$ == \"Odd\") set {probe}, 1; else if (.@s$ == \"\") set {probe}, 2; else set {probe}, 3;\n\tclose;\n}}\n");
        try
        {
            var load = await f.Server.Gm.RunAsync(Caller.Gm(1, 99), 0, $"@reloadnpcfile {file}");
            Assert.True(load.Ok, load.Message);
            var npc = f.Server.World.Npcs.All.Single(n => n.ExName == npcName);
            var user = await f.NewAccountWithCharAsync("prontera", 146, 118);
            await using var c = new TestClient(f);
            await c.EnterMapAsync(user);
            var charId = (int)c.CharList!.Characters[0].Gid;
            await c.Map!.DrainAsync(0.5);

            async Task Ask() 
            {
                await c.Map.SendAsync(new CzContactnpc { NpcId = (uint)npc.Id, Type = 1 });
                await c.Map.ExpectAsync(ZcOpenEditdlgstr.PacketId);
            }
            async Task Close()
            {
                await c.Map.ExpectAsync(ZcCloseDialog.PacketId);
                await c.Map.SendAsync(new CzCloseDialog { NpcId = (uint)npc.Id });
                await TestWait.Until(() => !f.Server.Npcs!.Runtime.IsBusy(charId));
            }

            await Ask();
            await c.Map.SendAsync(new HeadOnlyTextInput((uint)npc.Id));
            await c.Map.DrainAsync(0.5);
            Assert.Equal(0, Probe(probe)); // dropped: the script still waits for the text
            Assert.True(f.Server.Npcs!.Runtime.IsBusy(charId));
            await c.Map.SendAsync(new CzInputEditdlgstr { NpcId = (int)npc.Id, Value = [] }); // a lone NUL
            await WaitProbe(probe, 2);
            await Close();

            await Ask();
            await c.Map.SendAsync(new CzInputEditdlgstr { NpcId = (int)npc.Id, Value = "Odd"u8.ToArray() });
            await WaitProbe(probe, 1);
            await Close();
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
        }
    }

    /// <summary>
    /// prontera Busy Boy (npc/quests/quests_prontera.txt:251, OnTouch at 446) in the V4 crawl: the crawler @warps onto the
    /// NPC's cell for every path, so from the second path on it is already standing in the OnTouch area. rathena keeps
    /// sd->areanpc through pc_setpos (unit_remove_map_ only runs npc_touchnext_areanpc, unit.cpp:3669-3670), and
    /// clif_parse_LoadEndAck's npc_touch_area_allnpc only prunes the areas the new cell is outside of (npc.cpp:1961-1967),
    /// so npc_ontouch2_event finds the NPC in sd->areanpc and OnTouch does not run again (npc.cpp:977-978). A load off
    /// every NPC cell clears the list (clif.cpp:11148-11153), so coming back from outside runs it again. ro_server used to
    /// clear the list on every map removal and ran OnTouch on each warp.
    /// </summary>
    [Fact]
    public async Task AWarpInsideTheSameOnTouchAreaDoesNotRunItAgain()
    {
        const string npcName = "TouchAgain#twtest", probe = "$@touchagain_probe";
        var file = Path.Combine(Path.GetTempPath(), $"ro_touchagain_{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(file,
            $"prontera,170,120,3\tscript\t{npcName}\t706,3,3,{{\n\tend;\nOnTouch:\n\tset {probe}, {probe} + 1;\n\tend;\n}}\n");
        try
        {
            var load = await f.Server.Gm.RunAsync(Caller.Gm(1, 99), 0, $"@reloadnpcfile {file}");
            Assert.True(load.Ok, load.Message);
            var user = await f.NewAccountWithCharAsync("prontera", 160, 120, group: 99);
            await using var c = new TestClient(f);
            await c.EnterMapAsync(user);
            var p = f.Server.World.OnlineByChar((int)c.CharList!.Characters[0].Gid)!;
            await TestWait.Until(() => p.OnMap && p.Map is not null);
            await c.Map!.DrainAsync(0.5);

            async Task Warp(int x, int y)
            {
                await c.SayAsync($"@warp prontera {x} {y}");
                await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId);
                await c.Map.SendAsync(new CzNotifyActorinit());
                await c.Map.ExpectAsync(ZcMappropertyR2.PacketId);
                await c.Map.DrainAsync(0.3);
            }

            await Warp(170, 120); // into the area: OnTouch
            await WaitProbe(probe, 1);
            await Warp(170, 120); // the same cell again
            Assert.Equal(1, Probe(probe));
            await Warp(172, 122); // another cell of the same area
            Assert.Equal(1, Probe(probe));
            await Warp(160, 120); // off every NPC cell: sd->areanpc.clear()
            await Warp(170, 120);
            await WaitProbe(probe, 2);
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
        }
    }

    /// <summary>
    /// Black Shadow#fgtg01 (npc/re/quests/HelpMeShorty.txt:12-105): cloaked from OnInit (:91), its 5x5 OnTouch talks.
    /// #fgtg01 at 161,199 and #fgtg03 on Black Shadow's own cell (3x5) run cloakoffnpcself("Black Shadow#fgtg01") on
    /// touch (:99-107). npc_enable_target (src/map/npc.cpp:1035-1113) toggles sd->cloaked_npc for that player, and then,
    /// for every NPCVIEW_VISIBLE flag, the per-player one too, runs npc_enable_sub -> npc_touch_areanpc for the players
    /// standing in the NPC's area (1097-1110), where npc_is_cloaked is checked per player (1901-1902).
    /// </summary>
    private async Task<(TestClient C, Func<int, int, Task> Warp, string User)> CloakScene(string shadow, string trigger, string probe)
    {
        var file = Path.Combine(Path.GetTempPath(), $"ro_cloaktouch_{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(file,
            $"prontera,170,120,3\tscript\t{shadow}\t706,5,5,{{\n\tend;\nOnTouch:\n\tset {probe}, {probe} + 1;\n\tend;\nOnInit:\n\tcloakonnpc;\n\tend;\n}}\n"
            + $"prontera,160,120,0\tscript\t{trigger}1\t139,3,5,{{\n\tend;\nOnTouch:\n\tcloakoffnpcself \"{shadow}\";\n\tend;\n}}\n"
            + $"prontera,170,120,0\tduplicate({trigger}1)\t{trigger}3\t139,3,5\n");
        try
        {
            var load = await f.Server.Gm.RunAsync(Caller.Gm(1, 99), 0, $"@reloadnpcfile {file}");
            Assert.True(load.Ok, load.Message);
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
        }
        var user = await f.NewAccountWithCharAsync("prontera", 150, 120, group: 99);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var p = f.Server.World.OnlineByChar((int)c.CharList!.Characters[0].Gid)!;
        await TestWait.Until(() => p.OnMap && p.Map is not null);
        await c.Map!.DrainAsync(0.5);
        async Task Warp(int x, int y)
        {
            await c.SayAsync($"@warp prontera {x} {y}");
            await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId);
            await c.Map.SendAsync(new CzNotifyActorinit());
            await c.Map.ExpectAsync(ZcMappropertyR2.PacketId);
            await c.Map.DrainAsync(0.3);
            Assert.Equal((x, y), (p.X, p.Y)); // a free cell: @warp keeps it
        }
        return (c, Warp, user);
    }

    [Fact]
    public async Task ACloakedNpcShownToOnePlayerRunsItsOnTouchWhenThatPlayerWalksIn()
    {
        const string probe = "$@cloaktouch_probe";
        var (c, warp, _) = await CloakScene("Shadow#twcloak", "#twcloak", probe);
        await using (c)
        {
            await warp(174, 120); // in the shadow's area, outside #twcloak3's: still cloaked for this player
            Assert.Equal(0, Probe(probe));
            await warp(150, 120);
            await warp(160, 120); // #twcloak1: cloakoffnpcself for this player
            Assert.Equal(0, Probe(probe));

            await warp(174, 120);
            await WaitProbe(probe, 1);
        }
    }

    [Fact]
    public async Task CloakoffnpcselfTouchesThePlayerAlreadyStandingInTheArea()
    {
        const string probe = "$@cloaktouch2_probe";
        var (c, warp, _) = await CloakScene("Shadow#twcloak2", "#twcloakb", probe);
        await using (c)
        {
            // on the shadow's cell: #twcloakb3 uncloaks it there, and npc_enable_sub runs its OnTouch for this player
            await warp(170, 120);
            await WaitProbe(probe, 1);
        }
    }

    /// <summary>
    /// sd->cloaked_npc belongs to map_session_data: pc_setpos clears it when the map changes ("Remove Cloaked NPCs on
    /// map change", src/map/pc.cpp:7035-7036, inside sd->state.changemap), not on a warp within the map, and a relog
    /// starts a new map_session_data with an empty list (pc.hpp:822). ro_server kept the uncloak until the NPC's option
    /// changed, so the player came back from another map, or logged in again, still seeing it. Since local batch 34.
    /// </summary>
    [Fact]
    public async Task APerPlayerUncloakEndsOnAMapChangeAndOnARelog()
    {
        const string shadow = "Shadow#twcloak3", probe = "$@cloaktouch3_probe";
        var (c, warp, user) = await CloakScene(shadow, "#twcloakc", probe);
        var nd = f.Server.World.Npcs.ByExName(shadow)!;
        var charId = (int)c.CharList!.Characters[0].Gid;
        bool Cloaked() => f.Server.Api.Unit.IsNpcCloaked(new CallContext(Caller.System, charId), nd.Id).Value; // npc_is_cloaked
        await using (c)
        {
            await warp(160, 120); // #twcloakc1: cloakoffnpcself for this player
            Assert.False(Cloaked());
            await warp(150, 120); // a warp within the map keeps the list
            Assert.False(Cloaked());

            await c.SayAsync("@warp izlude 128 114");
            await c.Map!.ExpectAsync(ZcNpcackMapmove.PacketId);
            await c.Map.SendAsync(new CzNotifyActorinit());
            await c.Map.ExpectAsync(ZcMappropertyR2.PacketId);
            await c.Map.DrainAsync(0.3);
            Assert.True(Cloaked()); // the map change cleared it
            await warp(174, 120); // back in the shadow's area: cloaked again, no OnTouch
            Assert.Equal(0, Probe(probe));

            await warp(160, 120); // uncloaked once more, then the character logs out off the trigger's area
            Assert.False(Cloaked());
            await warp(150, 120);
        }
        await TestWait.Until(() => f.Server.World.OnlineByChar(charId) is null);
        Assert.Null(f.Server.World.OnlineByChar(charId));

        await using var again = new TestClient(f);
        await again.EnterMapAsync(user);
        Assert.True(Cloaked()); // a new map_session_data: an empty sd->cloaked_npc
        Assert.Equal(0, Probe(probe));
    }
}
