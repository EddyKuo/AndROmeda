// The scenario player of the cross-server diff tests (docs/2-dev/22-server/227-csharp-server-prd.md §9.2).
// A headless client that sends the same packets to rAthena and to ro_server and
// reacts to what comes back the way ro_client does (char list pages, NPC dialog
// buttons). Every request is followed by Settle: read until the expected answer
// arrived and then until the map is quiet for a moment, so each client packet's
// answers sit between it and the next client packet in the proxy's trace (the L1
// batches of diff_run.py).
using System.Buffers.Binary;
using System.Text;
using RoServer.Protocol;

namespace RoServer.Diff;

public sealed record Unit(uint Id, byte Type, short Job, int X, int Y);

public sealed class ScenarioException(string message) : Exception(message);

public sealed class Player(PacketLengths lengths, TextWriter log) : IAsyncDisposable
{
    public const byte TypeNpc = 6;  // clif_bl_type: BL_NPC -> 6
    public const byte TypeMob = 5;  // BL_MOB -> 5
    /// <summary>clif_bl_type: an NPC with a monster sprite is 0xC from PACKETVER 20170726 on (clif.cpp:363-373).</summary>
    public const byte TypeNpcMobLook = 0xC;

    /// <summary>A unit the client shows as an NPC: the NPC type, or an NPC that looks like a monster.</summary>
    public static bool IsNpc(Unit u) => u.Type is TypeNpc or TypeNpcMobLook;

    private static readonly Dictionary<ushort, string> Names = PacketTable.All.ToDictionary(p => p.Id, p => p.Name);
    // Packets about other units; they do not keep a Settle window open.
    private static readonly HashSet<string> Ambient =
    [
        "ZC_NOTIFY_MOVE", "ZC_NOTIFY_MOVEENTRY", "ZC_NOTIFY_NEWENTRY", "ZC_NOTIFY_STANDENTRY", "ZC_NOTIFY_VANISH",
        "ZC_STOPMOVE", "ZC_ACK_REQNAMEALL_NPC", "ZC_ACK_REQNAMEALL", "ZC_SPRITE_CHANGE2", "ZC_NOTIFY_ACT",
        "ZC_EFST_SET_ENTER", "ZC_MSG_STATE_CHANGE", "ZC_NOTIFY_TIME",
    ];

    private Link? _map;
    public uint Aid { get; private set; }
    public uint Cid { get; private set; }
    public string CharName { get; private set; } = "";
    public string MapName { get; private set; } = "";
    /// <summary>ZC_NPCACK_MAPMOVE packets seen so far (a "talk" step answers one that came while the dialog closed).</summary>
    public int MapMoves { get; private set; }
    public int X { get; private set; }
    public int Y { get; private set; }
    public Dictionary<uint, Unit> Units { get; } = [];
    public List<string> Notes { get; } = [];
    /// <summary>Inventory and storage as the client sees them: index -> (item id, amount).</summary>
    public Dictionary<int, (uint Nameid, int Count)> Inventory { get; } = [];
    public Dictionary<int, (uint Nameid, int Count)> Storage { get; } = [];
    /// <summary>The cart as the client sees it (crash_test.py's vending step): cart index -> (item id, amount).</summary>
    public Dictionary<int, (uint Nameid, int Count)> Cart { get; } = [];
    /// <summary>Items picked up (or got from @item) that can be worn: index -> (item id, wear location).</summary>
    public Dictionary<int, (uint Nameid, uint Location)> Wearable { get; } = [];
    /// <summary>What the character wears as the client was told at login (ZC_INVENTORY_ITEMLIST_EQUIP, WearState):
    /// index -> wear location. !unequip (Crawl.cs) takes these off.</summary>
    public Dictionary<int, uint> Worn { get; } = [];
    /// <summary>Weight and MaxWeight as the client last got them (ZC_PAR_CHANGE SP_WEIGHT 24 / SP_MAXWEIGHT 25), in tenths.</summary>
    public int Weight { get; private set; }
    public int MaxWeight { get; private set; }
    /// <summary>The character's job, base level and job level as the client last got them (ZC_SPRITE_CHANGE2 LOOK_BASE,
    /// ZC_PAR_CHANGE SP_BASELEVEL 11 / SP_JOBLEVEL 55); a Novice and -1 until a packet names them. A walk's "expect" reads them.</summary>
    public int Job { get; private set; }
    public int BaseLevel { get; private set; } = -1;
    public int JobLevel { get; private set; } = -1;
    /// <summary>The waiting rooms (chat rooms) in view: owner id -> room id (ZC_ROOM_NEWENTRY).</summary>
    public Dictionary<uint, uint> Rooms { get; } = [];
    /// <summary>The party id of the last party invitation (ZC_PARTY_JOIN_REQ), for the "partyok" step.</summary>
    public uint LastPartyInvite { get; private set; }
    /// <summary>The guild id of the last guild invitation (ZC_REQ_JOIN_GUILD), for the "guildok" step.</summary>
    public uint LastGuildInvite { get; private set; }
    /// <summary>The guild the character is in as the client was last told (ZC_UPDATE_GDID, ZC_GUILD_INFO), for "guildleave" and "guildexpel".</summary>
    public uint GuildId { get; private set; }

    /// <summary>Removes an amount from an item list (what the client does on delete packets and a finished trade).</summary>
    public static void Take(Dictionary<int, (uint Nameid, int Count)> list, int index, int amount)
    {
        if (!list.TryGetValue(index, out var had)) return;
        if (had.Count <= amount) list.Remove(index);
        else list[index] = (had.Nameid, had.Count - amount);
    }
    private Func<byte[], bool>? _hook;

    /// <summary>How long the map has to stay quiet after the answers while entering the game (the crawler shortens it).</summary>
    public int EnterQuietMs { get; set; } = 700;

    public static string NameOf(ReadOnlySpan<byte> p) => p.Length >= 2 && Names.TryGetValue(BinaryPrimitives.ReadUInt16LittleEndian(p), out var n) ? n : $"0x{BinaryPrimitives.ReadUInt16LittleEndian(p):x4}";
    internal static ushort IdOf(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);
    public static byte[] Latin1(string s) => Encoding.Latin1.GetBytes(s);

    private void Log(string s) => log.WriteLine(s);

    // ------------------------------------------------------------ entering the game

    public async Task EnterAsync(string host, int loginPort, string user, string password, string? charName, CancellationToken ct)
    {
        AcAcceptLogin accept;
        await using (var login = new Link(lengths))
        {
            await login.ConnectAsync(host, loginPort, 0, ct);
            await login.SendAsync(new CaLogin { Version = 20260219, Username = Latin1(user), Password = Latin1(password), Clienttype = 0 }, ct);
            var answer = await login.NextAsync(TimeSpan.FromSeconds(15), ct) ?? throw new ScenarioException("login: no answer");
            if (IdOf(answer) == AcRefuseLogin.PacketId) throw new ScenarioException($"login refused, code {AcRefuseLogin.Decode(answer).Error}");
            if (IdOf(answer) != AcAcceptLogin.PacketId) throw new ScenarioException($"login: unexpected {NameOf(answer)}");
            accept = AcAcceptLogin.Decode(answer);
            Log($"login: AC_ACCEPT_LOGIN aid {accept.Aid}");
        }
        Aid = accept.Aid;

        HcNotifyZonesvr zone;
        await using (var ch = new Link(lengths))
        {
            var server = accept.CharServers.FirstOrDefault() ?? throw new ScenarioException("no char server listed");
            await ch.ConnectAsync(server.Ip, server.Port, 4, ct);
            await ch.SendAsync(new ChEnter { Aid = accept.Aid, LoginId1 = accept.LoginId1, LoginId2 = accept.LoginId2, ClientType = 0, Sex = accept.Sex }, ct);
            // As ro_core char_select.cpp: HC_CHARLIST_NOTIFY asks for max(total, 1) pages; the list is HC_ACCEPT_ENTER
            // plus the pages. Wait for the list, every page asked for, and then a quiet moment.
            var chars = new Dictionary<int, CharacterInfo>();
            var pending = 0;
            var haveList = false;
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < deadline)
            {
                var p = await ch.NextAsync(TimeSpan.FromMilliseconds(haveList && pending == 0 ? Math.Min(600, EnterQuietMs) : 3000), ct);
                if (p is null) { if (haveList && pending == 0) break; continue; }
                switch (IdOf(p))
                {
                    case HcAcceptEnter.PacketId:
                        foreach (var c in HcAcceptEnter.Decode(p).Characters) chars[c.CharNum] = c;
                        haveList = true;
                        break;
                    case HcCharlistNotify.PacketId:
                    {
                        var n = Math.Max(HcCharlistNotify.Decode(p).Total, 1u);
                        for (var i = 0; i < n; i++) await ch.SendAsync(new ChCharlistReq(), ct);
                        pending += (int)n;
                        break;
                    }
                    case HcAckCharinfoPerPage.PacketId:
                        foreach (var c in HcAckCharinfoPerPage.Decode(p).Characters) chars[c.CharNum] = c;
                        if (pending > 0) pending--;
                        break;
                    case HcRefuseEnter.PacketId:
                        throw new ScenarioException($"char server refused, code {HcRefuseEnter.Decode(p).Error}");
                }
            }
            if (!haveList) throw new ScenarioException("char: no character list");
            if (pending > 0) Notes.Add($"char: {pending} CH_CHARLIST_REQ pages not answered");
            var mine = chars.Values.FirstOrDefault(c => charName is null || Encoding.Latin1.GetString(c.Name).TrimEnd('\0') == charName)
                       ?? throw new ScenarioException($"char: no character {charName} on the account");
            CharName = Encoding.Latin1.GetString(mine.Name).TrimEnd('\0');
            await ch.SendAsync(new ChSelectChar { Slot = mine.CharNum }, ct);
            while (true)
            {
                var p = await ch.NextAsync(TimeSpan.FromSeconds(10), ct) ?? throw new ScenarioException("char: no HC_NOTIFY_ZONESVR");
                if (IdOf(p) == HcNotifyZonesvr.PacketId) { zone = HcNotifyZonesvr.Decode(p); break; }
                if (IdOf(p) == HcRefuseEnter.PacketId) throw new ScenarioException($"char select refused, code {HcRefuseEnter.Decode(p).Error}");
            }
            Log($"char: {CharName} selected, map {Encoding.Latin1.GetString(zone.Mapname).TrimEnd('\0')}");
        }
        Cid = zone.Cid;

        _map = new Link(lengths);
        await _map.ConnectAsync(zone.Ip, zone.Port, 0, ct);
        await _map.SendAsync(new CzEnter2 { Aid = accept.Aid, Gid = zone.Cid, AuthCode = accept.LoginId1, ClientTime = 1000, Sex = accept.Sex }, ct);
        await SettleAsync("enter", p => IdOf(p) == ZcNpcackMapmove.PacketId, 15000, EnterQuietMs, ct);
        await SendAsync("actorinit", new CzNotifyActorinit(), p => IdOf(p) == ZcMappropertyR2.PacketId, quietMs: EnterQuietMs, ct: ct);
        Log($"map: {MapName} {X},{Y}");
    }

    // ------------------------------------------------------------ requests

    /// <summary>Sends and settles; returns the packets that arrived in the window.</summary>
    public async Task<List<byte[]>> SendAsync(string step, IPacket packet, Func<byte[], bool>? until = null, int timeoutMs = 8000, int quietMs = 700, CancellationToken ct = default)
    {
        await _map!.SendAsync(packet, ct);
        return await SettleAsync(step, until, timeoutMs, quietMs, ct);
    }

    public async Task<List<byte[]>> SettleAsync(string step, Func<byte[], bool>? until, int timeoutMs = 8000, int quietMs = 700, CancellationToken ct = default)
    {
        var got = new List<byte[]>();
        var matched = until is null;
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        var quietUntil = DateTime.UtcNow.AddMilliseconds(quietMs);
        while (true)
        {
            var now = DateTime.UtcNow;
            if (matched && now >= quietUntil) break;
            if (now >= deadline)
            {
                if (!matched) throw new ScenarioException($"{step}: no answer within {timeoutMs} ms (got {Summary(got)})");
                break;
            }
            var wait = (matched ? quietUntil : deadline) - now;
            var p = await _map!.NextAsync(wait < TimeSpan.Zero ? TimeSpan.Zero : wait, ct);
            if (p is null) continue;
            got.Add(p);
            Observe(p);
            if (!matched && until!(p)) matched = true;
            if (_hook is not null && _hook(p)) matched = true;
            if (!Ambient.Contains(NameOf(p))) quietUntil = DateTime.UtcNow.AddMilliseconds(quietMs);
        }
        Log($"{step}: {Summary(got)}");
        return got;
    }

    private static string Summary(List<byte[]> got) =>
        got.Count == 0 ? "nothing" : string.Join(" ", got.GroupBy(p => NameOf(p)).Select(g => g.Count() > 1 ? $"{g.Key}x{g.Count()}" : g.Key));

    private void Observe(byte[] p)
    {
        switch (IdOf(p))
        {
            case ZcAcceptEnter.PacketId:
            {
                var e = ZcAcceptEnter.Decode(p);
                (X, Y) = (e.PosDir.X, e.PosDir.Y);
                break;
            }
            case ZcNpcackMapmove.PacketId:
            {
                var m = ZcNpcackMapmove.Decode(p);
                MapName = Encoding.Latin1.GetString(m.MapName).TrimEnd('\0').Replace(".gat", "", StringComparison.Ordinal);
                (X, Y) = (m.X, m.Y);
                MapMoves++;
                Units.Clear();
                Rooms.Clear();
                break;
            }
            case ZcNotifyPlayermove.PacketId:
            {
                var m = ZcNotifyPlayermove.Decode(p).MoveData;
                (X, Y) = (m.X1, m.Y1);
                break;
            }
            case ZcStopmove.PacketId:
            {
                var s = ZcStopmove.Decode(p);
                if (s.Aid == Aid) (X, Y) = (s.X, s.Y);
                else if (Units.TryGetValue(s.Aid, out var u)) Units[s.Aid] = u with { X = s.X, Y = s.Y };
                break;
            }
            case ZcNotifyStandentry.PacketId:
            {
                var e = ZcNotifyStandentry.Decode(p);
                Units[e.Aid] = new Unit(e.Aid, e.Objecttype, e.Job, e.PosDir.X, e.PosDir.Y);
                UnitNames[e.Aid] = Encoding.UTF8.GetString(e.UnitName).TrimEnd('\0');
                break;
            }
            case ZcNotifyNewentry.PacketId:
            {
                var e = ZcNotifyNewentry.Decode(p);
                Units[e.Aid] = new Unit(e.Aid, e.Objecttype, e.Job, e.PosDir.X, e.PosDir.Y);
                UnitNames[e.Aid] = Encoding.UTF8.GetString(e.UnitName).TrimEnd('\0');
                break;
            }
            case ZcNotifyMoveentry.PacketId:
            {
                var e = ZcNotifyMoveentry.Decode(p);
                Units[e.Aid] = new Unit(e.Aid, e.Objecttype, e.Job, e.MoveData.X1, e.MoveData.Y1);
                break;
            }
            case ZcNotifyVanish.PacketId:
                Units.Remove(ZcNotifyVanish.Decode(p).Gid);
                break;
            // the item lists as the client keeps them (index -> item id, amount); crash_test.py's economy run
            case ZcInventoryItemlistNormal.PacketId:
            {
                var l = ZcInventoryItemlistNormal.Decode(p);
                var into = l.InvType switch { 0 => Inventory, 1 => Cart, 2 => Storage, _ => null }; // INVTYPE_INVENTORY, _CART, _STORAGE
                if (into is not null) foreach (var i in l.Items) into[i.Index] = (i.Itid, i.Count);
                break;
            }
            case ZcInventoryItemlistEquip.PacketId:
            {
                var l = ZcInventoryItemlistEquip.Decode(p);
                if (l.InvType == 0) foreach (var i in l.Items) if (i.WearState != 0) Worn[i.Index] = i.WearState; // INVTYPE_INVENTORY
                break;
            }
            case ZcItemPickupAck.PacketId:
            {
                var a = ZcItemPickupAck.Decode(p);
                if (a.Result == 0) Inventory[a.Index] = (a.Nameid, (Inventory.TryGetValue(a.Index, out var had) ? had.Count : 0) + a.Count);
                if (a.Result == 0 && a.Location != 0) Wearable[a.Index] = (a.Nameid, a.Location);
                break;
            }
            case ZcParChange.PacketId:
            {
                var c = ZcParChange.Decode(p);
                if (c.VarId == 24) Weight = c.Count; // SP_WEIGHT (map.hpp enum _sp)
                else if (c.VarId == 25) MaxWeight = c.Count; // SP_MAXWEIGHT
                else if (c.VarId == 11) BaseLevel = c.Count; // SP_BASELEVEL
                else if (c.VarId == 55) JobLevel = c.Count; // SP_JOBLEVEL
                break;
            }
            case ZcSpriteChange2.PacketId:
            {
                var c = ZcSpriteChange2.Decode(p);
                if (c.Aid == Aid && c.Type == 0) Job = (int)c.Val; // LOOK_BASE
                break;
            }
            case ZcReqTakeoffEquipAck.PacketId: // also what a job change takes off (an Acolyte's knife)
            {
                var off = ZcReqTakeoffEquipAck.Decode(p);
                if (off.Flag == 0) Worn.Remove(off.Index);
                break;
            }
            case ZcPartyJoinReq.PacketId:
                LastPartyInvite = (uint)ZcPartyJoinReq.Decode(p).Grid;
                break;
            case ZcReqJoinGuild.PacketId:
                LastGuildInvite = ZcReqJoinGuild.Decode(p).GuildId;
                break;
            case ZcUpdateGdid.PacketId:
                GuildId = ZcUpdateGdid.Decode(p).GuildId;
                break;
            case ZcGuildInfo.PacketId: // a member that joined gets this, not ZC_UPDATE_GDID
                GuildId = (uint)ZcGuildInfo.Decode(p).Gdid;
                break;
            case ZcRoomNewentry.PacketId:
            {
                var r = ZcRoomNewentry.Decode(p);
                Rooms[(uint)r.Owner] = (uint)r.Id;
                break;
            }
            case ZcDeleteItemFromBody.PacketId:
            {
                var d = ZcDeleteItemFromBody.Decode(p);
                Take(Inventory, d.Index, d.Count);
                break;
            }
            case ZcAddItemToStore.PacketId:
            {
                var a = ZcAddItemToStore.Decode(p);
                Storage[a.Index] = (a.ItemId, (Storage.TryGetValue(a.Index, out var had) ? had.Count : 0) + a.Amount);
                break;
            }
            case ZcDeleteItemFromStore.PacketId:
            {
                var d = ZcDeleteItemFromStore.Decode(p);
                Take(Storage, d.Index, (int)d.Amount);
                break;
            }
            case ZcAddItemToCart.PacketId:
            {
                var a = ZcAddItemToCart.Decode(p);
                Cart[a.Index] = (a.ItemId, (Cart.TryGetValue(a.Index, out var had) ? had.Count : 0) + a.Amount);
                break;
            }
            case ZcDeleteItemFromCart.PacketId: // also for a vending sale (pc_cart_delitem type 0 before clif_vendingreport)
            {
                var d = ZcDeleteItemFromCart.Decode(p);
                Take(Cart, d.Index, d.Amount);
                break;
            }
        }
    }

    // ------------------------------------------------------------ building blocks for scenarios

    public Unit FindNpcAt(int x, int y) =>
        Units.Values.Where(IsNpc).OrderBy(u => Math.Max(Math.Abs(u.X - x), Math.Abs(u.Y - y))).FirstOrDefault(u => Math.Max(Math.Abs(u.X - x), Math.Abs(u.Y - y)) <= 1)
        ?? throw new ScenarioException($"no NPC at {MapName} {x},{y} in view (units: {Units.Count(u => u.Value.Type == TypeNpc)} NPCs)");

    public Dictionary<uint, string> UnitNames { get; } = [];

    public Unit FindNpcNamed(string name) =>
        Units.Values.FirstOrDefault(u => IsNpc(u) && UnitNames.TryGetValue(u.Id, out var n) && n.StartsWith(name, StringComparison.Ordinal))
        ?? throw new ScenarioException($"no NPC named {name} in view on {MapName} ({Units.Count(u => u.Value.Type == TypeNpc)} NPCs)");

    public Task<List<byte[]>> SayAsync(string step, string text, Func<byte[], bool>? until = null, CancellationToken ct = default, int quietMs = 700) =>
        SendAsync(step, new CzRequestChat { Message = Latin1($"{CharName} : {text}") }, until ?? (p => IdOf(p) == ZcNotifyPlayerchat.PacketId), quietMs: quietMs, ct: ct);

    /// <summary>
    /// Clicks an NPC and walks its dialog with the script's own buttons: "next" on ZC_WAIT_DIALOG, the given menu
    /// choices in order on ZC_MENU_LIST, "close" on ZC_CLOSE_DIALOG (the close button), the buy/sell answer on
    /// ZC_SELECT_DEALTYPE. Returns when the dialog is closed or a shop list is open.
    /// </summary>
    public async Task<byte[]> TalkAsync(Unit npc, Queue<byte> choices, byte dealType, CancellationToken ct, string? sayOnFirstPage = null,
        bool holdAtNext = false, bool resume = false)
    {
        // holdAtNext: stop on the first "next" page and leave the dialog open (live batch 47: a skill while a dialog
        // waits); resume: press "next" on that page and walk the rest of the dialog to its close button
        static bool DialogStep(byte[] p) => IdOf(p) is ZcWaitDialog.PacketId or ZcMenuList.PacketId or ZcCloseDialog.PacketId
            or ZcSelectDealtype.PacketId or ZcPcPurchaseItemlist.PacketId or ZcPcSellItemlist.PacketId or ZcOpenEditdlg.PacketId;
        var got = resume
            ? await SendAsync("next", new CzReqNextScript { NpcId = npc.Id }, DialogStep, ct: ct)
            : await SendAsync("click npc", new CzContactnpc { NpcId = npc.Id, Type = 1 }, DialogStep, ct: ct);
        if (sayOnFirstPage is not null) // typed while the first page is open (atcommand.cpp:11960-11962, disable_atcommand_on_npc)
            got.AddRange(await SayAsync("say in dialog", sayOnFirstPage, ct: ct));
        for (var turn = 0; turn < 40; turn++)
        {
            var step = got.LastOrDefault(DialogStep) ?? throw new ScenarioException("dialog: no dialog packet");
            switch (IdOf(step))
            {
                case ZcWaitDialog.PacketId when holdAtNext:
                    return step;
                case ZcWaitDialog.PacketId:
                    got = await SendAsync("next", new CzReqNextScript { NpcId = npc.Id }, DialogStep, ct: ct);
                    break;
                case ZcMenuList.PacketId:
                {
                    var choice = choices.Count > 0 ? choices.Dequeue() : (byte)255;
                    got = await SendAsync($"menu {choice}", new CzChooseMenu { NpcId = npc.Id, Choice = choice }, DialogStep, ct: ct);
                    break;
                }
                case ZcOpenEditdlg.PacketId:
                {
                    // input with a number (clif_scriptinput, clif.cpp): the next of the choices is the value typed.
                    var value = choices.Count > 0 ? choices.Dequeue() : 0;
                    got = await SendAsync($"input {value}", new CzInputEditdlg { NpcId = npc.Id, Value = value }, DialogStep, ct: ct);
                    break;
                }
                case ZcCloseDialog.PacketId:
                    await SendAsync("close", new CzCloseDialog { NpcId = npc.Id }, ct: ct);
                    return step;
                case ZcSelectDealtype.PacketId:
                    got = await SendAsync(dealType == 0 ? "deal buy" : "deal sell", new CzAckSelectDealtype { NpcId = npc.Id, Type = dealType }, DialogStep, ct: ct);
                    break;
                default:
                    return step; // a shop list
            }
        }
        throw new ScenarioException("dialog: more than 40 turns");
    }

    public async Task QuitAsync(CancellationToken ct)
    {
        var acked = false;
        try
        {
            await SendAsync("quit", new CzReqDisconnect { Type = 0 }, p => acked = acked || IdOf(p) == ZcAckReqDisconnect.PacketId, timeoutMs: 5000, quietMs: 300, ct: ct);
        }
        catch (ScenarioException e) { Notes.Add(e.Message); }
        // rathena keeps the socket open after the ack (conf/battle/client.conf drop_connection_on_quit: no) and the
        // client closes it; a server that closes it itself is recorded, the quit still counts.
        catch (EndOfStreamException) { Notes.Add(acked ? "quit: map server closed the connection after ZC_ACK_REQ_DISCONNECT" : "quit: map server closed the connection before ZC_ACK_REQ_DISCONNECT"); }
    }

    public void Hook(Func<byte[], bool>? hook) => _hook = hook;

    public async ValueTask DisposeAsync()
    {
        if (_map is not null) await _map.DisposeAsync();
    }
}
