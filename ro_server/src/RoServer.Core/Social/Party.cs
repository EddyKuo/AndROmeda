// The party as the map server and the char server keep it: struct party,
// party_member (src/common/mmo.hpp) and party_data (src/map/party.hpp), rathena
// commit 1c33058. ro_server runs the char server's party code in the same
// process, so one object holds both halves: the member rows (char server) and
// the online sessions (map server's data[i].sd).
using RoServer.Core.Units;

namespace RoServer.Core.Social;

/// <summary>party_member plus party_data.data[i].sd.</summary>
public sealed class PartyMember
{
    public int AccountId { get; init; }
    public int CharId { get; init; }
    public string Name { get; init; } = "";
    public int Class { get; internal set; }
    /// <summary>member.lv (int_party keeps it for the even share range).</summary>
    public int Lv { get; internal set; }
    /// <summary>member.map without ".gat".</summary>
    public string Map { get; internal set; } = "";
    public bool Leader { get; internal set; }
    /// <summary>member.online as the char server sees it (set by party_send_movemap / party_send_logout).</summary>
    public bool Online { get; internal set; }
    /// <summary>data[i].sd: the session on this server, null when logged out.</summary>
    internal Player? Sd { get; set; }
}

/// <summary>struct party + party_data (int_party's min_lv / max_lv included).</summary>
public sealed class Party
{
    /// <summary>MAX_PARTY (src/common/mmo.hpp).</summary>
    public const int MaxParty = 12;

    public Party(int id, string name)
    {
        Id = id;
        Name = name;
    }

    public int Id { get; }
    public string Name { get; }
    /// <summary>party.exp: 1 = even share.</summary>
    public int Exp { get; internal set; }
    /// <summary>party.item: bit 1 = shared pickup (loot priority), bit 2 = random share of what is picked up.</summary>
    public int Item { get; internal set; }

    internal readonly PartyMember?[] Members = new PartyMember?[MaxParty];
    /// <summary>int_party: level range of the online members.</summary>
    internal int MinLv = int.MaxValue, MaxLv;
    /// <summary>party.itemc: the round robin position (party_item_share_type &amp; 2, not the default).</summary>
    internal int ItemC;

    internal IEnumerable<PartyMember> Current => Members.OfType<PartyMember>();
    /// <summary>party.count: members online.</summary>
    internal int Count => Current.Count(m => m.Online);
    /// <summary>party_data.size (char server): members with a level.</summary>
    internal int Size => Current.Count(m => m.Lv != 0);
    internal int IndexOf(int accountId, int charId) => Array.FindIndex(Members, m => m is not null && m.AccountId == accountId && m.CharId == charId);
    internal int IndexOf(Player sd) => Array.FindIndex(Members, m => m?.Sd == sd);
    /// <summary>party_getavailablesd.</summary>
    internal Player? AvailableSd => Current.FirstOrDefault(m => m.Sd is not null)?.Sd;
}
