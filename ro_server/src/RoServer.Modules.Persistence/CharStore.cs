// Characters (table "char", db/migrations/0001). Field meanings follow rathena's
// `char` table (upstream/rathena/sql-files/main.sql) so loaded rows mean the same.
using Dapper;
using Npgsql;
using RoServer.Bootstrap;
using RoServer.Core.Units;

namespace RoServer.Modules.Persistence;

public sealed class CharStore(Db db) : ICharStore
{
    private const string Columns = """
        char_id, account_id, char_num, name, class, base_level, job_level, base_exp, job_exp, zeny,
        str, agi, vit, "int", dex, luk, pow, sta, wis, spl, con, crt,
        max_hp, hp, max_sp, sp, max_ap, ap, status_point, skill_point, trait_point, "option", karma, manner,
        party_id, guild_id, hair, hair_color, clothes_color, body, weapon, shield, head_top, head_mid, head_bottom, robe,
        last_map, last_x, last_y, save_map, save_x, save_y, rename, delete_date, moves, font, sex,
        hotkey_rowshift, hotkey_rowshift2, title_id, show_equip, disable_call, inventory_slots, body_direction,
        partner_id, father, mother, child, clan_id, fame
        """;

    public Task<List<CharacterRow>> ListAsync(int accountId) => db.ReadAsync(async c =>
        (await c.QueryAsync<CharacterRow>($"SELECT {Columns} FROM \"char\" WHERE account_id = @accountId ORDER BY char_num", new { accountId })).ToList());

    public Task<CharacterRow?> GetAsync(int charId) => db.ReadAsync(c =>
        c.QuerySingleOrDefaultAsync<CharacterRow>($"SELECT {Columns} FROM \"char\" WHERE char_id = @charId", new { charId }));

    public Task<bool> NameTakenAsync(string name) => db.ReadAsync(c =>
        c.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM \"char\" WHERE lower(name) = lower(@name))", new { name }));

    public async Task<(int AccountId, int CharId)?> FindByNameAsync(string name)
    {
        var row = await db.ReadAsync(c => c.QueryFirstOrDefaultAsync<(int, int)?>(
            "SELECT account_id, char_id FROM \"char\" WHERE lower(name) = lower(@name) ORDER BY char_id LIMIT 1", new { name }));
        return row;
    }

    /// <summary>Inserts the character and its start items in one transaction; returns char_id.</summary>
    public async Task<int> CreateAsync(CharacterRow ch, IEnumerable<StartItem> items, int? charId = null)
    {
        var start = items.ToList();
        try { return await InsertAsync(ch, start, charId); }
        catch (PostgresException e) when (charId is null && e is { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "char_pkey" })
        {
            // Rows that were inserted with an id of their own (here, by a tool, by a restored dump) do not move the
            // identity's counter, so it hands out an id that is taken. Move it past them, never back, and try once more.
            await using (var c = await db.OpenAsync())
                await c.ExecuteAsync("""SELECT setval(pg_get_serial_sequence('"char"', 'char_id'), GREATEST(nextval(pg_get_serial_sequence('"char"', 'char_id')), (SELECT max(char_id) FROM "char")))""");
            return await InsertAsync(ch, start, null);
        }
    }

    private async Task<int> InsertAsync(CharacterRow ch, IReadOnlyList<StartItem> items, int? charId)
    {
        await using var c = await db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        var id = await c.ExecuteScalarAsync<int>(
            $"""
            INSERT INTO "char" ({(charId is null ? "" : "char_id, ")}account_id, char_num, name, class, zeny, status_point, str, agi, vit, "int", dex, luk,
                                max_hp, hp, max_sp, sp, hair, hair_color, body, last_map, last_x, last_y, save_map, save_x, save_y, sex)
            VALUES ({(charId is null ? "" : "@CharId, ")}@AccountId, @CharNum, @Name, @Class, @Zeny, @StatusPoint, @Str, @Agi, @Vit, @Int, @Dex, @Luk,
                    @MaxHp, @Hp, @MaxSp, @Sp, @Hair, @HairColor, @Body, @LastMap, @LastX, @LastY, @SaveMap, @SaveX, @SaveY, @Sex)
            RETURNING char_id
            """, new
            {
                CharId = charId ?? 0, ch.AccountId, ch.CharNum, ch.Name, ch.Class, ch.Zeny, ch.StatusPoint, ch.Str, ch.Agi, ch.Vit, ch.Int, ch.Dex, ch.Luk,
                ch.MaxHp, ch.Hp, ch.MaxSp, ch.Sp, ch.Hair, ch.HairColor, ch.Body, ch.LastMap, ch.LastX, ch.LastY, ch.SaveMap, ch.SaveX, ch.SaveY, ch.Sex,
            }, tx);
        foreach (var item in items)
            await c.ExecuteAsync("INSERT INTO item (container, char_id, nameid, amount, equip, identify) VALUES (0, @id, @NameId, @Amount, @EquipPos, true)",
                new { id, item.NameId, item.Amount, item.EquipPos }, tx);
        await tx.CommitAsync();
        return id;
    }

    /// <summary>
    /// char_set_char_online's `last_login`=NOW() (src/char/char.cpp:121-124), called when a character is selected
    /// (char_clif.cpp:955-956) and again when the map server's auth request is accepted (char_mapif.cpp:1048 for an
    /// autotrader coming back, 1077 for a login). Saves do not touch last_login: mmo_char_tosql does not write it.
    /// </summary>
    public async Task SetLastLoginAsync(int charId)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync("UPDATE \"char\" SET last_login = now() WHERE char_id = @charId", new { charId });
    }

    public async Task SetDeleteDateAsync(int charId, DateTime? when)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync("UPDATE \"char\" SET delete_date = @when WHERE char_id = @charId", new { charId, when });
    }

    public async Task DeleteAsync(int charId)
    {
        await using var c = await db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        await c.ExecuteAsync("DELETE FROM \"char\" WHERE char_id = @charId", new { charId }, tx);
        // the character's plugin values (plugin_kv scope 2) go with it, like char_var (ON DELETE CASCADE)
        await c.ExecuteAsync("DELETE FROM plugin_kv WHERE scope = 2 AND owner_id = @charId", new { charId }, tx);
        await tx.CommitAsync();
    }

    /// <summary>
    /// Everything the map server changes on the row, written back on save (§3.2 #8, M2-5): position and save point,
    /// class, levels and exp, zeny, stats and trait stats, HP/SP/AP, status/skill/trait points, option, karma and
    /// manner, look, and the client settings kept on the row. Name, slot, account, party/guild ids, rename and
    /// delete_date belong to the char server and are not touched here.
    /// </summary>
    public async Task SaveAsync(CharacterRow ch, Npgsql.NpgsqlConnection c, Npgsql.NpgsqlTransaction tx)
    {
        await c.ExecuteAsync(
            """
            UPDATE "char" SET class = @Class, base_level = @BaseLevel, job_level = @JobLevel, base_exp = @BaseExp, job_exp = @JobExp,
                zeny = @Zeny, str = @Str, agi = @Agi, vit = @Vit, "int" = @Int, dex = @Dex, luk = @Luk,
                pow = @Pow, sta = @Sta, wis = @Wis, spl = @Spl, con = @Con, crt = @Crt,
                max_hp = @MaxHp, hp = @Hp, max_sp = @MaxSp, sp = @Sp, max_ap = @MaxAp, ap = @Ap,
                status_point = @StatusPoint, skill_point = @SkillPoint, trait_point = @TraitPoint,
                "option" = @Option, karma = @Karma, manner = @Manner, font = @Font, title_id = @TitleId, show_equip = @ShowEquip, disable_call = @DisableCall, inventory_slots = @InventorySlots,
                hotkey_rowshift = @HotkeyRowshift, hotkey_rowshift2 = @HotkeyRowshift2, hair = @Hair, hair_color = @HairColor, clothes_color = @ClothesColor, body = @Body,
                weapon = @Weapon, shield = @Shield, head_top = @HeadTop, head_mid = @HeadMid, head_bottom = @HeadBottom, robe = @Robe,
                last_map = @LastMap, last_x = @LastX, last_y = @LastY, save_map = @SaveMap, save_x = @SaveX, save_y = @SaveY,
                body_direction = @BodyDirection,
                partner_id = NULLIF(@PartnerId, 0), father = NULLIF(@Father, 0), mother = NULLIF(@Mother, 0), child = NULLIF(@Child, 0), clan_id = NULLIF(@ClanId, 0),
                fame = @Fame
            WHERE char_id = @CharId
            """, ch, tx);
    }
}
