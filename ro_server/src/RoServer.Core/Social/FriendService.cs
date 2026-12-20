// Friend lists. Ported from rathena src/map/clif.cpp (commit 1c33058), GPL-3.0:
// clif_friendslist_toggle 15308-15321, clif_friendslist_toggle_sub 15324-15350,
// clif_friendslist_send 15356-15391, clif_friendslist_reqack 15398-15413,
// clif_friendlist_req 15418-15428, clif_parse_FriendsListAdd 15433-15480,
// clif_parse_FriendsListReply 15486-15549, clif_parse_FriendsListRemove 15555-15614,
// the login toggle in clif_parse_LoadEndAck 10949-10979 and the logout toggle in
// unit_remove_map (src/map/unit.cpp:3975-3980). Saving: char.cpp writes the list
// with the character; here every change is written right away (the friends table).
//
// @noask (clif.cpp:15459-15463, msg 398) since local batch 30.
// Left out: the char server's friend list cleanup when a character is deleted (the foreign keys
// cascade instead). AG_ADD_FRIEND (clif.cpp:15527, 15547) is updated on each player's own map queue.
using System.Text;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Social;

public sealed class FriendService
{
    /// <summary>MAX_FRIENDS (src/common/mmo.hpp), a setting here. It only stops new friends: a longer list stays.</summary>
    private int MaxFriends => _hub.World.Data.Limits.MaxFriends;

    private readonly Lock _gate = new();
    private readonly SocialHub _hub;

    internal FriendService(SocialHub hub) => _hub = hub;

    private bool AutoAdd => _hub.World.Data.Battle.Get("friend_auto_add", 1) != 0;
    private static byte[] Bytes(string s) => Encoding.Latin1.GetBytes(s);
    private static void Send(Player p, IPacket packet) => p.Client.Send(packet);

    /// <summary>The friend list (copy).</summary>
    public IReadOnlyList<FriendEntry> List(Player p)
    {
        lock (_gate) return SocialState.Of(p).Friends.ToList();
    }

    /// <summary>Loads the friend list (char_mmo_char_fromsql friends).</summary>
    public async Task LoadAsync(Player p)
    {
        var list = await _hub.Store.LoadFriendsAsync(p.CharId);
        lock (_gate)
        {
            var friends = SocialState.Of(p).Friends;
            friends.Clear();
            friends.AddRange(list);
        }
    }

    private static ZcFriendsState Toggle(FriendEntry f, bool online) =>
        new() { Aid = (uint)f.AccountId, Cid = (uint)f.CharId, Offline = (byte)(online ? 0 : 1), Name = Bytes(f.Name) };

    /// <summary>clif_friendslist_send: the list, then ZC_FRIENDS_STATE for each friend online (pc_authok).</summary>
    public void SendList(Player sd)
    {
        lock (_gate)
        {
            var friends = SocialState.Of(sd).Friends;
            Send(sd, new ZcFriendsList
            {
                Friends = friends.Select(f => new ZcFriendsListSub { Aid = (uint)f.AccountId, Cid = (uint)f.CharId, Name = Bytes(f.Name) }).ToList(),
            });
            foreach (var f in friends)
                if (_hub.World.OnlineByChar(f.CharId) is not null) Send(sd, Toggle(f, true));
        }
    }

    /// <summary>clif_parse_LoadEndAck (connect_new): tell the friends who have this character listed that it logged in.</summary>
    public void OnLoadEnd(Player sd) => NotifyFriends(sd, online: true, onlyMine: AutoAdd);

    /// <summary>unit_remove_map on logout: clif_friendslist_toggle_sub(..., false) to every player online.</summary>
    public void OnLogout(Player sd) => NotifyFriends(sd, online: false, onlyMine: false);

    private void NotifyFriends(Player sd, bool online, bool onlyMine)
    {
        lock (_gate)
        {
            // friend_auto_add: only the players on my own list are checked; otherwise everyone online
            IEnumerable<Player> targets = onlyMine
                ? SocialState.Of(sd).Friends.Select(f => _hub.World.OnlineByChar(f.CharId)).OfType<Player>()
                : _hub.World.Online.ToList();
            foreach (var tsd in targets)
            {
                if (tsd == sd) continue;
                var theirs = SocialState.Of(tsd).Friends.FirstOrDefault(f => f.AccountId == sd.AccountId && f.CharId == sd.CharId);
                if (theirs is not null) Send(tsd, Toggle(theirs, online));
            }
        }
    }

    private static ZcAddFriendsList ReqAck(Player? fsd, int type) => new()
    {
        Result = (ushort)type,
        FriendAid = (uint)(fsd?.AccountId ?? 0), FriendGid = (uint)(fsd?.CharId ?? 0), Name = fsd is null ? [] : Bytes(fsd.Character.Name),
    };

    /// <summary>clif_parse_FriendsListAdd: ask the named player (exact name) to become friends.</summary>
    public bool Add(Player sd, string name)
    {
        var fsd = _hub.World.OnlineByName(name);
        if (fsd is not null && fsd.Character.Name != name) fsd = null;
        if (fsd is null)
        {
            PartyService.Display(sd, "Character not found."); // msg_txt 3
            return false;
        }
        if (sd.Id == fsd.Id) return false; // adding oneself
        lock (_gate)
        {
            var mine = SocialState.Of(sd);
            if (mine.Friends.Count >= MaxFriends) { Send(sd, ReqAck(fsd, 2)); return false; }
            if (fsd.NoAsk) // @noask [LuzZza]
            {
                if (_hub.World.Data is { } gd) NoAsk.Sub(gd.Messages, sd, fsd, NoAsk.Friend); // Autorejected friend request from %s.
                return false;
            }
            if (mine.Friends.Any(f => f.CharId == fsd.CharId))
            {
                PartyService.Display(sd, "Friend already exists."); // msg_txt 671
                return false;
            }
            SocialState.Of(fsd).FriendReq = sd.CharId;
            mine.FriendReq = fsd.CharId;
            Send(fsd, new ZcReqAddFriends { ReqAid = (uint)sd.AccountId, ReqGid = (uint)sd.CharId, Name = Bytes(sd.Character.Name) });
            return true;
        }
    }

    /// <summary>AG_ADD_FRIEND with the friend count, on the player's map queue (the two may be on different maps).</summary>
    private static void AddFriendAchievement(Player p, int count)
    {
        var map = p.Map ?? p.PendingMap;
        map?.Actor.Post(() => { if ((p.Map ?? p.PendingMap) == map) Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.AddFriend, count); });
    }

    /// <summary>clif_parse_FriendsListReply: reply 0 rejects, anything else accepts.</summary>
    public bool Reply(Player sd, int accountId, int reply)
    {
        if (sd.Id == accountId) return false;
        var fsd = _hub.World.OnlineByAccount(accountId);
        if (fsd is null) return false;
        lock (_gate)
        {
            var mine = SocialState.Of(sd);
            var theirs = SocialState.Of(fsd);
            // rathena reads the reply into a char: only its low byte counts
            if ((sbyte)reply == 0 || !(mine.FriendReq == fsd.CharId && theirs.FriendReq == sd.CharId))
            {
                Send(fsd, ReqAck(sd, 1));
                return false;
            }
            if (theirs.Friends.Count >= MaxFriends) { Send(fsd, ReqAck(sd, 2)); return false; }
            theirs.Friends.Add(new FriendEntry(sd.AccountId, sd.CharId, sd.Character.Name));
            var (a, b) = (fsd.CharId, sd.CharId);
            _hub.Write(s => s.AddFriendAsync(a, b));
            Send(fsd, ReqAck(sd, 0));
            // Ported from rathena src/map/clif.cpp:15527 clif_parse_FriendsListReply (commit 1c33058), GPL-3.0:
            // achievement_update_objective(f_sd, AG_ADD_FRIEND, 1, i + 1), i the slot the friend took
            AddFriendAchievement(fsd, theirs.Friends.Count);
            if (AutoAdd)
            {
                if (mine.Friends.Any(f => f.CharId == fsd.CharId)) return true; // already there
                if (mine.Friends.Count >= MaxFriends) { Send(sd, ReqAck(fsd, 2)); return true; }
                mine.Friends.Add(new FriendEntry(fsd.AccountId, fsd.CharId, fsd.Character.Name));
                _hub.Write(s => s.AddFriendAsync(b, a));
                Send(sd, ReqAck(fsd, 0));
                AddFriendAchievement(sd, mine.Friends.Count); // clif.cpp:15547
            }
            return true;
        }
    }

    /// <summary>clif_parse_FriendsListRemove: off both lists (the other one through the database when offline).</summary>
    public bool Remove(Player sd, int accountId, int charId)
    {
        lock (_gate)
        {
            var mine = SocialState.Of(sd).Friends;
            var i = mine.FindIndex(f => f.CharId == charId && f.AccountId == accountId);
            if (i < 0)
            {
                PartyService.Display(sd, "Name not found in list."); // msg_txt 672
                return false;
            }
            var fsd = _hub.World.OnlineByAccount(accountId);
            if (fsd is not null && fsd.CharId == charId)
            {
                var theirs = SocialState.Of(fsd).Friends;
                var j = theirs.FindIndex(f => f.CharId == sd.CharId && f.AccountId == sd.AccountId);
                if (j >= 0)
                {
                    theirs.RemoveAt(j);
                    Send(fsd, new ZcDeleteFriends { Aid = (uint)sd.AccountId, Cid = (uint)sd.CharId });
                }
            }
            var (me, other) = (sd.CharId, charId);
            _hub.Write(s => s.RemoveFriendAsync(other, me)); // friend's list (chrif_removefriend when offline)
            mine.RemoveAt(i);
            _hub.Write(s => s.RemoveFriendAsync(me, other));
            PartyService.Display(sd, "Friend removed."); // msg_txt 674
            Send(sd, new ZcDeleteFriends { Aid = (uint)accountId, Cid = (uint)charId });
            return true;
        }
    }
}
