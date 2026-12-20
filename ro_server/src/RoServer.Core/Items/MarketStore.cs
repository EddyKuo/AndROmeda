// The database side of the cart, vending, buying store and mail (PRD §3.2 #8, §5.8):
// every change that moves items or zeny between players, containers or mails is
// written in ONE transaction together with the players it touches, and the clients
// are answered only after the write succeeded (Items/EconomyCommit.cs holds the packets
// back and puts memory back on failure). rathena writes these in steps (vending.cpp
// saves buyer and seller with separate chrif_save calls, mail.cpp lets the char server
// store the mail before the sender is saved); a crash between the steps can duplicate
// or lose items, which a single transaction rules out.
//
// RoServer.Host implements IMarketStore on PostgreSQL (Persistence/MarketStore.cs);
// MemoryMarketStore keeps mails in memory for tests and runs without a database.
using RoServer.Core.Units;

namespace RoServer.Core.Items;

/// <summary>rathena mail_status (mmo.hpp).</summary>
public enum MailStatus : short { New = 0, Unread = 1, Read = 2, Deleted = 3, Returned = 4 }

/// <summary>A mail (rathena mail_message). Items are copies; their DbId is the attachment row (container 4).</summary>
public sealed class MailMessage
{
    public long Id { get; set; }
    public string SendName { get; set; } = "";
    /// <summary>0 for a mail sent by an NPC or the server (shown with MAIL_TYPE_NPC).</summary>
    public int SendId { get; set; }
    public string DestName { get; set; } = "";
    public int DestId { get; set; }
    public byte[] Title { get; set; } = [];
    public byte[] Body { get; set; } = [];
    public long Time { get; set; }
    public MailStatus Status { get; set; }
    public int Zeny { get; set; }
    public byte Type { get; set; }
    public List<InventoryItem> Items { get; set; } = [];

    public MailMessage Clone()
    {
        var m = (MailMessage)MemberwiseClone();
        m.Items = Items.Select(i => i.Clone()).ToList();
        return m;
    }
}

/// <summary>Mail rows to write in the same transaction as the players.</summary>
public sealed class MarketWrites
{
    /// <summary>New mails; Id and the attachment DbIds are filled in by the write.</summary>
    public List<MailMessage> NewMails { get; } = [];
    /// <summary>Mails whose zeny, items or status changed: written as they are now (items not listed are deleted).</summary>
    public List<MailMessage> Changed { get; } = [];
    /// <summary>Mails to delete with their attachments.</summary>
    public List<long> Deleted { get; } = [];
    /// <summary>Cart type per character (0 removes the row).</summary>
    public Dictionary<int, int> CartTypes { get; } = [];

    public bool IsEmpty => NewMails.Count == 0 && Changed.Count == 0 && Deleted.Count == 0 && CartTypes.Count == 0;
}

/// <summary>A character as the mail receiver check sees it (mapif_parse_Mail_receiver_check).</summary>
public sealed record MailReceiver(int CharId, int Class, int BaseLevel, string Name);

public interface IMarketStore
{
    /// <summary>
    /// Writes the players (character row, inventory, cart) and the mail rows in one transaction. Throws when the
    /// transaction failed; nothing was written then. Runs on the map actor of the players.
    /// </summary>
    void Commit(IReadOnlyList<Player> players, MarketWrites writes);
    /// <summary>
    /// mail_fromsql: up to MAIL_MAX_INBOX + 1 mails of the character that are not deleted, by id. Mails still New are
    /// returned as New and stored as Unread (the receiver has now been told).
    /// </summary>
    IReadOnlyList<MailMessage> Inbox(int charId);
    /// <summary>intif_Mail_read / mapif_parse_Mail_read: stores the status of one mail.</summary>
    void SetStatus(long mailId, MailStatus status);
    /// <summary>Finds a character by exact name, online or not.</summary>
    MailReceiver? FindCharacter(string name);
    /// <summary>The cart a character pushes (0 for none) and the items in it (container 1).</summary>
    (int Type, List<InventoryItem> Items) LoadCart(int charId);
    /// <summary>
    /// <see cref="Inbox"/> and <see cref="LoadCart"/> for the login (MapServer.OnEnter), which is not on an actor:
    /// awaited instead of blocking a thread-pool thread (G6 with 500 bots, 2026-12-12).
    /// </summary>
    Task<IReadOnlyList<MailMessage>> InboxAsync(int charId) => Task.FromResult(Inbox(charId));
    /// <inheritdoc cref="InboxAsync"/>
    Task<(int Type, List<InventoryItem> Items)> LoadCartAsync(int charId) => Task.FromResult(LoadCart(charId));
    /// <summary>Test seam: runs inside the transaction just before it commits; an exception rolls it back (M4-2).</summary>
    Action<IReadOnlyList<Player>, MarketWrites>? BeforeCommit { get; set; }
    /// <summary>
    /// mail_return_timer + mail_delete_timer (int_mail.cpp mail_timer_sub): normal mails older than mail_return_days go
    /// back to their sender as "RE:" returned mails with their attachments (server mails are deleted), returned mails
    /// older than mail_delete_days are deleted; at most MAIL_ITERATION_SIZE of each per run, each one atomically.
    /// Returns what happened so the online players can be told.
    /// </summary>
    IReadOnlyList<MailExpiry> ExpireMails(long nowSeconds, int returnDays = Mail.ReturnDays, int deleteDays = Mail.DeleteDays);
}

/// <summary>
/// One mail the expiry timers took away from ReceiverId (Type is its inbox type). NewMailId is the returned mail now
/// in NewReceiverId's inbox, 0 when the mail was only deleted.
/// </summary>
public sealed record MailExpiry(long MailId, int ReceiverId, byte Type, long NewMailId = 0, int NewReceiverId = 0);

/// <summary>Mails kept in memory: for tests and a server without a database.</summary>
public sealed class MemoryMarketStore(Func<string, Player?>? online = null) : IMarketStore
{
    private readonly Dictionary<long, MailMessage> _mails = new();
    private readonly Dictionary<int, (int Type, List<InventoryItem> Items)> _carts = new();
    private long _nextMail = 1;
    private long _nextItem = 1;

    public Action<IReadOnlyList<Player>, MarketWrites>? BeforeCommit { get; set; }

    public void Commit(IReadOnlyList<Player> players, MarketWrites writes)
    {
        lock (_mails)
        {
            BeforeCommit?.Invoke(players, writes);
            foreach (var m in writes.NewMails)
            {
                m.Id = _nextMail++;
                foreach (var it in m.Items) it.DbId = _nextItem++;
                _mails[m.Id] = m.Clone();
            }
            // a mail the expiry timer took away in the meantime cannot be changed any more (no duplicated attachments)
            foreach (var m in writes.Changed)
                if (!_mails.TryGetValue(m.Id, out var old) || old.DestId != m.DestId) throw new InvalidOperationException($"mail {m.Id} is gone");
            foreach (var id in writes.Deleted)
                if (!_mails.ContainsKey(id)) throw new InvalidOperationException($"mail {id} is gone");
            foreach (var m in writes.Changed) _mails[m.Id] = m.Clone();
            foreach (var id in writes.Deleted) _mails.Remove(id);
            foreach (var p in players)
            {
                var cart = CartState.Of(p);
                foreach (var it in cart.Items.Where(i => i.DbId == 0)) it.DbId = _nextItem++;
                _carts[p.CharId] = (cart.Type, cart.Items.Select(i => i.Clone()).ToList());
            }
            foreach (var (cid, type) in writes.CartTypes)
                _carts[cid] = (type, _carts.GetValueOrDefault(cid).Items ?? []);
        }
    }

    /// <summary>Characters that exist (the JOINs on `char` in mail_timer_sub); null: every id.</summary>
    public Func<int, bool>? CharacterExists { get; set; }

    public IReadOnlyList<MailExpiry> ExpireMails(long nowSeconds, int returnDays = Mail.ReturnDays, int deleteDays = Mail.DeleteDays)
    {
        // Ported from rathena src/char/int_mail.cpp:248-323 + 508-578 (commit 1c33058), GPL-3.0
        var result = new List<MailExpiry>();
        lock (_mails)
        {
            foreach (var (type, limit) in new[] { (Mail.InboxNormal, returnDays), (Mail.InboxReturned, deleteDays) })
            {
                if (limit == 0) continue; // never delete or return mails
                var cutoff = nowSeconds - limit * 24L * 60 * 60;
                // Start by deleting all expired mails sent by the server
                foreach (var m in _mails.Values.Where(m => m.Type == type && m.SendId == 0 && m.Time <= cutoff).ToList()) _mails.Remove(m.Id);
                var exists = CharacterExists ?? (_ => true);
                var due = _mails.Values.Where(m => m.Type == type && m.Time <= cutoff && exists(m.DestId) && exists(m.SendId))
                    .OrderBy(m => m.Id).Take(Mail.IterationSize).ToList();
                foreach (var msg in due)
                {
                    _mails.Remove(msg.Id); // mapif_Mail_delete
                    if (type != Mail.InboxNormal || msg.SendId == 0
                        || (!Mail.ReturnEmpty && msg.Zeny == 0 && !msg.Items.Any(i => i.NameId > 0)))
                    {
                        result.Add(new MailExpiry(msg.Id, msg.DestId, msg.Type));
                        continue;
                    }
                    var back = Mail.Returned(msg, nowSeconds);
                    back.Id = _nextMail++;
                    _mails[back.Id] = back;
                    result.Add(new MailExpiry(msg.Id, msg.DestId, msg.Type, back.Id, back.DestId));
                }
            }
        }
        return result;
    }

    public IReadOnlyList<MailMessage> Inbox(int charId)
    {
        lock (_mails)
        {
            var list = _mails.Values.Where(m => m.DestId == charId && m.Status < MailStatus.Deleted).OrderBy(m => m.Id)
                .Take(Mail.MaxInbox + 1).ToList();
            var result = list.Select(m => m.Clone()).ToList();
            foreach (var m in list.Where(m => m.Status == MailStatus.New)) m.Status = MailStatus.Unread;
            return result;
        }
    }

    public void SetStatus(long mailId, MailStatus status)
    {
        lock (_mails)
            if (_mails.TryGetValue(mailId, out var m)) m.Status = status;
    }

    public MailReceiver? FindCharacter(string name) => online?.Invoke(name) is { } p
        ? new MailReceiver(p.CharId, p.Character.Class, p.Character.BaseLevel, p.Character.Name) : null;

    public (int Type, List<InventoryItem> Items) LoadCart(int charId)
    {
        lock (_mails)
            return _carts.TryGetValue(charId, out var c) ? (c.Type, c.Items.Select(i => i.Clone()).ToList()) : (0, []);
    }

    /// <summary>Every mail held (tests).</summary>
    /// <summary>Stores a mail as it is (tests; the server mails of the script command later). Returns its id.</summary>
    public long Put(MailMessage m) { lock (_mails) { m.Id = _nextMail++; _mails[m.Id] = m.Clone(); return m.Id; } }

    public IReadOnlyList<MailMessage> All() { lock (_mails) return _mails.Values.Select(m => m.Clone()).ToList(); }
}

public static class Market
{
    /// <summary>map_getmapflag(sd->m, flag) on the player's map (World/MapFlags.cs).</summary>
    public static bool MapFlag(World.GameWorld world, Player p, int flag) => world.MapFlags.On(p.Map?.Name ?? p.PendingMap?.Name, flag);

    /// <summary>msg 276 of conf/msg_conf/map_msg.conf.</summary>
    public const string NoShopHere = "You can't open a shop on this map";

    /// <summary>
    /// unit_can_move (rathena src/map/unit.cpp:1819): a player with an open shop, buying store or mail being written
    /// does not walk.
    /// </summary>
    public static bool BlocksMove(Player p) => VendingState.Of(p).Open || BuyingStoreState.Of(p).Open || MailState.Of(p).Writing;

    /// <summary>clif_getareachar_pc (rathena src/map/clif.cpp:4994-4997): viewer comes into sight of other's shop board.</summary>
    public static void Seen(Player viewer, Units.Unit other)
    {
        if (other is not Player o) return;
        if (VendingState.Of(o).Open) viewer.Send(Vending.Board(o));
        if (BuyingStoreState.Of(o).Open) viewer.Send(BuyingStore.Board(o));
    }

    /// <summary>
    /// map_quit (rathena src/map/map.cpp:2221-2228) and clif_parse_LoadEndAck: the shop and the buying store close, the
    /// mail being written and the refine window are dropped. Called when the player leaves the map.
    /// </summary>
    public static void Left(Player p)
    {
        Vending.Close(p);
        BuyingStore.Close(p);
        Mail.CancelWrite(p);
        Refine.CloseUi(p);
        SearchStore.Close(p); // unit_remove_map (unit.cpp:3644)
        ScriptUnits.SetWorkInProgress(p, false); // pc_setpos: WIP_DISABLE_NONE (pc.cpp:6953)
    }

    private sealed class Adapter(IMarketStore store, MarketWrites writes) : IEconomyStore
    {
        public void Commit(IReadOnlyList<Player> players) => store.Commit(players, writes);
    }

    private sealed record SavedCart(Player Player, List<InventoryItem> Items, int Weight, int Type);

    /// <summary>
    /// Runs change on the map actor with the players' packets held back, then writes the players and writes in one
    /// transaction (EconomyCommit.Run). Returns false when change failed (nothing changed) or the write failed (memory,
    /// cart included, is back as before and no packet of the change was sent).
    /// </summary>
    public static bool Run(World.GameWorld world, IReadOnlyList<Player> players, MarketWrites writes, Func<bool> change)
    {
        var carts = players.Select(p => new SavedCart(p, CartState.Of(p).Items.Select(i => i.Clone()).ToList(),
            CartState.Of(p).Weight, CartState.Of(p).Type)).ToList();
        var changed = false;
        var returned = false;
        var ok = EconomyCommit.Run(new Adapter(world.Market, writes), players, () =>
        {
            changed = change();
            returned = true;
            return changed;
        });
        if (!ok && (changed || !returned)) // the write failed, or change threw half way
            foreach (var c in carts)
            {
                var st = CartState.Of(c.Player);
                st.Items.Clear();
                st.Items.AddRange(c.Items);
                st.Weight = c.Weight;
                st.Type = c.Type;
            }
        return ok;
    }
}
