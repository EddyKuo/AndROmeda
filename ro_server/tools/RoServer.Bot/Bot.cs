// One headless player (PRD §3.2 #14). Login -> char list (create a novice
// when the account has none) -> select -> map, then optionally @warp to a
// field, then until stopped: walk to a random nearby cell, say something,
// attack the nearest monster, ask the server time. Every request whose answer
// the bot can recognise is timed:
//   login   CA_LOGIN            -> AC_ACCEPT_LOGIN
//   enter   CA_LOGIN sent       -> ZC_MAPPROPERTY_R2 after CZ_NOTIFY_ACTORINIT (whole entry)
//   move    CZ_REQUEST_MOVE2    -> ZC_NOTIFY_PLAYERMOVE
//   chat    CZ_REQUEST_CHAT     -> ZC_NOTIFY_PLAYERCHAT with the same text
//   time    CZ_REQUEST_TIME2    -> ZC_NOTIFY_TIME (answered on the network thread)
//   attack  CZ_REQUEST_ACT2     -> first ZC_NOTIFY_ACT from the bot, ZC_ATTACK_FAILURE_FOR_DISTANCE
//                                  or ZC_NOTIFY_PLAYERMOVE (walking to the target)
// The order of packets follows ro_client and tests/RoServer.Integration.Tests/TestClient.cs.
// Chaos (PRD §10 layer 7, gate G6): while Chaos.On, each action may drop the map connection without
// CZ_REQUEST_QUIT (disconnect), send @warp and drop it during the map change (warpkill), and every
// Chaos.TriggerStorm drops all bots at once (relog storm). A dropped bot logs in again; while the server
// still holds the old session the login is retried for up to 45 s.
// BgQueue (ro_bot --bg-queue NAME): after the warp the bot says each BgSetup command ("@jobchange 1;@baselevelup 79",
// ';'-separated; battleground_db JobRestrictions and MinLevel), applies alone (CZ_REQ_ENTRY_QUEUE_APPLY type 1,
// rathena clif_parse_bg_queue_apply_request), answers every ZC_NOTIFY_LOBBY_ADMISSION with yes
// (CZ_REPLY_LOBBY_ADMISSION 1, clif_parse_bg_queue_lobby_reply) and then only stands (revives when dead): it fills a
// queue so one real client can start a round.
using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using RoServer.Protocol;

namespace RoServer.Bot;

public sealed record BotOptions(
    string Host, int LoginPort, string Password, string? Warp, int ActionMs, double PendingTimeoutMs, bool Gm, int Seed,
    int CharPort = 0, int MapPort = 0, // 0: the port the server sends; else this one on Host (a server behind docker port mapping)
    string? BgQueue = null, string? BgSetup = null); // battleground queue filler (see PlayAsync)

public enum BotStage { Start, Login, Char, Make, Select, Map, Warp, InGame, Dropped, Failed }

/// <summary>The chaos switches shared by all bots (Program drives them).</summary>
public sealed class Chaos
{
    private volatile bool _on;
    private int _storm;
    public bool On { get => _on; set => _on = value; }
    /// <summary>Per action, the chance to drop the connection and the chance to drop it during an @warp.</summary>
    public double DisconnectChance { get; init; }
    public double WarpKillChance { get; init; }
    /// <summary>@warp targets for warpkill, used in turn.</summary>
    public string[] WarpMaps { get; init; } = ["prt_fild08", "prontera"];
    public int Storm => Volatile.Read(ref _storm);
    public void TriggerStorm() => Interlocked.Increment(ref _storm);
}

/// <summary>Thrown inside a bot to drop its connection on purpose.</summary>
public sealed class ChaosDrop(string kind) : Exception(kind)
{
    public string Kind { get; } = kind;
}

public sealed class Bot(int index, string user, BotOptions o, PacketLengths lengths, Latency stats, Chaos? chaos = null)
{
    private const byte ObjectTypeMob = 5; // clif_bl_type: BL_MOB -> 5
    private const byte VanishDied = 1;    // CLR_DEAD
    private const byte ActionContinuous = 7; // CZ_REQUEST_ACT2 action: attack repeatedly

    private readonly Random _rng = new(o.Seed + index);
    private readonly Lock _lock = new();
    private readonly Dictionary<uint, (int X, int Y)> _mobs = [];
    private readonly Dictionary<string, long> _pending = [];
    private Connection? _map;
    private uint _aid;
    private string _name = "";
    private string _mapName = "";
    private int _x, _y;
    private bool _dead;
    private uint _target;
    private int _chatNo;
    private TaskCompletionSource<bool>? _mapChanged;
    private string? _lastChat;

    private int _stormSeen;
    private int _warpTurn;

    public int Index => index;
    public BotStage Stage { get; private set; } = BotStage.Start;
    public string? Error { get; private set; }
    public int Drops { get; private set; }

    public async Task RunAsync(CancellationToken stop)
    {
        while (true)
        {
            try
            {
                if (Drops == 0) await EnterAsync(stop);
                else await ReenterAsync(stop);
                stats.Count(Drops == 0 ? "in_game" : "relogged");
                await PlayAsync(stop); // sets InGame once the bot is on its play map (after the @warp, if any)
                return;
            }
            catch (ChaosDrop d)
            {
                Drops++;
                Stage = BotStage.Dropped;
                stats.Count($"chaos_{d.Kind}");
                await CloseMapAsync();
                try { await Task.Delay(_rng.Next(0, 1000), stop); }
                catch (OperationCanceledException) { return; }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                Error = $"{Stage}: {e.GetType().Name}: {e.Message}";
                stats.Count($"failed_{Stage.ToString().ToLowerInvariant()}");
                Stage = BotStage.Failed;
                return;
            }
            finally
            {
                if (stop.IsCancellationRequested || Stage == BotStage.Failed) await CloseMapAsync();
            }
        }
    }

    private async Task CloseMapAsync()
    {
        if (_map is { } m)
        {
            _map = null;
            await m.DisposeAsync();
        }
    }

    /// <summary>A dropped bot logs in again; the server may still hold the old session for a while.</summary>
    private async Task ReenterAsync(CancellationToken stop)
    {
        var deadline = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                await CloseMapAsync();
                await EnterAsync(stop);
                return;
            }
            catch (Exception e) when (e is not OperationCanceledException || !stop.IsCancellationRequested)
            {
                if (deadline.Elapsed > TimeSpan.FromSeconds(45)) throw;
                stats.Count("relog_retries");
                await Task.Delay(1000, stop);
            }
        }
    }

    private static long Now => Stopwatch.GetTimestamp();
    private static double Ms(long since) => Stopwatch.GetElapsedTime(since).TotalMilliseconds;

    private async Task EnterAsync(CancellationToken stop)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        var started = Now;
        lock (_lock)
        {
            _mobs.Clear();
            _pending.Clear();
            _dead = false;
            _mapChanged = null;
        }

        Stage = BotStage.Login;
        AcAcceptLogin accept;
        await using (var login = new Connection(lengths))
        {
            await login.ConnectAsync(o.Host, o.LoginPort, ct);
            var sent = Now;
            await login.SendAsync(new CaLogin { Version = 20260219, Username = Latin1(user), Password = Latin1(o.Password), Clienttype = 0 }, ct);
            var answer = await login.NextAsync(ct) ?? throw new EndOfStreamException("login closed");
            var id = BinaryPrimitives.ReadUInt16LittleEndian(answer);
            if (id == AcRefuseLogin.PacketId) throw new InvalidOperationException($"login refused, code {AcRefuseLogin.Decode(answer).Error}");
            accept = AcAcceptLogin.Decode(answer);
            stats.Add("login", Ms(sent), always: true);
        }
        _aid = accept.Aid;

        Stage = BotStage.Char;
        HcNotifyZonesvr zone;
        await using (var ch = new Connection(lengths))
        {
            var server = accept.CharServers.FirstOrDefault() ?? throw new InvalidDataException("no char server listed");
            var charStart = Now;
            if (o.CharPort != 0) await ch.ConnectAsync(o.Host, o.CharPort, ct);
            else await ch.ConnectAsync(server.Ip, server.Port, ct);
            await ch.SendAsync(new ChEnter { Aid = accept.Aid, LoginId1 = accept.LoginId1, LoginId2 = accept.LoginId2, ClientType = 0, Sex = accept.Sex }, ct);
            var raw = await ch.ReadRawAsync(4, ct);
            if (BinaryPrimitives.ReadUInt32LittleEndian(raw) != accept.Aid) throw new InvalidDataException("char server sent another account id");
            var chars = await CharListAsync(ch, ct);
            stats.Add("enter_charlist", Ms(charStart), always: true); // connect + CH_ENTER -> the character list
            var mine = chars.OrderBy(c => c.CharNum).FirstOrDefault();
            if (mine is null)
            {
                Stage = BotStage.Make;
                await ch.SendAsync(new ChMakeChar
                {
                    CharName = Latin1(CharName()), Slot = 0, HairColor = (ushort)_rng.Next(0, 9), HairStyle = (ushort)_rng.Next(1, 20), Job = 0, Sex = accept.Sex,
                }, ct);
                while (true)
                {
                    var p = await ch.NextAsync(ct) ?? throw new EndOfStreamException("char closed during make");
                    var id = BinaryPrimitives.ReadUInt16LittleEndian(p);
                    if (id == HcRefuseMakechar.PacketId) throw new InvalidOperationException($"char make refused, code {HcRefuseMakechar.Decode(p).Error}");
                    if (id == HcAcceptMakechar.PacketId) { mine = HcAcceptMakechar.Decode(p).Character; break; }
                }
                stats.Count("chars_created");
            }
            _name = Encoding.Latin1.GetString(mine.Name);
            Stage = BotStage.Select;
            var selected = Now;
            await ch.SendAsync(new ChSelectChar { Slot = mine.CharNum }, ct);
            zone = HcNotifyZonesvr.Decode(await ch.ExpectAsync(HcNotifyZonesvr.PacketId, ct));
            stats.Add("enter_select", Ms(selected), always: true); // CH_SELECT_CHAR -> HC_NOTIFY_ZONESVR
        }

        Stage = BotStage.Map;
        _map = new Connection(lengths);
        if (o.MapPort != 0) await _map.ConnectAsync(o.Host, o.MapPort, ct);
        else await _map.ConnectAsync(zone.Ip, zone.Port, ct);
        var mapSent = Now;
        await _map.SendAsync(new CzEnter2 { Aid = accept.Aid, Gid = zone.Cid, AuthCode = accept.LoginId1, ClientTime = (uint)Environment.TickCount, Sex = accept.Sex }, ct);
        var enter = ZcAcceptEnter.Decode(await _map.ExpectAsync(ZcAcceptEnter.PacketId, ct, Handle));
        stats.Add("enter_map", Ms(mapSent), always: true); // CZ_ENTER2 -> ZC_ACCEPT_ENTER
        (_x, _y) = (enter.PosDir.X, enter.PosDir.Y);
        _mapName = Encoding.Latin1.GetString(zone.Mapname).Replace(".gat", "", StringComparison.Ordinal);
        await _map.ExpectAsync(ZcNpcackMapmove.PacketId, ct, Handle);
        var loadEnd = Now;
        await _map.SendAsync(new CzNotifyActorinit(), ct);
        await _map.ExpectAsync(ZcMappropertyR2.PacketId, ct, Handle);
        stats.Add("enter_loadend", Ms(loadEnd), always: true); // CZ_NOTIFY_ACTORINIT -> ZC_MAPPROPERTY_R2
        stats.Add("enter", Ms(started), always: true);
    }

    private string CharName() => $"{user}_c".Length <= 23 ? $"{user}_c" : user[..21] + "_c";

    /// <summary>ro_server answers CH_ENTER with HC_ACCEPT_ENTER; rathena 20260219 with HC_ACCEPT_ENTER2 and pages on request.</summary>
    private static async Task<List<CharacterInfo>> CharListAsync(Connection ch, CancellationToken ct)
    {
        var list = new List<CharacterInfo>();
        while (true)
        {
            var p = await ch.NextAsync(ct) ?? throw new EndOfStreamException("char closed before the list");
            var id = BinaryPrimitives.ReadUInt16LittleEndian(p);
            if (id == HcAcceptEnter.PacketId)
            {
                list.AddRange(HcAcceptEnter.Decode(p).Characters);
                return list;
            }
            if (id == HcAcceptEnter2.PacketId)
            {
                await ch.SendAsync(new ChCharlistReq(), ct);
                continue;
            }
            if (id == HcAckCharinfoPerPage.PacketId)
            {
                var page = HcAckCharinfoPerPage.Decode(p).Characters;
                if (page.Count == 0) return list;
                list.AddRange(page);
                await ch.SendAsync(new ChCharlistReq(), ct);
            }
        }
    }

    private async Task PlayAsync(CancellationToken stop)
    {
        var map = _map!;
        var reader = Task.Run(async () =>
        {
            while (await map.NextAsync(stop) is { } p) Handle(p);
            throw new EndOfStreamException("map server closed the connection");
        }, stop);

        if (o.Warp is not null && !string.Equals(o.Warp.Split(' ')[0], _mapName, StringComparison.OrdinalIgnoreCase))
        {
            Stage = BotStage.Warp;
            _mapChanged = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            for (var attempt = 1; ; attempt++)
            {
                await SayAsync($"@warp {o.Warp}", stop);
                var done = await Task.WhenAny(_mapChanged.Task, Task.Delay(TimeSpan.FromSeconds(5), stop), reader);
                if (done == _mapChanged.Task) break;
                if (reader.IsFaulted) await reader;
                stats.Count("warp_retries");
                if (attempt == 4) throw new TimeoutException($"@warp {o.Warp}: no map change; last chat: {_lastChat ?? "none"} (is the account a GM?)");
            }
        }
        // Only now: an InGame set before the @warp above was seen by the waits on InGame-or-Failed (BotTests, the ramp
        // in Program.cs) for the moment until Stage turned Warp, so they went on with a bot still warping (flaky, 2026-12-18)
        Stage = BotStage.InGame;

        if (o.BgQueue is { } bg)
        {
            foreach (var command in (o.BgSetup ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                await SayAsync(command, stop);
                await Task.Delay(500, stop);
            }
            await map.SendAsync(new CzReqEntryQueueApply { Type = 1, Name = Latin1(bg) }, stop);
            stats.Count("bg_applied");
            while (!stop.IsCancellationRequested)
            {
                if (reader.IsCompleted) await reader;
                if (_dead)
                {
                    _dead = false;
                    if (o.Gm) await SayAsync("@alive", stop);
                }
                await Task.Delay(500, stop);
            }
            return;
        }

        // Spread the bots over the action period so they do not all act on the same tick.
        await Task.Delay(_rng.Next(o.ActionMs), stop);
        var lastTime = 0L;
        _stormSeen = chaos?.Storm ?? 0;
        while (!stop.IsCancellationRequested)
        {
            if (reader.IsCompleted) await reader;
            if (chaos is { On: true } c)
            {
                if (c.Storm != _stormSeen) throw new ChaosDrop("storm");
                var r = _rng.NextDouble();
                if (r < c.DisconnectChance) throw new ChaosDrop("disconnect");
                if (r < c.DisconnectChance + c.WarpKillChance)
                {
                    await SayAsync($"@warp {c.WarpMaps[_warpTurn++ % c.WarpMaps.Length]}", stop);
                    await Task.Delay(_rng.Next(0, 400), stop); // somewhere in the map change
                    throw new ChaosDrop("warpkill");
                }
            }
            else _stormSeen = chaos?.Storm ?? 0;
            ExpirePending();
            if (Stopwatch.GetElapsedTime(lastTime).TotalSeconds >= 5)
            {
                lastTime = Now;
                await Request("time", new CzRequestTime2 { ClientTime = (uint)Environment.TickCount }, stop);
            }
            if (_dead)
            {
                _dead = false;
                if (o.Gm) await SayAsync("@alive", stop);
                else await map.SendAsync(new CzRestart { Type = 0 }, stop);
                stats.Count("revives");
            }
            else
            {
                var roll = _rng.NextDouble();
                if (roll < 0.35 && NearestMob() is { } mob) await AttackAsync(mob, stop);
                else if (roll < 0.85) await WalkAsync(stop);
                else await ChatAsync(stop);
            }
            await Task.Delay(o.ActionMs + _rng.Next(-o.ActionMs / 4, o.ActionMs / 4 + 1), stop);
        }
    }

    private uint? NearestMob()
    {
        lock (_lock)
        {
            uint? best = null;
            var bestD = int.MaxValue;
            foreach (var (gid, (x, y)) in _mobs)
            {
                var d = Math.Max(Math.Abs(x - _x), Math.Abs(y - _y));
                if (d < bestD && d <= 14) { best = gid; bestD = d; }
            }
            return best;
        }
    }

    private Task WalkAsync(CancellationToken ct)
    {
        int x, y;
        lock (_lock)
        {
            x = Math.Max(0, _x + _rng.Next(-7, 8));
            y = Math.Max(0, _y + _rng.Next(-7, 8));
        }
        return Request("move", new CzRequestMove2 { Dest = new Pos((ushort)x, (ushort)y, 0) }, ct);
    }

    private Task AttackAsync(uint target, CancellationToken ct)
    {
        _target = target;
        return Request("attack", new CzRequestAct2 { TargetGid = target, Action = ActionContinuous }, ct);
    }

    private Task ChatAsync(CancellationToken ct) => SayAsync($"bot {index} says {++_chatNo}", ct, timed: true);

    private Task SayAsync(string text, CancellationToken ct, bool timed = false)
    {
        var message = Latin1($"{_name} : {text}");
        if (!timed) return _map!.SendAsync(new CzRequestChat { Message = message }, ct);
        return Request("chat", new CzRequestChat { Message = message }, ct);
    }

    private async Task Request(string kind, IPacket packet, CancellationToken ct)
    {
        lock (_lock)
        {
            if (_pending.ContainsKey(kind)) return; // one outstanding request of a kind at a time
            _pending[kind] = Now;
        }
        stats.Count($"sent_{kind}");
        await _map!.SendAsync(packet, ct);
    }

    private void Answered(string kind)
    {
        long sent;
        lock (_lock)
        {
            if (!_pending.Remove(kind, out sent)) return;
        }
        stats.Add(kind, Ms(sent));
        stats.Count($"answered_{kind}");
    }

    private void ExpirePending()
    {
        lock (_lock)
        {
            foreach (var (kind, sent) in _pending.ToList())
                if (Ms(sent) > o.PendingTimeoutMs)
                {
                    _pending.Remove(kind);
                    stats.Count($"unanswered_{kind}");
                }
        }
    }

    /// <summary>Everything the map server sends: positions, monsters, deaths and the answers being timed.</summary>
    private void Handle(byte[] p)
    {
        var id = BinaryPrimitives.ReadUInt16LittleEndian(p);
        stats.Count("packets_in");
        switch (id)
        {
            case ZcNotifyPlayermove.PacketId:
            {
                var m = ZcNotifyPlayermove.Decode(p).MoveData;
                lock (_lock) (_x, _y) = (m.X1, m.Y1);
                Answered("move");
                Answered("attack"); // walking to the target is the first answer to an attack
                break;
            }
            case ZcStopmove.PacketId:
            {
                var s = ZcStopmove.Decode(p);
                lock (_lock)
                {
                    if (s.Aid == _aid) (_x, _y) = (s.X, s.Y);
                    else if (_mobs.ContainsKey(s.Aid)) _mobs[s.Aid] = (s.X, s.Y);
                }
                break;
            }
            case ZcNotifyPlayerchat.PacketId:
                _lastChat = Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(p).Message).TrimEnd('\0');
                Answered("chat");
                break;
            case ZcAckEntryQueueApply.PacketId:
                stats.Count($"bg_apply_result_{ZcAckEntryQueueApply.Decode(p).Result}");
                break;
            case ZcNotifyLobbyAdmission.PacketId when o.BgQueue is { } lobby && _map is { } lm:
                _ = lm.SendAsync(new CzReplyLobbyAdmission { Result = 1, Name = Latin1(lobby), LobbyName = Latin1(lobby) });
                stats.Count("bg_lobby_accepted");
                break;
            case ZcNotifyTime.PacketId:
                Answered("time");
                break;
            case ZcNotifyAct.PacketId:
                if (ZcNotifyAct.Decode(p).SrcId == (int)_aid) Answered("attack");
                break;
            case ZcAttackFailureForDistance.PacketId:
                Answered("attack");
                break;
            case ZcNotifyStandentry.PacketId:
            {
                var e = ZcNotifyStandentry.Decode(p);
                if (e.Objecttype == ObjectTypeMob) lock (_lock) _mobs[e.Aid] = (e.PosDir.X, e.PosDir.Y); // AID is the unit id; GID is the character id (0 for monsters), clif.cpp:1104-1105
                break;
            }
            case ZcNotifyNewentry.PacketId:
            {
                var e = ZcNotifyNewentry.Decode(p);
                if (e.Objecttype == ObjectTypeMob) lock (_lock) _mobs[e.Aid] = (e.PosDir.X, e.PosDir.Y);
                break;
            }
            case ZcNotifyMoveentry.PacketId:
            {
                var e = ZcNotifyMoveentry.Decode(p);
                if (e.Objecttype == ObjectTypeMob) lock (_lock) _mobs[e.Aid] = (e.MoveData.X1, e.MoveData.Y1);
                break;
            }
            case ZcNotifyVanish.PacketId:
            {
                var v = ZcNotifyVanish.Decode(p);
                if (v.Gid == _aid)
                {
                    if (v.Type == VanishDied) { _dead = true; stats.Count("deaths"); }
                    break;
                }
                lock (_lock) _mobs.Remove(v.Gid);
                if (v.Type == VanishDied && v.Gid == _target) stats.Count("kills");
                break;
            }
            case ZcNpcackMapmove.PacketId:
            {
                var m = ZcNpcackMapmove.Decode(p);
                lock (_lock)
                {
                    _mobs.Clear();
                    (_x, _y) = (m.X, m.Y);
                    _mapName = Encoding.Latin1.GetString(m.MapName).Replace(".gat", "", StringComparison.Ordinal);
                }
                if (Stage is BotStage.Warp or BotStage.InGame && _map is { } mc) _ = mc.SendAsync(new CzNotifyActorinit());
                stats.Count("map_changes");
                _mapChanged?.TrySetResult(true);
                break;
            }
        }
    }

    private static byte[] Latin1(string s) => Encoding.Latin1.GetBytes(s);
}
