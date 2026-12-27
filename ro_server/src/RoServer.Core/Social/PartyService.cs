// Parties: the map server's party.cpp and the char server's int_party.cpp in one
// world-level service. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/party.cpp: party_fill_member 43-54, party_create 144-165,
//     party_created 167-194, party_sd_check 85-104, party_recv_info 268-381,
//     party_invite 383-472, party_reply_invite 571-617, party_member_joined 623-640,
//     party_member_added 642-697, party_removemember 699-732, party_leave 759-797,
//     party_member_withdraw 800-849, party_broken 852-875, party_optionchanged 920-938,
//     party_changeleader 940-1007, party_recv_movemap 1013-1039, party_send_movemap
//     1041-1073, party_send_levelup 1075-1078, party_send_logout 1080-1099,
//     party_send_message 1101-1120, party_send_xy_timer 1185-1211,
//     party_send_dot_remove 1365-1371;
//   src/char/int_party.cpp: int_party_check_lv 44-67, int_party_calc_state 69-115,
//     party_check_exp_share 340-343, party_check_empty 345-360, mapif_parse_CreateParty
//     505-558, mapif_parse_PartyAddMember 574-609, mapif_parse_PartyChangeOption 612-631,
//     mapif_parse_PartyLeave 634-684, mapif_parse_PartyChangeMap 686-741,
//     mapif_parse_PartyLeaderChange 761-778;
//   src/map/clif.cpp: clif_party_created 7793, clif_party_member_info 7813-7848,
//     clif_party_info 7854-7904, clif_partyinvitationstate 7913-7921, clif_party_invite
//     7928-7942, clif_party_invite_reply 7959-7973, clif_party_option 7988-8017,
//     clif_party_withdraw 8026-8034, clif_party_message 8040-8060, clif_party_xy 8066-8075,
//     clif_party_xy_single 8080-8089, clif_party_hp 8094-8114, clif_party_job_and_level
//     8132-8143, clif_party_xy_remove 10154-10165, clif_update_hp 3538-3545,
//     clif_updatestatus SP_BASELEVEL 3895-3906, clif_parse_CreateParty2 13821-13841,
//     clif_parse_PartyChangeOption 13937-13963, clif_parse_PartyMessage 13969-13977,
//     clif_parse_PartyTick 17771-17777, clif_party_leaderchanged 20595-20604,
//     clif_send PARTY* targets 554-602.
//
// The char server's replies (mapif_*) come back at once instead of over the inter
// connection, but in the same order rathena processes them. Database writes go
// through SocialHub.Write in order (inter_party_tosql).
//
// Instances (party_data::instance_id): instance_reqinfo after party_recv_info and
// party_member_added, instance_block_invite / _leave / _expulsion / _leaderchange,
// instance_destroy in party_broken and pc_setpos_savepoint when a member leaves while on
// the party's instance map. The instance id is looked up outside this service's lock
// (InstanceManager asks the owners under its own lock, see Instances/InstanceOwners.cs).
// Script commands (src/map/script.cpp party_create 23496-23533, party_addmember 23541-23578,
// party_delmember 23591-23605, party_changeleader 23617-23651, party_changeoption
// 23659-23668, party_destroy 23675-23701) go through ScriptAddMember / ScriptRemove /
// ScriptChangeLeader / SetOption / Destroy (party_removemember2 734-757, party_setoption
// 890-918, party_changeleader with a party 940-1007).
//
// Since local batch 31: MF_PARTYLOCK where party.cpp reads it (party_invite 401-404, party_removemember 701-704,
// party_leave 761-769, party_changeleader 953-956) and clif_parse_CreateParty2 (clif.cpp:13826-13829);
// party_trade_bound_cancel (party.cpp:205-210; called in party_removemember 728 with the leader, party_removemember2
// 740, party_leave 793 and party_member_withdraw 827) and the BOUND_PARTY removal of party_member_withdraw (828-831);
// party_invite's order (leader, partylock, instance, ...) and its invite_request_check / session checks (448-457).
//
// Left out: party booking, family exp share (char_family /
// party_check_family_share), party spy
// (@partyspy), party skill checks (party_skill_check), achievements, chat logs,
// party_hp_mode 1, clif_party_dead and clif_party_show_picker.
using System.Text;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Social;

/// <summary>e_party_invite_reply (clif.hpp).</summary>
public enum PartyReply { JoinOtherParty = 0, Rejected = 1, Accepted = 2, Full = 3, Dual = 4, JoinMsgRefuse = 5, Offline = 7, MemorialDungeon = 10 }

/// <summary>e_party_member_withdraw (clif.hpp).</summary>
public enum PartyWithdraw : byte { Leave = 0, Expel = 1, CantLeave = 2, CantExpel = 3 }

/// <summary>A read-only copy for the Game API and the reward code.</summary>
public sealed record PartyView(int Id, string Name, int Exp, int Item, IReadOnlyList<PartyMemberView> Members)
{
    public IEnumerable<Player> OnlinePlayers => Members.Where(m => m.Player is not null).Select(m => m.Player!);
}

public sealed record PartyMemberView(int AccountId, int CharId, string Name, int Class, int Lv, string Map, bool Leader, bool Online, Player? Player);

public sealed class PartyService
{
    /// <summary>inter_athena.conf party_share_level (char server, not a battle setting).</summary>
    public int ShareLevel => World.Data.Char.PartyShareLevel;
    /// <summary>MSI_PARTY_MASTER_CHANGE_SAME_MAP for PACKETVER outside 20130807..20130814 (clif.hpp:628).</summary>
    public const ushort MsiPartyMasterChangeSameMap = 2094;

    private readonly object _gate = new();
    private readonly Dictionary<int, Party> _parties = new();
    private readonly SocialHub _hub;

    internal PartyService(SocialHub hub) => _hub = hub;

    private GameWorld World => _hub.World;
    private int Config(string name, int def) => World.Data.Battle.Get(name, def);

    // ------------------------------------------------------------------ lookups

    public PartyView? Get(int partyId)
    {
        lock (_gate) return _parties.TryGetValue(partyId, out var p) ? View(p) : null;
    }

    /// <summary>The party a player is in (status.party_id), when it is loaded.</summary>
    public PartyView? Of(Player p) => Pid(p) is > 0 and var id ? Get(id) : null;

    private static int Pid(Player p) => p.Character.PartyId ?? 0;

    /// <summary>party_search(...)->party.name for the name display; null without a party.</summary>
    public string? NameOf(Player p)
    {
        var id = Pid(p);
        if (id <= 0) return null;
        lock (_gate) return _parties.TryGetValue(id, out var party) ? party.Name : null;
    }

    /// <summary>party_searchname: the id of a loaded party with this name (case does not count), 0 when none.</summary>
    public int FindByName(string name)
    {
        // party_searchname (party.cpp:130-142): strncmpi(p->party.name, str, NAME_LENGTH), so case does not count
        // (local batch 26; before it the names had to match exactly)
        // (party names are at most 23 bytes, so the NAME_LENGTH limit never cuts one)
        lock (_gate) return _parties.Values.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.Id ?? 0;
    }

    /// <summary>party_data::instance_id. Never call this while holding _gate (lock order: instances, then parties).</summary>
    private int InstanceOf(int partyId)
    {
        if (partyId <= 0) return 0;
        return World.Instances.Live.FirstOrDefault(r => r.Mode == RoServer.GameApi.InstanceMode.Party && r.OwnerId == partyId && !r.Destroyed)
            ?.InstanceId ?? 0;
    }

    private bool InstanceBlocks(int partyId, string option) => Config(option, 1) != 0 && InstanceOf(partyId) > 0;

    /// <summary>map_getmapflag(sd.m, MF_PARTYLOCK): the player stands on a partylock map.</summary>
    private bool PartyLocked(Player sd) => World.MapFlags.On(sd.Map?.Name, MapFlags.PartyLock);

    /// <summary>e_bound_type BOUND_PARTY (mmo.hpp).</summary>
    internal const int BoundParty = 3;

    /// <summary>Runs job on the player's map actor: at once when the caller already is on it, otherwise posted there.</summary>
    private static void OnPlayerActor(Player sd, Action<MapInstance> job)
    {
        if (sd.Map is { } here && here.Actor.IsCurrent) job(here);
        else PostMap(sd, job);
    }

    /// <summary>
    /// party_trade_bound_cancel (party.cpp:205-210, BOUND_ITEMS): trade_tradecancel when the player has put a BOUND_PARTY
    /// item in the trade (Items/TradeState.BoundTrading). On the player's map actor. Since local batch 31.
    /// </summary>
    private static void TradeBoundCancel(Player sd) => OnPlayerActor(sd, map =>
    {
        if ((Items.TradeState.Of(sd).BoundTrading & (1 << BoundParty)) != 0) Items.Trade.Cancel(map, sd);
    });

    /// <summary>
    /// pc_bound_chk(sd, BOUND_PARTY) + pc_delitem(sd, idx, amount, 0, 1, LOG_TYPE_BOUND_REMOVAL) for each stack, in inventory
    /// order (party.cpp:828-831; pc.cpp:6772-6782). Call on the player's map actor.
    /// </summary>
    internal static void RemoveBoundItems(Player sd, GameData data)
    {
        foreach (var it in sd.Inventory.Where(i => i.NameId > 0 && i.Amount > 0 && i.Bound == BoundParty).OrderBy(i => i.Index).ToList())
            Items.InventoryOps.Delete(sd, data, it.Index, it.Amount, reason: 1);
    }

    /// <summary>instance_reqinfo for a member who just joined (posted: it runs on the member's map without this lock).</summary>
    private void PostReqInfo(Player sd, int partyId) => PostMap(sd, _ =>
    {
        if (sd.Character.PartyId == partyId && InstanceOf(partyId) is var id and > 0) World.Instances.ReqInfo(sd, id);
    });

    /// <summary>party_broken: instance_destroy of the party's instance (on the instance manager's queue).</summary>
    private void PostInstanceDestroy(int partyId)
    {
        var instances = World.Instances;
        instances.Actor.Post(() =>
        {
            if (InstanceOf(partyId) is var id and > 0) instances.Destroy(id);
        });
    }

    private static PartyView View(Party p) => new(p.Id, p.Name, p.Exp, p.Item,
        p.Current.Select(m => new PartyMemberView(m.AccountId, m.CharId, m.Name, m.Class, m.Lv, m.Map, m.Leader, m.Online, m.Sd)).ToList());

    // ------------------------------------------------------------------ packets

    private static byte[] Bytes(string s) => Encoding.Latin1.GetBytes(s);
    private static byte[] MapExt(string map) => Bytes(map + ".gat"); // mapindex_getmapname_ext
    private static void Send(Player p, IPacket packet) => p.Client.Send(packet);
    private static MapInstance? MapOf(Player p) => p.Map ?? p.PendingMap;

    /// <summary>clif_send PARTY / PARTY_WOS / PARTY_SAMEMAP(_WOS) / PARTY_AREA(_WOS) from src.</summary>
    private static void SendParty(Party party, Player src, IPacket packet, bool sameMap = false, bool area = false, bool withoutSelf = false)
    {
        var srcMap = MapOf(src);
        foreach (var m in party.Current)
        {
            if (m.Sd is not { } sd) continue;
            if (withoutSelf && sd.Id == src.Id) continue;
            if ((sameMap || area) && MapOf(sd) != srcMap) continue;
            if (area && !MapInstance.InArea(sd.X, sd.Y, src.X, src.Y)) continue;
            Send(sd, packet);
        }
    }

    private static ZcAckMakeGroup Created(int result) => new() { Result = (byte)result };

    /// <summary>clif_party_member_info to PARTY.</summary>
    private static void MemberInfo(Party party, Player sd)
    {
        var id = party.IndexOf(sd.AccountId, sd.CharId);
        if (id < 0) return;
        var m = party.Members[id]!;
        SendParty(party, sd, new ZcAddMemberToGroup
        {
            Aid = (uint)sd.AccountId, Gid = (uint)sd.CharId, Leader = m.Leader ? 0u : 1u,
            Class = (short)sd.Character.Class, BaseLevel = (short)sd.Character.BaseLevel,
            X = (short)sd.X, Y = (short)sd.Y, Offline = (byte)(m.Online ? 0 : 1),
            PartyName = Bytes(party.Name), PlayerName = Bytes(sd.Character.Name),
            MapName = MapExt(MapOf(sd)?.ClientName ?? sd.Character.LastMap),
            SharePickup = (byte)((party.Item & 1) != 0 ? 1 : 0), ShareLoot = (byte)((party.Item & 2) != 0 ? 1 : 0),
        });
    }

    private static ZcGroupList InfoPacket(Party party) => new()
    {
        PartyName = Bytes(party.Name),
        Members = party.Current.Select(m => new ZcGroupListSub
        {
            Aid = (uint)m.AccountId, Gid = (uint)m.CharId, PlayerName = Bytes(m.Name), MapName = MapExt(m.Map),
            Leader = (byte)(m.Leader ? 0 : 1), Offline = (byte)(m.Online ? 0 : 1), Class = (short)m.Class, BaseLevel = (short)m.Lv,
        }).ToList(),
    };

    /// <summary>clif_party_info: to one player, or (sd null) to everyone online in the party.</summary>
    private static void Info(Party party, Player? sd = null)
    {
        if (sd is not null) { Send(sd, InfoPacket(party)); return; }
        if (party.AvailableSd is not { } any) return; // nobody online to notify
        SendParty(party, any, InfoPacket(party));
    }

    /// <summary>clif_party_option: flag 0 to the party, otherwise to sd (flag &amp; 1: "cannot change exp share").</summary>
    private static void Option(Party party, Player? sd, int flag)
    {
        if (sd is null && flag == 0) sd = party.AvailableSd;
        if (sd is null) return;
        var packet = new ZcReqGroupinfoChangeV2
        {
            ExpOption = (flag & 0x01) != 0 ? 2u : (uint)party.Exp,
            ItemPickup = (byte)((party.Item & 1) != 0 ? 1 : 0),
            ItemShare = (byte)((party.Item & 2) != 0 ? 1 : 0),
        };
        if (flag == 0) SendParty(party, sd, packet);
        else Send(sd, packet);
    }

    private static void InviteReply(Player sd, string nick, PartyReply reply) =>
        Send(sd, new ZcPartyJoinReqAck { CharacterName = Bytes(nick), Result = (int)reply });

    private static void Withdraw(Player sd, int accountId, string name, PartyWithdraw result, bool toParty, Party? party)
    {
        var packet = new ZcDeleteMemberFromGroup { Aid = (uint)accountId, CharacterName = Bytes(name), Result = (byte)result };
        if (toParty && party is not null) SendParty(party, sd, packet);
        else Send(sd, packet);
    }

    private static ZcNotifyPositionToGroupm Xy(Player sd) => new() { Aid = (uint)sd.AccountId, X = (short)sd.X, Y = (short)sd.Y };

    private static ZcNotifyHpToGroupm Hp(Player sd) => new() { Aid = (uint)sd.AccountId, Hp = sd.Character.Hp, Maxhp = sd.Character.MaxHp };

    /// <summary>clif_displaymessage: a line in the chat window (ZC_NOTIFY_PLAYERCHAT).</summary>
    internal static void Display(Player sd, string text) => Send(sd, new ZcNotifyPlayerchat { Message = Bytes(text) });

    /// <summary>
    /// clif_name for a player (ZC_ACK_REQNAMEALL2): the guild part from GuildPackets.Name, the party name when
    /// the player is in a guild or display_party_name is on (clif.cpp:9958-9962).
    /// </summary>
    public ZcAckReqnameall2 NamePacket(Player t)
    {
        var party = NameOf(t);
        var packet = World.Guilds.Read(() => GuildPackets.Name(t, party ?? ""));
        if (party is not null && packet.PartyName.Length == 0 && Config("display_party_name", 0) != 0)
            packet.PartyName = Bytes(party.Length > 23 ? party[..23] : party);
        return packet;
    }

    /// <summary>clif_name_area: everyone around (the player included) sees the new party name. Posted to the player's map.</summary>
    private void NameArea(Player sd) => PostMap(sd, map =>
    {
        if (sd.Map != map) return;
        map.SendArea(sd.X, sd.Y, NamePacket(sd));
    });

    private static void PostMap(Player p, Action<MapInstance> job)
    {
        var map = MapOf(p);
        map?.Actor.Post(() => { if (MapOf(p) == map) job(map); });
    }

    // ------------------------------------------------------------------ char server state (int_party.cpp)

    /// <summary>int_party_calc_state without the family check: level range of the online members.</summary>
    private static void CalcState(Party p)
    {
        p.MinLv = int.MaxValue;
        p.MaxLv = 0;
        foreach (var m in p.Current)
        {
            if (m.Lv == 0 || !m.Online) continue;
            if (m.Lv < p.MinLv) p.MinLv = m.Lv;
            if (p.MaxLv < m.Lv) p.MaxLv = m.Lv;
        }
    }

    /// <summary>party_check_exp_share (family share left out).</summary>
    private bool CheckExpShare(Party p) => p.Count < 2 || p.MaxLv - p.MinLv <= ShareLevel;

    /// <summary>int_party_check_lv: recompute the range; turn even share off when it is broken.</summary>
    private bool CheckLv(Party p)
    {
        CalcState(p);
        if (p.Exp != 0 && !CheckExpShare(p))
        {
            p.Exp = 0;
            OptionChanged(p, null, 0); // mapif_party_optionchanged(0, &p->party, 0, 0)
            var (id, exp, item) = (p.Id, p.Exp, p.Item);
            _hub.Write(s => s.SavePartyOptionsAsync(id, exp, item)); // rathena leaves it to the next PS_BASIC save
            return false;
        }
        return true;
    }

    /// <summary>party_optionchanged (map server side of mapif_party_optionchanged).</summary>
    private static void OptionChanged(Party p, Player? sd, int flag) => Option(p, sd, flag);

    // ------------------------------------------------------------------ create

    /// <summary>clif_parse_CreateParty2 (basic skill check) + party_create.</summary>
    public Task CreateFromClientAsync(Player sd, string name, int item, int item2)
    {
        if (PartyLocked(sd)) // Party locked (clif.cpp:13826-13829, since local batch 31)
        {
            Display(sd, World.Data.Msg(227)); // Party modification is disabled on this map.
            return Task.CompletedTask;
        }
        // battle_config.basic_skill_check: NV_BASIC 7 (or SU_BASIC_SKILL) needed; clif_skill_fail(sd, 1, USESKILL_FAIL_LEVEL, 4)
        if (Config("basic_skill_check", 1) != 0 && sd.Skills.GetValueOrDefault(NvBasic) < 7 && sd.Skills.GetValueOrDefault(SuBasicSkill) < 1)
        {
            Send(sd, new ZcAckTouseskill { SkillId = 1, Btype = 4, ItemId = 0, Flag = 0, Cause = 0 });
            return Task.CompletedTask;
        }
        return CreateAsync(sd, name, item, item2);
    }

    /// <summary>
    /// party_create, then the char server (mapif_parse_CreateParty) and its answers (party_recv_info,
    /// party_created). Returns the new party id, 0 when nothing was created.
    /// </summary>
    public async Task<int> CreateAsync(Player sd, string name, int item, int item2)
    {
        var tname = TrimName(name);
        if (tname.Length == 0) return 0; // empty name
        PartyMember leader;
        lock (_gate)
        {
            var st = SocialState.Of(sd);
            if (sd.Character.PartyId > 0 || st.PartyJoining || st.PartyCreating)
            {
                Send(sd, Created(2)); // already associated with a party
                return 0;
            }
            st.PartyCreating = true;
            leader = FillMember(sd, leader: true);
        }

        // mapif_parse_CreateParty: search_partyname, then PS_CREATE | PS_ADDMEMBER (the name is used untrimmed).
        int? id = null;
        try
        {
            bool taken;
            lock (_gate) taken = _parties.Values.Any(p => p.Name == name);
            if (!taken && !await _hub.Store.PartyNameExistsAsync(name))
                id = await _hub.Store.CreatePartyAsync(name, 0, (item != 0 ? 1 : 0) | (item2 != 0 ? 2 : 0), leader.AccountId, leader.CharId);
        }
        catch (Exception ex) { _hub.Log($"party: create {name}: {ex.Message}"); }

        lock (_gate)
        {
            var st = SocialState.Of(sd);
            var online = World.OnlineByAccount(sd.AccountId) == sd;
            if (id is not { } pid)
            {
                if (online && st.PartyCreating) { st.PartyCreating = false; Send(sd, Created(1)); } // name already exists
                else st.PartyCreating = false;
                return 0;
            }
            var party = new Party(pid, name) { Exp = 0, Item = (item != 0 ? 1 : 0) | (item2 != 0 ? 2 : 0) };
            leader.Leader = true;
            leader.Online = true;
            party.Members[0] = leader;
            CalcState(party);
            _parties[pid] = party;

            if (!online || !st.PartyCreating)
            {
                // party_created: the character logged off before the ack -> leave, which breaks the new party
                st.PartyCreating = false;
                LeaveLocked(party, 0, PartyWithdraw.Leave);
                return 0;
            }
            // mapif_party_info -> party_recv_info: a new party, every member is "added"
            RecvInfoAdded(party, 0);
            // mapif_party_created -> party_created
            st.PartyCreating = false;
            sd.Character.PartyId = pid;
            Send(sd, Created(0));
            // party.cpp:185 achievement_update_objective(sd, AG_PARTY, 1, 1), on the player's map queue
            PostMap(sd, _ => Achievements.AchievementHooks.Update(sd, Achievements.AchievementGroup.Party, 1));
            return pid;
        }
    }

    /// <summary>trim(): leading and trailing whitespace (the 24-byte name is cut by the packet already).</summary>
    private static string TrimName(string name) => name.Trim(' ', '\t', '\n', '\r', '\f', '\v');

    /// <summary>party_fill_member.</summary>
    private static PartyMember FillMember(Player sd, bool leader) => new()
    {
        AccountId = sd.AccountId, CharId = sd.CharId, Name = sd.Character.Name, Class = sd.Character.Class,
        Map = MapOf(sd)?.ClientName ?? sd.Character.LastMap, Lv = sd.Character.BaseLevel, Online = true, Leader = leader,
    };

    /// <summary>party_sd_check: the member's session if it is online (and joins it to the party when it has none).</summary>
    private Player? SdCheck(Party party, PartyMember m)
    {
        var sd = World.OnlineByAccount(m.AccountId);
        if (sd is null || sd.CharId != m.CharId) return null;
        if (sd.Character.PartyId is null or 0) sd.Character.PartyId = party.Id; // auto-join if not in a party
        if (sd.Character.PartyId != party.Id)
        {
            // belongs to another party: kick it out of this one (intif_party_leave)
            var i = party.IndexOf(m.AccountId, m.CharId);
            if (i >= 0) LeaveLocked(party, i, PartyWithdraw.Leave);
            return null;
        }
        return sd;
    }

    /// <summary>party_recv_info for the members in added (sessions linked again for everyone).</summary>
    private void RecvInfoAdded(Party party, params int[] added)
    {
        foreach (var m in party.Current) m.Sd = SdCheck(party, m);
        for (var k = added.Length - 1; k >= 0; k--) // rathena walks added[] from the end
        {
            if (party.Members[added[k]]?.Sd is not { } sd) continue; // not online
            NameArea(sd);
            MemberInfo(party, sd);
            if (SocialState.Of(sd).PartyCreating) Option(party, sd, 0x100); // only on party creation
            Info(party);
            // if (p->instance_id > 0) instance_reqinfo(sd, p->instance_id) (party.cpp:364-365), in the same pass: under
            // _gate, so the instance is read without the instance manager's gate and clif_send's PARTY target is the
            // members' sds (live batch 43)
            if (World.Instances.OwnedLive(RoServer.GameApi.InstanceMode.Party, party.Id) is var id and > 0)
                World.Instances.ReqInfoTo(sd, id, [.. party.Current.Select(m => m.Sd).OfType<Player>()]);
        }
    }

    // ------------------------------------------------------------------ invite

    /// <summary>
    /// clif_parse_PartyInvite2 + party_invite. targetName is matched exactly (map_nick2sd(name, false)). The checks run
    /// in party.cpp:383-472's order: the leader (msg 282), MF_PARTYLOCK (msg 227), the party's instance, the target ...
    /// (before local batch 31 the instance came first and partylock was missing).
    /// </summary>
    public bool Invite(Player sd, string targetName)
    {
        var tsd = World.OnlineByName(targetName);
        if (tsd is not null && tsd.Character.Name != targetName) tsd = null;
        var blocked = InstanceBlocks(Pid(sd), "instance_block_invite");
        lock (_gate)
        {
            var pid = Pid(sd);
            if (pid <= 0 || !_parties.TryGetValue(pid, out var p)) return false;
            var i = p.IndexOf(sd);
            if (i < 0 || !p.Members[i]!.Leader) // confirm if this player is a party leader
            {
                Display(sd, "You need to be a party leader to use this command."); // msg_txt 282
                return false;
            }
            if (PartyLocked(sd)) // Party locked. (party.cpp:401-404)
            {
                Display(sd, World.Data.Msg(227)); // Party modification is disabled on this map.
                return false;
            }
            if (blocked) { InviteReply(sd, "", PartyReply.MemorialDungeon); return false; } // party.cpp:406-409
            if (tsd is null) { InviteReply(sd, "", PartyReply.Offline); return false; }
            var tst = SocialState.Of(tsd);
            if (tst.DisablePartyInvite) { InviteReply(sd, tsd.Character.Name, PartyReply.JoinMsgRefuse); return false; }
            if (tsd.NoAsk) // @noask [LuzZza] (party.cpp:421-425, since local batch 30)
            {
                if (World.Data is { } data) NoAsk.Sub(data.Messages, sd, tsd, NoAsk.Party); // Autorejected party invite from %s.
                return false;
            }
            if (Config("block_account_in_same_party", 1) != 0 && p.Current.Any(m => m.AccountId == tsd.AccountId))
            {
                InviteReply(sd, tsd.Character.Name, PartyReply.Dual);
                return false;
            }
            if (Array.FindIndex(p.Members, m => m is null) < 0) { InviteReply(sd, tsd.Character.Name, PartyReply.Full); return false; }
            // confirm whether the account has the ability to invite before checking the player (party.cpp:443-447,
            // commit 1c33058, GPL-3.0; local batch 25): PC_PERM_PARTY (can_party) of both, sd->permissions
            if (World.Data is { } gd && (!sd.HasPermission(gd.Groups, Data.PcPermission.Party) || !tsd.HasPermission(gd.Groups, Data.PcPermission.Party)))
            {
                Display(sd, gd.Msg(81)); // Your GM level doesn't authorize you to perform this action on the specified player.
                return false;
            }
            // party.cpp:448-451 (local batch 31): with invite_request_check off, a pending guild invite, a trade or an
            // adoption invite of the target refuses (the guild field is read without the guild lock: lock order)
            if (Config("invite_request_check", 1) == 0
                && (tsd.GuildState.InviteGuild > 0 || Items.TradeState.Of(tsd).Trading || FamilyState.Of(tsd).AdoptInvite != 0))
            {
                InviteReply(sd, tsd.Character.Name, PartyReply.JoinOtherParty);
                return false;
            }
            // You can't invite someone who has already disconnected. (party.cpp:453-457, local batch 31)
            if (World.OnlineByAccount(tsd.AccountId) != tsd)
            {
                InviteReply(sd, tsd.Character.Name, PartyReply.Rejected);
                return false;
            }
            if (tsd.Character.PartyId > 0 || tst.PartyInvite > 0)
            {
                InviteReply(sd, tsd.Character.Name, PartyReply.JoinOtherParty);
                return false;
            }
            tst.PartyInvite = p.Id;
            tst.PartyInviteAccount = sd.AccountId;
            Send(tsd, new ZcPartyJoinReq { Grid = p.Id, GroupName = Bytes(p.Name) }); // clif_party_invite
            return true;
        }
    }

    /// <summary>clif_parse_ReplyPartyInvite2 + party_reply_invite (flag 1 accepts).</summary>
    public bool ReplyInvite(Player sd, int partyId, int flag)
    {
        var blocked = flag == 1 && InstanceBlocks(partyId, "instance_block_invite");
        lock (_gate)
        {
            var st = SocialState.Of(sd);
            if (st.PartyInvite != partyId) { st.PartyInvite = st.PartyInviteAccount = 0; return false; } // forged
            if (sd.Character.PartyId is > 0)
            {
                // already in a party (Aegis sends no rejection to the inviter)
                st.PartyInvite = st.PartyInviteAccount = 0;
                return false;
            }
            if (flag == 1 && !st.PartyCreating && !st.PartyJoining)
            {
                if (_parties.ContainsKey(partyId) && blocked)
                {
                    st.PartyInvite = st.PartyInviteAccount = 0;
                    return false;
                }
                st.PartyJoining = true;
                AddMember(st.PartyInvite, FillMember(sd, leader: false));
                return true;
            }
            var tsd = World.OnlineByAccount(st.PartyInviteAccount);
            st.PartyInvite = st.PartyInviteAccount = 0;
            if (tsd is not null) InviteReply(tsd, sd.Character.Name, PartyReply.Rejected);
            return false;
        }
    }

    /// <summary>party_join (script and API): joins without an invite when there is room.</summary>
    public bool Join(Player sd, int partyId)
    {
        lock (_gate)
        {
            var st = SocialState.Of(sd);
            if (sd.Character.PartyId is > 0 || st.PartyCreating || st.PartyJoining) return false;
            if (!_parties.TryGetValue(partyId, out var p)) return false;
            if (Config("block_account_in_same_party", 1) != 0 && p.Current.Any(m => m.AccountId == sd.AccountId)) return false;
            if (Array.FindIndex(p.Members, m => m is null) < 0) return false;
            st.PartyJoining = true;
            AddMember(partyId, FillMember(sd, leader: false));
            return true;
        }
    }

    /// <summary>mapif_parse_PartyAddMember (char server), then party_recv_info and party_member_added.</summary>
    private void AddMember(int partyId, PartyMember member)
    {
        _parties.TryGetValue(partyId, out var p);
        var slot = p is null || p.Size == Party.MaxParty ? -1 : Array.FindIndex(p.Members, m => m is null);
        if (p is null || slot < 0)
        {
            MemberAdded(p, partyId, member, fail: true);
            return;
        }
        member.Leader = false;
        p.Members[slot] = member;
        CheckLv(p); // size 2/3 recalculates the state, otherwise the range is checked again
        RecvInfoAdded(p, slot); // mapif_party_info(-1, ...)
        MemberAdded(p, partyId, member, fail: false);
        var (cid, pid) = (member.CharId, partyId);
        _hub.Write(s => s.SetCharPartyAsync(cid, pid)); // PS_ADDMEMBER
    }

    /// <summary>party_member_added.</summary>
    private void MemberAdded(Party? p, int partyId, PartyMember member, bool fail)
    {
        var sd = World.OnlineByAccount(member.AccountId);
        if (sd is null || sd.CharId != member.CharId || !SocialState.Of(sd).PartyJoining)
        {
            if (!fail && p is not null) // logged off before being accepted
            {
                var i = p.IndexOf(member.AccountId, member.CharId);
                if (i >= 0) LeaveLocked(p, i, PartyWithdraw.Leave);
            }
            return;
        }
        var st = SocialState.Of(sd);
        var sd2 = World.OnlineByAccount(st.PartyInviteAccount);
        st.PartyJoining = false;
        st.PartyInvite = st.PartyInviteAccount = 0;
        if (p is null) return;
        if (fail)
        {
            if (sd2 is not null) InviteReply(sd2, sd.Character.Name, PartyReply.Full);
            return;
        }
        sd.Character.PartyId = partyId;
        MemberInfo(p, sd);
        Option(p, sd, 0x100);
        Info(p, sd);
        if (sd2 is not null) InviteReply(sd2, sd.Character.Name, PartyReply.Accepted);
        PostMap(sd, map =>
        {
            EnsureTimer(map); // a party made here: nobody on this map may have loaded it with one
            // clif_party_hp (PARTY_AREA_WOS) and clif_party_xy (PARTY_SAMEMAP_WOS) read the position on the map's queue
            lock (_gate)
            {
                if (!_parties.TryGetValue(partyId, out var party) || sd.Character.PartyId != partyId) return;
                // party.cpp:681-686: clif_hpmeter_single of every other online member to the new one
                foreach (var m in party.Current)
                    if (m.Sd is { } other && other.Id != sd.Id) Send(sd, Hp(other));
                SendParty(party, sd, Hp(sd), area: true, withoutSelf: true);
                SendParty(party, sd, Xy(sd), sameMap: true, withoutSelf: true);
            }
        });
        NameArea(sd);
        PostReqInfo(sd, partyId); // if (p->instance_id > 0) instance_reqinfo(sd, p->instance_id)
    }

    // ------------------------------------------------------------------ leave, expel, break

    /// <summary>
    /// clif_parse_LeaveParty + party_leave (party.cpp:759-797): MF_PARTYLOCK first (msg 227 only when the player asked),
    /// then the party, its instance and the membership; party_trade_bound_cancel before the leave.
    /// </summary>
    public bool Leave(Player sd, bool showMessage = false)
    {
        if (PartyLocked(sd)) // Party locked. (party.cpp:761-769, local batch 31)
        {
            if (showMessage) Display(sd, World.Data.Msg(227)); // If it was not triggered by the user itself, but from a script for example
            return false;
        }
        var blocked = InstanceBlocks(Pid(sd), "instance_block_leave");
        lock (_gate)
        {
            var pid = Pid(sd);
            if (pid <= 0 || !_parties.TryGetValue(pid, out var p)) return false;
            if (blocked)
            {
                // only when the player asked (not from a script)
                if (showMessage) Withdraw(sd, sd.AccountId, sd.Character.Name, PartyWithdraw.CantLeave, toParty: false, null);
                return false;
            }
            var i = p.IndexOf(sd.AccountId, sd.CharId);
            if (i < 0) return false;
            TradeBoundCancel(sd); // party.cpp:793
            LeaveLocked(p, i, PartyWithdraw.Leave);
            return true;
        }
    }

    /// <summary>
    /// clif_parse_RemovePartyMember + party_removemember (party.cpp:699-732): MF_PARTYLOCK first (msg 227), then the
    /// leader expels (account id and name must match); party_trade_bound_cancel runs for the leader, as in rAthena.
    /// </summary>
    public bool Expel(Player sd, int accountId, string name)
    {
        if (PartyLocked(sd)) // Party locked. (party.cpp:701-704, local batch 31)
        {
            Display(sd, World.Data.Msg(227)); // Party modification is disabled on this map.
            return false;
        }
        var blocked = InstanceBlocks(Pid(sd), "instance_block_expulsion");
        lock (_gate)
        {
            var pid = Pid(sd);
            if (pid <= 0 || !_parties.TryGetValue(pid, out var p) || blocked) return false;
            var i = p.IndexOf(sd.AccountId, sd.CharId);
            if (i < 0 || !p.Members[i]!.Leader) return false; // only the leader may remove members
            i = Array.FindIndex(p.Members, m => m is not null && m.AccountId == accountId && m.Name == name);
            if (i < 0) return false;
            TradeBoundCancel(sd); // party.cpp:728: the requesting leader's trade, not the expelled member's
            LeaveLocked(p, i, PartyWithdraw.Expel);
            return true;
        }
    }

    /// <summary>party_removemember2 (script/API): expel by character id without the leader check.</summary>
    public bool Remove(int partyId, int charId)
    {
        lock (_gate)
        {
            if (!_parties.TryGetValue(partyId, out var p)) return false;
            var i = Array.FindIndex(p.Members, m => m?.CharId == charId);
            if (i < 0) return false;
            LeaveLocked(p, i, PartyWithdraw.Expel);
            return true;
        }
    }

    /// <summary>
    /// mapif_parse_PartyLeave: the member leaves; a leaving leader takes everyone with them and the party
    /// is broken (party_check_empty).
    /// </summary>
    private void LeaveLocked(Party p, int i, PartyWithdraw type)
    {
        var m = p.Members[i]!;
        MemberWithdraw(p, m, type);
        if (m.Leader)
        {
            foreach (var other in p.Members.ToArray())
                if (other is not null) MemberWithdraw(p, other, type);
            // party_check_empty -> mapif_party_broken + PS_BREAK; party_broken finds nobody left to notify
            _parties.Remove(p.Id);
            var id = p.Id;
            _hub.Write(s => s.BreakPartyAsync(id));
            PostInstanceDestroy(id); // party_broken: instance_destroy(p->instance_id)
            return;
        }
        var (pid, cid) = (p.Id, m.CharId);
        _hub.Write(s => s.SetCharPartyAsync(cid, 0)); // PS_DELMEMBER
        var lv = m.Lv;
        if (lv == p.MinLv || lv == p.MaxLv) CheckLv(p);
        else CalcState(p);
        if (!p.Current.Any())
        {
            _parties.Remove(p.Id);
            _hub.Write(s => s.BreakPartyAsync(pid));
            PostInstanceDestroy(pid);
        }
    }

    /// <summary>party_member_withdraw: ZC_DELETE_MEMBER_FROM_GROUP to the party, the slot is cleared.</summary>
    private void MemberWithdraw(Party p, PartyMember m, PartyWithdraw type)
    {
        var i = Array.IndexOf(p.Members, m);
        if (i < 0) return;
        if (p.AvailableSd is { } any) Withdraw(any, m.AccountId, m.Name, type, toParty: true, p);
        p.Members[i] = null;
        var sd = World.OnlineByChar(m.CharId);
        if (sd is not null && sd.Character.PartyId == p.Id)
        {
            // BOUND_ITEMS (party.cpp:823-832, local batch 31): party_trade_bound_cancel, then every BOUND_PARTY stack
            // is deleted; on the member's map actor, ahead of the name update and the savepoint warp
            var data = World.Data;
            OnPlayerActor(sd, map =>
            {
                if ((Items.TradeState.Of(sd).BoundTrading & (1 << BoundParty)) != 0) Items.Trade.Cancel(map, sd);
                RemoveBoundItems(sd, data);
            });
            sd.Character.PartyId = 0;
            NameArea(sd);
            // on the party's instance map: pc_setpos_savepoint
            var partyId = p.Id;
            PostMap(sd, map =>
            {
                if (sd.Map != map || map.InstanceId <= 0) return;
                if (World.Instances.Get(map.InstanceId) is { Mode: RoServer.GameApi.InstanceMode.Party } run && run.OwnerId == partyId)
                    _ = World.WarpAsync(sd, sd.Character.SaveMap, sd.Character.SaveX, sd.Character.SaveY);
            });
        }
    }

    // ------------------------------------------------------------------ options, leader, chat

    /// <summary>clif_parse_PartyChangeOption: leader only. item null keeps the item rules (CZ_CHANGE_GROUPEXPOPTION).</summary>
    public bool ChangeOption(Player sd, int exp, int? item)
    {
        lock (_gate)
        {
            var pid = Pid(sd);
            if (pid <= 0 || !_parties.TryGetValue(pid, out var p)) return false;
            var i = p.IndexOf(sd);
            if (i < 0 || !p.Members[i]!.Leader) return false;
            ApplyOption(p, sd, exp, item ?? p.Item);
            return true;
        }
    }

    /// <summary>mapif_parse_PartyChangeOption + party_optionchanged; sd gets the refusal (flag 1), else the party hears it.</summary>
    private void ApplyOption(Party p, Player? sd, int exp, int item)
    {
        CalcState(p);
        var flag = 0;
        p.Exp = exp;
        if (exp != 0 && !CheckExpShare(p))
        {
            flag |= 0x01;
            p.Exp = 0;
        }
        p.Item = item & 0x3;
        if (flag == 0 || sd is not null) OptionChanged(p, sd, flag);
        var (id, e, it) = (p.Id, p.Exp, p.Item);
        _hub.Write(s => s.SavePartyOptionsAsync(id, e, it)); // PS_BASIC
    }

    /// <summary>party_changeleader(sd, tsd, nullptr). 1 changed, 0 refused, negative for no party / bad target.</summary>
    public int ChangeLeader(Player sd, Player? tsd)
    {
        var blocked = InstanceBlocks(Pid(sd), "instance_block_leaderchange");
        lock (_gate)
        {
            if (sd.Character.PartyId is not > 0) return -1;
            if (tsd is null || tsd.Character.PartyId != sd.Character.PartyId)
            {
                Display(sd, "Target character must be online and in your current party."); // msg_txt 283
                return -3;
            }
            if (PartyLocked(sd)) // party.cpp:953-956 (local batch 31)
            {
                Display(sd, World.Data.Msg(287)); // You cannot change party leaders on this map.
                return 0;
            }
            if (!_parties.TryGetValue(sd.Character.PartyId!.Value, out var p)) return -1;
            if (blocked) return 0;
            var mi = p.IndexOf(sd);
            if (mi < 0) return 0;
            if (!p.Members[mi]!.Leader)
            {
                Display(sd, "You need to be a party leader to use this command."); // msg_txt 282
                return 0;
            }
            var tmi = p.IndexOf(tsd);
            if (tmi < 0) return 0;
            if (Config("change_party_leader_samemap", 1) != 0 && p.Members[mi]!.Map != p.Members[tmi]!.Map)
            {
                Send(sd, new ZcMsg { MsgId = MsiPartyMasterChangeSameMap });
                return 0;
            }
            p.Members[mi]!.Leader = false;
            p.Members[tmi]!.Leader = true;
            SendParty(p, sd, new ZcChangeGroupMaster { OldMasterAid = (uint)sd.AccountId, NewMasterAid = (uint)tsd.AccountId });
            var (id, aid, cid) = (p.Id, tsd.AccountId, tsd.CharId);
            _hub.Write(s => s.SavePartyLeaderAsync(id, aid, cid)); // PS_LEADER
            Info(p);
            return 1;
        }
    }

    /// <summary>
    /// party_send_message: ZC_NOTIFY_CHAT_PARTY with the whole "name : message" text to everyone online
    /// in the party, the sender included. text is the validated text without its NUL.
    /// </summary>
    public bool Message(Player sd, byte[] text)
    {
        lock (_gate)
        {
            var pid = Pid(sd);
            if (pid <= 0 || !_parties.TryGetValue(pid, out var p)) return false;
            if (p.AvailableSd is not { } any) return false;
            const int ChatSizeMax = 255 + 1; // CHAT_SIZE_MAX: the text and its NUL
            var len = Math.Min(text.Length, ChatSizeMax - 1);
            SendParty(p, any, new ZcNotifyChatParty { Aid = (uint)sd.AccountId, Message = text[..len] });
            return true;
        }
    }

    /// <summary>clif_parse_PartyTick: /accept and /refuse, answered with ZC_PARTY_CONFIG.</summary>
    public void SetRefuseInvites(Player sd, bool refuse)
    {
        SocialState.Of(sd).DisablePartyInvite = refuse;
        Send(sd, new ZcPartyConfig { DenyPartyInvites = (byte)(refuse ? 1 : 0) });
        var cid = sd.CharId;
        _hub.Write(s => s.SetDisablePartyInviteAsync(cid, refuse));
    }

    // ------------------------------------------------------------------ login, map changes, logout

    /// <summary>
    /// pc_authok -> party_member_joined: loads the party when nobody had it loaded yet (party_request_info)
    /// and links the session. A character that is not really a member loses its party id.
    /// </summary>
    public async Task LoginAsync(Player sd)
    {
        var pid = Pid(sd);
        if (pid <= 0) return;
        bool loaded;
        lock (_gate) loaded = _parties.ContainsKey(pid);
        StoredParty? stored = null;
        if (!loaded)
        {
            try { stored = await _hub.Store.LoadPartyAsync(pid); }
            catch (Exception ex) { _hub.Log($"party: load {pid}: {ex.Message}"); return; }
        }
        lock (_gate)
        {
            if (!_parties.TryGetValue(pid, out var p))
            {
                if (stored is null) { sd.Character.PartyId = 0; return; } // party_recv_noinfo
                p = FromStore(stored);
                _parties[pid] = p;
                foreach (var m in p.Current) // party_recv_info: link whoever is online
                    if (m.CharId != sd.CharId) m.Sd = SdCheck(p, m);
            }
            var i = p.IndexOf(sd.AccountId, sd.CharId);
            if (i >= 0) p.Members[i]!.Sd = sd;
            else sd.Character.PartyId = 0; // does not belong to the party
        }
    }

    /// <summary>inter_party_fromsql (+ int_party_calc_state). Every member starts offline.</summary>
    private Party FromStore(StoredParty s)
    {
        var p = new Party(s.PartyId, s.Name) { Exp = s.Exp != 0 ? 1 : 0, Item = s.Item };
        var i = 0;
        foreach (var m in s.Members.Take(Party.MaxParty))
            p.Members[i++] = new PartyMember
            {
                AccountId = m.AccountId, CharId = m.CharId, Name = m.Name, Class = m.Class, Lv = m.BaseLevel, Map = m.LastMap,
                Leader = m.AccountId == s.LeaderAccountId && m.CharId == s.LeaderCharId,
            };
        CalcState(p);
        if (p.Exp != 0 && !CheckExpShare(p)) p.Exp = 0;
        return p;
    }

    /// <summary>
    /// clif_parse_LoadEndAck: party_send_movemap, then clif_party_hp. Call on the map's queue once the
    /// player was added (connectNew = first map after login).
    /// </summary>
    public void OnLoadEnd(MapInstance map, Player sd, bool connectNew)
    {
        var pid = Pid(sd);
        if (pid <= 0) return;
        EnsureTimer(map);
        lock (_gate)
        {
            if (!_parties.TryGetValue(pid, out var p)) return;
            var i = p.IndexOf(sd.AccountId, sd.CharId);
            if (connectNew)
            {
                Option(p, sd, 0x100);
                Info(p, sd);
                MemberInfo(p, sd);
            }
            // synchronize minimap positions with the rest of the party on this map
            foreach (var m in p.Current)
            {
                if (m.Sd is not { } other || other == sd || other.Map != map) continue;
                Send(other, Xy(sd));
                Send(sd, Xy(other));
            }
            SendParty(p, sd, Hp(sd), area: true, withoutSelf: true); // clif_party_hp
            if (i >= 0) ChangeMap(p, i, online: true, sd.Character.BaseLevel, map.ClientName); // intif_party_changemap(sd, 1)
        }
    }

    /// <summary>mapif_parse_PartyChangeMap and its answer party_recv_movemap (party_info to everyone).</summary>
    private void ChangeMap(Party p, int i, bool online, int lv, string map)
    {
        var m = p.Members[i]!;
        var moved = false;
        if (m.Online != online)
        {
            m.Online = online;
            if (m.Lv <= p.MinLv || m.Lv >= p.MaxLv || (m.Lv != lv && (lv <= p.MinLv || lv >= p.MaxLv)))
            {
                m.Lv = lv;
                CheckLv(p);
            }
            else CalcState(p);
            moved = true;
        }
        if (m.Lv != lv)
        {
            var edge = m.Lv == p.MinLv || m.Lv == p.MaxLv;
            m.Lv = lv;
            if (edge) CheckLv(p);
        }
        if (m.Map != map)
        {
            m.Map = map;
            moved = true;
            CheckLv(p);
        }
        if (moved)
        {
            m.Sd = online ? World.OnlineByAccount(m.AccountId) is { } s && s.CharId == m.CharId ? s : null : null;
            Info(p);
        }
    }

    /// <summary>map_quit -> party_send_logout: the session is gone, the member goes offline.</summary>
    public void OnLogout(Player sd)
    {
        var pid = Pid(sd);
        if (pid <= 0) return;
        lock (_gate)
        {
            var st = SocialState.Of(sd);
            st.PartyInvite = st.PartyInviteAccount = 0;
            if (!_parties.TryGetValue(pid, out var p)) return;
            var i = p.IndexOf(sd.AccountId, sd.CharId);
            if (i < 0) return;
            p.Members[i]!.Sd = null;
            ChangeMap(p, i, online: false, sd.Character.BaseLevel, p.Members[i]!.Map);
        }
    }

    /// <summary>unit_remove_map / pc_setpos: party_send_dot_remove (-1,-1 to the members on the same map). Map queue.</summary>
    public void OnRemovedFromMap(MapInstance map, Player sd)
    {
        var pid = Pid(sd);
        if (pid <= 0) return;
        lock (_gate)
        {
            if (!_parties.TryGetValue(pid, out var p)) return;
            var packet = new ZcNotifyPositionToGroupm { Aid = (uint)sd.AccountId, X = -1, Y = -1 };
            foreach (var m in p.Current)
                if (m.Sd is { } other && other != sd && other.Map == map) Send(other, packet);
        }
    }

    /// <summary>clif_update_hp (party_hp_mode 0): the HP bar of the party members around. Map queue.</summary>
    public void OnHpChanged(Player sd)
    {
        var pid = Pid(sd);
        if (Config("party_hp_mode", 0) != 0 || pid <= 0 || sd.Map is null) return;
        lock (_gate)
            if (_parties.TryGetValue(pid, out var p)) SendParty(p, sd, Hp(sd), area: true, withoutSelf: true);
    }

    /// <summary>pc_jobchange (pc.cpp:11063-11074): the member's class, then clif_party_job_and_level.</summary>
    public void OnJobChanged(Player sd)
    {
        var pid = Pid(sd);
        if (pid <= 0) return;
        lock (_gate)
        {
            if (!_parties.TryGetValue(pid, out var p)) return;
            var i = Array.FindIndex(p.Members, m => m?.CharId == sd.CharId);
            if (i < 0) return;
            p.Members[i]!.Class = sd.Character.Class;
            SendParty(p, sd, new ZcNotifyMemberinfoToGroupm { Aid = (uint)sd.AccountId, Job = (short)sd.Character.Class, Level = (short)sd.Character.BaseLevel });
        }
    }

    /// <summary>clif_updatestatus SP_BASELEVEL: member level and ZC_NOTIFY_MEMBERINFO_TO_GROUPM; party_send_levelup.</summary>
    public void OnBaseLevelChanged(Player sd)
    {
        var pid = Pid(sd);
        if (pid <= 0) return;
        lock (_gate)
        {
            if (!_parties.TryGetValue(pid, out var p)) return;
            var i = Array.FindIndex(p.Members, m => m?.CharId == sd.CharId);
            if (i < 0) return;
            SendParty(p, sd, new ZcNotifyMemberinfoToGroupm { Aid = (uint)sd.AccountId, Job = (short)sd.Character.Class, Level = (short)sd.Character.BaseLevel });
            ChangeMap(p, i, p.Members[i]!.Online, sd.Character.BaseLevel, p.Members[i]!.Map); // intif_party_changemap(sd, 1)
        }
    }

    /// <summary>party_send_xy_timer, per map: every party_update_interval ms, positions that changed.</summary>
    private void EnsureTimer(MapInstance map)
    {
        if (map.PartyTimerStarted) return;
        map.PartyTimerStarted = true;
        var interval = Math.Max(1, Config("party_update_interval", 1000));
        map.Actor.AddTimer(map.Now + interval, _ => XyTick(map), interval);
    }

    /// <summary>One party_send_xy_timer pass for the players on this map (map queue).</summary>
    public void XyTick(MapInstance map)
    {
        foreach (var sd in map.Players.ToList())
        {
            var pid = Pid(sd);
            if (!sd.OnMap || pid <= 0) continue;
            var st = SocialState.Of(sd);
            if (st.DotX == sd.X && st.DotY == sd.Y) continue;
            lock (_gate)
            {
                if (!_parties.TryGetValue(pid, out var p)) continue;
                SendParty(p, sd, Xy(sd), sameMap: true, withoutSelf: true);
            }
            st.DotX = sd.X;
            st.DotY = sd.Y;
        }
    }

    // ------------------------------------------------------------------ script commands

    /// <summary>
    /// party_addmember: sd joins partyId without an invite. 1 joined, 0 refused (instance_block_invite),
    /// -2 sd is in a party, -3 no such party, -4 full, -5 another character of the account is in it.
    /// </summary>
    public int ScriptAddMember(int partyId, Player sd)
    {
        lock (_gate)
        {
            if (sd.Character.PartyId is > 0) return -2;
            if (!_parties.TryGetValue(partyId, out var p)) return -3;
            if (Config("block_account_in_same_party", 1) != 0 && p.Current.Any(m => m.AccountId == sd.AccountId)) return -5;
            if (p.Count >= Party.MaxParty) return -4;
            SocialState.Of(sd).PartyInvite = partyId;
        }
        return ReplyInvite(sd, partyId, 1) ? 1 : 0; // party_add_member = party_reply_invite(sd, party_id, 1)
    }

    /// <summary>
    /// party_removemember2: with sd, sd is expelled from its party (-3 when in none); otherwise charId is expelled
    /// from partyId (-2 no such party, -1 not a member). 1 when done.
    /// </summary>
    public int ScriptRemove(Player? sd, int charId, int partyId)
    {
        if (sd is not null)
        {
            var pid = Pid(sd);
            if (pid <= 0) return -3;
            lock (_gate)
            {
                TradeBoundCancel(sd); // party.cpp:740
                if (_parties.TryGetValue(pid, out var p) && p.IndexOf(sd.AccountId, sd.CharId) is var i and >= 0)
                    LeaveLocked(p, i, PartyWithdraw.Expel);
            }
            return 1;
        }
        lock (_gate)
        {
            if (!_parties.TryGetValue(partyId, out var p)) return -2;
            var i = Array.FindIndex(p.Members, m => m?.CharId == charId);
            if (i < 0) return -1;
            LeaveLocked(p, i, PartyWithdraw.Expel);
            return 1;
        }
    }

    /// <summary>
    /// party_changeleader for a script: tsd (online) becomes the leader of partyId even when the old leader is
    /// offline. -1 no such party, -3 tsd not in it, -4 tsd leads already, 0 no leader found, 1 changed.
    /// </summary>
    public int ScriptChangeLeader(int partyId, Player tsd)
    {
        lock (_gate)
        {
            if (!_parties.TryGetValue(partyId, out var p)) return -1;
            if (tsd.Character.PartyId != partyId) return -3;
            var mi = Array.FindIndex(p.Members, m => m is { Leader: true });
            if (mi < 0) return 0;
            if (p.Members[mi]!.Sd == tsd) return -4;
            var tmi = p.IndexOf(tsd);
            if (tmi < 0) return 0;
            var old = p.Members[mi]!;
            old.Leader = false;
            p.Members[tmi]!.Leader = true;
            // clif_party_leaderchanged(p->data[mi].sd, ...): sent from the old leader; any member online when they are not
            if ((old.Sd ?? p.AvailableSd) is { } from)
                SendParty(p, from, new ZcChangeGroupMaster { OldMasterAid = (uint)old.AccountId, NewMasterAid = (uint)tsd.AccountId });
            var (id, aid, cid) = (p.Id, tsd.AccountId, tsd.CharId);
            _hub.Write(s => s.SavePartyLeaderAsync(id, aid, cid)); // PS_LEADER
            Info(p);
            return 1;
        }
    }

    /// <summary>
    /// party_setoption: option 0 exp share (flag), 1 shared pickup (item &amp; 1), 2 random share (item &amp; 2), for the
    /// leader's account. -1 no such party, 0 bad option or no leader, 1 done.
    /// </summary>
    public int SetOption(int partyId, int option, int flag)
    {
        lock (_gate)
        {
            if (!_parties.TryGetValue(partyId, out var p)) return -1;
            var leader = p.Current.FirstOrDefault(m => m.Leader);
            if (leader is null) return 0;
            int exp = p.Exp, item = p.Item;
            switch (option)
            {
                case 0: exp = flag; break;
                case 1: item = flag != 0 ? item | 1 : item & ~1; break;
                case 2: item = flag != 0 ? item | 2 : item & ~2; break;
                default: return 0;
            }
            // party_optionchanged: clif_party_option(p, map_id2sd(leader account), flag)
            ApplyOption(p, leader.Sd, exp, item);
            return 1;
        }
    }

    /// <summary>
    /// party_destroy: an online leader leaves (which breaks the party; refused while the party has an instance and
    /// instance_block_leave is on); without one every member is withdrawn and the party broken. 1 done, 0 not.
    /// </summary>
    public int Destroy(int partyId)
    {
        Player? leaderSd;
        lock (_gate)
        {
            if (!_parties.TryGetValue(partyId, out var p)) return 0;
            leaderSd = p.Current.FirstOrDefault(m => m.Leader)?.Sd;
            if (leaderSd is null)
            {
                foreach (var m in p.Members.ToArray())
                    if (m is not null) MemberWithdraw(p, m, PartyWithdraw.Leave);
                _parties.Remove(partyId);
                _hub.Write(s => s.BreakPartyAsync(partyId));
                PostInstanceDestroy(partyId);
                return 1;
            }
        }
        return Leave(leaderSd) ? 1 : 0; // party_leave(*sd) without the message
    }

    /// <summary>is_party_leader: sd's slot in partyId is the leader's.</summary>
    public bool IsLeader(Player sd, int partyId)
    {
        lock (_gate)
            return _parties.TryGetValue(partyId, out var p) && p.IndexOf(sd) is var i and >= 0 && p.Members[i]!.Leader;
    }

    /// <summary>party_share_loot round robin (party_item_share_type &amp; 2): the next member after itemc that takes it.</summary>
    internal Player? RoundRobin(int partyId, Func<Player, bool> tryGive)
    {
        lock (_gate)
        {
            if (!_parties.TryGetValue(partyId, out var p)) return null;
            var i = p.ItemC;
            do
            {
                i++;
                if (i >= Party.MaxParty) i = 0;
                if (p.Members[i]?.Sd is not { } psd || !tryGive(psd)) continue;
                p.ItemC = i;
                return psd;
            } while (i != p.ItemC);
            return null;
        }
    }
}
