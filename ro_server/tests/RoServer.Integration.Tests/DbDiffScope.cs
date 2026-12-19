// The part of a db_diff that belongs to the characters a test uses. The db_diff tests (EconomyTests, MarketWireTests)
// check that a failed economy write changes nothing, but the server keeps writing for everyone else meanwhile: the
// $ variables every autosave interval (GameServer.MapregSaveAsync, rathena mapreg_save_timer), mail that expires
// (mail_timer), guild and party changes, and the saves of characters other tests left online. PlayerStore.HoldSavesAsync
// stops only the per-character saves, so the diff is scoped to the rows of the test's own accounts and characters
// instead (local batch 35).
using System.Text.Json;
using RoServer.Modules.Persistence;
using RoServer.Bootstrap;

namespace RoServer.Integration.Tests;

public static class DbDiffScope
{
    /// <summary>Columns that name the account or character a row belongs to (db/migrations).</summary>
    private static readonly string[] CharColumns = ["char_id", "dest_id", "send_id"];

    /// <summary>
    /// Tables that hold server-wide or guild/party state with no account or character column: written by the $ variable
    /// save and the guild / party / clan code, which none of the db_diff tests touch.
    /// </summary>
    private static readonly HashSet<string> SharedTables =
    [
        "server_var", "guild", "guild_position", "guild_alliance", "guild_expulsion", "guild_skill", "guild_castle",
        "guild_storage_log", "party", "clan", "clan_alliance",
    ];

    /// <summary>
    /// The rows of the diff that are not someone else's. A row is someone else's when it names an owner (char_id,
    /// account_id, dest_id, send_id) and none of them is one of the test's characters or accounts; when its table is
    /// shared state (SharedTables); when it is an item with no owner column in a guild storage, or attached to someone
    /// else's mail; or when it is a card or option of someone else's item. Everything else stays, so a row the test's
    /// write should not have left still shows.
    /// </summary>
    public static IReadOnlyList<DbTableDiff> Own(object? diff, IReadOnlyCollection<int> accountIds, IReadOnlyCollection<int> charIds)
    {
        var tables = Assert.IsAssignableFrom<IReadOnlyList<DbTableDiff>>(diff);
        var foreignMail = new HashSet<long>();
        var foreignItem = new HashSet<long>();

        bool? Owned(JsonElement row)
        {
            var named = false;
            foreach (var col in CharColumns)
                if (Int(row, col) is { } id and not 0)
                {
                    named = true;
                    if (charIds.Contains((int)id)) return true;
                }
            if (Int(row, "account_id") is { } aid and not 0)
            {
                named = true;
                if (accountIds.Contains((int)aid)) return true;
            }
            return named ? false : null;
        }

        // first pass: mail and items, so attachments, cards and options can follow them
        foreach (var t in tables.Where(t => t.Table is "mail" or "item"))
            foreach (var r in t.Added.Concat(t.Removed))
            {
                using var doc = JsonDocument.Parse(r);
                var row = doc.RootElement;
                var owned = Owned(row);
                if (t.Table == "item" && owned is null)
                    owned = Int(row, "guild_id") is not null ? false : null;
                if (owned != false) continue;
                (t.Table == "mail" ? foreignMail : foreignItem).Add(Int(row, "id")!.Value);
            }
        foreach (var t in tables.Where(t => t.Table == "item"))
            foreach (var r in t.Added.Concat(t.Removed))
            {
                using var doc = JsonDocument.Parse(r);
                if (Int(doc.RootElement, "mail_id") is { } mail && foreignMail.Contains(mail))
                    foreignItem.Add(Int(doc.RootElement, "id")!.Value);
            }

        bool Mine(string table, string r)
        {
            if (SharedTables.Contains(table)) return false;
            using var doc = JsonDocument.Parse(r);
            var row = doc.RootElement;
            return table switch
            {
                "item" => !foreignItem.Contains(Int(row, "id")!.Value),
                "item_card" or "item_option" => !foreignItem.Contains(Int(row, "item_id")!.Value),
                _ => Owned(row) != false,
            };
        }

        var result = new List<DbTableDiff>();
        foreach (var t in tables)
        {
            var added = t.Added.Where(r => Mine(t.Table, r)).ToList();
            var removed = t.Removed.Where(r => Mine(t.Table, r)).ToList();
            if (added.Count > 0 || removed.Count > 0) result.Add(new DbTableDiff(t.Table, added, removed));
        }
        return result;
    }

    private static long? Int(JsonElement row, string column) =>
        row.TryGetProperty(column, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : null;
}
