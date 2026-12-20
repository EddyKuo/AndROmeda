// One talk with an NPC (Crawl.cs, Walk.cs): click, answer every prompt along a path, load the maps its warps lead to,
// and hash the dialog packets into a signature that is the same for the same talk on another server.
using System.Text;
using RoServer.Protocol;

namespace RoServer.Diff;

public static partial class Crawl
{
    /// <summary>A packet that opens or moves a dialog (or ends it with a warp).</summary>
    internal static bool IsDialog(byte[] p) => Step(p);

    private static bool Step(byte[] p) => Player.IdOf(p) is ZcWaitDialog.PacketId or ZcMenuList.PacketId or ZcCloseDialog.PacketId
        or ZcSelectDealtype.PacketId or ZcPcPurchaseItemlist.PacketId or ZcPcSellItemlist.PacketId or ZcOpenEditdlg.PacketId
        or ZcOpenEditdlgstr.PacketId or ZcNpcackMapmove.PacketId or ZcProgress.PacketId;

    /// <summary>
    /// One answer and the next prompt. No prompt in time: the script ended without close (rathena sends nothing then,
    /// script_detach_state; a dialog that ends after its last mes leaves the window open with no button, as in
    /// quests_nameless.txt's Rogue Guild Agent "I forgot what you need."), and the crawler closes the window as a player
    /// would.
    /// </summary>
    private static async Task<List<byte[]>> Ask(Player me, string step, IPacket packet, uint npcId, CancellationToken ct, int timeoutMs = 4000)
    {
        try { return await me.SendAsync(step, packet, Step, timeoutMs: timeoutMs, quietMs: TalkQuietMs, ct: ct); }
        catch (ScenarioException) when (packet is not CzContactnpc)
        {
            await me.SendAsync("close (no prompt)", new CzCloseDialog { NpcId = npcId }, quietMs: TalkQuietMs, ct: ct);
            return [];
        }
    }

    /// <summary>The NPC a dialog packet is from (ZC_PROGRESS names none).</summary>
    private static uint? NpcOf(byte[] p) => NpcIdOffset(p) is var at and >= 0 ? BitConverter.ToUInt32(p, at) : null;

    /// <summary>Where a dialog packet keeps the NPC's id, -1 for other packets.</summary>
    private static int NpcIdOffset(byte[] p) => Player.IdOf(p) switch
    {
        ZcSayDialog.PacketId or ZcMenuList.PacketId => 4, // id, length, npc id
        ZcWaitDialog.PacketId or ZcCloseDialog.PacketId or ZcOpenEditdlg.PacketId or ZcOpenEditdlgstr.PacketId
            or ZcSelectDealtype.PacketId => 2,
        _ => -1,
    };

    /// <summary>RO_DIFF_SIGS=2: the bytes a talk's signature hashed, for reading a cross-server difference.</summary>
    private static readonly AsyncLocal<StringBuilder?> SigDump = new();

    /// <summary>RO_CRAWL_TEXT: a folder that gets what the NPCs said, one file per process, for
    /// ro_client/tests/twro_text_replay.cpp. Each line is one part of a dialog: the lines said (joined by \n), a TAB and
    /// the menu after them.</summary>
    private static readonly string? TextDir = Environment.GetEnvironmentVariable("RO_CRAWL_TEXT");

    private static readonly HashSet<string> TextSeen = [];

    private static void RecordText(List<byte[]> packets, List<string> page)
    {
        if (TextDir is null) return;
        static string Flat(string s) => s.TrimEnd('\0').Replace("\r", "").Replace("\t", " ").Replace("\n", "\\n");
        foreach (var p in packets)
        {
            if (Player.IdOf(p) == ZcSayDialog.PacketId)
            {
                page.Add(Flat(Encoding.UTF8.GetString(p.AsSpan(8))));
                continue;
            }
            if (!Step(p)) continue;
            var menu = Player.IdOf(p) == ZcMenuList.PacketId ? Flat(Encoding.UTF8.GetString(p.AsSpan(8))) : "";
            var line = string.Join("\\n", page) + "\t" + menu;
            page.Clear();
            lock (TextSeen)
            {
                if (line.Length > 1 && TextSeen.Add(line))
                    File.AppendAllText(Path.Combine(TextDir, $"said_{Environment.ProcessId}.tsv"), line + "\n");
            }
        }
    }

    /// <summary>One talk along path.</summary>
    /// <param name="literal">Number inputs take the path's entry as the number itself (a walkthrough, Walk.cs), not as
    /// an index into NumberAnswers; past the path's end the input answers 0.</param>
    /// <param name="texts">What a text input (ZC_OPEN_EDITDLGSTR) may answer: the strings the script compares the input
    /// with (npc_seeds.py), the Odd / Even of Moonho Ahn's game or a password. A crawl takes them as choices 1..n and an
    /// empty text as n+1; a walkthrough (literal) uses them in order, then empty texts.</param>
    /// <param name="onPrompt">Called at every prompt (next, menu, input) before it is answered, with how many answers
    /// were given so far (Walk "during").</param>
    internal static async Task<TalkResult> TalkAsync(Player me, Unit npc, List<int> path, List<byte[]> arrived, CancellationToken ct, bool literal = false,
        IReadOnlyList<string>? texts = null, Func<int, Task>? onPrompt = null)
    {
        var textAt = 0;
        var at = 0;
        var single = 0; // one-entry menus answered (a crawl only)
        var taken = new List<int>();
        var more = new List<List<int>>();
        var inputs = 0;
        int Next(int options)
        {
            // the path's answer, or (past its end) the first one, queueing the others
            if (at < path.Count) { taken.Add(path[at]); return path[at++]; }
            for (var i = 2; i <= options; i++) more.Add([.. taken, i]);
            taken.Add(1);
            at++;
            return 1;
        }
        if (arrived.LastOrDefault(Step) is { } first && NpcOf(first) is { } other && other != npc.Id)
        {
            // walking in set off another NPC's OnTouch area (Criatura Academy Staff#0's 3x3 covers Information Staff#0's
            // cell): its dialog is run to its end first, every menu cancelled, then this NPC is clicked
            await TalkAsync(me, new Unit(other, 0, 0, 0, 0), [], arrived, ct);
            arrived = [];
        }
        if (arrived.Where(Step).All(p => Player.IdOf(p) == ZcCloseDialog.PacketId) && arrived.Any(Step)
            && !arrived.Any(p => Player.IdOf(p) == ZcSayDialog.PacketId))
        {
            // the NPC's own OnTouch only ran "end" (buildin_end sends ZC_CLOSE_DIALOG, script.cpp:10500-10515): close
            // that window and click, as a player would. A close2 there may warp once the window is closed: load the map
            var closed = await me.SendAsync("close (touch)", new CzCloseDialog { NpcId = npc.Id }, quietMs: TalkQuietMs, ct: ct);
            if (closed.Any(p => Player.IdOf(p) == ZcNpcackMapmove.PacketId))
            {
                await me.SendAsync("actorinit", new CzNotifyActorinit(), p => Player.IdOf(p) == ZcMappropertyR2.PacketId, timeoutMs: 15000, quietMs: 300, ct: ct);
                return new(taken, 0, more, true, 0, 0);
            }
            arrived = [];
        }
        List<byte[]> got = arrived;
        if (!arrived.Any(Step))
        {
            try { got = await Ask(me, "click", new CzContactnpc { NpcId = npc.Id, Type = 1 }, npc.Id, ct); }
            catch (ScenarioException) { return new(taken, 0, more, false, 0, 0); } // nothing shown: the script ended at once (end; without mes)
        }
        ulong sig = 14695981039346656037UL; // FNV-1a over the dialog packets
        void Sig(List<byte[]> packets)
        {
            foreach (var p in packets)
            {
                if (Player.IdOf(p) is not (ZcSayDialog.PacketId or ZcMenuList.PacketId or ZcWaitDialog.PacketId or ZcCloseDialog.PacketId
                    or ZcOpenEditdlg.PacketId or ZcOpenEditdlgstr.PacketId or ZcNpcackMapmove.PacketId or ZcSelectDealtype.PacketId
                    or ZcProgress.PacketId)) continue;
                // the NPC's own id is left out, so the same talk has the same signature on another server; so is the id
                // field of another NPC's dialog packet (an OnTouch NPC at a warp's destination that closes its window,
                // alberta 117,56 after a Kafra teleport): the two servers number their NPCs differently
                var id = BitConverter.GetBytes((uint)npc.Id);
                var idAt = NpcIdOffset(p);
                SigDump.Value?.Append(SigDump.Value.Length > 0 ? " " : "");
                for (var i = 0; i < p.Length; i++)
                {
                    if (i == idAt || (i + 4 <= p.Length && p.AsSpan(i, 4).SequenceEqual(id)))
                    {
                        for (var k = 0; k < 4; k++) sig *= 1099511628211UL;
                        SigDump.Value?.Append("<id>");
                        i += 3;
                        continue;
                    }
                    sig = (sig ^ p[i]) * 1099511628211UL;
                    SigDump.Value?.Append(p[i].ToString("x2"));
                }
            }
        }
        var page = new List<string>();
        var warped = false;
        // a marketshop or barter window (callshop after close2) stays open until the client closes it, and rathena
        // refuses NPC clicks while it is (pc_cant_act2: sd->npc_shopid): close it as a player would
        // (clif_parse_NPCMarketClosed, clif_parse_barter_close, clif_parse_barter_extended_close)
        async Task CloseMarket(List<byte[]> packets)
        {
            IPacket? close = null;
            foreach (var p in packets)
                close = Player.IdOf(p) switch
                {
                    ZcNpcMarketOpen.PacketId => new CzNpcMarketClose(),
                    ZcNpcBarterMarketIteminfo.PacketId => new CzNpcBarterMarketClose(),
                    ZcNpcExpandedBarterMarketIteminfo.PacketId => new CzNpcExpandedBarterMarketClose(),
                    _ => close,
                };
            if (close is not null) packets.AddRange(await me.SendAsync("shop close", close, quietMs: 250, ct: ct));
        }
        for (var turn = 0; turn < MaxTurns; turn++)
        {
            await CloseMarket(got);
            Sig(got);
            RecordText(got, page);
            if (got.Any(p => Player.IdOf(p) == ZcNpcackMapmove.PacketId))
            {
                // a warp in the middle of the script (warp "...",x,y; ...; close;): pc_setpos sends the move first and
                // the script goes on, so its next prompt (often the close button) comes after it. Load the map, then
                // answer that prompt; a close left open keeps the player in the script, and an OnTouch_ at the
                // destination waits in the event queue behind it (npc_event_sub) until then (#3rdgc_battleroom01)
                var after = got.Skip(got.FindLastIndex(p => Player.IdOf(p) == ZcNpcackMapmove.PacketId) + 1).ToList();
                var loaded = await me.SendAsync("actorinit", new CzNotifyActorinit(), p => Player.IdOf(p) == ZcMappropertyR2.PacketId, timeoutMs: 15000, quietMs: 300, ct: ct);
                warped = true;
                List<byte[]> rest = [.. after, .. loaded];
                if (!rest.Any(p => Step(p) && NpcOf(p) == npc.Id)) return new(taken, 0, more, true, inputs, sig);
                got = rest;
                continue;
            }
            var step = got.LastOrDefault(Step);
            if (step is null) return new(taken, 0, more, warped, inputs, sig); // the script ended without a dialog packet (end; with no mes)
            if (onPrompt is not null && Player.IdOf(step) is ZcWaitDialog.PacketId or ZcMenuList.PacketId or ZcOpenEditdlg.PacketId or ZcOpenEditdlgstr.PacketId)
                await onPrompt(at);
            switch (Player.IdOf(step))
            {
                case ZcWaitDialog.PacketId:
                    got = await Ask(me, "next", new CzReqNextScript { NpcId = npc.Id }, npc.Id, ct);
                    break;
                case ZcMenuList.PacketId:
                {
                    // the client lists only the non-empty entries and numbers them 1..n (roBrowserLegacy NpcMenu.js:169-184),
                    // the same n the server checks the answer against (menu_countoptions, script.cpp:5048-5082)
                    var entries = Encoding.Latin1.GetString(ZcMenuList.Decode(step).Menu).TrimEnd('\0').Split(':').Count(e => e.Length > 0);
                    if (!literal && entries == 1 && single < MaxSingleMenus)
                    {
                        // a menu with one entry (select("How can you help me?")) only moves the story on: a crawl answers it
                        // and does not count it as a choice, so the path's depth goes to the menus with a choice. Its cancel
                        // only ends the script (select / menu: st->state = END on 255), which the other menus' cancels cover
                        single++;
                        got = await Ask(me, "menu 1 (only entry)", new CzChooseMenu { NpcId = npc.Id, Choice = 1 }, npc.Id, ct);
                        break;
                    }
                    if (at >= path.Count)
                    {
                        await me.SendAsync("cancel", new CzChooseMenu { NpcId = npc.Id, Choice = 255 }, quietMs: TalkQuietMs, ct: ct);
                        return new(taken, entries, more, warped, inputs, sig);
                    }
                    var choice = path[at++];
                    taken.Add(choice);
                    got = await Ask(me, $"menu {choice}", new CzChooseMenu { NpcId = npc.Id, Choice = (byte)choice }, npc.Id, ct);
                    break;
                }
                case ZcOpenEditdlg.PacketId:
                {
                    inputs++;
                    var value = literal
                        ? (at < path.Count ? path[at++] : 0)
                        : NumberAnswers[Math.Clamp(Next(NumberAnswers.Length), 1, NumberAnswers.Length) - 1];
                    got = await Ask(me, $"input {value}", new CzInputEditdlg { NpcId = npc.Id, Value = value }, npc.Id, ct);
                    break;
                }
                case ZcOpenEditdlgstr.PacketId:
                {
                    inputs++;
                    // the packet always ends with a NUL (an empty answer is a lone NUL): rathena drops one with no text
                    // at all (clif_parse_NpcStringInput, clif.cpp:13386-13387)
                    var text = "";
                    if (texts is { Count: > 0 })
                    {
                        if (literal) text = textAt < texts.Count ? texts[textAt++] : "";
                        else if (Next(texts.Count + 1) is var k && k <= texts.Count) text = texts[k - 1];
                    }
                    got = await Ask(me, $"input '{text}'", new CzInputEditdlgstr { NpcId = (int)npc.Id, Value = Player.Latin1(text) }, npc.Id, ct);
                    break;
                }
                case ZcProgress.PacketId:
                    // clif_parse_progressbar ends the script when the answer comes before the time is up (clif.cpp:11322-11350)
                    await Task.Delay(TimeSpan.FromSeconds(Math.Min(ZcProgress.Decode(step).Time, 30u)) + TimeSpan.FromMilliseconds(200), ct);
                    got = await Ask(me, "progress", new CzProgress(), npc.Id, ct, timeoutMs: 6000);
                    break;
                case ZcCloseDialog.PacketId:
                {
                    // close2 waits for this close and the script goes on (buildin_close2: st->state = STOP): a warp after
                    // it answers only now. The new map must be loaded, or the server drops every packet after it
                    // (clif.cpp:25791-25792), which is what lost the session after Optamara Crew's "Go to Port Malaya."
                    var closed = await me.SendAsync("close", new CzCloseDialog { NpcId = npc.Id }, quietMs: 250, ct: ct);
                    await CloseMarket(closed);
                    if (!closed.Any(Step)) Sig(closed); // with more dialog the next turn counts it
                    if (closed.Any(p => Player.IdOf(p) == ZcNpcackMapmove.PacketId))
                    {
                        await me.SendAsync("actorinit", new CzNotifyActorinit(), p => Player.IdOf(p) == ZcMappropertyR2.PacketId, timeoutMs: 15000, quietMs: 300, ct: ct);
                        return new(taken, 0, more, true, inputs, sig);
                    }
                    got = closed;
                    if (closed.Any(Step)) continue; // close2 then more dialog
                    return new(taken, 0, more, warped, inputs, sig);
                }
                case ZcSelectDealtype.PacketId:
                    got = await Ask(me, "deal buy", new CzAckSelectDealtype { NpcId = npc.Id, Type = 0 }, npc.Id, ct);
                    break;
                default:
                    // a shop list: nothing bought. Close it as the client does (CZ_NPC_TRADE_QUIT, clif_parse_NPCShopClosed,
                    // clif.cpp:2317-2322), or the next click is refused (pc_cant_act2: sd->npc_shopid, pc.hpp:1159)
                    if (Player.IdOf(step) is ZcPcPurchaseItemlist.PacketId or ZcPcSellItemlist.PacketId)
                        await me.SendAsync("shop quit", new CzNpcTradeQuit(), quietMs: 150, ct: ct);
                    return new(taken, 0, more, warped, inputs, sig);
            }
        }
        throw new ScenarioException($"dialog: more than {MaxTurns} turns");
    }
}
