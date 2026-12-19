// The scenarios of the cross-server diff tests (PRD §9.2). Each one starts from
// the character state diff_run.py puts in both databases (map and cell in
// diff_run.py SCENARIOS) and ends with CZ_REQ_DISCONNECT, so the server saves.
using System.Buffers.Binary;
using RoServer.Protocol;

namespace RoServer.Diff;

public static class Scenarios
{
    public static readonly string[] All = ["enter", "walk", "chat", "npc_dialog", "shop", "attack_poring", "npc", "hold", "gm", "steps"];

    // Man from Morocc, upstream/rathena/npc/quests/quests_nameless.txt:11409 (rumour_nd == 0 after the fixture):
    // mes, next, select("Nice day today, huh?:How's Morocc lately?") -> 1, mes, close. 13 cells from 160,191,
    // inside rathena's click range (npc_checknear: AREA_SIZE + 1).
    private const int DialogNpcX = 163, DialogNpcY = 204;
    // Tool Dealer in prt_in (upstream/rathena/npc/merchants/shops.txt:254, npc/re/merchants/Dealer_Update.txt:169).
    private const int ShopNpcX = 126, ShopNpcY = 76;
    private const uint RedPotion = 501;
    private const short Poring = 1002;

    /// <summary>
    /// CZ_NOTIFY_ACTORINIT after a ZC_NPCACK_MAPMOVE, until the map is loaded. Another map move may come instead of the
    /// map properties: rAthena's pc_setpos tags a player warped while off the map for a rewarp (state.rewarp), sent
    /// after LoadEnd (a battleground member leaving by a warp is moved twice, live batch 41); load that map too.
    /// </summary>
    private static async Task<List<byte[]>> LoadMapAsync(Player me, CancellationToken ct)
    {
        List<byte[]> all = [];
        for (var i = 0; i < 3; i++)
        {
            var got = await me.SendAsync("map change", new CzNotifyActorinit(), p => Id(p) == ZcMappropertyR2.PacketId || Id(p) == ZcNpcackMapmove.PacketId, ct: ct);
            all.AddRange(got);
            if (!got.Any(p => Id(p) == ZcNpcackMapmove.PacketId)) break;
        }
        return all;
    }

    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    private static Unit? NearestMob(Player me, short job) => me.Units.Values.Where(u => u.Type == Player.TypeMob && u.Job == job)
        .OrderBy(u => Math.Max(Math.Abs(u.X - me.X), Math.Abs(u.Y - me.Y))).FirstOrDefault();

    private static Unit? NearestMobTo(Player me, short job, int x, int y) => me.Units.Values.Where(u => u.Type == Player.TypeMob && u.Job == job)
        .OrderBy(u => Math.Max(Math.Abs(u.X - x), Math.Abs(u.Y - y))).FirstOrDefault();

    /// <summary>A monster at (mx, my) chasing a player at (px, py): the player jumps to Q, three cells from the monster along
    /// the y axis away from the player (or +y when they share a row), so the monster's straight path to Q crosses P, the
    /// cell next to it, which the player never stood on (live batch 23: a monster walking into a Warp Portal).</summary>
    private static ((int X, int Y) P, (int X, int Y) Q) ChasePath(int mx, int my, int px, int py)
    {
        var ey = my == py ? 1 : Math.Sign(my - py);
        return ((mx, my + ey), (mx, my + 3 * ey));
    }

    /// <param name="npcName">"npc" only: the NPC's name as the map sends it (a prefix is enough).</param>
    /// <param name="choices">"npc" only: menu answers in order.</param>
    /// <param name="holdSeconds">"hold" only: how long to stay online.</param>
    /// <param name="say">"gm" only: chat lines (GM commands) said in order before holding.</param>
    /// <param name="attackJob">"gm" only: a monster class to keep attacking (the nearest one in view), 0 for none.</param>
    /// <param name="throwItem">"gm" only: an item id from the inventory to drop on the floor after the commands.</param>
    public static async Task RunAsync(string name, Player me, CancellationToken ct, string? npcName = null, byte[]? choices = null, int holdSeconds = 20,
        IReadOnlyList<string>? say = null, short attackJob = 0, uint throwItem = 0)
    {
        switch (name)
        {
            case "gm":
            {
                // Live checks: say GM commands, optionally drop an item and attack a monster class, then hold and log
                // what arrives every second.
                // Skill, emotion, chat, sprite and item packets are written out with their fields (--detail).
                var detail = new HashSet<string>(["ZC_USESKILL_ACK", "ZC_USESKILL_ACK2", "ZC_USE_SKILL", "ZC_USE_SKILL2", "ZC_NOTIFY_SKILL",
                    "ZC_NOTIFY_SKILL2", "ZC_NOTIFY_GROUNDSKILL", "ZC_EMOTION", "ZC_NPC_CHAT", "ZC_NPCSPRITE_CHANGE", "ZC_ITEM_FALL_ENTRY",
                    "ZC_ITEM_DISAPPEAR", "ZC_SKILL_ENTRY", "ZC_SKILL_ENTRY5", "ZC_MSG_STATE_CHANGE", "ZC_MSG_STATE_CHANGE2", "ZC_MSG_STATE_CHANGE3",
                    "ZC_USE_ITEM_ACK", "ZC_DISPEL", "ZC_ACK_REQNAMEALL_NPC", "ZC_NOTIFY_ACT", "ZC_NOTIFY_ACT3", "ZC_NOTIFY_VANISH",
                    "ZC_ATTACK_FAILURE_FOR_DISTANCE", "ZC_ITEM_PICKUP_ACK3", "ZC_ITEM_THROW_ACK"]);
                var start = DateTime.UtcNow;
                var died = false;
                me.Hook(p =>
                {
                    var n = Player.NameOf(p);
                    if (Id(p) == ZcNotifyVanish.PacketId && ZcNotifyVanish.Decode(p) is { Type: 1 } v && v.Gid == me.Aid) died = true;
                    if (detail.Contains(n))
                        me.Notes.Add($"{(DateTime.UtcNow - start).TotalMilliseconds:0} {n} {PacketJson.Fields(p)?.ToJsonString()}");
                    return false;
                });
                foreach (var line in say ?? [])
                    if (line.StartsWith("quiet:", StringComparison.Ordinal)) await me.SayAsync("say " + line, line[6..], p => true, ct: ct);
                    else await me.SayAsync("say " + line, line, ct: ct);
                if (throwItem != 0 && me.Inventory.FirstOrDefault(kv => kv.Value.Nameid == throwItem) is { Value.Count: > 0 } it)
                    await me.SendAsync("throw", new CzItemThrow2 { Index = (ushort)it.Key, Count = 1 }, ct: ct);
                var end = DateTime.UtcNow.AddSeconds(holdSeconds);
                try
                {
                    while (DateTime.UtcNow < end)
                    {
                        if (died)
                        {
                            died = false;
                            await me.SayAsync("alive", "@alive", ct: ct); // stay in the fight
                        }
                        if (attackJob != 0 && me.Units.Values.Where(u => u.Type == Player.TypeMob && u.Job == attackJob)
                                .OrderBy(u => Math.Max(Math.Abs(u.X - me.X), Math.Abs(u.Y - me.Y))).FirstOrDefault() is { } mob)
                        {
                            var got = await me.SendAsync("attack", new CzRequestAct2 { TargetGid = mob.Id, Action = 7 }, timeoutMs: 1000, quietMs: 1000, ct: ct);
                            if (got.LastOrDefault(p => Id(p) == ZcAttackFailureForDistance.PacketId) is { } far)
                            {
                                // out of reach: walk to the cell before the target, as ro_client does
                                var away = ZcAttackFailureForDistance.Decode(far);
                                var (cx, cy) = (away.TargetX - Math.Sign(away.TargetX - me.X), away.TargetY - Math.Sign(away.TargetY - me.Y));
                                await me.SendAsync("chase", new CzRequestMove2 { Dest = new Pos((ushort)cx, (ushort)cy, 0) }, timeoutMs: 1000, quietMs: 600, ct: ct);
                            }
                        }
                        else
                            await me.SettleAsync("hold", null, timeoutMs: 1000, quietMs: 1000, ct: ct);
                    }
                }
                catch (EndOfStreamException) { me.Notes.Add("gm: the server closed the connection"); }
                break;
            }

            case "steps":
            {
                // Live comparisons recorded through ro_proxy: --say holds the steps, ';'-separated: "@cmd" says a GM
                // command, "hex:0438..." sends a raw client packet ("{aid}" in it: the account id), "equip:ITEMID:POS" and
                // "skill:ID:LV[:AID|:mCLASS]" wear an item and use a skill (on oneself, a unit or the nearest monster of a class),
                // "ground:ID:LV:DX:DY" uses a ground skill on a cell relative to the player ("groundm:ID:LV:CLASS" on the nearest monster of that class),
                // "groundpath:ID:LV:CLASS:AID" on the cell a monster chasing that player crosses after "jumppath:CLASS" (ChasePath), "walk:DX:DY" walks ("walkto:X:Y" to a cell), "wait:MS" reads for that long ("until:EPOCHMS:S" until a wall-clock time), "quiet:@cmd" says a command that
                // answers with something other than a chat line, "talk:NAME:1,2"
                // walks an NPC's dialog with those menu choices, "attack:MOBCLASS:MS" attacks the nearest one for that long, "partyok" accepts the last party invitation, "guildok"/"guildno" answer the last guild invitation, "guildleave" and
                // "guildexpel:AID:CID" leave or expel from one's guild, "tradeadd:ITEMID:AMOUNT" puts an item into the open trade, "cart:ITEMID:AMOUNT" moves an item into the cart. Then the character holds for --seconds, answering
                // map changes like "hold".
                // "noload" stops answering map changes (the player stays on the loading screen, live batch 43: a warp while
                // loading only tags the rewarp, pc.cpp:7115-7120); "load" sends CZ_NOTIFY_ACTORINIT and answers again.
                var deferLoad = false;
                foreach (var step in say ?? [])
                {
                    List<byte[]> got = [];
                    if (step == "noload")
                    {
                        deferLoad = true;
                        continue;
                    }
                    if (step == "load")
                    {
                        deferLoad = false;
                        await LoadMapAsync(me, ct);
                        continue;
                    }
                    if (step.StartsWith("hex:", StringComparison.Ordinal)) // "{aid}" in the hex: the account id, 4 bytes little-endian
                    {
                        // live batch 48: "{mob:CLASS}" the id of the nearest monster of that class, "{npc:NAME}" an NPC's id
                        // (ids differ between servers; the right-click /kick packet carries one)
                        var body = System.Text.RegularExpressions.Regex.Replace(step[4..].Replace("{aid}",
                            Convert.ToHexString(BitConverter.GetBytes(me.Aid))), @"\{(mob|npc):([^}]+)\}", m =>
                        {
                            uint id = 0;
                            if (m.Groups[1].Value == "mob")
                            {
                                if (NearestMob(me, short.Parse(m.Groups[2].Value)) is { } mob) id = mob.Id;
                                else me.Notes.Add($"{step}: no such monster in sight");
                            }
                            else
                            {
                                try { id = me.FindNpcNamed(m.Groups[2].Value).Id; }
                                catch (ScenarioException e) { me.Notes.Add($"{step}: {e.Message}"); }
                            }
                            return Convert.ToHexString(BitConverter.GetBytes(id));
                        });
                        got = await me.SendAsync(step, new RawPacket(Convert.FromHexString(body)), timeoutMs: 1500, quietMs: 800, ct: ct);
                    }
                    else if (step.StartsWith("until:", StringComparison.Ordinal)) // until:EPOCHMS:SECONDS reads until that wall-clock time (players in step)
                    {
                        var parts = step[6..].Split(':');
                        var ms = (int)(long.Parse(parts[0]) + (long)(double.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) * 1000) - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                        if (ms <= 0) me.Notes.Add($"{step}: {-ms} ms late");
                        // short reads: a packet restarts SettleAsync's quiet time, so one long read can run past the time
                        var end = DateTime.UtcNow.AddMilliseconds(ms);
                        for (var left = ms; left > 0; left = (int)(end - DateTime.UtcNow).TotalMilliseconds)
                            got.AddRange(await me.SettleAsync(step, null, timeoutMs: Math.Min(left, 300), quietMs: Math.Min(left, 300), ct: ct));
                    }
                    else if (step.StartsWith("wait:", StringComparison.Ordinal))
                        got = await me.SettleAsync(step, null, timeoutMs: int.Parse(step[5..]), quietMs: int.Parse(step[5..]), ct: ct);
                    else if (step.StartsWith("equip:", StringComparison.Ordinal)) // equip:ITEMID:POSITION
                    {
                        var parts = step[6..].Split(':');
                        if (me.Inventory.FirstOrDefault(kv => kv.Value.Nameid == uint.Parse(parts[0])) is { Value.Count: > 0 } item)
                            got = await me.SendAsync(step, new CzReqWearEquip { Index = (ushort)item.Key, Position = uint.Parse(parts[1]) }, timeoutMs: 1500, quietMs: 800, ct: ct);
                        else me.Notes.Add($"{step}: not in the inventory");
                    }
                    else if (step.StartsWith("skill:", StringComparison.Ordinal)) // skill:ID:LV[:TARGET_AID], on oneself by default
                    {
                        var parts = step[6..].Split(':');
                        var target = me.Aid;
                        if (parts.Length > 2 && parts[2].StartsWith('m')) // mCLASS: the nearest monster of that class
                        {
                            var job = short.Parse(parts[2][1..]);
                            if (NearestMob(me, job) is { } mob) target = mob.Id;
                            else me.Notes.Add($"{step}: no such monster in sight");
                        }
                        else if (parts.Length > 2) target = uint.Parse(parts[2]);
                        got = await me.SendAsync(step, new CzUseSkill2 { SkillId = ushort.Parse(parts[0]), SkillLv = ushort.Parse(parts[1]),
                            TargetId = target }, timeoutMs: 1500, quietMs: 800, ct: ct);
                    }
                    else if (step.StartsWith("groundm:", StringComparison.Ordinal)) // groundm:ID:LV:CLASS, the cell of the nearest monster of that class
                    {
                        var parts = step[8..].Split(':');
                        if (NearestMob(me, short.Parse(parts[2])) is { } mob)
                            got = await me.SendAsync(step, new CzUseSkillToground2 { SkillId = ushort.Parse(parts[0]), SkillLv = ushort.Parse(parts[1]),
                                X = (ushort)mob.X, Y = (ushort)mob.Y }, timeoutMs: 1500, quietMs: 800, ct: ct);
                        else me.Notes.Add($"{step}: no such monster in sight");
                    }
                    else if (step.StartsWith("groundpath:", StringComparison.Ordinal)) // groundpath:ID:LV:CLASS:AID, cell P of ChasePath (AID 0: oneself)
                    {
                        var parts = step[11..].Split(':');
                        var aid = uint.Parse(parts[3]);
                        var (tx, ty) = aid == 0 || aid == me.Aid ? (me.X, me.Y) : me.Units.TryGetValue(aid, out var tu) ? (tu.X, tu.Y) : (-1, -1);
                        if (tx < 0) me.Notes.Add($"{step}: player {aid} not in sight");
                        else if (NearestMobTo(me, short.Parse(parts[2]), tx, ty) is { } mob)
                        {
                            var (p, _) = ChasePath(mob.X, mob.Y, tx, ty);
                            me.Notes.Add($"{step}: monster at {mob.X},{mob.Y}, player at {tx},{ty}, portal cell {p.X},{p.Y}");
                            got = await me.SendAsync(step, new CzUseSkillToground2 { SkillId = ushort.Parse(parts[0]), SkillLv = ushort.Parse(parts[1]),
                                X = (ushort)p.X, Y = (ushort)p.Y }, timeoutMs: 1500, quietMs: 800, ct: ct);
                        }
                        else me.Notes.Add($"{step}: no such monster in sight");
                    }
                    else if (step.StartsWith("walkpath:", StringComparison.Ordinal)) // walkpath:CLASS, walk to cell Q of ChasePath
                    {
                        // a walk keeps the player on the map (an @jump leaves it until CZ_NOTIFY_ACTORINIT and starts
                        // the warp invincibility, pc_setinvincibletimer)
                        if (NearestMob(me, short.Parse(step[9..])) is { } mob)
                        {
                            var (_, q) = ChasePath(mob.X, mob.Y, me.X, me.Y);
                            me.Notes.Add($"{step}: monster at {mob.X},{mob.Y}, player at {me.X},{me.Y}, walk to {q.X},{q.Y}");
                            got = await me.SendAsync(step, new CzRequestMove2 { Dest = new Pos((ushort)q.X, (ushort)q.Y, 0) },
                                timeoutMs: 1500, quietMs: 1500, ct: ct);
                        }
                        else me.Notes.Add($"{step}: no such monster in sight");
                    }
                    else if (step.StartsWith("jumppath:", StringComparison.Ordinal)) // jumppath:CLASS, "@jump" to cell Q of ChasePath
                    {
                        if (NearestMob(me, short.Parse(step[9..])) is { } mob)
                        {
                            var (_, q) = ChasePath(mob.X, mob.Y, me.X, me.Y);
                            me.Notes.Add($"{step}: monster at {mob.X},{mob.Y}, player at {me.X},{me.Y}, jump to {q.X},{q.Y}");
                            got = await me.SayAsync(step, $"@jump {q.X} {q.Y}", ct: ct);
                        }
                        else me.Notes.Add($"{step}: no such monster in sight");
                    }
                    else if (step.StartsWith("ground:", StringComparison.Ordinal)) // ground:ID:LV:DX:DY, a cell relative to the player
                    {
                        var parts = step[7..].Split(':');
                        got = await me.SendAsync(step, new CzUseSkillToground2 { SkillId = ushort.Parse(parts[0]), SkillLv = ushort.Parse(parts[1]),
                            X = (ushort)(me.X + int.Parse(parts[2])), Y = (ushort)(me.Y + int.Parse(parts[3])) }, timeoutMs: 1500, quietMs: 800, ct: ct);
                    }
                    else if (step.StartsWith("walkto:", StringComparison.Ordinal)) // walkto:X:Y walks to a cell of the map
                    {
                        var parts = step[7..].Split(':');
                        var (x, y) = (int.Parse(parts[0]), int.Parse(parts[1]));
                        got = await me.SendAsync(step, new CzRequestMove2 { Dest = new Pos((ushort)x, (ushort)y, 0) },
                            timeoutMs: 1500, quietMs: Math.Max(Math.Abs(x - me.X), Math.Abs(y - me.Y)) * 150 + 600, ct: ct);
                    }
                    else if (step.StartsWith("walk:", StringComparison.Ordinal)) // walk:DX:DY, then read until the walk is over
                    {
                        var parts = step[5..].Split(':');
                        var (dx, dy) = (int.Parse(parts[0]), int.Parse(parts[1]));
                        got = await me.SendAsync(step, new CzRequestMove2 { Dest = new Pos((ushort)(me.X + dx), (ushort)(me.Y + dy), 0) },
                            timeoutMs: 1500, quietMs: Math.Max(Math.Abs(dx), Math.Abs(dy)) * 150 + 600, ct: ct);
                    }
                    else if (step.StartsWith("attack:", StringComparison.Ordinal)) // attack:MOBCLASS:MS keeps attacking the nearest one
                    {
                        var parts = step[7..].Split(':');
                        var (job, until) = (short.Parse(parts[0]), DateTime.UtcNow.AddMilliseconds(int.Parse(parts[1])));
                        if (NearestMob(me, job) is { } mob)
                        {
                            // Out of reach (ZC_ATTACK_FAILURE_FOR_DISTANCE): walk to the cell before the target and ask
                            // again, as ro_client does (online_units.cpp on_zc_attack_failure_for_distance) and "gm" here.
                            while (DateTime.UtcNow < until)
                            {
                                var part = await me.SendAsync(step, new CzRequestAct2 { TargetGid = mob.Id, Action = 7 }, timeoutMs: 1000, quietMs: 1000, ct: ct);
                                got.AddRange(part);
                                if (part.LastOrDefault(p => Id(p) == ZcAttackFailureForDistance.PacketId) is { } far)
                                {
                                    var away = ZcAttackFailureForDistance.Decode(far);
                                    var (cx, cy) = (away.TargetX - Math.Sign(away.TargetX - me.X), away.TargetY - Math.Sign(away.TargetY - me.Y));
                                    var cells = Math.Max(Math.Abs(cx - me.X), Math.Abs(cy - me.Y));
                                    got.AddRange(await me.SendAsync(step + " chase", new CzRequestMove2 { Dest = new Pos((ushort)cx, (ushort)cy, 0) },
                                        timeoutMs: 1000, quietMs: cells * 150 + 600, ct: ct));
                                    continue;
                                }
                                if (!me.Units.ContainsKey(mob.Id)) break; // dead or gone
                                got.AddRange(await me.SettleAsync(step, null, timeoutMs: 1000, quietMs: 1000, ct: ct));
                            }
                        }
                        else me.Notes.Add($"{step}: no such monster in sight");
                    }
                    else if (step.StartsWith("quiet:", StringComparison.Ordinal)) // a GM command that answers with no chat line
                        got = await me.SayAsync(step, step[6..], p => true, ct: ct);
                    else if (step == "partyok") // accept the last party invitation (its party id differs between servers)
                        got = await me.SendAsync(step, new CzPartyJoinReqAck { PartyId = me.LastPartyInvite, Flag = 1 }, timeoutMs: 1500, quietMs: 800, ct: ct);
                    else if (step == "guildok" || step == "guildno") // answer the last guild invitation (its guild id differs between servers)
                        got = await me.SendAsync(step, new CzJoinGuild { GuildId = me.LastGuildInvite, Answer = step == "guildok" ? 1 : 0 }, timeoutMs: 1500, quietMs: 800, ct: ct);
                    else if (step == "guildleave") // CZ_REQ_LEAVE_GUILD for one's own guild
                        got = await me.SendAsync(step, new CzReqLeaveGuild { GuildId = me.GuildId, Aid = me.Aid, Cid = me.Cid, Message = Player.Latin1("live") },
                            timeoutMs: 1500, quietMs: 800, ct: ct);
                    else if (step.StartsWith("guildexpel:", StringComparison.Ordinal)) // guildexpel:AID:CID from one's own guild
                    {
                        var parts = step[11..].Split(':');
                        got = await me.SendAsync(step, new CzReqBanGuild { GuildId = me.GuildId, Aid = uint.Parse(parts[0]), Cid = uint.Parse(parts[1]),
                            Message = Player.Latin1("live") }, timeoutMs: 1500, quietMs: 800, ct: ct);
                    }
                    else if (step.StartsWith("tradeadd:", StringComparison.Ordinal)) // tradeadd:ITEMID:AMOUNT puts an inventory item into the open trade
                    {
                        var parts = step[9..].Split(':');
                        if (me.Inventory.FirstOrDefault(kv => kv.Value.Nameid == uint.Parse(parts[0])) is { Value.Count: > 0 } item)
                            got = await me.SendAsync(step, new CzAddExchangeItem { Index = (ushort)item.Key, Amount = int.Parse(parts[1]) }, timeoutMs: 1500, quietMs: 800, ct: ct);
                        else me.Notes.Add($"{step}: not in the inventory");
                    }
                    else if (step.StartsWith("useitem:", StringComparison.Ordinal)) // useitem:ITEMID uses the first stack of that item (CZ_USE_ITEM2)
                    {
                        if (me.Inventory.FirstOrDefault(kv => kv.Value.Nameid == uint.Parse(step[8..])) is { Value.Count: > 0 } item)
                            got = await me.SendAsync(step, new CzUseItem2 { Index = (ushort)item.Key, Aid = me.Aid }, timeoutMs: 1500, quietMs: 800, ct: ct);
                        else me.Notes.Add($"{step}: not in the inventory");
                    }
                    else if (step.StartsWith("cart:", StringComparison.Ordinal)) // cart:ITEMID:AMOUNT moves an inventory item into the cart
                    {
                        var parts = step[5..].Split(':');
                        if (me.Inventory.FirstOrDefault(kv => kv.Value.Nameid == uint.Parse(parts[0])) is { Value.Count: > 0 } item)
                            got = await me.SendAsync(step, new CzMoveItemFromBodyToCart { Index = (short)item.Key, Count = int.Parse(parts[1]) }, timeoutMs: 1500, quietMs: 800, ct: ct);
                        else me.Notes.Add($"{step}: not in the inventory");
                    }
                    else if (step.StartsWith("talkcmd:", StringComparison.Ordinal)) // talkcmd:NAME:PICKS:TEXT says TEXT on the first dialog page, then walks the dialog
                    {
                        var parts = step[8..].Split(':', 3);
                        var picks = parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(byte.Parse);
                        try { await me.TalkAsync(me.FindNpcNamed(parts[0]), new Queue<byte>(picks), 0, ct, parts[2]); }
                        catch (ScenarioException e) { me.Notes.Add($"{step}: {e.Message}"); }
                    }
                    else if (step.StartsWith("drop:", StringComparison.Ordinal)) // drop:ITEMID:AMOUNT throws an inventory item (CZ_ITEM_THROW2)
                    {
                        var parts = step[5..].Split(':');
                        if (me.Inventory.FirstOrDefault(kv => kv.Value.Nameid == uint.Parse(parts[0])) is { Value.Count: > 0 } item)
                            got = await me.SendAsync(step, new CzItemThrow2 { Index = (ushort)item.Key, Count = ushort.Parse(parts[1]) }, timeoutMs: 1500, quietMs: 800, ct: ct);
                        else me.Notes.Add($"{step}: not in the inventory");
                    }
                    else if (step.StartsWith("cartget:", StringComparison.Ordinal)) // cartget:ITEMID:AMOUNT takes an item out of the cart
                    {
                        var parts = step[8..].Split(':');
                        if (me.Cart.FirstOrDefault(kv => kv.Value.Nameid == uint.Parse(parts[0])) is { Value.Count: > 0 } item)
                            got = await me.SendAsync(step, new CzMoveItemFromCartToBody { Index = (ushort)item.Key, Amount = int.Parse(parts[1]) }, timeoutMs: 1500, quietMs: 800, ct: ct);
                        else me.Notes.Add($"{step}: not in the cart");
                    }
                    else if (step.StartsWith("talkhold:", StringComparison.Ordinal) || step.StartsWith("talkresume:", StringComparison.Ordinal))
                    {
                        // talkhold:NAME:1,2 walks the dialog up to its first "next" page and leaves it open;
                        // talkresume:NAME presses "next" there and walks on to the script's close button
                        var resume = step.StartsWith("talkresume:", StringComparison.Ordinal);
                        var parts = step[(resume ? 11 : 9)..].Split(':');
                        var picks = parts.Length > 1 ? parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(byte.Parse) : [];
                        try { await me.TalkAsync(me.FindNpcNamed(parts[0]), new Queue<byte>(picks), 0, ct, holdAtNext: !resume, resume: resume); }
                        catch (ScenarioException e) { me.Notes.Add($"{step}: {e.Message}"); }
                    }
                    else if (step.StartsWith("talk:", StringComparison.Ordinal))
                    {
                        var parts = step[5..].Split(':');
                        var picks = parts.Length > 1 ? parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(byte.Parse) : [];
                        var moves = me.MapMoves;
                        try { await me.TalkAsync(me.FindNpcNamed(parts[0]), new Queue<byte>(picks), 0, ct); }
                        catch (ScenarioException e) { me.Notes.Add($"{step}: {e.Message}"); }
                        // a warp right after close2 (instance_enter, warp) arrives while the dialog closes: load the map as the client does
                        // (not after "noload": live batch 44 keeps a player on the loading screen of a script warp, bg_join)
                        if (me.MapMoves != moves && !deferLoad)
                            got = await LoadMapAsync(me, ct);
                    }
                    else
                        got = await me.SayAsync(step, step, ct: ct);
                    if (!deferLoad && got.Any(p => Id(p) == ZcNpcackMapmove.PacketId))
                    {
                        // @refresh (clif_refresh) sends ZC_NPCACK_MAPMOVE and the whole area itself, ending with
                        // ZC_NOTIFY_ACTORINIT; the client still answers CZ_NOTIFY_ACTORINIT, which gets no map properties
                        // (live batch 49)
                        if (got.FindLastIndex(p => Id(p) == ZcNotifyActorinit.PacketId) > got.FindLastIndex(p => Id(p) == ZcNpcackMapmove.PacketId))
                            await me.SendAsync("refresh: actorinit", new CzNotifyActorinit(), ct: ct);
                        else
                            await LoadMapAsync(me, ct);
                    }
                }
                goto case "hold";
            }

            case "hold":
            {
                // G4 (tools/gate/g4_mcp.py): stay online, reading everything, while the server MCP acts on the player.
                var end = DateTime.UtcNow.AddSeconds(holdSeconds);
                try
                {
                    while (DateTime.UtcNow < end)
                    {
                        var got = await me.SettleAsync("hold", null, timeoutMs: 1000, quietMs: 1000, ct: ct);
                        // a warp on the same map server: answer like the client (ZC_NPCACK_MAPMOVE -> CZ_NOTIFY_ACTORINIT)
                        if (got.Any(p => Player.IdOf(p) == ZcNpcackMapmove.PacketId))
                            await me.SendAsync("hold: map change", new CzNotifyActorinit(), p => Player.IdOf(p) == ZcMappropertyR2.PacketId, ct: ct);
                    }
                }
                catch (EndOfStreamException) { me.Notes.Add("hold: the server closed the connection"); }
                break;
            }

            case "npc":
            {
                // V3 (PRD §9.4): one test NPC of tests/script_conformance. A script that ends without close (a
                // script error) leaves the dialog open on both servers; that is a result, not a failure of the run.
                var npc = me.FindNpcNamed(npcName ?? throw new ArgumentException("npc: --npc NAME is required"));
                try { await me.TalkAsync(npc, new Queue<byte>(choices ?? []), 0, ct); }
                catch (ScenarioException e) { me.Notes.Add($"dialog did not close: {e.Message}"); }
                break;
            }

            case "enter":
                await me.SettleAsync("idle", null, quietMs: 1500, ct: ct);
                await me.SendAsync("time", new CzRequestTime2 { ClientTime = 5000 }, p => Id(p) == ZcNotifyTime.PacketId, ct: ct);
                break;

            case "walk":
            {
                foreach (var (dx, label) in new[] { (-6, "walk west"), (6, "walk back") })
                {
                    var (x0, y0) = (me.X, me.Y);
                    await me.SendAsync(label, new CzRequestMove2 { Dest = new Pos((ushort)(x0 + dx), (ushort)y0, 0) },
                        p => Id(p) == ZcNotifyPlayermove.PacketId, ct: ct);
                    // 150 ms a cell at the novice's speed; wait until the walk is over.
                    await me.SettleAsync("arrive", null, quietMs: Math.Abs(dx) * 150 + 600, ct: ct);
                }
                break;
            }

            case "chat":
                await me.SayAsync("chat", "hello from the diff test", ct: ct);
                break;

            case "npc_dialog":
            {
                var npc = me.FindNpcAt(DialogNpcX, DialogNpcY);
                await me.TalkAsync(npc, new Queue<byte>([1]), 0, ct);
                break;
            }

            case "shop":
            {
                var npc = me.FindNpcAt(ShopNpcX, ShopNpcY);
                var list = await me.TalkAsync(npc, new Queue<byte>(), 0, ct);
                if (Id(list) != ZcPcPurchaseItemlist.PacketId) throw new ScenarioException($"shop: got {Player.NameOf(list)}, not the buy list");
                if (ZcPcPurchaseItemlist.Decode(list).Items.All(i => i.ItemId != RedPotion)) throw new ScenarioException("shop: no Red Potion in the list");
                await me.SendAsync("buy", new CzPcPurchaseItemlist { Items = [new CzPcPurchaseItemlistSub { Amount = 2, ItemId = RedPotion }] },
                    p => Id(p) == ZcPcPurchaseResult.PacketId, ct: ct);
                break;
            }

            case "attack_poring":
            {
                // GM spawn next to the player (the fixture makes the account GM for this run), so the target is the
                // same on both servers; never in a town (ro-live-test rules).
                var before = me.Units.Keys.ToHashSet();
                Unit? mob = null;
                bool Spawned(byte[] p)
                {
                    mob = me.Units.Values.Where(u => u.Type == Player.TypeMob && u.Job == Poring && !before.Contains(u.Id))
                        .OrderBy(u => Math.Max(Math.Abs(u.X - me.X), Math.Abs(u.Y - me.Y))).FirstOrDefault();
                    return mob is not null;
                }
                await me.SayAsync("spawn", "@monster 1002 1", Spawned, ct);
                if (mob is null) throw new ScenarioException("spawn: no new Poring in view");
                var target = mob.Id;
                bool Died(byte[] p) => Id(p) == ZcNotifyVanish.PacketId && ZcNotifyVanish.Decode(p) is { Type: 1 } v && v.Gid == target;
                // As ro_client (online_units.cpp on_zc_attack_failure_for_distance): out of reach, walk to the cell
                // before the target and ask again, at most 5 times.
                for (var chase = 0; ; chase++)
                {
                    var got = await me.SendAsync("attack", new CzRequestAct2 { TargetGid = target, Action = 7 },
                        p => Died(p) || Id(p) == ZcAttackFailureForDistance.PacketId, timeoutMs: 90_000, quietMs: 1500, ct: ct);
                    if (got.Any(Died)) break;
                    var away = ZcAttackFailureForDistance.Decode(got.Last(p => Id(p) == ZcAttackFailureForDistance.PacketId));
                    if (chase == 5) throw new ScenarioException($"attack: still out of reach after 5 chases ({away.TargetX},{away.TargetY})");
                    var (tx, ty) = (away.TargetX, away.TargetY);
                    var (cx, cy) = (tx - Math.Sign(tx - me.X), ty - Math.Sign(ty - me.Y));
                    var cells = Math.Max(Math.Abs(cx - me.X), Math.Abs(cy - me.Y));
                    await me.SendAsync("chase", new CzRequestMove2 { Dest = new Pos((ushort)cx, (ushort)cy, 0) },
                        p => Id(p) == ZcNotifyPlayermove.PacketId || Died(p), quietMs: cells * 150 + 600, ct: ct);
                }
                break;
            }

            default:
                throw new ArgumentException($"unknown scenario {name}; known: {string.Join(", ", All)}");
        }
    }
}

/// <summary>A client packet given as bytes (the "steps" scenario's hex: step).</summary>
public sealed class RawPacket(byte[] bytes) : IPacket
{
    public ushort Id => BitConverter.ToUInt16(bytes, 0);
    public byte[] Encode() => bytes;
}
