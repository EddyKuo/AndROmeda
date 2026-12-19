// Player chat rooms. Ported from rathena (commit 1c33058), GPL-3.0:
// src/map/chat.cpp chat_createchat 28-68, chat_createpcchat 77-118, chat_joinchat
// 128-183, chat_leavechat 191-253, chat_changechatowner 262-307,
// chat_changechatstatus 316-336, chat_kickchat 362-389; src/map/clif.cpp
// clif_createchat 4505, clif_chat_status 4519-4528, clif_dispchat 4540-4561,
// clif_changechatstatus 4565-4586, clif_clearchat 4591-4599, clif_joinchatfail 4613,
// clif_joinchatok 4628-4660, clif_addchat 4666-4674, clif_chat_role 4682-4691,
// clif_chat_leave 4698-4707, clif_parse_CreateChatRoom 12368-12406,
// clif_parse_ChatRoomStatusChange 12428-12448, clif_send AREA_WOSC 429-443 and
// CHAT / CHAT_WOS 531-552, AREA_CHAT_WOC 526-529, clif_getareachar_pc 4988-4993,
// clif_outsight 5619-5624, clif_parse_GlobalMessage 11525.
// NPC waiting rooms: src/map/chat.cpp chat_npckickchat 344-353, chat_createnpcchat 403-427,
// chat_deletenpcchat 433-451, chat_triggerevent 458-466, chat_enableevent 473-481,
// chat_disableevent 487-494, chat_npckickall 499-507 and the NPC parts of chat_joinchat /
// chat_leavechat; src/map/clif.cpp clif_chat_status 4520-4527, clif_chat_usercount 4530-4536,
// clif_joinchatok's NPC owner 4631-4645, clif_getareachar_unit BL_NPC 5093-5099;
// src/map/script.cpp:13089-13325 (waitingroom ... warpwaitingpc: Core/Api/WaitingRoomApiService.cs).
//
// A room belongs to its map and is only touched on that map's queue.
// SC_NOCHAT with MANNER_NOROOM refuses a new room without a reply (clif.cpp:12375-12377, feat46).
// Left out: MF_NOCHAT / CELL_CHKNOCHAT, npc_isnear (min_npc_vendchat_distance),
// vending/buying store checks, PC_PERM_JOIN_ALL_CHAT / PC_PERM_NO_CHAT_KICK,
// and the warp portal re-trigger after an empty room is deleted.
// Achievements (2026-12-16, M4-3 side by side): chat.cpp:111-114 AG_CHATTING_DYING / AG_CHATTING_CREATE in
// chat_createpcchat, chat.cpp:177-178 AG_CHATTING_COUNT in chat_joinchat.
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Social;

/// <summary>chat_data for a player's room.</summary>
public sealed class ChatRoom
{
    /// <summary>MAX_CHAT_USERS (chat.hpp).</summary>
    public const int MaxUsers = 20;
    /// <summary>CHATROOM_TITLE_SIZE - 1 and CHATROOM_PASS_SIZE - 1 (map.hpp).</summary>
    public const int TitleSize = 36, PassSize = 8;

    internal ChatRoom(int id, MapInstance map) { Id = id; Map = map; }

    public int Id { get; }
    public MapInstance Map { get; }
    public byte[] Title { get; internal set; } = [];
    internal byte[] Pass { get; set; } = [];
    public int Limit { get; internal set; }
    public bool Public { get; internal set; }
    /// <summary>usersd[]: the owner is the first.</summary>
    internal readonly List<Player> Users = [];
    internal readonly HashSet<int> KickList = [];
    internal int X, Y;
    /// <summary>The owner of a player's room (usersd[0]); not for an NPC waiting room.</summary>
    public Player Owner => Users[0];
    public IReadOnlyList<Player> Members => Users;

    /// <summary>cd->owner when it is an NPC: a waiting room (the NPC is not one of the users).</summary>
    public Npc? NpcOwner { get; internal set; }
    /// <summary>cd->owner.</summary>
    public Unit OwnerUnit => NpcOwner ?? (Unit)Users[0];
    /// <summary>cd->trigger: the user count that runs the event; bit 0x80 disables it.</summary>
    public int Trigger { get; internal set; }
    public int Zeny { get; internal set; }
    public int MinLevel { get; internal set; } = 1;
    public int MaxLevel { get; internal set; } = ChatRooms.MaxLevel;
    /// <summary>cd->npc_event.</summary>
    public string NpcEvent { get; internal set; } = "";
    /// <summary>cd->users (players only).</summary>
    public int UserCount => Users.Count;

    /// <summary>Guards Users, so the Game API can read an NPC room from other threads (scripts run on the npc-events actor).</summary>
    internal readonly Lock Gate = new();

    /// <summary>The users in order, read under Gate (safe from any thread).</summary>
    public List<Player> UsersSnapshot() { lock (Gate) return [.. Users]; }
    internal byte[] Password => Pass;
}

/// <summary>e_refuse_enter_room (clif.hpp).</summary>
public enum EnterRoomResult : byte { Full = 0, WrongPassword = 1, Kicked = 2, NoZeny = 4, TooLowLevel = 5, TooHighLevel = 6 }

public static class ChatRooms
{
    /// <summary>MAX_LEVEL (Renewal) and MAX_ZENY (mmo.hpp, INT_MAX).</summary>
    public const int MaxLevel = 275, MaxZeny = int.MaxValue;
    /// <summary>NAME_LENGTH * 2 + 3 (EVENT_NAME_LENGTH).</summary>
    private const int EventNameLength = 51;

    /// <summary>clif_chat_usercount: an NPC room counts its NPC.</summary>
    private static int UserCountShown(ChatRoom cd) => cd.NpcOwner is not null ? cd.Users.Count + 1 : cd.Users.Count;

    private static bool IsOwner(ChatRoom cd, Player sd) => cd.NpcOwner is null && cd.Owner == sd;

    private static byte[] Name(Player p) => System.Text.Encoding.Latin1.GetBytes(p.Character.Name);
    private static ChatRoom? RoomOf(Player sd) =>
        SocialState.Of(sd).ChatId is var id and > 0 && sd.Map is { } map && map.ChatRooms.TryGetValue(id, out var cd) ? cd : null;

    /// <summary>The room a player is in (map queue).</summary>
    public static ChatRoom? Of(Player sd) => RoomOf(sd);

    /// <summary>safestrncpy into a buffer of size + 1: up to the first NUL, at most size bytes.</summary>
    private static byte[] Cut(ReadOnlySpan<byte> s, int size)
    {
        var end = s.IndexOf((byte)0);
        if (end < 0) end = s.Length;
        return s[..Math.Min(end, size)].ToArray();
    }

    /// <summary>clif_chat_status: STATUSROOM_PUBLIC / PRIVATE for a player's room, ARENA / PK_ZONE (no limit) for an NPC's.</summary>
    private static byte ChatStatus(ChatRoom cd) => cd.NpcOwner is not null ? (byte)(cd.Limit != 0 ? 2 : 3) : (byte)(cd.Public ? 1 : 0);

    /// <summary>clif_dispchat: ZC_ROOM_NEWENTRY around the owner, not to the people in the room (AREA_WOSC).</summary>
    private static void DispChat(ChatRoom cd)
    {
        var packet = new ZcRoomNewentry
        {
            Owner = cd.OwnerUnit.Id, Id = cd.Id, Limit = (ushort)cd.Limit, Users = (ushort)UserCountShown(cd), Type = ChatStatus(cd),
            Title = cd.Title.Select(b => new RoomTitleByte { C = b }).ToList(),
        };
        SendAreaWithoutRoom(cd, packet);
    }

    /// <summary>clif_clearchat: ZC_DESTROY_ROOM around the owner (AREA_WOSC).</summary>
    private static void ClearChat(ChatRoom cd, Unit owner) => SendAreaWithoutRoom(cd, new ZcDestroyRoom { ChatId = (uint)cd.Id }, owner);

    private static void SendAreaWithoutRoom(ChatRoom cd, IPacket packet, Unit? src = null)
    {
        src ??= cd.OwnerUnit;
        foreach (var u in cd.Map.InSight(src.X, src.Y))
            if (u is Player p && p.OnMap && SocialState.Of(p).ChatId != cd.Id) p.Client.Send(packet);
    }

    /// <summary>clif_send CHAT / CHAT_WOS.</summary>
    private static void SendChat(ChatRoom cd, IPacket packet, Player? except = null)
    {
        foreach (var u in cd.Users.ToList())
            if (u != except) u.Client.Send(packet);
    }

    /// <summary>clif_parse_CreateChatRoom + chat_createpcchat. pub: the packet's type byte is not 0.</summary>
    public static ChatRoom? Create(MapInstance map, Player sd, int limit, bool pub, ReadOnlySpan<byte> password, ReadOnlySpan<byte> title, int newId, BattleConfigView bc)
    {
        if (Status.Manner.Blocks(sd, Status.Manner.NoRoom)) return null; // SC_NOCHAT val1 & MANNER_NOROOM: no reply
        if (bc.BasicSkillCheck && sd.Skills.GetValueOrDefault(NvBasic) < 4 && sd.Skills.GetValueOrDefault(SuBasicSkill) < 1)
        {
            sd.Client.Send(new ZcAckTouseskill { SkillId = 1, Btype = 3, ItemId = 0, Flag = 0, Cause = 0 }); // USESKILL_FAIL_LEVEL, 3
            return null;
        }
        var st = SocialState.Of(sd);
        if (st.ChatId != 0) return null; // one room at a time
        // unit_stop_walking(sd, USW_FIXPOS): clif_fixpos only for a walking player (unit.cpp:1711-1712; live batch 47)
        map.StopWalking(sd, sendStop: sd.IsWalking);
        var cd = new ChatRoom(newId, map)
        {
            Title = Cut(title, ChatRoom.TitleSize), Pass = Cut(password, ChatRoom.PassSize),
            Limit = Math.Min(limit, ChatRoom.MaxUsers), Public = pub, X = sd.X, Y = sd.Y,
        };
        lock (cd.Gate) cd.Users.Add(sd);
        map.ChatRooms[cd.Id] = cd;
        st.ChatId = cd.Id;
        Battle.Combat.StopAttack(map, sd); // unit_stop_attack
        sd.Client.Send(new ZcAckCreateChatroom { Flag = 0 }); // CREATEROOM_SUCCESS
        DispChat(cd);
        // Ported from rathena src/map/chat.cpp:111-114 chat_createpcchat (commit 1c33058), GPL-3.0
        Achievements.AchievementHooks.Update(sd, sd.IsDead ? Achievements.AchievementGroup.ChattingDying
            : Achievements.AchievementGroup.ChattingCreate, 1);
        return cd;
    }

    /// <summary>clif_parse_ChatAddMember + chat_joinchat.</summary>
    public static bool Join(MapInstance map, Player sd, int chatId, ReadOnlySpan<byte> password)
    {
        var st = SocialState.Of(sd);
        map.ChatRooms.TryGetValue(chatId, out var cd);
        void Fail(EnterRoomResult r) => sd.Client.Send(new ZcRefuseEnterRoom { Result = (byte)r });
        if (cd is null || cd.Map != sd.Map || st.ChatId != 0 || UserCountShown(cd) >= cd.Limit) { Fail(EnterRoomResult.Full); return false; }
        if (!cd.Public && !Cut(password, ChatRoom.PassSize).AsSpan().SequenceEqual(cd.Pass)) { Fail(EnterRoomResult.WrongPassword); return false; }
        if (sd.Character.BaseLevel < cd.MinLevel || sd.Character.BaseLevel > cd.MaxLevel)
        {
            Fail(sd.Character.BaseLevel < cd.MinLevel ? EnterRoomResult.TooLowLevel : EnterRoomResult.TooHighLevel);
            return false;
        }
        if (sd.Character.Zeny < cd.Zeny) { Fail(EnterRoomResult.NoZeny); return false; }
        if (cd.NpcOwner is null && cd.KickList.Contains(sd.CharId)) { Fail(EnterRoomResult.Kicked); return false; }
        map.StopWalking(sd, sendStop: sd.IsWalking); // chat.cpp:165, as in Create
        lock (cd.Gate) cd.Users.Add(sd);
        st.ChatId = cd.Id;
        // clif_joinchatok: to the new member
        var members = cd.Users.Select((u, i) => new ZcEnterRoomSub { Flag = cd.NpcOwner is not null || i > 0 ? 1u : 0u, Name = Name(u) }).ToList();
        if (cd.NpcOwner is { } nd) members.Insert(0, new ZcEnterRoomSub { Flag = 0, Name = Cut(nd.Name, 24) }); // the NPC is the owner (menu)
        sd.Client.Send(new ZcEnterRoom { ChatId = (uint)cd.Id, Members = members });
        // clif_addchat: to the others in the room
        SendChat(cd, new ZcMemberNewentry { Count = (ushort)cd.Users.Count, Name = Name(sd) }, except: sd);
        DispChat(cd);
        // Ported from rathena src/map/chat.cpp:177-178 chat_joinchat (commit 1c33058), GPL-3.0: the owner's room count
        if (cd.NpcOwner is null) Achievements.AchievementHooks.Update(cd.Users[0], Achievements.AchievementGroup.ChattingCount, cd.Users.Count);
        TriggerEvent(cd); // chat_triggerevent
        return true;
    }

    /// <summary>chat_leavechat. Returns false when the player was in no room.</summary>
    public static bool Leave(Player sd, bool kicked = false)
    {
        var st = SocialState.Of(sd);
        var cd = RoomOf(sd);
        if (cd is null) { st.ChatId = 0; return false; }
        var i = cd.Users.IndexOf(sd);
        if (i < 0) { st.ChatId = 0; return false; }
        // clif_chat_leave: to the room, the leaver included
        SendChat(cd, new ZcMemberExit { Count = (ushort)(cd.Users.Count - 1), Name = Name(sd), Kicked = (byte)(kicked ? 1 : 0) });
        st.ChatId = 0;
        lock (cd.Gate) cd.Users.RemoveAt(i);
        if (cd.NpcOwner is not null) // an NPC room stays; it is only refreshed
        {
            DispChat(cd);
            return true;
        }
        if (cd.Users.Count == 0)
        {
            ClearChat(cd, sd); // delete the empty room
            cd.Map.ChatRooms.Remove(cd.Id);
            return true;
        }
        if (i == 0)
        {
            // the owner left: the next member owns the room, shown at their place
            var owner = cd.Users[0];
            SendChat(cd, new ZcRoleChange { Flag = 0, Name = Name(owner) }); // clif_chat_role
            ClearChat(cd, owner); // sent from the new owner (cd->owner was changed first)
            cd.X = owner.X;
            cd.Y = owner.Y;
        }
        DispChat(cd);
        return true;
    }

    /// <summary>clif_parse_ChangeChatOwner + chat_changechatowner: the owner hands the room to a member by name.</summary>
    public static bool ChangeOwner(Player sd, ReadOnlySpan<byte> nextOwnerName)
    {
        var cd = RoomOf(sd);
        if (cd is null || !IsOwner(cd, sd)) return false;
        var name = Cut(nextOwnerName, 24);
        var i = -1;
        for (var k = 1; k < cd.Users.Count; k++)
            if (Name(cd.Users[k]).AsSpan().SequenceEqual(name)) { i = k; break; }
        if (i < 0) return false; // name not found
        ClearChat(cd, sd);
        (cd.Users[0], cd.Users[i]) = (cd.Users[i], cd.Users[0]);
        SendChat(cd, new ZcRoleChange { Flag = 0, Name = Name(cd.Users[0]) });
        SendChat(cd, new ZcRoleChange { Flag = 1, Name = Name(cd.Users[i]) });
        cd.X = cd.Owner.X;
        cd.Y = cd.Owner.Y;
        DispChat(cd);
        return true;
    }

    /// <summary>clif_parse_ChatRoomStatusChange + chat_changechatstatus: owner only.</summary>
    public static bool ChangeStatus(Player sd, ReadOnlySpan<byte> title, ReadOnlySpan<byte> password, int limit, bool pub)
    {
        var cd = RoomOf(sd);
        if (cd is null || !IsOwner(cd, sd)) return false;
        cd.Title = Cut(title, ChatRoom.TitleSize);
        cd.Pass = Cut(password, ChatRoom.PassSize);
        cd.Limit = Math.Min(limit, ChatRoom.MaxUsers);
        cd.Public = pub;
        SendChat(cd, new ZcChangeChatroom
        {
            OwnerId = (uint)cd.OwnerUnit.Id, ChatId = (uint)cd.Id, Limit = (ushort)cd.Limit, Users = (ushort)cd.Users.Count, Flag = ChatStatus(cd),
            Title = cd.Title.Select(b => new RoomTitleByte { C = b }).ToList(),
        });
        DispChat(cd);
        return true;
    }

    /// <summary>clif_parse_KickFromChat + chat_kickchat: the owner kicks a member by name; they cannot come back.</summary>
    public static bool Kick(Player sd, ReadOnlySpan<byte> name)
    {
        var cd = RoomOf(sd);
        if (cd is null || !IsOwner(cd, sd)) return false;
        var n = Cut(name, 24);
        var target = cd.Users.FirstOrDefault(u => Name(u).AsSpan().SequenceEqual(n));
        if (target is null) return false;
        cd.KickList.Add(target.CharId);
        Leave(target, kicked: true);
        return true;
    }

    /// <summary>
    /// clif_parse_GlobalMessage: in a room the text goes to the other members (CHAT_WOS); otherwise to the
    /// players within AREA_SIZE - 5 who are not in a room (AREA_CHAT_WOC). The sender gets ZC_NOTIFY_PLAYERCHAT
    /// from the caller.
    /// </summary>
    public static void GlobalMessage(MapInstance map, Player sd, IPacket packet)
    {
        if (RoomOf(sd) is { } cd)
        {
            SendChat(cd, packet, except: sd);
            return;
        }
        foreach (var u in map.InSight(sd.X, sd.Y, sd))
            if (u is Player p && p.OnMap && SocialState.Of(p).ChatId == 0 && MapInstance.InArea(p.X, p.Y, sd.X, sd.Y, MapInstance.AreaSize - 5))
                p.Client.Send(packet);
    }

    /// <summary>
    /// clif_getareachar_pc / clif_outsight: when a viewer and a room owner come into (or leave) each other's
    /// sight, the room is announced again around the owner (clif_dispchat). Map queue.
    /// </summary>
    public static void OwnerSeen(Unit other)
    {
        if (other is Npc nd && nd.Map is { } m && OfNpc(m, nd) is { } ncd) { DispChat(ncd); return; } // clif_getareachar_unit BL_NPC
        if (other is not Player owner || RoomOf(owner) is not { } cd || cd.Owner != owner) return;
        DispChat(cd);
    }

    // ------------------------------------------------------------------ NPC waiting rooms

    /// <summary>nd->chat_id, readable from any thread: set when the room is made, cleared when it is deleted.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Npc, ChatRoom> NpcRooms = new();

    /// <summary>nd->chat_id: the NPC's waiting room (any thread; the room may still be on its way to the map queue).</summary>
    public static ChatRoom? OfNpc(Npc nd) => NpcRooms.TryGetValue(nd, out var cd) ? cd : null;

    /// <summary>nd->chat_id: the NPC's waiting room on its map.</summary>
    public static ChatRoom? OfNpc(MapInstance map, Npc nd) => OfNpc(nd) is { } cd && cd.Map == map ? cd : null;

    /// <summary>
    /// chat_createnpcchat (waitingroom): the NPC's waiting room, shown around it. Returns the error rathena prints
    /// (the NPC already has a room, or zeny / level over the limit), null when created. Map queue.
    /// </summary>
    public static string? CreateNpc(MapInstance map, Npc nd, ReadOnlySpan<byte> title, int limit, bool pub, int trigger, string ev,
        int zeny, int minLvl, int maxLvl, int newId, string exName)
    {
        var error = NewNpc(map, nd, title, limit, pub, trigger, ev, zeny, minLvl, maxLvl, newId, exName, out var cd);
        if (error is null) PlaceNpc(cd!);
        return error;
    }

    /// <summary>
    /// The first half of chat_createnpcchat, safe from any thread: the checks and the room, which becomes the NPC's
    /// room at once (nd->chat_id). PlaceNpc puts it on the map queue.
    /// </summary>
    public static string? NewNpc(MapInstance map, Npc nd, ReadOnlySpan<byte> title, int limit, bool pub, int trigger, string ev,
        int zeny, int minLvl, int maxLvl, int newId, string exName, out ChatRoom? room)
    {
        room = null;
        if (OfNpc(nd) is not null) return $"chat_createnpcchat: npc '{exName}' already has a chatroom, cannot create new one!";
        if (zeny > MaxZeny || maxLvl > MaxLevel) return $"chat_createnpcchat: npc '{exName}' has a required lvl or amount of zeny over the max limit!";
        // chat_createchat
        var cd = new ChatRoom(newId, map)
        {
            Title = Cut(title, ChatRoom.TitleSize), Pass = [], Public = pub, Limit = Math.Min(limit, ChatRoom.MaxUsers),
            Trigger = trigger, Zeny = zeny, MinLevel = minLvl, MaxLevel = maxLvl, NpcOwner = nd,
            NpcEvent = ev.Length > EventNameLength - 1 ? ev[..(EventNameLength - 1)] : ev, X = nd.X, Y = nd.Y,
        };
        if (!NpcRooms.TryAdd(nd, cd)) return $"chat_createnpcchat: npc '{exName}' already has a chatroom, cannot create new one!";
        room = cd;
        return null;
    }

    /// <summary>The map half of chat_createnpcchat: the room is listed on the map and shown around the NPC. Map queue.</summary>
    public static void PlaceNpc(ChatRoom cd)
    {
        if (cd.NpcOwner is not { } nd || OfNpc(nd) != cd) return; // deleted before it got here
        cd.Map.ChatRooms[cd.Id] = cd;
        DispChat(cd);
    }

    /// <summary>The thread-safe half of chat_deletenpcchat: the NPC no longer has the room. Returns it (null for none).</summary>
    public static ChatRoom? DetachNpc(Npc nd)
    {
        if (OfNpc(nd) is not { } cd) return null;
        NpcRooms.Remove(nd);
        return cd;
    }

    /// <summary>The map half of chat_deletenpcchat: everyone is kicked and the room goes. Map queue.</summary>
    public static void RemoveNpc(ChatRoom cd)
    {
        NpcKickAll(cd);
        if (cd.NpcOwner is { } nd) ClearChat(cd, nd);
        cd.Map.ChatRooms.Remove(cd.Id);
    }

    /// <summary>chat_deletenpcchat (delwaitingroom): everyone is kicked and the room goes. Map queue.</summary>
    public static bool DeleteNpc(MapInstance map, Npc nd)
    {
        if (OfNpc(map, nd) is null || DetachNpc(nd) is not { } cd) return false;
        RemoveNpc(cd);
        return true;
    }

    /// <summary>chat_npckickall (kickwaitingroomall): the last user leaves first.</summary>
    public static void NpcKickAll(ChatRoom cd)
    {
        while (cd.Users.Count > 0) Leave(cd.Users[^1]);
    }

    /// <summary>chat_npckickchat (waitingroomkick): the user with that name leaves as kicked.</summary>
    public static bool NpcKick(ChatRoom cd, ReadOnlySpan<byte> name)
    {
        var n = Cut(name, 24);
        var target = cd.Users.FirstOrDefault(u => Name(u).AsSpan().SequenceEqual(n));
        if (target is null) return false;
        Leave(target, kicked: true);
        return true;
    }

    /// <summary>chat_triggerevent: npc_event_do(cd->npc_event) once enough users are in.</summary>
    public static void TriggerEvent(ChatRoom cd)
    {
        if (cd.Users.Count >= cd.Trigger && cd.NpcEvent.Length > 0)
            cd.Map.RaiseEvent(new GameApi.PlayerNpcEvent(cd.NpcEvent, 0));
    }

    /// <summary>chat_enableevent (at most 127 users trigger it).</summary>
    public static void EnableEvent(ChatRoom cd)
    {
        cd.Trigger &= 0x7f;
        TriggerEvent(cd);
    }

    /// <summary>chat_disableevent.</summary>
    public static void DisableEvent(ChatRoom cd) => cd.Trigger |= 0x80;
}

/// <summary>The battle settings the chat room code reads.</summary>
public readonly record struct BattleConfigView(bool BasicSkillCheck)
{
    public static BattleConfigView From(Data.BattleConfig bc) => new(bc.Get("basic_skill_check", 1) != 0);
}
