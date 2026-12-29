// RODEX mail. Ported from rathena src/map/mail.cpp:24-540 (mail_clear, mail_removeitem,
// mail_removezeny, mail_setitem, mail_setattachment, mail_getattachment, mail_openmail,
// mail_deliveryfail, mail_invalid_operation, mail_send), src/map/clif.cpp:15860-16860
// (clif_Mail_setattachment, clif_mail_getattachment, clif_Mail_send, clif_mail_delete,
// clif_Mail_new, clif_Mail_refreshinbox, clif_parse_Mail_refreshinbox, clif_Mail_read,
// clif_parse_Mail_read, clif_parse_Mail_beginwrite, clif_parse_Mail_cancelwrite,
// clif_Mail_Receiver_Ack, clif_parse_Mail_getattach, clif_parse_Mail_delete,
// clif_parse_Mail_setattach, clif_mail_removeitem, clif_parse_Mail_winopen,
// clif_parse_Mail_send), src/map/intif.cpp:2334-2650 (intif_parse_Mail_inboxreceived,
// intif_parse_Mail_getattach, intif_parse_Mail_delete, intif_parse_Mail_send, intif_parse_Mail_new)
// and src/char/int_mail.cpp (mail_fromsql, mapif_parse_Mail_send, mapif_Mail_new) (commit 1c33058),
// GPL-3.0.
//
// Differences on purpose:
// - Sending takes the attachments and zeny from the sender and stores the mail with its
//   attachment rows (item container 4) in ONE transaction (Market.Run); taking an attachment
//   moves it from the mail to the inventory in one transaction too. rathena hands the mail to
//   the char server first and saves the sender later, so a crash between can duplicate or lose
//   items. pending_zeny / pending_weight / pending_slots are not needed: the take is immediate.
// - The receiver is found by name in the same step (rathena: char server, int_mail.cpp).
// Left out: mail expiry and return (mail_return, scheduled_deletion), the account mail tab,
// the daily send count (mail_daily_count, SC_DAILYSENDMAILCNT), pet eggs as attachments,
// map flag norodex (no Core accessor for map flags yet), bound items permissions, logging.
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>rathena sd->mail (item[], zeny, dest_id, inbox, changed) and sd->state.mail_writing.</summary>
public sealed class MailState
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, MailState> States = new();

    public static MailState Of(Player p) => States.GetValue(p, _ => new MailState());

    public bool Writing { get; set; }
    /// <summary>Attachments being written: inventory index, item id, amount.</summary>
    public List<(int Index, int NameId, int Amount)> Items { get; } = [];
    public int Zeny { get; set; }
    public int DestId { get; set; }
    /// <summary>The inbox as last loaded (up to MAIL_MAX_INBOX mails).</summary>
    public List<MailMessage> Inbox { get; } = [];
    public bool Full { get; set; }
    /// <summary>The inbox must be loaded again (sd->mail.changed; true before the first load).</summary>
    public bool Changed { get; set; } = true;
    public int Unread { get; set; }
    public int Unchecked { get; set; }
    /// <summary>sd->cansendmail_tick.</summary>
    public long CanSendTick { get; set; }
}

/// <summary>rathena mail_attach_result (PACKETVER >= 20150513).</summary>
public enum MailAttachResult : byte { Success = 0, Weight = 1, Error = 2, Space = 3, Untradeable = 4, EquipSwitch = 5 }

/// <summary>rathena mail_send_result.</summary>
public enum MailSendResult : byte { Success = 0, Failed = 1, FailedCount = 2, FailedItem = 3, FailedCheckName = 4, FailedWhisperBlock = 5 }

public static class Mail
{
    public const int MaxInbox = 30;      // mmo.hpp MAIL_MAX_INBOX
    public const int MaxItem = 5;        // mmo.hpp MAIL_MAX_ITEM (PACKETVER >= 20150513)
    public const int TitleLength = 40;   // mmo.hpp MAIL_TITLE_LENGTH (PACKETVER >= 20150513)
    public const int BodyLength = 500;   // mmo.hpp MAIL_BODY_LENGTH
    public const int NameLength = 24;    // NAME_LENGTH
    /// <summary>mail_inbox_type (mmo.hpp:642-646).</summary>
    public const byte InboxNormal = 0, InboxAccount = 1, InboxReturned = 2;
    // char_athena.conf defaults (char.cpp:2821-2823, conf/char_athena.conf:287-303): the char server's mail timers
    public const int ReturnDays = 15, DeleteDays = 15; // the defaults; the settings are GameData.Char
    public const bool ReturnEmpty = true;
    /// <summary>MAIL_ITERATION_SIZE (mmo.hpp:202-204): mails returned or deleted per timer run.</summary>
    public const int IterationSize = 100;
    /// <summary>SC_DAILYSENDMAILCNT (status.hpp) and its icon EFST_DAILYSENDMAILCNT.</summary>
    public const int ScDailySendMailCnt = 672, EfstDailySendMailCnt = 824;
    private const int TypeText = 1, TypeZeny = 2, TypeItem = 4, TypeNpc = 8; // mail_type
    private const int AttZeny = 1, AttItem = 2; // mail_attachment_type

    private static int AttachmentPrice(GameData d) => d.Battle.Get("mail_attachment_price", 2500);
    private static int ZenyFee(GameData d) => d.Battle.Get("mail_zeny_fee", 2);
    private static int DailyCount(GameData d) => d.Battle.Get("mail_daily_count", 100);

    /// <summary>
    /// mail_refresh_remaining_amount: SC_DAILYSENDMAILCNT (val1 day of year, val2 mails sent that day) starts again at 0
    /// on another day. INFINITE_TICK, its icon sends val2 (status.yml Dailysendmailcnt: SendVal2).
    /// </summary>
    // Ported from rathena src/map/mail.cpp:528-535 (commit 1c33058), GPL-3.0
    public static void RefreshRemaining(Player p)
    {
        var doy = WallClock.Of(p).LocalNow().DayOfYear - 1; // date_get_dayofyear: localtime tm_yday
        if (p.Sc.Get(ScDailySendMailCnt) is not { } e || e.Val1 != doy) SetDailyCount(p, doy, 0);
    }

    private static void SetDailyCount(Player p, int doy, int count)
    {
        if (p.Sc.Get(ScDailySendMailCnt) is { } e) { e.Val1 = doy; e.Val2 = count; }
        else p.Sc.Set(new Status.StatusChangeEntry { Type = ScDailySendMailCnt, Val1 = doy, Val2 = count, EndTick = Status.StatusChange.Infinite });
        if (p.Map is { } map && p.OnMap) Status.StatusChange.Icon(map, p, EfstDailySendMailCnt, true, -1, 0, count, 0);
        else p.Send(new ZcMsgStateChange3 { Index = EfstDailySendMailCnt, Aid = (uint)p.AccountId, State = 1, Total = 9999, Left = 9999, Val2 = count });
    }
    private static int AttachmentWeight(GameData d) => d.Battle.Get("mail_attachment_weight", 2000);

    /// <summary>mail_clear.</summary>
    public static void Clear(Player p)
    {
        var st = MailState.Of(p);
        st.Items.Clear();
        st.Zeny = 0;
        st.DestId = 0;
    }

    /// <summary>Stops writing (clif_parse_Mail_cancelwrite; the player left the map).</summary>
    public static void CancelWrite(Player p)
    {
        MailState.Of(p).Writing = false;
        Clear(p);
    }

    /// <summary>The inbox is stale (a mail arrived, or one was taken out in another session).</summary>
    public static void MarkChanged(Player p) => MailState.Of(p).Changed = true;

    /// <summary>
    /// intif_Mail_requestinbox + intif_parse_Mail_inboxreceived: loads the inbox, refreshes the unread icon and with
    /// refresh sends the list.
    /// </summary>
    public static void LoadInbox(GameWorld world, Player p, bool refresh) => LoadInbox(world, p, refresh, world.Market.Inbox(p.CharId));

    /// <summary><see cref="LoadInbox(GameWorld, Player, bool)"/> with the mails already read (IMarketStore.InboxAsync).</summary>
    public static void LoadInbox(GameWorld world, Player p, bool refresh, IReadOnlyList<MailMessage> mails)
    {
        var st = MailState.Of(p);
        st.Inbox.Clear();
        st.Inbox.AddRange(mails.Take(MaxInbox));
        st.Full = mails.Count > MaxInbox;
        st.Unchecked = 0;
        st.Unread = 0;
        foreach (var m in st.Inbox)
        {
            if (m.Status == MailStatus.New)
            { // mail_fromsql: the store marked it unread
                m.Status = MailStatus.Unread;
                st.Unchecked++;
            }
            else if (m.Status == MailStatus.Unread) st.Unread++;
        }
        st.Changed = false; // cache is now in sync
        // Refresh top right icon
        Icon(p);
        if (refresh) { if (DailyCount(world.Data) > 0) RefreshRemaining(p); p.Send(List(p)); }
    }

    /// <summary>clif_Mail_new (RODEX): the unread icon.</summary>
    public static void Icon(Player p)
    {
        var st = MailState.Of(p);
        p.Send(new ZcNotifyUnreadmail { Result = (byte)(st.Unread > 0 || st.Unchecked > 0 ? 1 : 0) });
    }

    /// <summary>clif_Mail_refreshinbox (PACKETVER >= 20170419): every mail not yet due for return/deletion, newest first.</summary>
    // Ported from rathena src/map/clif.cpp:16148-16258 (commit 1c33058), GPL-3.0
    public static ZcAckMailList3 List(Player p, long? nowSeconds = null)
    {
        var st = MailState.Of(p);
        var now = nowSeconds ?? WallClock.Of(p).UnixSeconds();
        var conf = (p.Map ?? p.PendingMap)?.Data?.Char ?? CharConf.Default;
        var entries = new List<ZcAckMailList3Sub>();
        foreach (var msg in st.Inbox.AsEnumerable().Reverse())
        {
            if (msg.Id < 1) continue;
            var deletion = ScheduledDeletion(msg, conf.MailReturnDays, conf.MailDeleteDays);
            if (deletion > 0 && deletion <= now) continue;
            var mailType = TypeText; // Normal letter
            if (msg.Zeny > 0) mailType |= TypeZeny; // Mail contains zeny
            if (msg.Items.Any(i => i.NameId > 0)) mailType |= TypeItem; // Mail contains items
            if (msg.SendId == 0) mailType |= TypeNpc;
            entries.Add(new ZcAckMailList3Sub
            {
                OpenType = msg.Type,
                MailId = msg.Id,
                IsRead = (sbyte)(msg.Status != MailStatus.Unread ? 1 : 0),
                Type = (byte)mailType,
                SenderName = CString(Encoding.Latin1.GetBytes(msg.SendName), NameLength - 1), // safestrncpy NAME_LENGTH
                // If automatic return/deletion of mails is enabled, notify the client when it will kick in; else fake it
                // one year ahead (the client shows 24 hours at most anyway)
                ExpireDateTime = deletion > 0 ? (int)(uint)(deletion - now) : 365 * 24 * 60 * 60,
                Title = CString(msg.Title, TitleLength - 1), // Titlelength = strlen + 1, written by the encoder
            });
        }
        return new ZcAckMailList3 { IsEnd = 1, Entries = entries };
    }

    /// <summary>
    /// mail_loadmessage's scheduled_deletion: a normal mail goes back after mail_return_days, a returned one is deleted
    /// mail_delete_days after it came back; 0 when neither applies.
    /// </summary>
    // Ported from rathena src/char/int_mail.cpp:187-193 (commit 1c33058), GPL-3.0
    public static long ScheduledDeletion(MailMessage msg, int returnDays = ReturnDays, int deleteDays = DeleteDays) => msg.Type switch
    {
        InboxNormal when returnDays > 0 => msg.Time + returnDays * 24L * 60 * 60,
        InboxReturned when deleteDays > 0 => msg.Time + deleteDays * 24L * 60 * 60,
        _ => 0,
    };

    /// <summary>
    /// mapif_Mail_return: the mail going back to its sender, sender and receiver swapped, "RE:" before the title
    /// (cut to MAIL_TITLE_LENGTH + 3 like rathena's temp_ buffer), MAIL_NEW, MAIL_INBOX_RETURNED, sent now. Attachments
    /// and zeny go with it.
    /// </summary>
    // Ported from rathena src/char/int_mail.cpp:537-551 (commit 1c33058), GPL-3.0
    public static MailMessage Returned(MailMessage msg, long nowSeconds)
    {
        var back = msg.Clone();
        (back.SendId, back.DestId) = (msg.DestId, msg.SendId);
        (back.SendName, back.DestName) = (msg.DestName, msg.SendName);
        var title = Encoding.Latin1.GetBytes("RE:").Concat(CString(msg.Title, TitleLength - 1)).ToArray();
        back.Title = title[..Math.Min(title.Length, TitleLength + 3 - 1)];
        back.Status = MailStatus.New;
        back.Type = InboxReturned;
        back.Time = nowSeconds;
        return back;
    }

    /// <summary>
    /// mail_return_timer + mail_delete_timer (char.cpp:3254-3258): every minute, starting a second after the start,
    /// expired mails go back to their senders or are deleted (RunExpiry). GameServer runs it until stop.
    /// </summary>
    public static async Task RunTimerAsync(GameWorld world, CancellationToken stop)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(1), stop);
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
            do
            {
                try { await Task.Run(() => RunExpiry(world, world.WallClock.UnixSeconds()), stop); }
                catch (Exception ex) when (ex is not OperationCanceledException) { Console.Error.WriteLine($"mail timer: {ex.Message}"); }
            }
            while (await timer.WaitForNextTickAsync(stop));
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// The map side of the expiry timers: the receiver loses the mail (intif_parse_Mail_delete: clif_mail_delete, and
    /// reloads when the inbox was full or had unchecked mails; intif_parse_Mail_return: ZC_ACK_MAIL_RETURN), the sender
    /// is told about the returned one (intif_parse_Mail_new). Each player on its own map queue.
    /// </summary>
    // Ported from rathena src/map/intif.cpp:2477-2567 (commit 1c33058), GPL-3.0
    public static IReadOnlyList<MailExpiry> RunExpiry(GameWorld world, long nowSeconds)
    {
        var done = world.Market.ExpireMails(nowSeconds, world.Data.Char.MailReturnDays, world.Data.Char.MailDeleteDays);
        foreach (var e in done)
        {
            if (world.OnlineByChar(e.ReceiverId) is { } rp && (rp.Map ?? rp.PendingMap) is { } map)
                map.Actor.Post(() =>
                {
                    var st = MailState.Of(rp);
                    if (st.Inbox.FirstOrDefault(m => m.Id == e.MailId) is { } msg)
                    {
                        rp.Send(new ZcAckDeleteMail { OpenType = msg.Type, MailId = msg.Id });
                        st.Inbox.Remove(msg);
                        if (st.Full || st.Unchecked > 0) LoadInbox(world, rp, refresh: true); // Free space is available for new mails
                    }
                    if (e.NewMailId != 0) rp.Send(new ZcAckMailReturn { MailId = (uint)e.MailId, Fail = 0 });
                });
            if (e.NewMailId != 0 && world.OnlineByChar(e.NewReceiverId) is { } sp && (sp.Map ?? sp.PendingMap) is { } smap)
                smap.Actor.Post(() => NewMail(world, sp));
        }
        return done;
    }

    private static byte[] Fixed(byte[] s, int n)
    {
        var r = new byte[n];
        Array.Copy(s, r, Math.Min(s.Length, n - 1));
        return r;
    }

    /// <summary>mail_invalid_operation (PACKETVER >= 20150513): RODEX is closed on norodex maps (msg 796).</summary>
    // Ported from rathena src/map/mail.cpp:436-451 (commit 1c33058), GPL-3.0
    public static bool InvalidOperation(GameWorld world, Player p)
    {
        if (!Market.MapFlag(world, p, MapFlags.NoRodex)) return false;
        Cart.Display(p, "You cannot use RODEX on this map."); // msg 796
        return true;
    }

    /// <summary>The bytes up to the first NUL, at most max.</summary>
    public static byte[] CString(byte[] s, int max)
    {
        var end = Array.IndexOf(s, (byte)0);
        if (end < 0) end = s.Length;
        return s[..Math.Min(end, max)];
    }

    /// <summary>
    /// clif_parse_Mail_refreshinbox for CZ_OPEN_MAILBOX2 (reload false) and CZ_REQ_REFRESH_MAIL_LIST2 (reload true).
    /// The account and returned tabs show no mails (not kept).
    /// </summary>
    public static void Open(GameWorld world, Player p, bool reload, int openType = 0)
    {
        if (openType is not (0 or 1 or 2)) return; // MAIL_INBOX_NORMAL, _ACCOUNT, _RETURNED; unknown type: ignore request
        // PACKETVER >= 20170419 sends every mail with its type; the client sorts them into its tabs
        var st = MailState.Of(p);
        if (st.Changed || reload) LoadInbox(world, p, refresh: true);
        else { if (DailyCount(world.Data) > 0) RefreshRemaining(p); p.Send(List(p)); }
    }

    /// <summary>clif_Mail_read: sends the mail and marks it read. False when the mail is not in the inbox.</summary>
    public static bool Read(GameWorld world, Player p, long mailId)
    {
        if (mailId <= 0) return false;
        var st = MailState.Of(p);
        var msg = st.Inbox.FirstOrDefault(m => m.Id == mailId);
        if (msg is null) return false; // Mail doesn't exist (clif_Mail_return has no RODEX packet)
        var data = world.Data;
        var body = CString(msg.Body, BodyLength - 1);
        if (body.Length == 0) body = Encoding.Latin1.GetBytes("(no message)");
        var items = new List<ZcAckReadRodexSub>();
        foreach (var item in msg.Items)
        {
            if (item.NameId <= 0 || item.Amount <= 0 || data.Items.Get(item.NameId) is not { } d) continue;
            items.Add(ReadSub(item, d));
        }
        // The encoder writes TextcontentsLength (body and its NUL) and ItemCnt from Text and Items (gen_packets.py,
        // M0-1); they are set here too so the packet object reads the same before encoding.
        p.Send(new ZcAckReadRodex
        {
            OpenType = (sbyte)msg.Type, MailId = msg.Id, TextLength = (short)(body.Length + 1), Zeny = msg.Zeny,
            ItemCount = (sbyte)items.Count, Text = body, Items = items,
        });
        if (msg.Status == MailStatus.Unread)
        {
            msg.Status = MailStatus.Read;
            world.Market.SetStatus(msg.Id, MailStatus.Read); // intif_Mail_read
            { if (DailyCount(world.Data) > 0) RefreshRemaining(p); p.Send(List(p)); } // clif_parse_Mail_refreshinbox
            st.Unread--;
            Icon(p);
        }
        return true;
    }

    /// <summary>PACKET_ZC_ACK_READ_RODEX_SUB for PACKETVER 20200916+ (packets_struct.hpp:1920-1938, filled in
    /// clif_Mail_read, clif.cpp:16404-16420): refiningLevel and grade come after the options.</summary>
    private static ZcAckReadRodexSub ReadSub(InventoryItem it, ItemData d) => new()
    {
        Count = (short)it.Amount, Itid = (uint)it.NameId,
        IsIdentified = (sbyte)(it.Identify ? 1 : 0), IsDamaged = (sbyte)(it.Attribute != 0 ? 1 : 0),
        Slot = ItemViews.Slot(it),
        Location = (uint)d.Locations,          // pc_equippoint_sub
        Type = (byte)d.ClientType, ViewSprite = (ushort)d.View,
        BindOnEquip = (ushort)(it.Bound != 0 ? 2 : d.BindOnEquip ? 1 : 0),
        OptionData = ItemViews.Options(it),
        RefiningLevel = unchecked((sbyte)it.Refine), Grade = unchecked((sbyte)it.EnchantGrade),
    };

    /// <summary>clif_parse_Mail_beginwrite: name is what the client typed as receiver.</summary>
    public static bool BeginWrite(Player p, byte[] name)
    {
        var st = MailState.Of(p);
        var ok = !(StorageState.Of(p).Open || st.Writing || TradeState.Of(p).PartnerId != 0);
        if (ok)
        {
            Clear(p);
            st.Writing = true;
        }
        p.Send(new ZcAckOpenWriteMail { ReceiveName = CString(name, NameLength - 1), Result = (sbyte)(ok ? 1 : 0) });
        return ok;
    }

    /// <summary>clif_parse_Mail_Receiver_Check + mapif_parse_Mail_receiver_check: char id 0 when there is no such character.</summary>
    public static MailReceiver? CheckReceiver(GameWorld world, Player p, string name)
    {
        var r = world.Market.FindCharacter(name);
        p.Send(new ZcCheckname
        {
            CharId = r?.CharId ?? 0, Class = (short)(r?.Class ?? 0), BaseLevel = (short)(r?.BaseLevel ?? 0),
            Name = CString(Encoding.Latin1.GetBytes(r?.Name ?? name), NameLength - 1),
        });
        return r;
    }

    private static int AttachedWeight(Player p, GameData data) =>
        MailState.Of(p).Items.Sum(i => i.Amount * ((data.Items.Get(i.NameId)?.Weight ?? 0) / 10));

    /// <summary>mail_setitem: index 0 sets zeny, otherwise the client inventory index (2-based).</summary>
    public static MailAttachResult SetItem(Player p, GameData data, int index, int amount)
    {
        var st = MailState.Of(p);
        if (TradeState.Of(p).PartnerId != 0) return MailAttachResult.Error;
        if (index == 0)
        { // Zeny Transfer
            if ((long)amount + (long)ZenyFee(data) / 100 * amount > p.Character.Zeny) return MailAttachResult.Error;
            st.Zeny = amount;
            return MailAttachResult.Success;
        }
        // Item Transfer
        var idx = index - 2;
        var it = p.Inventory.FirstOrDefault(i => i.Index == idx);
        if (idx is < 0 or >= InventoryOps.MaxInventory || it is null || data.Items.Get(it.NameId) is not { } d)
            return MailAttachResult.Error;
        if (it.EquipSwitch != 0) return MailAttachResult.EquipSwitch;
        var maxWeight = AttachmentWeight(data);
        var i = st.Items.FindIndex(x => x.Index == idx && x.NameId > 0);
        // The same item had already been added to the mail
        if (i >= 0)
        {
            // Check if it is stackable
            if (!InventoryOps.IsStackable(d)) return MailAttachResult.Error;
            // Check if it exceeds the total amount
            if (amount + st.Items[i].Amount > it.Amount) return MailAttachResult.Error;
            // Check if it exceeds the total weight
            if (maxWeight != 0 && AttachedWeight(p, data) + amount * d.Weight / 10 > maxWeight) return MailAttachResult.Weight;
            st.Items[i] = st.Items[i] with { Amount = st.Items[i].Amount + amount };
            return MailAttachResult.Success;
        }
        if (st.Items.Count >= MaxItem) return MailAttachResult.Space;
        // Check if it exceeds the total weight
        if (maxWeight != 0 && AttachedWeight(p, data) + amount * d.Weight / 10 > maxWeight) return MailAttachResult.Weight;
        if (amount > it.Amount || amount <= 0) return MailAttachResult.Error;
        if (it.ExpireTime is not null || !ItemViews.Allowed(it, data.Items, ItemTrade.NoMail, p.GroupId))
            return MailAttachResult.Untradeable;
        st.Items.Add((idx, it.NameId, amount));
        return MailAttachResult.Success;
    }

    /// <summary>clif_parse_Mail_setattach + clif_Mail_setattachment.</summary>
    public static MailAttachResult Attach(GameWorld world, Player p, int index, int amount)
    {
        var data = world.Data;
        if (amount < 0 || index - 2 >= InventoryOps.MaxInventory) return MailAttachResult.Error;
        if (index != 0 && p.Inventory.All(i => i.Index != index - 2)) return MailAttachResult.Error;
        var flag = SetItem(p, data, index, amount);
        if (flag == MailAttachResult.EquipSwitch)
        {
            Cart.Display(p, "Please remove the item from the equipment swap window first."); // MSI_SWAP_EQUIPITEM_UNREGISTER_FIRST
            return flag;
        }
        var ack = new ZcAckAddItemRodex { Result = (sbyte)flag, Slot = new Equipslotinfo(), OptionData = EmptyOptions() };
        if (flag == MailAttachResult.Success && index != 0 && p.Inventory.FirstOrDefault(i => i.Index == index - 2) is { } it
            && data.Items.Get(it.NameId) is { } d)
        {
            ack = new ZcAckAddItemRodex
            {
                Result = 0, Index = (short)index, Count = (short)amount, ItemId = (uint)it.NameId, Type = (sbyte)d.ClientType,
                IsIdentified = (sbyte)(it.Identify ? 1 : 0), IsDamaged = (sbyte)(it.Attribute != 0 ? 1 : 0), RefiningLevel = (sbyte)it.Refine,
                Slot = ItemViews.Slot(it), OptionData = ItemViews.Options(it), Weight = (short)AttachedWeight(p, data),
                Favorite = (byte)(it.Favorite ? 1 : 0), Location = it.Equip != 0 ? (uint)it.Equip : (uint)d.Locations, Grade = (sbyte)it.EnchantGrade,
            };
        }
        if (index != 0 || flag != MailAttachResult.Success) p.Send(ack); // zeny is only checked when the mail is sent
        return flag;
    }

    private static ItemOptions[] EmptyOptions() => Enumerable.Range(0, 5).Select(_ => new ItemOptions()).ToArray();

    /// <summary>mail_removeitem flag 0 (clif_parse_Mail_winopen, CZ_REQ_REMOVE_ITEM_MAIL): index is the client index.</summary>
    public static bool RemoveItem(Player p, GameData data, int index, int amount)
    {
        var st = MailState.Of(p);
        var idx = index - 2;
        var it = p.Inventory.FirstOrDefault(i => i.Index == idx);
        if (idx is < 0 or >= InventoryOps.MaxInventory || it is null) return false;
        if (amount <= 0 || amount > it.Amount) return false;
        var i = st.Items.FindIndex(x => x.Index == idx && x.NameId > 0);
        if (i < 0) return false;
        st.Items[i] = st.Items[i] with { Amount = st.Items[i].Amount - amount };
        // Item was removed completely
        if (st.Items[i].Amount <= 0) st.Items.RemoveAt(i);
        p.Send(new ZcAckRemoveItemMail { Result = 1, Index = (short)index, Cnt = (ushort)amount, Weight = (short)AttachedWeight(p, data) });
        return true;
    }

    /// <summary>
    /// clif_parse_Mail_send + mail_send + mapif_parse_Mail_send: the mail with its attachments is stored and the
    /// attachments and zeny taken from the sender in one transaction. Returns the result the sender was told.
    /// </summary>
    public static MailSendResult Send(GameWorld world, Player sd, string receiver, byte[] title, byte[] body, long zeny, long nowTick)
    {
        var st = MailState.Of(sd);
        var data = world.Data;
        // Forged request without a begin writing packet?
        if (!st.Writing) return MailSendResult.Failed;
        if (zeny > 0 && (zeny > int.MaxValue || SetItem(sd, data, 0, (int)zeny) != MailAttachResult.Success))
            return Result(sd, MailSendResult.Failed);
        if (TradeState.Of(sd).PartnerId != 0) return MailSendResult.Failed;
        if (st.CanSendTick > nowTick)
        {
            Cart.Display(sd, "Cannot send mails too fast!!."); // msg 675
            return Result(sd, MailSendResult.Failed);
        }
        // Ported from rathena src/map/mail.cpp:476-486 mail_send (commit 1c33058), GPL-3.0
        if (DailyCount(data) > 0)
        {
            RefreshRemaining(sd);
            var count = sd.Sc.Get(ScDailySendMailCnt)!;
            if (count.Val2 >= DailyCount(data)) return Result(sd, MailSendResult.FailedCount);
            SetDailyCount(sd, count.Val1, count.Val2 + 1);
        }
        title = CString(title, TitleLength - 1);
        if (title.Length == 0) return MailSendResult.Failed; // Message has no length and somehow client verification was skipped.
        body = CString(body, BodyLength - 1);

        // mail_setattachment: everything must still be there and paid for
        var items = new List<InventoryItem>();
        foreach (var (idx, nameId, amount) in st.Items)
        {
            var it = sd.Inventory.FirstOrDefault(i => i.Index == idx);
            if (it is null || it.NameId != nameId || it.Amount < amount || sd.Status.Weight > sd.Status.MaxWeight)
                return Failed(sd);
            var copy = it.Clone();
            copy.DbId = 0;
            copy.Index = 0;
            copy.Amount = amount;
            copy.Equip = 0;
            copy.EquipSwitch = 0;
            copy.Favorite = false;
            items.Add(copy);
        }
        long fee = (long)st.Zeny * ZenyFee(data) / 100;
        long cost = st.Zeny + fee + (long)items.Count * AttachmentPrice(data);
        if (st.Zeny < 0 || cost > sd.Character.Zeny || st.Zeny + fee > int.MaxValue) return Failed(sd);

        // mapif_parse_Mail_send: the receiver by name (RODEX may send to oneself)
        var dest = world.Market.FindCharacter(receiver);
        if (dest is null || (st.DestId != 0 && st.DestId != dest.CharId)) return Failed(sd, MailSendResult.FailedCheckName);

        var msg = new MailMessage
        {
            SendName = sd.Character.Name, SendId = sd.CharId, DestName = dest.Name, DestId = dest.CharId,
            Title = title, Body = body, Time = world.WallClock.UnixSeconds(), Status = MailStatus.New,
            Zeny = st.Zeny, Type = 0, Items = items,
        };
        var writes = new MarketWrites();
        writes.NewMails.Add(msg);
        var attached = st.Items.ToList();
        var ok = Market.Run(world, [sd], writes, () =>
        {
            // Removes the attachment from sender: mail_removeitem flag 1. pc_delitem type 0 since PACKETVER 20150513: the client is told (mail.cpp:71-76)
            foreach (var (idx, _, amount) in attached)
            {
                var price = AttachmentPrice(data);
                if (price > 0)
                {
                    if (sd.Character.Zeny < price) throw new InvalidOperationException("mail: attachment price");
                    Status.Experience.PayZeny(sd, price);
                }
                if (!InventoryOps.Delete(sd, data, idx, amount)) throw new InvalidOperationException("mail: attachment gone");
            }
            // mail_removezeny flag true
            if (msg.Zeny > 0) Status.Experience.PayZeny(sd, (int)(msg.Zeny + fee));
            sd.Send(new ZcWriteMailResult { Result = (sbyte)MailSendResult.Success });
            return true;
        });
        st.CanSendTick = nowTick + data.Battle.Get("mail_delay", 1000); // Flood Protection
        if (!ok)
        { // mail_deliveryfail: nothing was taken, so nothing has to be given back
            st.Writing = false;
            Clear(sd);
            return Result(sd, MailSendResult.Failed);
        }
        st.Writing = false;
        Clear(sd);
        // mapif_Mail_new + intif_parse_Mail_new: tell the receiver if online
        if (world.OnlineByName(dest.Name) is { } rd)
            rd.Map?.Actor.Post(() => NewMail(world, rd));
        return MailSendResult.Success;
    }

    /// <summary>intif_parse_Mail_new: a mail arrived; reload the inbox (refreshes the icon and the open list).</summary>
    public static void NewMail(GameWorld world, Player p)
    {
        var st = MailState.Of(p);
        st.Changed = true;
        if (!p.OnMap) return;
        LoadInbox(world, p, refresh: true);
    }

    private static MailSendResult Failed(Player sd, MailSendResult result = MailSendResult.Failed)
    { // mail_send: invalid append condition
        var st = MailState.Of(sd);
        st.Items.Clear();
        st.Zeny = 0;
        return Result(sd, result);
    }

    private static MailSendResult Result(Player sd, MailSendResult result)
    {
        sd.Send(new ZcWriteMailResult { Result = (sbyte)result });
        return result;
    }

    /// <summary>
    /// clif_parse_Mail_getattach + mail_getattachment: takes the zeny (zeny true) or the items of a mail. Returns 0 on
    /// success, 1 too much zeny, 2 no room, -1 nothing to take.
    /// </summary>
    public static int GetAttachment(GameWorld world, Player sd, long mailId, bool zeny)
    {
        var data = world.Data;
        if (mailId <= 0) return -1;
        var st = MailState.Of(sd);
        var msg = st.Inbox.FirstOrDefault(m => m.Id == mailId);
        if (msg is null) return -1;
        var attachment = zeny ? AttZeny : AttItem;
        if (zeny && msg.Zeny < 1) return -1;
        if (!zeny && !msg.Items.Any(i => i.NameId > 0 || i.Amount > 0)) return -1;

        if (attachment == AttZeny && (long)msg.Zeny + sd.Character.Zeny > int.MaxValue)
        {
            GetAttachmentAck(sd, msg, 1, AttZeny); //too many zeny
            return 1;
        }
        if (attachment == AttItem)
        {
            int slots = 0;
            long totalWeight = 0;
            foreach (var item in msg.Items)
            {
                if (item.NameId <= 0 || item.Amount <= 0 || data.Items.Get(item.NameId) is not { } d) continue;
                switch (ItemViews.CheckAdd(sd, d, item.Amount))
                {
                    case ItemViews.AddCheck.New: slots += ItemViews.SlotsNeeded(d, item.Amount); break;
                    case ItemViews.AddCheck.OverAmount:
                        GetAttachmentAck(sd, msg, 2, AttItem);
                        return 2;
                }
                totalWeight += (long)d.Weight * item.Amount;
            }
            if (totalWeight + sd.Status.Weight > sd.Status.MaxWeight || ItemViews.InventoryBlank(sd) < slots)
            {
                GetAttachmentAck(sd, msg, 2, AttItem);
                return 2;
            }
        }

        var before = msg.Clone();
        var writes = new MarketWrites();
        writes.Changed.Add(msg);
        var ok = Market.Run(world, [sd], writes, () =>
        {
            if (attachment == AttItem)
            {
                foreach (var item in msg.Items)
                {
                    if (item.NameId <= 0 || item.Amount <= 0 || data.Items.Get(item.NameId) is null) continue;
                    if (InventoryOps.Add(sd, data, item, item.Amount) != AddItemResult.Success)
                        throw new InvalidOperationException("mail: the checked attachment did not fit");
                }
                msg.Items = [];
                GetAttachmentAck(sd, msg, 0, AttItem);
            }
            else
            {
                var z = msg.Zeny;
                msg.Zeny = 0;
                Status.Experience.GetZeny(sd, z);
                GetAttachmentAck(sd, msg, 0, AttZeny);
            }
            return true;
        });
        if (!ok)
        {
            msg.Items = before.Items;
            msg.Zeny = before.Zeny;
            GetAttachmentAck(sd, msg, 2, attachment);
            return 2;
        }
        return 0;
    }

    /// <summary>clif_mail_getattachment: the answer, then the list again.</summary>
    private static void GetAttachmentAck(Player sd, MailMessage msg, byte result, int type)
    {
        if (type == AttZeny) sd.Send(new ZcAckZenyFromMail { MailId = msg.Id, OpenType = msg.Type, Result = result });
        else sd.Send(new ZcAckItemFromMail { MailId = msg.Id, OpenType = msg.Type, Result = result });
        sd.Send(List(sd));
    }

    /// <summary>clif_parse_Mail_delete + intif_parse_Mail_delete: only a mail without zeny and items can go.</summary>
    public static bool Delete(GameWorld world, Player sd, long mailId)
    {
        if (mailId <= 0) return false;
        var st = MailState.Of(sd);
        var msg = st.Inbox.FirstOrDefault(m => m.Id == mailId);
        if (msg is null) return false;
        // can't delete mail without removing zeny / attachment(s) first (failure is not shown on RODEX)
        if (msg.Zeny > 0 || msg.Items.Any(i => i.NameId > 0 && i.Amount > 0)) return false;
        var writes = new MarketWrites();
        writes.Deleted.Add(msg.Id);
        if (!Market.Run(world, [sd], writes, () => true)) return false;
        sd.Send(new ZcAckDeleteMail { OpenType = msg.Type, MailId = msg.Id });
        st.Inbox.Remove(msg);
        if (msg.Status == MailStatus.Unread)
        {
            st.Unread--;
            Icon(sd);
        }
        if (st.Full || st.Unchecked > 0) LoadInbox(world, sd, refresh: true); // Free space is available for new mails
        return true;
    }
}
