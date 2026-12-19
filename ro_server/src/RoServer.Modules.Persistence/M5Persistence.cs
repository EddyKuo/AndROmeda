// Loads and saves the M5 parts of a player with the rest of the character (PlayerStore):
//  - achievements (table achievement, db/migrations/0008; rathena int_achievement.cpp mapif_achievements_fromsql /
//    mapif_achievement_save: rows of achievements no longer held are deleted, the rest written)
//  - (cash points, Kafra points and the bank vault are account variables in the script variable store:
//    Core/Economy/AccountPoints.cs, saved by ScriptVarStore in the same transaction)
//  - the clan list (clan, clan_alliance; rathena int_clan.cpp inter_clan_fromsql), read once at start
// A part is captured on the map queue (SaveSnapshot) and written in the same transaction, so an achievement reward
// goes to the database together with the item and points it gave.
using Dapper;
using Npgsql;
using RoServer.Core.Achievements;
using RoServer.Core.Social;
using RoServer.Core.Units;

namespace RoServer.Modules.Persistence;

public sealed class M5Snapshot
{
    public int CharId { get; init; }
    public int AccountId { get; init; }
    /// <summary>Null when the achievements were never loaded (nothing is written then).</summary>
    public IReadOnlyList<AchievementEntry>? Achievements { get; init; }

    public static M5Snapshot Capture(Player p)
    {
        var log = AchievementLog.Of(p);
        return new M5Snapshot
        {
            CharId = p.CharId,
            AccountId = p.AccountId,
            Achievements = log.Loaded ? log.Snapshot() : null,
        };
    }
}

public static class M5Persistence
{
    private sealed record AchievementRow(long Id, int Count1, int Count2, int Count3, int Count4, int Count5, int Count6, int Count7,
        int Count8, int Count9, int Count10, DateTime? Completed, DateTime? Rewarded);

    private static long Unix(DateTime? t) => t is { } v ? new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)).ToUnixTimeSeconds() : 0;

    private static DateTime? Time(long unix) => unix > 0 ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime : null;

    public static async Task LoadAsync(NpgsqlConnection c, Player p)
    {
        var rows = await c.QueryAsync<AchievementRow>(
            "SELECT id, count1, count2, count3, count4, count5, count6, count7, count8, count9, count10, completed, rewarded FROM achievement WHERE char_id = @cid ORDER BY id",
            new { cid = p.CharId });
        var log = AchievementLog.Of(p);
        log.Load(rows.Select(r => new AchievementEntry
        {
            Id = (int)r.Id,
            Count = [r.Count1, r.Count2, r.Count3, r.Count4, r.Count5, r.Count6, r.Count7, r.Count8, r.Count9, r.Count10],
            Completed = Unix(r.Completed),
            Rewarded = Unix(r.Rewarded),
        }));
        log.Loaded = true;
    }

    public static async Task WriteAsync(NpgsqlConnection c, NpgsqlTransaction tx, M5Snapshot s)
    {
        if (s.Achievements is { } list)
        {
            var keep = list.Select(a => (long)a.Id).ToArray();
            await c.ExecuteAsync("DELETE FROM achievement WHERE char_id = @cid AND NOT (id = ANY(@keep))", new { cid = s.CharId, keep }, tx);
            foreach (var a in list)
                await c.ExecuteAsync(
                    """
                    INSERT INTO achievement (char_id, id, count1, count2, count3, count4, count5, count6, count7, count8, count9, count10, completed, rewarded)
                    VALUES (@cid, @id, @c1, @c2, @c3, @c4, @c5, @c6, @c7, @c8, @c9, @c10, @completed, @rewarded)
                    ON CONFLICT (char_id, id) DO UPDATE SET count1 = EXCLUDED.count1, count2 = EXCLUDED.count2, count3 = EXCLUDED.count3,
                        count4 = EXCLUDED.count4, count5 = EXCLUDED.count5, count6 = EXCLUDED.count6, count7 = EXCLUDED.count7,
                        count8 = EXCLUDED.count8, count9 = EXCLUDED.count9, count10 = EXCLUDED.count10,
                        completed = EXCLUDED.completed, rewarded = EXCLUDED.rewarded
                    """,
                    new
                    {
                        cid = s.CharId, id = (long)a.Id,
                        c1 = Math.Max(0, a.Count[0]), c2 = Math.Max(0, a.Count[1]), c3 = Math.Max(0, a.Count[2]), c4 = Math.Max(0, a.Count[3]),
                        c5 = Math.Max(0, a.Count[4]), c6 = Math.Max(0, a.Count[5]), c7 = Math.Max(0, a.Count[6]), c8 = Math.Max(0, a.Count[7]),
                        c9 = Math.Max(0, a.Count[8]), c10 = Math.Max(0, a.Count[9]),
                        completed = Time(a.Completed), rewarded = Time(a.Rewarded),
                    }, tx);
        }
    }

    private sealed record ClanRow(int ClanId, string Name, string Master, string Mapname, short MaxMember);
    private sealed record AllianceRow(int ClanId, short Opposition, int AllianceId, string Name);

    /// <summary>inter_clan_fromsql: every clan with its alliances.</summary>
    public static async Task<List<Clan>> LoadClansAsync(Db db)
    {
        await using var c = await db.OpenAsync();
        var alliances = (await c.QueryAsync<AllianceRow>("SELECT clan_id, opposition, alliance_id, name FROM clan_alliance ORDER BY clan_id, alliance_id"))
            .ToLookup(a => a.ClanId);
        return (await c.QueryAsync<ClanRow>("SELECT clan_id, name, master, mapname, max_member FROM clan ORDER BY clan_id"))
            .Select(r => new Clan
            {
                Id = r.ClanId, Name = r.Name, Master = r.Master, Map = r.Mapname, MaxMember = r.MaxMember,
                Alliances = alliances[r.ClanId].Select(a => new ClanAlliance(a.AllianceId, a.Opposition, a.Name)).ToList(),
            }).ToList();
    }
}

/// <summary>chrif_divorce -> char_divorce_char_sql for a partner who is offline.</summary>
public sealed class FamilyStore(Db db) : IFamilyStore
{
    public async Task DivorceAsync(int charId, int partnerId)
    {
        // The online side (charId) is changed in memory and saved with its character; this writes the offline partner.
        await using var c = await db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        await c.ExecuteAsync("UPDATE \"char\" SET partner_id = NULL WHERE char_id = @partnerId AND partner_id = @charId", new { charId, partnerId }, tx);
        // char_divorce_char_sql deletes the wedding ring (container 0 = inventory)
        await c.ExecuteAsync(
            "DELETE FROM item WHERE id = (SELECT id FROM item WHERE container = 0 AND char_id = @partnerId AND nameid IN (2634, 2635) ORDER BY id LIMIT 1)",
            new { partnerId }, tx);
        await tx.CommitAsync();
    }
}
