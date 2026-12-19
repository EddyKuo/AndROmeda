// The dialog crawler's session and database state (Crawl.cs): who is logged in, which snapshot the database was put
// back to (db_snapshot / db_restore, with --vars also vars_snapshot / vars_restore), the "crawl_party" snapshot and
// the NPC wall clock (the server MCP's clock tool).
using RoServer.Protocol;
using RoServer.Tooling;

namespace RoServer.Diff;

public static partial class Crawl
{
    internal sealed class State(Func<CancellationToken, Task<Player>> connect, Options o)
    {
        public Player? Me;
        /// <summary>Me is the --female-user character.</summary>
        public bool MeFemale;
        public int Reconnects;
        /// <summary>The database may differ from the snapshot it was last put back to: a path ran since then.</summary>
        public bool Dirty;
        /// <summary>The snapshot the database was last put back to (or saved as).</summary>
        public string Loaded = Base;
        /// <summary>"crawl_party" exists (null: not tried yet; false: making it failed).</summary>
        public bool? PartyReady;
        /// <summary>The hour the clock was set to; null: local time.</summary>
        public int? Hour;
        public const string Base = "crawl_base", PartySnapshot = "crawl_party";
        public readonly Func<CancellationToken, Task<Player>> Connect = connect;
        public readonly Options O = o;

        public async Task<Player> OnlineAsync(CancellationToken ct, bool female = false)
        {
            if (female && (O.FemaleUser is null || O.Helpers is null)) throw new ScenarioException("no --female-user for a female variant");
            if (Me is not null && MeFemale != female) await OfflineAsync();
            if (Me is not null) return Me;
            var t0 = Environment.TickCount64;
            Me = female ? await O.Helpers!(O.FemaleUser!, ct) : await Connect(ct);
            MeFemale = female;
            Time("login", t0);
            return Me;
        }

        /// <summary>A timing line on stderr (npc_coverage.py keeps it in crawl.err).</summary>
        public static void Time(string what, long since) => Console.Error.WriteLine($"{what} {Environment.TickCount64 - since} ms");

        /// <summary>The database back to "crawl_base" and the clock to local time.</summary>
        public async Task LeaveAsync()
        {
            await HourAsync(null, CancellationToken.None);
            if (Dirty || Loaded != Base) await DbAsync("db_restore", Base, CancellationToken.None);
            Loaded = Base;
            Dirty = false;
        }

        public async Task OfflineAsync()
        {
            if (Me is null) return;
            try { await Me.QuitAsync(CancellationToken.None); } catch (Exception e) when (e is IOException or ScenarioException or InvalidDataException) { }
            await Me.DisposeAsync();
            Me = null;
        }

        /// <summary>
        /// Puts the database back to "crawl_base", or "crawl_party" for party (made the first time it is asked for),
        /// unless it is that snapshot already. Without the party snapshot a party variant starts from "crawl_base".
        /// </summary>
        public async Task ResetAsync(bool party, CancellationToken ct)
        {
            if (party && PartyReady is null) PartyReady = await MakePartyAsync(ct);
            var want = party && PartyReady == true ? PartySnapshot : Base;
            if (!Dirty && Loaded == want) return;
            await DbAsync("db_restore", want, ct);
            Loaded = want;
            Dirty = false;
        }

        /// <summary>The crawler leads a party of the --party-users characters, saved as "crawl_party"; false when that failed.</summary>
        private async Task<bool> MakePartyAsync(CancellationToken ct)
        {
            if (O.PartyUsers is not { Count: > 0 } users || O.Helpers is null) return false;
            if (Dirty || Loaded != Base) await DbAsync("db_restore", Base, ct);
            var t0 = Environment.TickCount64;
            var helpers = new List<Player>();
            try
            {
                var me = await OnlineAsync(ct);
                // ACMD_FUNC(party): party_create, answered with ZC_ACK_MAKE_GROUP
                await me.SayAsync("party", "@party crawlers", p => Player.IdOf(p) == ZcAckMakeGroup.PacketId, ct, quietMs: TalkQuietMs);
                foreach (var u in users)
                {
                    var h = await O.Helpers(u, ct);
                    helpers.Add(h);
                    // clif_parse_PartyInvite2 -> party_invite -> clif_party_invite (ZC_PARTY_JOIN_REQ to the helper)
                    await me.SendAsync("invite", new CzPartyJoinReq { Name = Player.Latin1(h.CharName) }, quietMs: TalkQuietMs, ct: ct);
                    var req = (await h.SettleAsync("invited", p => Player.IdOf(p) == ZcPartyJoinReq.PacketId, 8000, TalkQuietMs, ct))
                        .Last(p => Player.IdOf(p) == ZcPartyJoinReq.PacketId);
                    // clif_parse_ReplyPartyInvite2 -> party_reply_invite(sd, party_id, 1)
                    await h.SendAsync("join", new CzPartyJoinReqAck { PartyId = (uint)ZcPartyJoinReq.Decode(req).Grid, Flag = 1 },
                        p => Player.IdOf(p) == ZcAddMemberToGroup.PacketId, quietMs: TalkQuietMs, ct: ct);
                }
            }
            catch (Exception e) when (e is ScenarioException or IOException or InvalidOperationException or EndOfStreamException)
            {
                Console.Error.WriteLine($"party: {e.Message}");
                foreach (var h in helpers) await h.DisposeAsync();
                Dirty = true;
                return false;
            }
            foreach (var h in helpers)
            {
                try { await h.QuitAsync(CancellationToken.None); } catch (Exception e) when (e is IOException or ScenarioException or InvalidDataException) { }
                await h.DisposeAsync();
            }
            Dirty = true;
            await DbAsync("db_snapshot", PartySnapshot, ct);
            Loaded = PartySnapshot;
            Dirty = false;
            Time("party", t0);
            return true;
        }

        /// <summary>The variant's quest_progress calls for the character.</summary>
        public async Task QuestsAsync(Player me, Variant v, List<string> errors, CancellationToken ct)
        {
            if (O.Mcp is null || v.Quests is not { Count: > 0 } quests) return;
            foreach (var q in quests)
            {
                var r = await O.Mcp.CallAsync("quest_progress", "admin",
                    new { player = me.CharName, quest = q.Id, state = q.State, hunted = q.Hunted, expired = q.Expired }, ct);
                if (!McpJsonRpcClient.IsOk(r)) errors.Add($"{v.Name}: quest_progress {q.Id}: {r.ToJsonString()}");
            }
        }

        /// <summary>Sets the NPC wall clock to hour:30 (null: local time) with the server MCP's clock tool.</summary>
        public async Task HourAsync(int? hour, CancellationToken ct)
        {
            if (O.Mcp is null || hour == Hour) return;
            var now = await O.Mcp.CallAsync("clock", "admin", new { offset = 0 }, ct);
            var offset = 0;
            if (hour is { } h)
            {
                var at = DateTime.ParseExact((string)now["value"]!, "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
                offset = ((h * 60 + 30) - (at.Hour * 60 + at.Minute) + 24 * 60) % (24 * 60);
                var r = await O.Mcp.CallAsync("clock", "admin", new { offset }, ct);
                if (!McpJsonRpcClient.IsOk(r)) throw new ScenarioException($"clock {offset}: {r.ToJsonString()}");
            }
            Hour = hour;
        }

        /// <summary>db_restore (or db_snapshot) with nobody online; the server refuses a restore while the character is still saving.</summary>
        public async Task DbAsync(string tool, string name, CancellationToken ct)
        {
            var t0 = Environment.TickCount64;
            await OfflineAsync();
            Time("quit", t0);
            t0 = Environment.TickCount64;
            for (var attempt = 0; ; attempt++)
            {
                // the server keeps a leaving character online until its logout save is written (MapServer.LeaveAsync);
                // db_restore refuses until then, db_snapshot does not check, and copying the database in between
                // ends the save's connection (the save is retried after the copy and lost for the snapshot)
                var who = await O.Mcp!.CallAsync("list_sessions", "observe", new { }, ct);
                if (who["value"] is System.Text.Json.Nodes.JsonArray { Count: > 0 } && attempt < 300)
                {
                    await Task.Delay(100, ct);
                    continue;
                }
                var r = await O.Mcp!.CallAsync(tool, "admin", new { name }, ct);
                if (McpJsonRpcClient.IsOk(r))
                {
                    // --vars: the NPC variables (.name) and $@ variables, which live only in the server's memory, go with
                    // the snapshot (vars_snapshot / vars_restore, ScriptVarSnapshots), so every path starts from the same ones
                    if (O.Vars)
                    {
                        var vt = tool == "db_snapshot" ? "vars_snapshot" : "vars_restore";
                        var v = await O.Mcp!.CallAsync(vt, "admin", new { name }, ct);
                        if (!McpJsonRpcClient.IsOk(v)) throw new ScenarioException($"{vt} {name}: {v.ToJsonString()}");
                    }
                    Time(tool, t0);
                    return;
                }
                if (attempt >= 300) throw new ScenarioException($"{tool} {name}: {r.ToJsonString()}");
                await Task.Delay(100, ct);
            }
        }
    }
}
