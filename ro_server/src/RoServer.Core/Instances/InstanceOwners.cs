// Who owns an instance and who hears about it. Ported from rathena (commit 1c33058), GPL-3.0:
// instance.cpp instance_getsd 294-324 (party_getavailablesd / guild_getavailablesd), instance_create's
// owner checks 608-708 (map_charid2sd / party_search / guild_search / clan_search) and the leader checks
// of instance_destroy_command 850-927 (party leader flag, guild master by name).
//
// Parties come from Social/PartyService.cs, guilds from Social/GuildService.cs and clans from
// Social/ClanService.cs. Each keeps its own lock; InstanceManager calls these under its own lock, so
// none of those services may wait on the instance manager while holding theirs.
// Left out: clan instances have no destroy button in rathena (no IM_CLAN branch), so IsLeader is false.
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Core.Instances;

public interface IInstanceOwners
{
    /// <summary>map_charid2sd / party_search / guild_search / clan_search: the owner is known.</summary>
    bool Exists(InstanceMode mode, int ownerId);

    /// <summary>sd->status.char_id / party_id / guild_id / clan_id; 0 for none.</summary>
    int OwnerOf(Player p, InstanceMode mode);

    /// <summary>The online players a clif_send with target SELF / PARTY / GUILD / CLAN reaches.</summary>
    IReadOnlyList<Player> Members(InstanceMode mode, int ownerId);

    /// <summary>instance_destroy_command: the party leader or the guild master.</summary>
    bool IsLeader(Player p, InstanceMode mode, int ownerId);
}

/// <summary>The owners as the party, guild and clan services know them.</summary>
public sealed class WorldInstanceOwners(GameWorld world) : IInstanceOwners
{
    public bool Exists(InstanceMode mode, int ownerId) => mode switch
    {
        InstanceMode.None => true,
        InstanceMode.Char => world.OnlineByChar(ownerId) is not null,
        InstanceMode.Party => ownerId > 0 && world.Social.Parties.Get(ownerId) is not null,
        InstanceMode.Guild => ownerId > 0 && world.Guilds.Find(ownerId) is not null,
        InstanceMode.Clan => ownerId > 0 && world.Clans.Search(ownerId) is not null,
        _ => false,
    };

    public int OwnerOf(Player p, InstanceMode mode) => mode switch
    {
        InstanceMode.Char => p.CharId,
        InstanceMode.Party => p.Character.PartyId ?? 0,
        InstanceMode.Guild => p.Character.GuildId ?? 0,
        InstanceMode.Clan => p.Character.ClanId ?? 0,
        _ => 0,
    };

    public IReadOnlyList<Player> Members(InstanceMode mode, int ownerId)
    {
        if (ownerId <= 0) return [];
        switch (mode)
        {
            case InstanceMode.Char:
                return world.OnlineByChar(ownerId) is { } p ? [p] : [];
            case InstanceMode.Party:
                // party->data[i].sd in slot order
                return world.Social.Parties.Get(ownerId) is { } party ? [.. party.OnlinePlayers] : [];
            case InstanceMode.Guild:
                return world.Guilds.Read(() => world.Guilds.Find(ownerId) is { } g
                    ? g.Members.Where(m => m.Sd is not null).Select(m => m.Sd!).ToList()
                    : []);
            case InstanceMode.Clan:
                return world.Clans.Search(ownerId) is null
                    ? []
                    : world.Online.Where(p => p.Character.ClanId == ownerId).OrderBy(p => p.CharId).ToList();
            default:
                return [];
        }
    }

    public bool IsLeader(Player p, InstanceMode mode, int ownerId) => mode switch
    {
        InstanceMode.Char => p.CharId == ownerId,
        // ARR_FIND(pd->data[i].sd == sd && pd->party.member[i].leader)
        InstanceMode.Party => world.Social.Parties.Get(ownerId) is { } party
                              && party.Members.Any(m => m.Leader && m.Player == p),
        // strcmp(sd->status.name, gd->guild.master) == 0
        InstanceMode.Guild => world.Guilds.Read(() => world.Guilds.Find(ownerId) is { } g && g.Master == p.Character.Name),
        _ => false,
    };
}
