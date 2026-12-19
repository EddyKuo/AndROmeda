// The variant's commands (Crawl.cs, also run by Walk.cs): GM commands sent as chat, each answered by a chat line, and
// the "!" commands a player does instead (!equip, !use, !fill, !guild, !unequip, !merdelete).
using System.Text;
using RoServer.Protocol;

namespace RoServer.Diff;

public static partial class Crawl
{
    /// <summary>The variant's GM commands, each answered by a chat line.</summary>
    internal static async Task SeedAsync(Player me, Variant v, List<string> errors, CancellationToken ct)
    {
        foreach (var c in v.Commands)
        {
            if (c.StartsWith("!equip ", StringComparison.Ordinal))
            {
                await EquipAsync(me, c, v, errors, ct);
                continue;
            }
            if (c.StartsWith("!use ", StringComparison.Ordinal))
            {
                await UseAsync(me, c, v, errors, ct);
                continue;
            }
            if (c == "!fill" || c.StartsWith("!fill ", StringComparison.Ordinal))
            {
                // the character loaded up to its weight limit, for the "you are carrying too much" answers of
                // checkweight(...) == 0 and MaxWeight - Weight < n: as many Jellopy (weight 1.0) as still fit
                // (pc_additem refuses only above max_weight, pc.cpp), so no item of weight 1 or more fits after it.
                // "!fill <n>" (n in tenths, as the script's MaxWeight - Weight) loads only until less than n is free, so
                // a script that first wants checkweight(item, 1) to pass and then MaxWeight - Weight < n to hold gets
                // both (An Old Woman#pa0829, Goodman#qsk_bs)
                if (me.MaxWeight <= 0) { errors.Add($"{v.Name}: !fill: no weight from the server"); continue; }
                var free = me.MaxWeight - me.Weight;
                int room;
                if (c == "!fill") room = free / 10;
                else if (int.TryParse(c.AsSpan(6).Trim(), out var under) && under > 0) room = free < under ? 0 : (free - under) / 10 + 1;
                else { errors.Add($"{v.Name}: {c}: not a weight"); continue; }
                room = Math.Min(room, 30000);
                if (room > 0) await SeedAsync(me, new Variant(v.Name, [$"@item 909 {room}"]), errors, ct);
                continue;
            }
            if (c.StartsWith("!guild ", StringComparison.Ordinal))
            {
                await GuildAsync(me, c[7..].Trim(), v, errors, ct);
                continue;
            }
            if (c == "!unequip")
            {
                // takes off everything worn, as a player does (CZ_REQ_TAKEOFF_EQUIP per item, clif_parse_UnequipItem ->
                // pc_unequipitem): @itemreset leaves worn items (atcommand.cpp:1652, equip == 0), and a script that
                // wants Weight == 0 (the Hypnotist's reset, npc/re/other/resetskill.txt:95) needs them gone as well
                foreach (var (index, _) in me.Worn.ToList())
                {
                    var off = await me.SendAsync("unequip", new CzReqTakeoffEquip { Index = (ushort)index },
                        p => Player.IdOf(p) == ZcReqTakeoffEquipAck.PacketId, timeoutMs: 4000, quietMs: TalkQuietMs, ct: ct);
                    if (off.Any(p => Player.IdOf(p) == ZcReqTakeoffEquipAck.PacketId && ZcReqTakeoffEquipAck.Decode(p).Flag == 0))
                        me.Worn.Remove(index);
                    else
                        errors.Add($"{v.Name}: !unequip: index {index} not taken off");
                }
                continue;
            }
            if (c == "!merdelete")
            {
                // the client's "cancel contract" (CZ_MER_COMMAND 2 -> mercenary_delete(sd->md, 2), clif.cpp:18364-18371)
                await me.SendAsync("mercenary delete", new CzMerCommand { Command = 2 }, quietMs: 500, ct: ct);
                continue;
            }
            // most commands answer with a chat line; a successful @setquest / @completequest / @erasequest answers
            // only with the quest window packets (ACMD_FUNC(setquest) prints nothing), so those end the wait as well
            List<byte[]> got;
            static bool Answer(byte[] p) => Player.IdOf(p) == ZcNotifyPlayerchat.PacketId || Player.NameOf(p).Contains("QUEST", StringComparison.Ordinal);
            try
            {
                // ZC_NPCACK_MAPMOVE ends the wait as well: a script's mapwarp / warp that lands just before the command
                // takes the character off the map, the server drops the command (clif.cpp:25791-25792) and only the
                // map move comes; thrown away with the timeout, the map was never loaded and every later packet was
                // dropped too (NPC coverage round 9: ranger-tests, the Third Test Timer's mapwarp at 121 s,
                // ranger.txt:1434-1437, during the @killmonster steps)
                got = await me.SendAsync($"seed {c}", new CzRequestChat { Message = Player.Latin1($"{me.CharName} : {c}") },
                    p => Answer(p) || Player.IdOf(p) == ZcNpcackMapmove.PacketId, timeoutMs: 4000, quietMs: TalkQuietMs, ct: ct);
            }
            catch (ScenarioException) { continue; } // nothing at all: a command that answers nothing
            // a @warp (or @jump, @go) in the commands: load the new map, or the server drops every packet after it
            // (clif.cpp:25791-25792) and the next command gets no answer
            if (got.Any(p => Player.IdOf(p) == ZcNpcackMapmove.PacketId))
            {
                await me.SendAsync("actorinit", new CzNotifyActorinit(), p => Player.IdOf(p) == ZcMappropertyR2.PacketId, timeoutMs: 15000, quietMs: 200, ct: ct);
                // the move was not the command's (no answer came with it, and the command does not move the character):
                // the command was dropped, send it again
                var moves = c.Split(' ')[0] is "@warp" or "@rura" or "@warpto" or "@mapmove" or "@jump" or "@go" or "@load"
                    or "@return" or "@jumpto" or "@goto" or "@recall";
                if (!moves && !got.Any(Answer))
                {
                    try
                    {
                        got = await me.SendAsync($"seed {c} (again)", new CzRequestChat { Message = Player.Latin1($"{me.CharName} : {c}") },
                            Answer, timeoutMs: 4000, quietMs: TalkQuietMs, ct: ct);
                    }
                    catch (ScenarioException) { continue; }
                    if (got.Any(p => Player.IdOf(p) == ZcNpcackMapmove.PacketId))
                        await me.SendAsync("actorinit", new CzNotifyActorinit(), p => Player.IdOf(p) == ZcMappropertyR2.PacketId, timeoutMs: 15000, quietMs: 200, ct: ct);
                }
            }
            // a failed command ends with "<command> failed." (is_atcommand, atcommand.cpp:12097-12102)
            foreach (var p in got.Where(p => Player.IdOf(p) == ZcNotifyPlayerchat.PacketId))
            {
                var text = Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(p).Message).TrimEnd('\0');
                if (text.EndsWith(" failed.", StringComparison.Ordinal) || text.Contains("Unknown Command", StringComparison.Ordinal))
                {
                    errors.Add($"{v.Name}: {c}: {text}");
                    break;
                }
            }
        }
    }

    /// <summary>
    /// "!equip &lt;item id&gt;" (a variant or walk command, not a GM command): wears the item as a player does
    /// (CZ_REQ_WEAR_EQUIP with the index and location ZC_ITEM_PICKUP_ACK gave when @item handed it over), for a script
    /// that tests isequipped / getequipid.
    /// </summary>
    private static async Task EquipAsync(Player me, string command, Variant v, List<string> errors, CancellationToken ct)
    {
        if (!uint.TryParse(command.AsSpan(7).Trim(), out var id)) { errors.Add($"{v.Name}: {command}: not an item id"); return; }
        var held = me.Wearable.Where(w => w.Value.Nameid == id && me.Inventory.ContainsKey(w.Key)).Select(w => (int?)w.Key).FirstOrDefault();
        if (held is not { } index) { errors.Add($"{v.Name}: {command}: no such item to wear"); return; }
        var got = await me.SendAsync($"equip {id}", new CzReqWearEquip { Index = (ushort)index, Position = me.Wearable[index].Location },
            p => Player.IdOf(p) == ZcReqWearEquipAck.PacketId, timeoutMs: 4000, quietMs: TalkQuietMs, ct: ct);
        // clif_equipitemack: ITEM_EQUIP_ACK_OK (0) when worn
        if (ZcReqWearEquipAck.Decode(got.Last(p => Player.IdOf(p) == ZcReqWearEquipAck.PacketId)).Result != 0)
            errors.Add($"{v.Name}: {command}: not worn");
        else
            me.Worn[index] = me.Wearable[index].Location;
    }

    /// <summary>
    /// "!use &lt;item id&gt;" (a walk command, not a GM command): uses the item as a player does (CZ_USE_ITEM2 with its
    /// inventory index), for a quest that wants an item's script run: the Arch Bishop trial's Valkyrie scroll summons
    /// the mercenary the checkpoints test (mercenary_create 2037, db/re/item_db_usable.yml 12381).
    /// </summary>
    private static async Task UseAsync(Player me, string command, Variant v, List<string> errors, CancellationToken ct)
    {
        if (!uint.TryParse(command.AsSpan(5).Trim(), out var id)) { errors.Add($"{v.Name}: {command}: not an item id"); return; }
        var held = me.Inventory.Where(i => i.Value.Nameid == id && i.Value.Count > 0).Select(i => (int?)i.Key).FirstOrDefault();
        if (held is not { } index) { errors.Add($"{v.Name}: {command}: no such item to use"); return; }
        var got = await me.SendAsync($"use {id}", new CzUseItem2 { Index = (ushort)index, Aid = me.Aid },
            p => Player.IdOf(p) == ZcUseItemAck.PacketId, timeoutMs: 4000, quietMs: 300, ct: ct);
        // clif_useitemack: result 1 when the item was used
        if (ZcUseItemAck.Decode(got.Last(p => Player.IdOf(p) == ZcUseItemAck.PacketId)).Result == 0)
            errors.Add($"{v.Name}: {command}: not used");
    }

    /// <summary>
    /// "!guild &lt;name&gt;" (a walk command, not a GM command): founds a guild as a player does, with an Emperium
    /// (@item 714, then CZ_REQ_MAKE_GUILD, clif_parse_CreateGuild -> guild_create, guild.cpp), for a script that wants
    /// getcharid(2) > 0 (Ledrion's party relay, npc/quests/partyrelay.txt:39). ZC_RESULT_MAKE_GUILD 0 is success.
    /// </summary>
    private static async Task GuildAsync(Player me, string name, Variant v, List<string> errors, CancellationToken ct)
    {
        if (name.Length is 0 or > 23) { errors.Add($"{v.Name}: !guild: a name of 1..23 characters"); return; }
        await SeedAsync(me, new Variant(v.Name, ["@item 714 1"]), errors, ct);
        var got = await me.SendAsync($"guild {name}", new CzReqMakeGuild { Gid = me.Cid, GuildName = Player.Latin1(name) },
            p => Player.IdOf(p) == ZcResultMakeGuild.PacketId, timeoutMs: 6000, quietMs: 300, ct: ct);
        var r = ZcResultMakeGuild.Decode(got.Last(p => Player.IdOf(p) == ZcResultMakeGuild.PacketId)).Result;
        if (r != 0) errors.Add($"{v.Name}: !guild {name}: ZC_RESULT_MAKE_GUILD {r}");
    }
}
