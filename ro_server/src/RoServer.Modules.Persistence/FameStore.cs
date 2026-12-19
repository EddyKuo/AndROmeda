// The char server's side of the fame lists and of CZ_REQNAME_BYGID2. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/char/char.cpp:2008-2064 char_read_fame_list (the `char` rows with fame > 0; Core/Social/FameLists.cs filters
//    by class, sorts and keeps ten), 2068-2089 char_loadName (PACKETVER >= 20180221: "" when there is no such character)
using Dapper;
using RoServer.Core.Social;

namespace RoServer.Modules.Persistence;

public sealed class FameStore(Db db) : IFameStore
{
    // char.class is smallint (migration 0001), so Dapper hands it over as a short.
    private sealed record Row(int CharId, int Fame, string Name, short Class);

    public async Task<IReadOnlyList<FameRow>> ReadAsync()
    {
        await using var c = await db.OpenAsync();
        return (await c.QueryAsync<Row>("SELECT char_id, fame, name, class FROM \"char\" WHERE fame > 0"))
            .Select(r => new FameRow(r.CharId, r.Fame, r.Name, r.Class)).ToList();
    }

    /// <summary>char_loadName: the name of a character, "" when there is none.</summary>
    public async Task<string> NameAsync(int charId)
    {
        await using var c = await db.OpenAsync();
        return await c.QuerySingleOrDefaultAsync<string>("SELECT name FROM \"char\" WHERE char_id = @charId", new { charId }) ?? "";
    }
}
