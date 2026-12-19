// Duels (@duel, @invite, @accept, @reject, @leave): players in the same duel may only fight each other.
// Ported from rathena src/map/duel.cpp:1-311 (duel_list, duel_savetime, duel_checktime, duel_check_player_limit,
// duel_showinfo, duel_set, duel_create, duel_invite, duel_leave, duel_accept, duel_reject), src/map/clif.cpp:604-619
// (clif_send DUEL / DUEL_WOS), src/map/atcommand.cpp:9214-9371 (ACMD_FUNC invite / duel / leave / accept / reject)
// (commit 1c33058), GPL-3.0.
// A duel is global (its members may be on several maps); the table is guarded by a lock and a player's
// duel_group / duel_invite (PvpState) are changed under it. Messages to other players go straight to their client
// (Player.Send's HeldPackets belongs to the player's own map actor), and Get hands out a copy (Wave 0 P0-6 / P0-7).
// Left out: duel_set's skill unit moves (skill_clear_unitgroup / skill_unit_move / skill_cleartimerskill).
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Battle;

/// <summary>struct duel, as it was when read (Duels.Get).</summary>
public sealed record Duel(int MembersCount, int InvitesCount, int MaxPlayersLimit);

public sealed class Duels(GameWorld world)
{
    /// <summary>color_table[COLOR_LIGHT_GREEN] (0xB5FFB5 as BGR).</summary>

    private readonly object _lock = new();
    private readonly Dictionary<int, DuelData> _list = new();

    /// <summary>struct duel; changed only under _lock.</summary>
    private sealed class DuelData
    {
        public int MembersCount, InvitesCount, MaxPlayersLimit;
        public Duel Snapshot() => new(MembersCount, InvitesCount, MaxPlayersLimit);
    }
    private int _lastId;

    /// <summary>duel_exist.</summary>
    public bool Exists(int did) { lock (_lock) return _list.ContainsKey(did); }

    public Duel? Get(int did) { lock (_lock) return _list.GetValueOrDefault(did)?.Snapshot(); }

    /// <summary>duel_counttotal.</summary>
    public int CountTotal() { lock (_lock) return _list.Count; }

    /// <summary>duel_countactives: duels where someone accepted.</summary>
    public int CountActives() { lock (_lock) return _list.Values.Count(d => d.MembersCount > 1); }

    private string Msg(int id) => world.Data.Msg(id);

    private static void Color(Player sd, string text) =>
        sd.Send(new ZcNpcChat { Gid = (uint)sd.Id, Color = ColorLightGreen, Message = System.Text.Encoding.Latin1.GetBytes(text) }); // clif_messagecolor SELF

    /// <summary>clif_disp_message(sd, ..., DUEL_WOS): ZC_GUILD_CHAT to the other members of sd's duel.</summary>
    private void SendDuelWos(Player sd, string text)
    {
        var did = PvpState.Of(sd).DuelGroup;
        if (did == 0) return; // Invalid usage.
        var packet = new ZcGuildChat { Message = System.Text.Encoding.Latin1.GetBytes(text) };
        foreach (var p in world.Online)
            if (p != sd && PvpState.Of(p).DuelGroup == did) p.Client.Send(packet); // another member may be on another map
    }

    /// <summary>The day minute of local time (tm_mday*24*60 + tm_hour*60 + tm_min).</summary>
    private DateTime LocalNow() => world.WallClock.LocalNow();

    private int DayMinute() { var t = LocalNow(); return t.Day * 24 * 60 + t.Hour * 60 + t.Minute; }

    /// <summary>PC_LAST_DUEL_TIME (a permanent character variable); kept with the player here.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, StrongBox> LastDuel = new();
    private sealed class StrongBox { public long Value; }

    /// <summary>pc_readglobalreg / pc_setglobalreg PC_LAST_DUEL_TIME: a hook to the character's variables.</summary>
    public Func<Player, long>? ReadLastDuelTime { get; set; }
    public Action<Player, long>? WriteLastDuelTime { get; set; }

    /// <summary>duel_savetime.</summary>
    public void SaveTime(Player sd)
    {
        var v = DayMinute();
        if (WriteLastDuelTime is { } w) w(sd, v);
        else LastDuel.GetValue(sd, _ => new StrongBox()).Value = v;
    }

    /// <summary>duel_checktime: false while duel_time_interval minutes have not passed since the last duel.</summary>
    public bool CheckTime(Player sd)
    {
        var last = ReadLastDuelTime?.Invoke(sd) ?? (LastDuel.TryGetValue(sd, out var b) ? b.Value : 0);
        long diff = DayMinute() - last;
        return !(diff >= 0 && diff < world.Data.Battle.Get("duel_time_interval", 60));
    }

    /// <summary>duel_check_player_limit.</summary>
    public static bool CheckPlayerLimit(Duel d) => !(d.MaxPlayersLimit > 0 && d.MembersCount >= d.MaxPlayersLimit);

    /// <summary>duel_showinfo: the duel's numbers and its members in light green.</summary>
    public void ShowInfo(int did, Player sd)
    {
        Duel d;
        int total;
        lock (_lock)
        {
            if (!_list.TryGetValue(did, out var data)) return;
            d = data.Snapshot(); // the numbers as they are now, read under the lock
            total = _list.Count;
        }
        var output = d.MaxPlayersLimit > 0
            ? world.Data.Messages.Format(370, did, total, d.MembersCount, d.MembersCount + d.InvitesCount, d.MaxPlayersLimit) // " -- Duels: %d/%d, Members: %d/%d, Max players: %d --"
            : world.Data.Messages.Format(371, did, total, d.MembersCount, d.MembersCount + d.InvitesCount); // " -- Duels: %d/%d, Members: %d/%d --"
        Color(sd, output);
        var n = 0;
        foreach (var p in world.Online.OrderBy(p => p.AccountId))
            if (PvpState.Of(p).DuelGroup == PvpState.Of(sd).DuelGroup)
                Color(sd, $"      {++n}. {p.Character.Name}");
    }

    /// <summary>duel_set: sd moves to the duel's plane.</summary>
    private static void Set(int did, Player sd) => PvpState.Of(sd).DuelGroup = did;

    /// <summary>duel_create: a new duel with sd in it; returns its id.</summary>
    public int Create(Player sd, int maxPlayers)
    {
        int id;
        lock (_lock)
        {
            id = ++_lastId;
            _list[id] = new DuelData { MembersCount = 1, InvitesCount = 0, MaxPlayersLimit = maxPlayers };
            Set(id, sd);
        }
        Color(sd, Msg(372)); // " -- Duel has been created (@invite/@leave) --"
        Pvp.SendProperty(sd, sd.Map, Pvp.PropertyFreePvpZone);
        return id;
    }

    /// <summary>duel_invite: target is invited to sd's duel.</summary>
    public bool Invite(int did, Player sd, Player target)
    {
        lock (_lock)
        {
            if (!_list.TryGetValue(did, out var d)) return false;
            PvpState.Of(target).DuelInvite = did;
            d.InvitesCount++;
        }
        SendDuelWos(sd, world.Data.Messages.Format(373, sd.Character.Name, target.Character.Name)); // " -- Player %s invites %s to duel --"
        // "Blue -- Player %s invites you to PVP duel (@accept/@reject) --": clif_broadcast BC_BLUE to target
        target.Client.Send(new ZcBroadcast { Message = [.. "blue"u8, .. System.Text.Encoding.Latin1.GetBytes(world.Data.Messages.Format(374, sd.Character.Name))] });
        return true;
    }

    /// <summary>duel_leave: sd leaves; the last member's leaving ends the duel and its invites.</summary>
    public bool Leave(int did, Player sd)
    {
        lock (_lock)
        {
            if (!_list.TryGetValue(did, out var d)) return false;
            d.MembersCount--;
            if (d.MembersCount == 0)
            {
                foreach (var p in world.Online) // duel_leave_sub
                    if (PvpState.Of(p).DuelInvite == did) PvpState.Of(p).DuelInvite = 0;
                _list.Remove(did);
            }
        }
        // duel_set(0) comes first, so clif_send(DUEL_WOS) finds no duel and the message goes nowhere (as in rathena)
        Set(0, sd);
        SaveTime(sd);
        SendDuelWos(sd, world.Data.Messages.Format(375, sd.Character.Name)); // " <- Player %s has left duel --"
        Pvp.SendProperty(sd, sd.Map, Pvp.PropertyNothing);
        return true;
    }

    /// <summary>duel_accept.</summary>
    public bool Accept(int did, Player sd)
    {
        lock (_lock)
        {
            if (!_list.TryGetValue(did, out var d)) return false;
            d.MembersCount++;
            d.InvitesCount--;
            Set(PvpState.Of(sd).DuelInvite, sd);
            PvpState.Of(sd).DuelInvite = 0;
        }
        SendDuelWos(sd, world.Data.Messages.Format(376, sd.Character.Name)); // " -> Player %s has accepted duel --"
        Pvp.SendProperty(sd, sd.Map, Pvp.PropertyFreePvpZone);
        return true;
    }

    /// <summary>duel_reject.</summary>
    public bool Reject(int did, Player sd)
    {
        lock (_lock)
        {
            if (!_list.TryGetValue(did, out var d)) return false;
            d.InvitesCount--;
            PvpState.Of(sd).DuelInvite = 0;
        }
        SendDuelWos(sd, world.Data.Messages.Format(377, sd.Character.Name)); // " -- Player %s has rejected duel --"
        return true;
    }

    /// <summary>unit_free: a leaving player rejects the invite (the duel itself ended in unit_remove_map).</summary>
    public void Quit(Player sd)
    {
        var st = PvpState.Of(sd);
        if (st.DuelGroup > 0) Leave(st.DuelGroup, sd);
        if (st.DuelInvite > 0) Reject(st.DuelInvite, sd);
    }

    // ------------------------------------------------------------------ the GM commands

    /// <summary>ACMD_FUNC(duel): the reply lines (clif_displaymessage); message is the text after the command.</summary>
    public (bool Ok, List<string> Lines) CommandDuel(Player sd, string message, string command)
    {
        var st = PvpState.Of(sd);
        if (st.DuelGroup > 0) { ShowInfo(st.DuelGroup, sd); return (true, []); }
        if (st.DuelInvite > 0) return (true, [Msg(355)]); // "Duel: @duel without @reject."
        if (!CheckTime(sd)) return (true, [world.Data.Messages.Format(356, world.Data.Battle.Get("duel_time_interval", 60))]);
        if (message.Length > 0)
        {
            if (TryScanUInt(message, out var maxpl))
            {
                if (maxpl < 2 || maxpl > 65535) return (true, [Msg(357)]); // "Duel: Invalid value."
                Create(sd, (int)maxpl);
                return (true, []);
            }
            var name = PlayerName(message);
            if (name.Length == 0) return (false, [world.Data.Messages.Format(435, command)]); // return -1
            if (world.OnlineByName(name) is not { } target) return (true, [Msg(352)]); // "Duel: Player not found."
            var newDuel = Create(sd, 2);
            var ts = PvpState.Of(target);
            if (ts.DuelGroup > 0 || ts.DuelInvite > 0) return (true, [Msg(353)]); // "Duel: Player already in duel."
            Invite(newDuel, sd, target);
            return (true, [Msg(354)]); // "Duel: Invitation has been sent."
        }
        Create(sd, 0);
        return (true, []);
    }

    /// <summary>ACMD_FUNC(invite).</summary>
    public (bool Ok, List<string> Lines) CommandInvite(Player sd, string message, string command)
    {
        var did = PvpState.Of(sd).DuelGroup;
        var name = PlayerName(message);
        if (name.Length == 0) return (false, [world.Data.Messages.Format(435, command)]); // Please enter a player name
        if (did == 0 || !Exists(did)) return (true, [Msg(350)]); // "Duel: @invite without @duel."
        if (Get(did) is not { } d || !CheckPlayerLimit(d)) return (true, [Msg(351)]); // "Duel: Limit of players is reached."
        if (world.OnlineByName(name) is not { } target) return (true, [Msg(352)]);
        var ts = PvpState.Of(target);
        if (ts.DuelGroup > 0 || ts.DuelInvite > 0) return (true, [Msg(353)]);
        if (world.Data.Battle.Get("duel_only_on_same_map", 0) != 0 && target.Map != sd.Map)
            return (true, [world.Data.Messages.Format(364, name)]); // You can't invite %s because he/she isn't on the same map.
        Invite(did, sd, target);
        return (true, [Msg(354)]);
    }

    /// <summary>ACMD_FUNC(leave).</summary>
    public List<string> CommandLeave(Player sd)
    {
        var did = PvpState.Of(sd).DuelGroup;
        if (did <= 0) return [Msg(358)]; // "Duel: @leave without @duel."
        Leave(did, sd);
        return [Msg(359)]; // "Duel: You left the duel."
    }

    /// <summary>ACMD_FUNC(accept).</summary>
    public List<string> CommandAccept(Player sd)
    {
        if (!CheckTime(sd)) return [world.Data.Messages.Format(356, world.Data.Battle.Get("duel_time_interval", 60))];
        var inv = PvpState.Of(sd).DuelInvite;
        if (inv <= 0 || !Exists(inv)) return [Msg(360)]; // "Duel: @accept without invititation."
        if (Get(inv) is not { } d || !CheckPlayerLimit(d)) return [Msg(351)];
        Accept(inv, sd);
        return [Msg(361)]; // "Duel: Invitation has been accepted."
    }

    /// <summary>ACMD_FUNC(reject).</summary>
    public List<string> CommandReject(Player sd)
    {
        var inv = PvpState.Of(sd).DuelInvite;
        if (inv <= 0) return [Msg(362)]; // "Duel: @reject without invititation."
        Reject(inv, sd);
        return [Msg(363)]; // "Duel: Invitation has been rejected."
    }

    /// <summary>sscanf(message, "%11u"): leading digits (after spaces), at most 11 characters.</summary>
    private static bool TryScanUInt(string s, out uint v)
    {
        v = 0;
        s = s.TrimStart();
        var i = 0;
        if (i < s.Length && s[i] == '+') i++;
        var start = i;
        ulong n = 0;
        while (i < s.Length && i - start < 11 && char.IsAsciiDigit(s[i])) n = n * 10 + (ulong)(s[i++] - '0');
        if (i == start) return false;
        v = (uint)n;
        return true;
    }

    /// <summary>sscanf(message, "%23[^\n]").</summary>
    private static string PlayerName(string message)
    {
        var nl = message.IndexOf('\n');
        if (nl >= 0) message = message[..nl];
        return message.Length > 23 ? message[..23] : message;
    }
}
